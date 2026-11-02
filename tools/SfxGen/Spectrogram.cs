using System.Buffers.Binary;
using System.IO.Compression;

namespace SfxGen;

/// <summary>
/// Renders a sound as a PNG for eyeballing (<c>sfxgen sheet</c>): a log-frequency spectrogram (40 Hz – 20 kHz, -90…0 dB) over
/// the waveform envelope. An agent cannot listen; it can look at this.
/// </summary>
public static class Spectrogram
{
    private const int Height = 160;
    private const int WaveHeight = 48;
    private const int Window = 1024;
    private const int MaxWidth = 900;
    private const double LowHz = 40;
    private const double HighHz = 20000;
    private static readonly (byte R, byte G, byte B) Clip = (255, 40, 40);
    private static readonly (byte R, byte G, byte B) Wave = (120, 200, 255);
    private static readonly (byte R, byte G, byte B) Back = (16, 16, 24);

    /// <summary>The PNG bytes for <paramref name="x"/> at <paramref name="rate"/>.</summary>
    public static byte[] Render(float[] x, int rate)
    {
        int hop = Math.Max(128, x.Length / MaxWidth);
        int width = Math.Max(1, (x.Length + hop - 1) / hop);
        int height = Height + WaveHeight + 1;
        var rgba = new byte[width * height * 4];
        var re = new double[Window];
        var im = new double[Window];
        for (int col = 0; col < width; col++)
        {
            Fft.Frame(x, (col * hop) - (Window / 2), re, im);
            for (int row = 0; row < Height; row++)
            {
                double f = LowHz * Math.Pow(HighHz / LowHz, 1 - ((double)row / (Height - 1)));
                int bin = Math.Clamp((int)Math.Round(f * Window / rate), 1, (Window / 2) - 1);
                double mag = Math.Sqrt((re[bin] * re[bin]) + (im[bin] * im[bin])) / (Window / 4);
                double level = Math.Clamp((SoundStats.ToDb(mag) + 90) / 90, 0, 1);
                Put(rgba, width, col, row, Heat(level));
            }

            double peak = 0;
            for (int i = col * hop; i < Math.Min(x.Length, (col + 1) * hop); i++)
            {
                peak = Math.Max(peak, Math.Abs(x[i]));
            }

            int bar = (int)Math.Round(peak * (WaveHeight / 2));
            for (int row = 0; row < WaveHeight; row++)
            {
                bool on = Math.Abs(row - (WaveHeight / 2)) <= bar;
                Put(rgba, width, col, Height + 1 + row, on ? (peak >= 0.999 ? Clip : Wave) : Back);
            }
        }

        return Png(rgba, width, height);
    }

    // Dark blue → purple → orange → yellow.
    private static (byte R, byte G, byte B) Heat(double v) =>
        ((byte)(255 * Math.Clamp((v * 1.6) - 0.3, 0, 1)), (byte)(255 * Math.Clamp((v * 1.8) - 0.9, 0, 1)), (byte)(255 * Math.Clamp(0.25 + (v * 0.9) - (v * v * 1.1), 0, 1)));

    private static void Put(byte[] rgba, int width, int x, int y, (byte R, byte G, byte B) c)
    {
        int i = ((y * width) + x) * 4;
        rgba[i] = c.R;
        rgba[i + 1] = c.G;
        rgba[i + 2] = c.B;
        rgba[i + 3] = 255;
    }

    private static byte[] Png(byte[] rgba, int width, int height)
    {
        using MemoryStream raw = new();
        for (int y = 0; y < height; y++)
        {
            raw.WriteByte(0);
            raw.Write(rgba, y * width * 4, width * 4);
        }

        using MemoryStream z = new();
        using (ZLibStream zlib = new(z, CompressionLevel.Optimal, leaveOpen: true))
        {
            raw.Position = 0;
            raw.CopyTo(zlib);
        }

        using MemoryStream png = new();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0), (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), (uint)height);
        header[8] = 8;
        header[9] = 6;
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", z.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void Chunk(Stream png, string type, byte[] data)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)data.Length);
        png.Write(length);
        byte[] typed = [.. System.Text.Encoding.ASCII.GetBytes(type), .. data];
        png.Write(typed);
        var crc = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc(typed));
        png.Write(crc);
    }

    private static uint Crc(byte[] data)
    {
        uint c = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            c ^= b;
            for (int k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            }
        }

        return c ^ 0xFFFFFFFF;
    }
}
