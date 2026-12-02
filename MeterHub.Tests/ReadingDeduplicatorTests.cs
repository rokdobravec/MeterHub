using MeterHub.Core;

namespace MeterHub.Tests;

public class ReadingDeduplicatorTests
{
    // helper: creates a reading for a meter at a given minute
    private static Reading R(string serial, int minute) => new()
    {
        MeterSerial = serial,
        ObisCode = "1-0:1.8.0",
        Timestamp = new DateTime(2026, 12, 2, 18, minute, 0),
        Value = 1.0
    };

    // helper: the key of a reading, same shape as in the database query
    private static (string, string, DateTime) Key(Reading r) =>
        (r.MeterSerial, r.ObisCode, r.Timestamp);

    [Fact]
    public void FilterNew_EmptyDatabase_KeepsAll()
    {
        // Arrange
        var readings = new List<Reading> { R("ISK-001", 0), R("ISK-002", 0) };
        var existingKeys = new HashSet<(string, string, DateTime)>();

        // Act
        var result = ReadingDeduplicator.FilterNew(readings, existingKeys);

        // Assert
        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void FilterNew_AlreadyInDatabase_IsSkipped()
    {
        // Arrange
        var reading = R("ISK-001", 0);
        var existingKeys = new HashSet<(string, string, DateTime)> { Key(reading) };

        // Act
        var result = ReadingDeduplicator.FilterNew(new List<Reading> { reading }, existingKeys);

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public void FilterNew_DuplicateInSameBatch_KeptOnce()
    {
        // Arrange: same meter, same minute, twice in one batch
        var readings = new List<Reading> { R("ISK-001", 0), R("ISK-001", 0) };
        var existingKeys = new HashSet<(string, string, DateTime)>();

        // Act
        var result = ReadingDeduplicator.FilterNew(readings, existingKeys);

        // Assert
        Assert.Single(result);
    }

    [Fact]
    public void FilterNew_SameMeterDifferentTime_KeepsBoth()
    {
        // Arrange: same meter, different minutes
        var readings = new List<Reading> { R("ISK-001", 0), R("ISK-001", 1) };
        var existingKeys = new HashSet<(string, string, DateTime)>();

        // Act
        var result = ReadingDeduplicator.FilterNew(readings, existingKeys);

        // Assert
        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void FilterNew_MixedBatch_KeepsOnlyNew()
    {
        // Arrange: ISK-001 is already saved, ISK-002 is new
        var old = R("ISK-001", 0);
        var fresh = R("ISK-002", 0);
        var existingKeys = new HashSet<(string, string, DateTime)> { Key(old) };

        // Act
        var result = ReadingDeduplicator.FilterNew(new List<Reading> { old, fresh }, existingKeys);

        // Assert
        var kept = Assert.Single(result);
        Assert.Equal("ISK-002", kept.MeterSerial);
    }
}