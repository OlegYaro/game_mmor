using System.Buffers.Binary;
using System.IO.Compression;
using ArtGen;
using Core.Tests.Content;
using Game.Ui;

namespace Core.Tests.Art;

/// <summary>
/// The compression-independent view of a PNG that the staleness tests compare (<see cref="PngContent"/>): the same pixels
/// compressed another way (another zlib, level or IDAT split) read as the same content, one changed pixel does not, a broken
/// file fails to read; and the committed atlases are really compressed.
/// </summary>
public sealed class PngContentTests
{
    // On disk each atlas must take at most this share of its inflated data. The worst today is the tile atlas at about 12.6 %
    // (198 KB of 1.57 MB); the whole set is about 2.8 % (1.09 MB of 39.2 MB). The margins leave room for another platform's zlib
    // compressing a little worse, but not for stored (uncompressed) blocks, which take slightly more than 100 %.
    private const int MaxPercentPerAtlas = 25;
    private const int MaxPercentAll = 10;

    private static readonly string _artFolder = Path.Combine("src", "Game", "art");

    private static List<string> AtlasPaths() =>
    [
        ArtGenerator.TilesPath, ArtGenerator.ObjectsPath, ArtGenerator.BuildingsPath, ArtGenerator.BuildingsEmitPath,
        ArtGenerator.CreaturesPath, IconArt.AtlasPath, PortraitArt.AtlasPath, StreetArt.AtlasPath, .. UiAtlasLayout.Styles.Select(UiArt.AtlasPath),
    ];

    // A PNG of the given content written by hand: the IDAT stream compressed at the given level and cut into chunks of the given size.
    private static byte[] Encode(PngContent c, CompressionLevel level, int chunkSize)
    {
        using MemoryStream z = new();
        using (ZLibStream deflate = new(z, level, leaveOpen: true))
        {
            deflate.Write(c.Data);
        }

        byte[] ihdr = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr, (uint)c.Width);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4), (uint)c.Height);
        ihdr[8] = c.BitDepth;
        ihdr[9] = c.ColourType;
        ihdr[12] = c.Interlace;

        using MemoryStream png = new();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk(png, "IHDR", ihdr);
        byte[] idat = z.ToArray();
        for (int at = 0; at < idat.Length; at += chunkSize)
        {
            Chunk(png, "IDAT", idat.AsSpan(at, Math.Min(chunkSize, idat.Length - at)).ToArray());
        }

        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void Chunk(Stream s, string type, byte[] data)
    {
        byte[] body = [.. System.Text.Encoding.ASCII.GetBytes(type), .. data];
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(word, (uint)data.Length);
        s.Write(word);
        s.Write(body);
        BinaryPrimitives.WriteUInt32BigEndian(word, PngWriter.Crc32(body));
        s.Write(word);
    }

    [Theory]
    [InlineData(CompressionLevel.NoCompression, int.MaxValue)]
    [InlineData(CompressionLevel.Fastest, int.MaxValue)]
    [InlineData(CompressionLevel.Optimal, 8192)]
    public void TheSamePixelsCompressedAnotherWayAreTheSameContent(CompressionLevel level, int chunkSize)
    {
        byte[] ours = IconArt.Png();
        PngContent content = PngContent.Read(ours);
        byte[] other = Encode(content, level, chunkSize);

        Assert.False(other.AsSpan().SequenceEqual(ours)); // a byte-for-byte comparison would call this stale
        PngContent again = PngContent.Read(other);
        Assert.Equal((content.Width, content.Height, content.BitDepth, content.ColourType, content.Interlace, content.Chunks),
            (again.Width, again.Height, again.BitDepth, again.ColourType, again.Interlace, again.Chunks));
        Assert.True(again.Data.AsSpan().SequenceEqual(content.Data));
    }

    [Fact]
    public void OneChangedPixelIsAnotherContent()
    {
        Canvas atlas = IconArt.Generate();
        PngContent before = PngContent.Read(PngWriter.Encode(atlas));
        Rgba p = atlas.Get(0, 0);
        atlas.Set(0, 0, p with { R = (byte)(p.R ^ 1) });
        PngContent after = PngContent.Read(PngWriter.Encode(atlas));

        Assert.False(after.Data.AsSpan().SequenceEqual(before.Data));
    }

    [Fact]
    public void ABrokenFileDoesNotRead()
    {
        byte[] good = IconArt.Png();
        PngContent.Read(good);

        byte[] badCrc = (byte[])good.Clone();
        badCrc[8 + 4 + 4 + 13] ^= 0xFF; // the first byte of IHDR's CRC
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => PngContent.Read(badCrc));

        byte[] trailing = [.. good, 0];
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => PngContent.Read(trailing));

        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => PngContent.Read(good.AsSpan(0, good.Length - 12).ToArray())); // no IEND

        byte[] badSignature = (byte[])good.Clone();
        badSignature[1] = (byte)'X';
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => PngContent.Read(badSignature));
    }

    [Fact]
    public void TheCommittedAtlasesAreCompressed()
    {
        List<string> atlases = AtlasPaths();
        List<string> onDisk = Directory.GetFiles(Path.Combine(TestPaths.Root, _artFolder), "*.png")
            .Select(f => Path.Combine(_artFolder, Path.GetFileName(f)).Replace('\\', '/'))
            .Order(StringComparer.Ordinal).ToList();
        Assert.Equal(atlases.Order(StringComparer.Ordinal), onDisk); // every committed atlas is one ArtGen writes and checks

        long files = 0;
        long data = 0;
        foreach (string atlas in atlases)
        {
            PngContent c = PngContent.Read(File.ReadAllBytes(Path.Combine(TestPaths.Root, atlas)), atlas);
            Assert.True((long)c.FileSize * 100 <= (long)c.Data.Length * MaxPercentPerAtlas,
                $"{atlas}: {c.FileSize} bytes on disk for {c.Data.Length} bytes of pixels, over {MaxPercentPerAtlas} %");
            files += c.FileSize;
            data += c.Data.Length;
        }

        Assert.True(files * 100 <= data * MaxPercentAll, $"the atlases take {files} bytes on disk for {data} bytes of pixels, over {MaxPercentAll} %");
    }
}
