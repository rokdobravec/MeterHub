using System.Diagnostics;
using MeterHub.Report;
using Microsoft.Extensions.Configuration;

// usage:  dotnet run --project MeterHub.Report -- [hours] [meter]
// example: dotnet run --project MeterHub.Report -- 24 ISK-007

// configuration: appsettings.json, overridden by user-secrets (on the Mac they point to the Docker database)
var config = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false)
    .AddUserSecrets<Program>(optional: true)
    .Build();

string connectionString = config.GetConnectionString("MeterHub")
    ?? throw new InvalidOperationException("Connection string 'MeterHub' is missing");

int hours = args.Length > 0 && int.TryParse(args[0], out var h) ? h : 24;
string meter = args.Length > 1 ? args[1] : "ISK-001";
DateTime from = DateTime.Now.AddHours(-hours);

Console.WriteLine($"MeterHub report - last {hours} h (since {from:yyyy-MM-dd HH:mm})");
Console.WriteLine();

// 1. summary with ADO.NET
var sw = Stopwatch.StartNew();
List<MeterSummary> summary = await AdoNetReport.GetSummaryAsync(connectionString, from);
long adoMs = sw.ElapsedMilliseconds;

PrintSummary(summary);

// 2. last readings of one meter (query with parameters)
Console.WriteLine();
Console.WriteLine($"Last 5 readings of {meter}:");
var last = await AdoNetReport.GetLastReadingsAsync(connectionString, meter, 5);
if (last.Count == 0)
{
    Console.WriteLine("  (no readings)");
}
foreach (var r in last)
{
    Console.WriteLine($"  {r.Timestamp:yyyy-MM-dd HH:mm:ss}  {r.ObisCode}  {r.Value,8:F3} kWh");
}

// 3. the same summary with EF Core, to compare
sw.Restart();
List<MeterSummary> efSummary = await EfReport.GetSummaryAsync(connectionString, from);
long efMs = sw.ElapsedMilliseconds;

Console.WriteLine();
Console.WriteLine($"ADO.NET: {summary.Count} meters in {adoMs} ms");
Console.WriteLine($"EF Core: {efSummary.Count} meters in {efMs} ms");
Console.WriteLine(summary.SequenceEqual(efSummary)
    ? "Both reports are identical."
    : "Reports differ!");

static void PrintSummary(List<MeterSummary> rows)
{
    if (rows.Count == 0)
    {
        Console.WriteLine("No readings in this period. Run the Simulator and Collector first.");
        return;
    }

    Console.WriteLine($"{"Meter",-10}{"Readings",10}{"Total kWh",12}  {"Last reading",-19}");
    Console.WriteLine(new string('-', 53));

    foreach (var r in rows)
    {
        Console.WriteLine($"{r.MeterSerial,-10}{r.Readings,10}{r.TotalKwh,12:F3}  {r.LastReading:yyyy-MM-dd HH:mm:ss}");
    }

    Console.WriteLine(new string('-', 53));
    Console.WriteLine($"{"Total",-10}{rows.Sum(r => r.Readings),10}{rows.Sum(r => r.TotalKwh),12:F3}");
}
