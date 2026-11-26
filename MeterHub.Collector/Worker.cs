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
    private const int MaxParallel = 100;          // max simultaneous connections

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

            // bulk insert: all readings in one SaveChanges
            await using (var db = await dbFactory.CreateDbContextAsync(stoppingToken))
            {
                db.Readings.AddRange(readings);
                await db.SaveChangesAsync(stoppingToken);
            }

            logger.LogInformation("Cycle done: {Ok}/{Total} meters read in {Ms} ms",
                readings.Count, MeterCount, sw.ElapsedMilliseconds);

            await Task.Delay(10_000, stoppingToken);         // next cycle in 10 s
        }
    }

    // reads one meter; returns null if it fails (timeout, connection error, bad packet)
    private async Task<Reading?> ReadMeterAsync(uint meterId, CancellationToken stoppingToken)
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
            logger.LogWarning("Meter {Id} timeout", meterId);
        }
        catch (Exception ex)
        {
            logger.LogWarning("Meter {Id} failed: {Message}", meterId, ex.Message);
        }
        return null;
    }
}