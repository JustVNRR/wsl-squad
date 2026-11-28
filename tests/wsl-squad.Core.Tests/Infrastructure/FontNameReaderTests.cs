using System.Buffers.Binary;
using System.Text;

using FluentAssertions;

using WslSquad.Core.Infrastructure;

namespace WslSquad.Core.Tests.Infrastructure;

public sealed class FontNameReaderTests
{
    [Fact]
    public void ReadFamily_reads_bundled_truetype_fonts()
    {
        string repoRoot = FindRepoRoot();
        byte[] meslo = File.ReadAllBytes(
            Path.Combine(repoRoot, "Assets", "fonts", "MesloLGS NF Regular-7c66a6d9", "MesloLGS NF Regular.ttf"));
        byte[] vt323 = File.ReadAllBytes(
            Path.Combine(repoRoot, "Assets", "fonts", "VT323", "VT323-Regular.ttf"));

        FontNameReader.ReadFamily(meslo).Should().Be("MesloLGS NF");
        FontNameReader.ReadFamily(vt323).Should().Be("VT323");
    }

    [Fact]
    public void ReadFamily_prefers_typographic_name_over_family_name()
    {
        byte[] fontWithTypographic = BuildFontWithNames((1, "Legacy Family"), (16, "Typographic Family"));
        byte[] fontFamilyOnly = BuildFontWithNames((1, "Only Family"));

        FontNameReader.ReadFamily(fontWithTypographic).Should().Be("Typographic Family");
        FontNameReader.ReadFamily(fontFamilyOnly).Should().Be("Only Family");
    }

    [Fact]
    public void ReadFamily_returns_null_for_invalid_or_truncated_data()
    {
        FontNameReader.ReadFamily([]).Should().BeNull();
        FontNameReader.ReadFamily(new byte[8]).Should().BeNull();

        byte[] unknownTag = new byte[12];
        BinaryPrimitives.WriteUInt32BigEndian(unknownTag, 0x12345678u);
        FontNameReader.ReadFamily(unknownTag).Should().BeNull();

        byte[] missingNameTable = new byte[12 + 16];
        BinaryPrimitives.WriteUInt32BigEndian(missingNameTable, 0x00010000u);
        BinaryPrimitives.WriteUInt16BigEndian(missingNameTable.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt32BigEndian(missingNameTable.AsSpan(12), 0x68656164u);
        FontNameReader.ReadFamily(missingNameTable).Should().BeNull();

        byte[] truncatedTableDir = new byte[12 + 4];
        BinaryPrimitives.WriteUInt32BigEndian(truncatedTableDir, 0x00010000u);
        BinaryPrimitives.WriteUInt16BigEndian(truncatedTableDir.AsSpan(4), 1);
        FontNameReader.ReadFamily(truncatedTableDir).Should().BeNull();
    }

    private static byte[] BuildFontWithNames(params (ushort NameId, string Value)[] entries)
    {
        int nameOffset = 12 + 16;
        int recordsSize = 6 + (entries.Length * 12);
        List<byte[]> encoded = [];
        int stringBytes = 0;

        foreach ((_, string value) in entries)
        {
            byte[] bytes = Encoding.BigEndianUnicode.GetBytes(value);
            encoded.Add(bytes);
            stringBytes += bytes.Length;
        }

        byte[] data = new byte[nameOffset + recordsSize + stringBytes];
        BinaryPrimitives.WriteUInt32BigEndian(data, 0x00010000u);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(4), 1);

        data[12] = (byte)'n';
        data[13] = (byte)'a';
        data[14] = (byte)'m';
        data[15] = (byte)'e';
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(20), (uint)nameOffset);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(24), (uint)(recordsSize + stringBytes));

        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(nameOffset), 0);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(nameOffset + 2), (ushort)entries.Length);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(nameOffset + 4), (ushort)recordsSize);

        int stringCursor = 0;

        for (int index = 0; index < entries.Length; index++)
        {
            int record = nameOffset + 6 + (index * 12);
            byte[] bytes = encoded[index];

            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(record), 3);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(record + 2), 1);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(record + 4), 0x0409);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(record + 6), entries[index].NameId);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(record + 8), (ushort)bytes.Length);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(record + 10), (ushort)stringCursor);

            bytes.CopyTo(data.AsSpan(nameOffset + recordsSize + stringCursor));
            stringCursor += bytes.Length;
        }

        return data;
    }

    private static string FindRepoRoot()
    {
        DirectoryInfo? current = new(AppContext.BaseDirectory);

        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "wsl-squad.slnx")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new InvalidOperationException("Repository root not found.");
    }
}
