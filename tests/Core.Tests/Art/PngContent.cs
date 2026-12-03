using System.Buffers.Binary;
using System.IO.Compression;
using ArtGen;
using Core.Tests.Content;

namespace Core.Tests.Art;

/// <summary>
/// What a PNG file shows, independent of how its pixels were compressed: the header fields, the order of the chunk types
/// (consecutive IDAT chunks counted once) and the inflated IDAT stream (filter bytes and pixels). ArtGen compresses with the
/// runtime's zlib, whose output differs between platforms (zlib-ng on Windows, the system zlib on macOS and Linux), so the
/// staleness tests compare this content and not the file bytes. Reading checks the signature, every chunk's CRC, the chunk
/// layout (IHDR first, IDAT contiguous, IEND last and nothing after it) and, through the inflater, the zlib checksum.
/// </summary>
/// <param name="Width">Image width from IHDR.</param>
/// <param name="Height">Image height from IHDR.</param>
/// <param name="BitDepth">Bit depth from IHDR.</param>
/// <param name="ColourType">Colour type from IHDR.</param>
/// <param name="Interlace">Interlace method from IHDR.</param>
/// <param name="Chunks">Chunk types in file order, a run of IDAT chunks written once.</param>
/// <param name="Data">The inflated IDAT stream.</param>
/// <param name="FileSize">Size of the encoded file in bytes.</param>
internal sealed record PngContent(int Width, int Height, byte BitDepth, byte ColourType, byte Interlace, string Chunks, byte[] Data, int FileSize)
{
    private static readonly byte[] _signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Parses and validates an encoded PNG; a malformed file fails the calling test.</summary>
    public static PngContent Read(byte[] png, string name = "png")
    {
        Assert.True(png.Length >= 8 && png.AsSpan(0, 8).SequenceEqual(_signature), name + ": no PNG signature");
        int pos = 8;
        List<string> chunks = [];
        byte[]? ihdr = null;
        using MemoryStream idat = new();
        while (pos < png.Length)
        {
            Assert.True(pos + 12 <= png.Length, name + ": truncated chunk header");
            int len = checked((int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(pos)));
            Assert.True(len >= 0 && pos + 12 + len <= png.Length, name + ": chunk runs past the end of the file");
            string type = System.Text.Encoding.ASCII.GetString(png, pos + 4, 4);
            uint crc = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(pos + 8 + len));
            Assert.True(crc == PngWriter.Crc32(png.AsSpan(pos + 4, 4 + len)), $"{name}: bad CRC of chunk {type} at {pos}");
            if (type == "IHDR")
            {
                Assert.True(chunks.Count == 0 && len == 13, name + ": IHDR must be the first chunk and 13 bytes long");
                ihdr = png.AsSpan(pos + 8, len).ToArray();
            }
            else if (type == "IDAT")
            {
                Assert.True(chunks.Count == 0 || chunks[^1] == "IDAT" || !chunks.Contains("IDAT"), name + ": IDAT chunks are not contiguous");
                idat.Write(png, pos + 8, len);
            }

            if (chunks.Count == 0 || chunks[^1] != "IDAT" || type != "IDAT")
            {
                chunks.Add(type);
            }

            pos += 12 + len;
            if (type == "IEND")
            {
                break;
            }
        }

        Assert.True(ihdr != null, name + ": no IHDR");
        Assert.True(chunks.Count > 0 && chunks[^1] == "IEND", name + ": no IEND at the end");
        Assert.True(pos == png.Length, name + ": bytes after IEND");
        Assert.True(chunks.Contains("IDAT"), name + ": no IDAT");

        idat.Position = 0;
        using ZLibStream z = new(idat, CompressionMode.Decompress);
        using MemoryStream raw = new();
        z.CopyTo(raw);

        return new PngContent(
            checked((int)BinaryPrimitives.ReadUInt32BigEndian(ihdr)),
            checked((int)BinaryPrimitives.ReadUInt32BigEndian(ihdr.AsSpan(4))),
            ihdr[8],
            ihdr[9],
            ihdr[12],
            string.Join(",", chunks),
            raw.ToArray(),
            png.Length);
    }

    /// <summary>
    /// Asserts that the committed file at <paramref name="relative"/> (from the repository root) shows the same image as
    /// <paramref name="expected"/>, ArtGen's fresh encoding: same header, chunk layout and inflated data, whatever the compression.
    /// </summary>
    public static void AssertCommittedMatches(string relative, byte[] expected)
    {
        string path = Path.Combine(TestPaths.Root, relative);
        Assert.True(File.Exists(path), relative + " is missing; run tools/artgen.sh");
        PngContent committed = Read(File.ReadAllBytes(path), relative);
        PngContent fresh = Read(expected, relative + " (regenerated)");
        Assert.True(
            (committed.Width, committed.Height, committed.BitDepth, committed.ColourType, committed.Interlace, committed.Chunks)
            == (fresh.Width, fresh.Height, fresh.BitDepth, fresh.ColourType, fresh.Interlace, fresh.Chunks),
            $"{relative} is stale (header or chunks differ); run tools/artgen.sh");
        Assert.True(committed.Data.AsSpan().SequenceEqual(fresh.Data), $"{relative} is stale (pixels differ); run tools/artgen.sh");
    }
}
