using MeterHub.Data;
using Microsoft.EntityFrameworkCore;

namespace MeterHub.Report;

// The same summary report with EF Core: we write LINQ, EF generates the SQL.
public static class EfReport
{
    public static async Task<List<MeterSummary>> GetSummaryAsync(string connectionString, DateTime from)
    {
        var options = new DbContextOptionsBuilder<MeterHubDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        await using var db = new MeterHubDbContext(options);

        return await db.Readings
            .Where(r => r.Timestamp >= from)
            .GroupBy(r => r.MeterSerial)
            .OrderBy(g => g.Key)
            .Select(g => new MeterSummary(
                g.Key,
                g.Count(),
                g.Sum(r => r.Value),
                g.Max(r => r.Timestamp)))
            .ToListAsync();
    }
}
