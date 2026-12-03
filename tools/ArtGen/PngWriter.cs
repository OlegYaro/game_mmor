using System.Buffers.Binary;
using System.IO.Compression;

namespace ArtGen;

/// <summary>
/// Minimal PNG encoder (RGBA, 8 bit, no interlace, filter none). The IDAT stream is zlib-compressed (smallest size).
/// The decoded pixels are exact, but the compressed bytes depend on the platform's zlib and on the runtime (.NET uses
/// zlib-ng on Windows and the system zlib on macOS and Linux), so the same pixels may encode to different files. The
/// staleness tests therefore compare the inflated content of the committed atlases (tests/Core.Tests/Art/PngContent.cs),
/// not their bytes. Re-running tools/artgen.sh on another OS or runtime may rewrite the PNG files without changing a
/// pixel; that is expected and harmless.
/// </summary>
public static class PngWriter
{
    private static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>Encodes the canvas as a PNG file.</summary>
    public static byte[] Encode(Canvas canvas)
    {
        int stride = canvas.Width * 4;
        byte[] raw = new byte[(stride + 1) * canvas.Height];
        for (int y = 0; y < canvas.Height; y++)
        {
            raw[y * (stride + 1)] = 0; // filter type: none
            Buffer.BlockCopy(canvas.Pixels, y * stride, raw, (y * (stride + 1)) + 1, stride);
        }

        using MemoryStream png = new();
        png.Write(Signature);

        byte[] ihdr = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(0), (uint)canvas.Width);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4), (uint)canvas.Height);
        ihdr[8] = 8; // bit depth
        ihdr[9] = 6; // colour type: RGBA
        WriteChunk(png, "IHDR", ihdr);
        WriteChunk(png, "IDAT", Zlib(raw));
        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    /// <summary>CRC-32 (IEEE, as used by PNG) of a chunk's type and data.</summary>
    public static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return ~crc;
    }

    private static void WriteChunk(Stream s, string type, byte[] data)
    {
        Span<byte> len = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(len, (uint)data.Length);
        s.Write(len);
        byte[] body = new byte[4 + data.Length];
        for (int i = 0; i < 4; i++)
        {
            body[i] = (byte)type[i];
        }

        data.CopyTo(body, 4);
        s.Write(body);
        BinaryPrimitives.WriteUInt32BigEndian(len, Crc32(body));
        s.Write(len);
    }

    private static byte[] Zlib(byte[] raw)
    {
        using MemoryStream z = new();
        using (ZLibStream deflate = new(z, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            deflate.Write(raw, 0, raw.Length);
        }

        return z.ToArray();
    }

    private static uint[] BuildCrcTable()
    {
        uint[] table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }
}
