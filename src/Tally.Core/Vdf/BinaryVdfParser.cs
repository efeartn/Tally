using System.Globalization;
using System.Text;

namespace Tally.Core.Vdf;

public enum BinaryVdfType : byte
{
    None = 0x00,
    String = 0x01,
    Int32 = 0x02,
    Float32 = 0x03,
    Pointer = 0x04,
    WideString = 0x05,
    Color = 0x06,
    UInt64 = 0x07,
    End = 0x08,
}

/// <summary>
/// Represents a single entry in Valve's Binary KeyValues (VDF) format.
/// Children are stored in an ordered list because schemas may contain duplicate sibling keys (such as "bits").
/// </summary>
public sealed class BinaryVdfNode
{
    public BinaryVdfNode(string name, BinaryVdfType type, object? value = null)
    {
        Name = name;
        Type = type;
        Value = value;
    }

    public string Name { get; }
    public BinaryVdfType Type { get; }
    public object? Value { get; }
    public List<BinaryVdfNode> Children { get; } = [];

    public BinaryVdfNode? this[string name] => GetChild(name);

    public BinaryVdfNode? GetChild(string name)
    {
        for (int i = 0; i < Children.Count; i++)
        {
            if (string.Equals(Children[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return Children[i];
            }
        }
        return null;
    }

    public IEnumerable<BinaryVdfNode> GetChildren(string name)
    {
        foreach (var child in Children)
        {
            if (string.Equals(child.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                yield return child;
            }
        }
    }

    public string AsString(string fallback = "") => Value switch
    {
        null => fallback,
        string s => s,
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => Value.ToString() ?? fallback,
    };

    public int AsInt(int fallback = 0) => Value switch
    {
        int i => i,
        uint u => unchecked((int)u),
        ulong ul => unchecked((int)ul),
        float f => (int)f,
        string s when int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) => parsed,
        _ => fallback,
    };

    public float AsFloat(float fallback = 0f) => Value switch
    {
        float f => f,
        int i => i,
        uint u => u,
        ulong ul => ul,
        string s when float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) => parsed,
        _ => fallback,
    };

    public ulong AsUInt64(ulong fallback = 0) => Value switch
    {
        ulong ul => ul,
        uint u => u,
        int i when i >= 0 => (ulong)i,
        string s when ulong.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong parsed) => parsed,
        _ => fallback,
    };

    public bool AsBool(bool fallback = false) => Value switch
    {
        bool b => b,
        int i => i != 0,
        uint u => u != 0,
        ulong ul => ul != 0,
        float f => Math.Abs(f) > float.Epsilon,
        string s when int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) => parsed != 0,
        string s when bool.TryParse(s, out bool parsedBool) => parsedBool,
        _ => fallback,
    };
}

/// <summary>
/// Clean, allocation-conscious parser for Valve's Binary KeyValue (VDF) format used in UserGameStatsSchema_*.bin.
/// </summary>
public static class BinaryVdfParser
{
    public const int MaxNestingDepth = 64;
    public const int MaxStringByteLength = 1_048_576;

    public static BinaryVdfNode ParseFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return Parse(stream);
    }

    public static BinaryVdfNode Parse(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        using var stream = new MemoryStream(data, writable: false);
        return Parse(stream);
    }

    public static BinaryVdfNode Parse(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        var root = new BinaryVdfNode("root", BinaryVdfType.None);
        try
        {
            ReadMapEntries(reader, root, depth: 0);
        }
        catch (EndOfStreamException ex)
        {
            throw new FormatException("Unexpected end of binary VDF stream.", ex);
        }
        return root;
    }

    private static void ReadMapEntries(BinaryReader reader, BinaryVdfNode parent, int depth)
    {
        if (depth > MaxNestingDepth)
        {
            throw new FormatException($"Binary VDF exceeded maximum nesting depth of {MaxNestingDepth}.");
        }

        while (true)
        {
            int rawType = reader.BaseStream.ReadByte();
            if (rawType < 0)
            {
                if (depth == 0)
                {
                    break;
                }
                throw new FormatException("Unexpected end of stream inside binary VDF map.");
            }

            var type = (BinaryVdfType)(byte)rawType;
            if (type == BinaryVdfType.End)
            {
                break;
            }

            string name = ReadNullTerminatedUtf8(reader);
            BinaryVdfNode child;

            switch (type)
            {
                case BinaryVdfType.None:
                    child = new BinaryVdfNode(name, type);
                    ReadMapEntries(reader, child, depth + 1);
                    break;

                case BinaryVdfType.String:
                    child = new BinaryVdfNode(name, type, ReadNullTerminatedUtf8(reader));
                    break;

                case BinaryVdfType.WideString:
                    child = new BinaryVdfNode(name, type, ReadNullTerminatedUtf16(reader));
                    break;

                case BinaryVdfType.Int32:
                    EnsureRemaining(reader, 4);
                    child = new BinaryVdfNode(name, type, reader.ReadInt32());
                    break;

                case BinaryVdfType.Float32:
                    EnsureRemaining(reader, 4);
                    child = new BinaryVdfNode(name, type, reader.ReadSingle());
                    break;

                case BinaryVdfType.Pointer:
                case BinaryVdfType.Color:
                    EnsureRemaining(reader, 4);
                    child = new BinaryVdfNode(name, type, reader.ReadUInt32());
                    break;

                case BinaryVdfType.UInt64:
                    EnsureRemaining(reader, 8);
                    child = new BinaryVdfNode(name, type, reader.ReadUInt64());
                    break;

                default:
                    throw new FormatException($"Unsupported binary VDF value type 0x{rawType:X2} for key '{name}'.");
            }

            parent.Children.Add(child);
        }
    }

    private static void EnsureRemaining(BinaryReader reader, int byteCount)
    {
        if (reader.BaseStream.CanSeek && reader.BaseStream.Length - reader.BaseStream.Position < byteCount)
        {
            throw new FormatException($"Unexpected end of stream; expected {byteCount} bytes.");
        }
    }

    private static string ReadNullTerminatedUtf8(BinaryReader reader)
    {
        var buffer = new List<byte>(32);
        while (true)
        {
            int next = reader.BaseStream.ReadByte();
            if (next < 0)
            {
                throw new FormatException("Unexpected end of stream while reading binary VDF UTF-8 string.");
            }
            if (next == 0)
            {
                break;
            }
            if (buffer.Count >= MaxStringByteLength)
            {
                throw new FormatException($"Binary VDF UTF-8 string exceeded {MaxStringByteLength} bytes.");
            }
            buffer.Add((byte)next);
        }
        return buffer.Count == 0 ? string.Empty : Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static string ReadNullTerminatedUtf16(BinaryReader reader)
    {
        var buffer = new List<byte>(64);
        while (true)
        {
            int b1 = reader.BaseStream.ReadByte();
            int b2 = reader.BaseStream.ReadByte();
            if (b1 < 0 || b2 < 0)
            {
                throw new FormatException("Unexpected end of stream while reading binary VDF UTF-16 string.");
            }
            if (b1 == 0 && b2 == 0)
            {
                break;
            }
            if (buffer.Count >= MaxStringByteLength)
            {
                throw new FormatException($"Binary VDF UTF-16 string exceeded {MaxStringByteLength} bytes.");
            }
            buffer.Add((byte)b1);
            buffer.Add((byte)b2);
        }
        return buffer.Count == 0 ? string.Empty : Encoding.Unicode.GetString(buffer.ToArray());
    }
}
