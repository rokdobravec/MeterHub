using System.Buffers.Binary;
using System.Diagnostics;
using System.Net.Sockets;
using MeterHub.Core;
using MeterHub.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MeterHub.Collector;

public class Worker(
    ILogger<Worker> logger,
    IDbContextFactory<MeterHubDbContext> dbFactory,
    IOptions<CollectorOptions> options) : BackgroundService
{
    // settings from the "Collector" section of appsettings.json
    private readonly CollectorOptions _opt = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation(
            "Collector started: {Meters} meters at {Host}:{Port}, max {Parallel} parallel, every {Cycle} s",
            _opt.MeterCount, _opt.Host, _opt.Port, _opt.MaxParallel, _opt.CycleSeconds);

        var meterIds = Enumerable.Range(1, _opt.MeterCount).Select(i => (uint)i).ToList();
        using var limiter = new SemaphoreSlim(_opt.MaxParallel);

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
                    readings.Count, _opt.MeterCount, saved, readings.Count - saved, sw.ElapsedMilliseconds);
            }
            else
            {
                logger.LogWarning(
                    "Cycle done: {Ok}/{Total} read, NOT SAVED, {Ms} ms",
                    readings.Count, _opt.MeterCount, sw.ElapsedMilliseconds);
            }

            await Task.Delay(TimeSpan.FromSeconds(_opt.CycleSeconds), stoppingToken);   // wait for next cycle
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
        for (int attempt = 1; attempt <= _opt.MaxAttempts; attempt++)
        {
            var reading = await ReadOnceAsync(meterId, stoppingToken);
            if (reading is not null)
            {
                return reading;
            }

            if (attempt < _opt.MaxAttempts)
            {
                TimeSpan delay = TimeSpan.FromMilliseconds(500 * Math.Pow(2, attempt - 1));
                await Task.Delay(delay, stoppingToken);
            }
        }

        logger.LogWarning("Meter {Id} failed after {Attempts} attempts", meterId, _opt.MaxAttempts);
        return null;
    }

    // one attempt; returns null if it fails (timeout, connection error, bad packet)
    private async Task<Reading?> ReadOnceAsync(uint meterId, CancellationToken stoppingToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(_opt.TimeoutSeconds));

            using var client = new TcpClient();
            await client.ConnectAsync(_opt.Host, _opt.Port, timeout.Token);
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