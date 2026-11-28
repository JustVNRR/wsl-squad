using System.Buffers.Binary;

using FluentAssertions;

using WslSquad.Core.Infrastructure;
using WslSquad.Core.Tests.Support;

namespace WslSquad.Core.Tests.Infrastructure;

public sealed class FontGlyphReaderTests
{
    [Fact]
    public void Reads_glyphs_and_icon_presence_from_bundled_fonts()
    {
        string repoRoot = FindRepoRoot();
        string meslo = Path.Combine(repoRoot, "Assets", "fonts", "MesloLGS NF Regular-7c66a6d9", "MesloLGS NF Regular.ttf");
        string vt323 = Path.Combine(repoRoot, "Assets", "fonts", "VT323", "VT323-Regular.ttf");

        FontGlyphReader.HasGlyph(meslo, 'A').Should().BeTrue();
        FontGlyphReader.HasIconGlyph(meslo).Should().BeTrue();

        FontGlyphReader.HasGlyph(vt323, 'A').Should().BeTrue();
        FontGlyphReader.HasIconGlyph(vt323).Should().BeFalse();
    }

    [Fact]
    public void HasGlyph_supports_synthetic_cmap_format4_and_format12()
    {
        using TemporaryDirectory temp = new();
        string format4Path = Path.Combine(temp.Path, "format4.ttf");
        string format12Path = Path.Combine(temp.Path, "format12.ttf");

        File.WriteAllBytes(format4Path, BuildFormat4Font(start: 0x0041, end: 0x0043, delta: -64));
        File.WriteAllBytes(format12Path, BuildFormat12Font(start: 0x1F600u, end: 0x1F605u, startGlyph: 10u));

        FontGlyphReader.HasGlyph(format4Path, 'A').Should().BeTrue();
        FontGlyphReader.HasGlyph(format4Path, 'C').Should().BeTrue();
        FontGlyphReader.HasGlyph(format4Path, 'Z').Should().BeFalse();
        FontGlyphReader.HasGlyph(format4Path, 0x1F600).Should().BeFalse();

        FontGlyphReader.HasGlyph(format12Path, 0x1F600).Should().BeTrue();
        FontGlyphReader.HasGlyph(format12Path, 0x1F605).Should().BeTrue();
        FontGlyphReader.HasGlyph(format12Path, 'A').Should().BeFalse();
    }

    [Fact]
    public void HasGlyph_returns_false_for_missing_corrupt_or_negative_codepoint()
    {
        using TemporaryDirectory temp = new();
        string missing = temp.Combine("missing.ttf");
        string corrupt = temp.Write("corrupt.ttf", "not-a-font");

        FontGlyphReader.HasGlyph(missing, 'A').Should().BeFalse();
        FontGlyphReader.HasIconGlyph(missing).Should().BeFalse();
        FontGlyphReader.HasGlyph(corrupt, 'A').Should().BeFalse();
        FontGlyphReader.HasGlyph(corrupt, -1).Should().BeFalse();
    }

    private static byte[] BuildFormat4Font(ushort start, ushort end, short delta)
    {
        int cmapOffset = 12 + 16;
        int subtableRelativeOffset = 4 + 8;
        int subtableOffset = cmapOffset + subtableRelativeOffset;
        int segCount = 2;
        int subtableLength = 14 + (segCount * 8) + 2;
        byte[] data = new byte[subtableOffset + subtableLength];

        WriteCmapDirectory(data, cmapOffset, (uint)(subtableRelativeOffset + subtableLength), subtableRelativeOffset);

        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(subtableOffset), 4);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(subtableOffset + 2), (ushort)subtableLength);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(subtableOffset + 6), (ushort)(segCount * 2));

        int endCodes = subtableOffset + 14;
        int startCodes = endCodes + (segCount * 2) + 2;
        int deltas = startCodes + (segCount * 2);
        int rangeOffsets = deltas + (segCount * 2);

        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(endCodes), end);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(endCodes + 2), 0xFFFF);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(startCodes), start);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(startCodes + 2), 0xFFFF);
        BinaryPrimitives.WriteInt16BigEndian(data.AsSpan(deltas), delta);
        BinaryPrimitives.WriteInt16BigEndian(data.AsSpan(deltas + 2), 1);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(rangeOffsets), 0);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(rangeOffsets + 2), 0);

        return data;
    }

    private static byte[] BuildFormat12Font(uint start, uint end, uint startGlyph)
    {
        int cmapOffset = 12 + 16;
        int subtableRelativeOffset = 4 + 8;
        int subtableOffset = cmapOffset + subtableRelativeOffset;
        int subtableLength = 16 + 12;
        byte[] data = new byte[subtableOffset + subtableLength];

        WriteCmapDirectory(data, cmapOffset, (uint)(subtableRelativeOffset + subtableLength), subtableRelativeOffset);

        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(subtableOffset), 12);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(subtableOffset + 4), (uint)subtableLength);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(subtableOffset + 12), 1u);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(subtableOffset + 16), start);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(subtableOffset + 20), end);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(subtableOffset + 24), startGlyph);

        return data;
    }

    private static void WriteCmapDirectory(byte[] data, int cmapOffset, uint cmapLength, int subtableRelativeOffset)
    {
        BinaryPrimitives.WriteUInt32BigEndian(data, 0x00010000u);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(4), 1);

        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(12), 0x636D6170u);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(20), (uint)cmapOffset);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(24), cmapLength);

        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(cmapOffset), 0);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(cmapOffset + 2), 1);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(cmapOffset + 4), 3);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(cmapOffset + 6), 10);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(cmapOffset + 8), (uint)subtableRelativeOffset);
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
