using System.Buffers.Binary;
using System.Diagnostics;
using System.Net.Sockets;
using MeterHub.Core;
using MeterHub.Data;
using Microsoft.EntityFrameworkCore;

namespace MeterHub.Collector;

public class Worker(ILogger<Worker> logger, IDbContextFactory<MeterHubDbContext> dbFactory) : BackgroundService
{
    private const int MeterCount = 100;          // meters ISK-001 .. ISK-100
    private const int MaxParallel = 100;         // max simultaneous connections
    private const int MaxAttempts = 3;           // read attempts per meter

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var meterIds = Enumerable.Range(1, MeterCount).Select(i => (uint)i).ToList();
        using var limiter = new SemaphoreSlim(MaxParallel);

        while (!stoppingToken.IsCancellationRequested)
        {
            var sw = Stopwatch.StartNew();

            // start reading all meters, at most MaxParallel at a time
            var tasks = meterIds.Select(async id =>
            {
                await limiter.WaitAsync(stoppingToken);      // wait for a free slot
                try
                {
                    return await ReadMeterAsync(id, stoppingToken);
                }
                finally
                {
                    limiter.Release();                       // free the slot
                }
            });

            Reading?[] results = await Task.WhenAll(tasks);
            var readings = results.Where(r => r != null).Select(r => r!).ToList();

            int? newCount = null;   // null = saving failed

            // a database failure must not stop the collector
            try
            {
                newCount = await SaveNewReadingsAsync(readings, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Saving {Count} readings failed", readings.Count);
            }

            if (newCount is int saved)
            {
                logger.LogInformation(
                    "Cycle done: {Ok}/{Total} read, {New} new, {Dup} duplicates, {Ms} ms",
                    readings.Count, MeterCount, saved, readings.Count - saved, sw.ElapsedMilliseconds);
            }
            else
            {
                logger.LogWarning(
                    "Cycle done: {Ok}/{Total} read, NOT SAVED, {Ms} ms",
                    readings.Count, MeterCount, sw.ElapsedMilliseconds);
            }

            await Task.Delay(10_000, stoppingToken);         // next cycle in 10 s
        }
    }

    // saves only readings that are not in the database yet (idempotency); returns how many were saved
    private async Task<int> SaveNewReadingsAsync(List<Reading> readings, CancellationToken stoppingToken)
    {
        if (readings.Count == 0)
        {
            return 0;
        }

        await using var db = await dbFactory.CreateDbContextAsync(stoppingToken);

        var serials = readings.Select(r => r.MeterSerial).Distinct().ToList();
        var minTs = readings.Min(r => r.Timestamp);

        // keys that already exist for these meters since the oldest new reading
        var existingKeys = (await db.Readings
                .Where(r => serials.Contains(r.MeterSerial) && r.Timestamp >= minTs)
                .Select(r => new { r.MeterSerial, r.ObisCode, r.Timestamp })
                .ToListAsync(stoppingToken))
            .Select(e => (Serial: e.MeterSerial, Obis: e.ObisCode, Timestamp: e.Timestamp))
            .ToHashSet();

        // pure filtering logic lives in Core so it can be unit tested
        var newReadings = ReadingDeduplicator.FilterNew(readings, existingKeys);

        db.Readings.AddRange(newReadings);
        await db.SaveChangesAsync(stoppingToken);

        return newReadings.Count;
    }

    // reads one meter with retries and exponential backoff (500 ms, 1000 ms ...)
    private async Task<Reading?> ReadMeterAsync(uint meterId, CancellationToken stoppingToken)
    {
        for (int attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            var reading = await ReadOnceAsync(meterId, stoppingToken);
            if (reading is not null)
            {
                return reading;
            }

            if (attempt < MaxAttempts)
            {
                TimeSpan delay = TimeSpan.FromMilliseconds(500 * Math.Pow(2, attempt - 1));
                await Task.Delay(delay, stoppingToken);
            }
        }

        logger.LogWarning("Meter {Id} failed after {Attempts} attempts", meterId, MaxAttempts);
        return null;
    }

    // one attempt; returns null if it fails (timeout, connection error, bad packet)
    private async Task<Reading?> ReadOnceAsync(uint meterId, CancellationToken stoppingToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));

            using var client = new TcpClient();
            await client.ConnectAsync("127.0.0.1", 5000, timeout.Token);
            var stream = client.GetStream();

            byte[] request = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(request, meterId);
            await stream.WriteAsync(request, timeout.Token);

            byte[] buffer = new byte[PacketParser.PacketLength];
            await stream.ReadExactlyAsync(buffer, timeout.Token);
            return PacketParser.Parse(buffer);
        }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogDebug("Meter {Id} timeout", meterId);
        }
        catch (Exception ex)
        {
            logger.LogDebug("Meter {Id} failed: {Message}", meterId, ex.Message);
        }
        return null;
    }
}