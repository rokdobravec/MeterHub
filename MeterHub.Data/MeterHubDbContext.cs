using MeterHub.Core;
using Microsoft.EntityFrameworkCore;


namespace MeterHub.Data;
public class MeterHubDbContext(DbContextOptions<MeterHubDbContext> options) : DbContext(options)
{
    public DbSet<Reading> Readings => Set<Reading>();   // table "Readings"

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Reading>(e =>
        {
            e.Property(r => r.MeterSerial).HasMaxLength(20);
            e.Property(r => r.ObisCode).HasMaxLength(20);
            e.HasIndex(r => new { r.MeterSerial, r.ObisCode, r.Timestamp }).IsUnique()  ;   // index for faster queries by meter and timestamp
        });
    }
}