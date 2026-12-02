namespace MeterHub.Core;

public static class ReadingDeduplicator
{
    // returns readings whose key (serial, OBIS, timestamp) is not in existingKeys
    // and also removes duplicates inside the new batch itself
    public static List<Reading> FilterNew(
        IEnumerable<Reading> readings,
        HashSet<(string Serial, string Obis, DateTime Timestamp)> existingKeys)
    {
        var seen = new HashSet<(string, string, DateTime)>(existingKeys);
        var result = new List<Reading>();

        foreach (var r in readings)
        {
            // Add returns false if the key is already in the set
            if (seen.Add((r.MeterSerial, r.ObisCode, r.Timestamp)))
            {
                result.Add(r);
            }
        }

        return result;
    }
}