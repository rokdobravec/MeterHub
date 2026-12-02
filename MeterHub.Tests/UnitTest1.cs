using System.Buffers.Binary;
using MeterHub.Core;

namespace MeterHub.Tests;

public class PacketParserTests
{
    // builds a valid 23-byte packet, same format as the simulator
    private static byte[] BuildPacket(uint meterId, long unixTime, uint valueWh)
    {
        var p = new byte[PacketParser.PacketLength];
        p[0] = PacketParser.StartByte;
        BinaryPrimitives.WriteUInt32BigEndian(p.AsSpan(1), meterId);
        p[5] = 1; p[6] = 0; p[7] = 1; p[8] = 8; p[9] = 0; p[10] = 255;   // OBIS 1-0:1.8.0*255
        BinaryPrimitives.WriteInt64BigEndian(p.AsSpan(11), unixTime);
        BinaryPrimitives.WriteUInt32BigEndian(p.AsSpan(19), valueWh);
        return p;
    }

    [Fact]
    public void Parse_ValidPacket_ReturnsCorrectReading()
    {
        // Arrange
        byte[] packet = BuildPacket(meterId: 42, unixTime: 1_700_000_000, valueWh: 12345);

        // Act
        Reading reading = PacketParser.Parse(packet);

        // Assert
        Assert.Equal("ISK-042", reading.MeterSerial);
        Assert.Equal("1-0:1.8.0", reading.ObisCode);
        Assert.Equal(12.345, reading.Value);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_700_000_000).LocalDateTime, reading.Timestamp);
    }

    [Fact]
    public void Parse_WrongLength_Throws()
    {
        // Arrange: one byte too short
        byte[] packet = new byte[PacketParser.PacketLength - 1];

        // Act + Assert
        Assert.Throws<ArgumentException>(() => PacketParser.Parse(packet));
    }

    [Fact]
    public void Parse_WrongStartByte_Throws()
    {
        // Arrange: valid packet with a broken start byte
        byte[] packet = BuildPacket(meterId: 1, unixTime: 1_700_000_000, valueWh: 100);
        packet[0] = 0x00;

        // Act + Assert
        Assert.Throws<ArgumentException>(() => PacketParser.Parse(packet));
    }

    [Theory]
    [InlineData(1u, "ISK-001")]
    [InlineData(999u, "ISK-999")]
    [InlineData(1000u, "ISK-1000")]   // :D3 is a minimum width, longer numbers are not cut off
    public void Parse_FormatsMeterSerial(uint meterId, string expected)
    {
        // Arrange
        byte[] packet = BuildPacket(meterId, unixTime: 1_700_000_000, valueWh: 0);

        // Act
        Reading reading = PacketParser.Parse(packet);

        // Assert
        Assert.Equal(expected, reading.MeterSerial);
    }
}