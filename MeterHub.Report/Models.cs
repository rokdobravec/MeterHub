namespace MeterHub.Report;

// one row of the summary report: one line per meter
public record MeterSummary(string MeterSerial, int Readings, double TotalKwh, DateTime LastReading);

// one raw reading of a single meter
public record ReadingRow(DateTime Timestamp, string ObisCode, double Value);
