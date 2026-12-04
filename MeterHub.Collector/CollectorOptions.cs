namespace MeterHub.Collector;

// settings for the collector, read from the "Collector" section in appsettings.json
public class CollectorOptions
{
    public const string Section = "Collector";

    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 5000;
    public int MeterCount { get; set; } = 100;
    public int MaxParallel { get; set; } = 100;
    public int MaxAttempts { get; set; } = 3;
    public int TimeoutSeconds { get; set; } = 3;
    public int CycleSeconds { get; set; } = 10;
}
