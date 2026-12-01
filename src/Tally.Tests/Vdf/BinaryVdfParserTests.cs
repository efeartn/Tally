using System.Text;
using Tally.Core.Vdf;
using Xunit;

namespace Tally.Tests.Vdf;

public sealed class BinaryVdfParserTests
{
    [Fact]
    public void Parse_AllSupportedValueTypes_ReadsExactTree()
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);

        // Root map "1019550"
        bw.Write((byte)BinaryVdfType.None);
        WriteCString(bw, "1019550");

        bw.Write((byte)BinaryVdfType.String);
        WriteCString(bw, "gamename");
        WriteCString(bw, "Café Röcket 🚀");

        bw.Write((byte)BinaryVdfType.Int32);
        WriteCString(bw, "version");
        bw.Write(-42);

        bw.Write((byte)BinaryVdfType.Float32);
        WriteCString(bw, "ratio");
        bw.Write(3.5f);

        bw.Write((byte)BinaryVdfType.Pointer);
        WriteCString(bw, "ptr");
        bw.Write(0xDEADBEEFu);

        bw.Write((byte)BinaryVdfType.WideString);
        WriteCString(bw, "wtitle");
        WriteWideString(bw, "WideTitle");

        bw.Write((byte)BinaryVdfType.Color);
        WriteCString(bw, "tint");
        bw.Write(0xAABBCCDDu);

        bw.Write((byte)BinaryVdfType.UInt64);
        WriteCString(bw, "steamid");
        bw.Write(76561198000000001UL);

        bw.Write((byte)BinaryVdfType.End);
        bw.Write((byte)BinaryVdfType.End);
        bw.Flush();

        var root = BinaryVdfParser.Parse(ms.ToArray());
        var app = root["1019550"];
        Assert.NotNull(app);
        Assert.Equal("Café Röcket 🚀", app!["gamename"]!.AsString());
        Assert.Equal(-42, app["version"]!.AsInt());
        Assert.Equal(3.5f, app["ratio"]!.AsFloat(), precision: 4);
        Assert.Equal(0xDEADBEEFu, (uint)app["ptr"]!.Value!);
        Assert.Equal("WideTitle", app["wtitle"]!.AsString());
        Assert.Equal(0xAABBCCDDu, (uint)app["tint"]!.Value!);
        Assert.Equal(76561198000000001UL, app["steamid"]!.AsUInt64());
    }

    [Fact]
    public void Parse_DuplicateSiblingKeys_PreservesAllChildren()
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);

        bw.Write((byte)BinaryVdfType.None);
        WriteCString(bw, "stat");

        for (int i = 0; i < 2; i++)
        {
            bw.Write((byte)BinaryVdfType.None);
            WriteCString(bw, "bits");
            bw.Write((byte)BinaryVdfType.String);
            WriteCString(bw, "name");
            WriteCString(bw, $"ACH_{i}");
            bw.Write((byte)BinaryVdfType.End);
        }

        bw.Write((byte)BinaryVdfType.End);
        bw.Write((byte)BinaryVdfType.End);
        bw.Flush();

        var root = BinaryVdfParser.Parse(ms.ToArray());
        var bits = root["stat"]!.GetChildren("bits").ToList();
        Assert.Equal(2, bits.Count);
        Assert.Equal("ACH_0", bits[0]["name"]!.AsString());
        Assert.Equal("ACH_1", bits[1]["name"]!.AsString());
    }

    [Fact]
    public void Parse_TruncatedMap_ThrowsFormatException()
    {
        byte[] truncated = [(byte)BinaryVdfType.None, (byte)'a', 0x00, (byte)BinaryVdfType.Int32, (byte)'x', 0x00, 0x01, 0x02];
        Assert.Throws<FormatException>(() => BinaryVdfParser.Parse(truncated));
    }

    [Fact]
    public void Parse_UnknownTypeByte_ThrowsFormatException()
    {
        byte[] invalid = [0x42, (byte)'k', 0x00];
        Assert.Throws<FormatException>(() => BinaryVdfParser.Parse(invalid));
    }

    [Fact]
    public void Parse_ExcessiveDepth_ThrowsFormatException()
    {
        using var ms = new MemoryStream();
        for (int i = 0; i <= BinaryVdfParser.MaxNestingDepth + 2; i++)
        {
            ms.WriteByte((byte)BinaryVdfType.None);
            ms.WriteByte((byte)'n');
            ms.WriteByte(0x00);
        }
        Assert.Throws<FormatException>(() => BinaryVdfParser.Parse(ms.ToArray()));
    }

    private static void WriteCString(BinaryWriter bw, string value)
    {
        bw.Write(Encoding.UTF8.GetBytes(value));
        bw.Write((byte)0);
    }

    private static void WriteWideString(BinaryWriter bw, string value)
    {
        bw.Write(Encoding.Unicode.GetBytes(value));
        bw.Write((ushort)0);
    }
}
