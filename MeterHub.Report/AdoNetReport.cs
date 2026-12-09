using System.Data;
using Microsoft.Data.SqlClient;

namespace MeterHub.Report;

// Reports written with plain ADO.NET: we write the SQL ourselves and read the results row by row.
// This is how a lot of older .NET Framework code talks to the database.
public static class AdoNetReport
{
    // one line per meter: how many readings, total kWh, time of the last reading
    public static async Task<List<MeterSummary>> GetSummaryAsync(string connectionString, DateTime from)
    {
        const string sql = """
            SELECT MeterSerial,
                   COUNT(*)         AS Readings,
                   SUM(Value)       AS TotalKwh,
                   MAX([Timestamp]) AS LastReading
            FROM Readings
            WHERE [Timestamp] >= @from
            GROUP BY MeterSerial
            ORDER BY MeterSerial
            """;

        var result = new List<MeterSummary>();

        // 1. open a connection ("await using" closes it at the end of the method, even on an exception)
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        // 2. the command = SQL text + parameters
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@from", SqlDbType.DateTime2).Value = from;

        // 3. execute and read the result row by row
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            // columns by position (0, 1, 2 ...) in the same order as in SELECT
            result.Add(new MeterSummary(
                MeterSerial: reader.GetString(0),
                Readings: reader.GetInt32(1),
                TotalKwh: reader.GetDouble(2),
                LastReading: reader.GetDateTime(3)));
        }

        return result;
    }

    // the last N readings of one meter
    public static async Task<List<ReadingRow>> GetLastReadingsAsync(string connectionString, string meterSerial, int count)
    {
        // NEVER build SQL by gluing user input into the string, for example:
        //     $"SELECT ... WHERE MeterSerial = '{meterSerial}'"
        // If meterSerial were  x'; DROP TABLE Readings; --  the database would run that too (SQL injection).
        // With parameters the value is always sent as data, never as SQL.
        const string sql = """
            SELECT TOP (@count) [Timestamp], ObisCode, Value
            FROM Readings
            WHERE MeterSerial = @meter
            ORDER BY [Timestamp] DESC
            """;

        var result = new List<ReadingRow>();

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@meter", SqlDbType.NVarChar, 20).Value = meterSerial;
        command.Parameters.Add("@count", SqlDbType.Int).Value = count;

        await using var reader = await command.ExecuteReaderAsync();

        // columns by name: safer if someone later changes the order in SELECT
        int tsCol = reader.GetOrdinal("Timestamp");
        int obisCol = reader.GetOrdinal("ObisCode");
        int valueCol = reader.GetOrdinal("Value");

        while (await reader.ReadAsync())
        {
            result.Add(new ReadingRow(
                reader.GetDateTime(tsCol),
                reader.GetString(obisCol),
                reader.GetDouble(valueCol)));
        }

        return result;
    }
}
