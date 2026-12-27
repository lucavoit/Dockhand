namespace Dockhand.Device;

/// <summary>The two facts Dockhand needs from a HID report descriptor: what the interface is for, and how long its output reports are.</summary>
public sealed record HidReportDescriptor(IReadOnlyList<uint> Usages, int MaxOutputLength)
{
    /// <summary>Reads the descriptor's items (HID 1.11, section 6.2.2).</summary>
    /// <returns>Usages are page &lt;&lt; 16 | usage of each top-level collection. The length includes the report ID, 0 if there are no output reports.</returns>
    public static HidReportDescriptor Parse(ReadOnlySpan<byte> bytes)
    {
        var usages = new List<uint>();
        var outputBits = new Dictionary<uint, long>();
        uint page = 0, size = 0, count = 0, id = 0;
        uint? usage = null;
        var depth = 0;
        for (var i = 0; i < bytes.Length;)
        {
            var prefix = bytes[i++];
            if (prefix == 0xFE) // long item: length, tag, data
            {
                i += i < bytes.Length ? 2 + bytes[i] : 0;
                continue;
            }
            var length = (prefix & 3) == 3 ? 4 : prefix & 3;
            if (i + length > bytes.Length)
                break;
            uint value = 0;
            for (var b = 0; b < length; b++)
                value |= (uint)bytes[i + b] << (8 * b);
            i += length;
            switch (prefix & 0xFC)
            {
                case 0x04: page = value; break;
                case 0x74: size = value; break;
                case 0x94: count = value; break;
                case 0x84: id = value; break;
                case 0x08: usage ??= length == 4 ? value : (page << 16) | value; break;
                case 0xA0: // collection
                    if (depth++ == 0 && usage is { } u)
                        usages.Add(u);
                    usage = null;
                    break;
                case 0xC0: // end collection
                    depth--;
                    usage = null;
                    break;
                case 0x90: // output
                    outputBits[id] = outputBits.GetValueOrDefault(id) + (long)size * count;
                    usage = null;
                    break;
                case 0x80 or 0xB0: // input, feature
                    usage = null;
                    break;
            }
        }
        var bits = outputBits.Count == 0 ? 0 : outputBits.Values.Max();
        return new HidReportDescriptor(usages, bits == 0 ? 0 : (int)((bits + 7) / 8) + 1);
    }
}
