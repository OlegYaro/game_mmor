using OggVorbisEncoder;

namespace SfxGen;

/// <summary>
/// Ogg Vorbis in and out, fully managed (OggVorbisEncoder and NVorbis, both MIT): encodes the rendered mono buffers at a
/// fixed quality with a fixed stream serial (so the same samples give the same bytes) and decodes files back for the checks.
/// The mono setup of OggVorbisEncoder 1.2.2 writes books NVorbis rejects (and crashes at 22 kHz), so the sound goes out as
/// two identical channels: Vorbis codes them as mid/side and the empty side costs almost nothing.
/// </summary>
public static class OggCodec
{
    /// <summary>Vorbis VBR quality (0.4 ≈ 80 kbit/s for mono 44.1 kHz): transparent enough for effects, small in git.</summary>
    public const float Quality = 0.4f;

    private const int SerialNumber = 0x53465847; // "SFXG"
    private const int BlockSize = 1024;

    // OggVorbisEncoder 1.2.2 sets the granule positions as if the first short block of samples were pre-roll: decoders
    // (NVorbis here, libvorbis in Godot) drop the first 1024 samples. They are padded with silence so nothing is lost and a
    // loop starts exactly on its first sample (checked by sfxgen: the decoded length must equal the rendered length).
    private const int LostLead = 1024;

    /// <summary>Encodes mono samples (±1) as an Ogg Vorbis file.</summary>
    public static byte[] Encode(float[] samples, string title)
    {
        using MemoryStream output = new();
        VorbisInfo info = VorbisInfo.InitVariableBitRate(2, Dsp.Rate, Quality);
        OggStream stream = new(SerialNumber);
        Comments comments = new();
        comments.AddTag("TITLE", title);
        comments.AddTag("ENCODER", "tools/SfxGen");
        stream.PacketIn(HeaderPacketBuilder.BuildInfoPacket(info));
        stream.PacketIn(HeaderPacketBuilder.BuildCommentsPacket(comments));
        stream.PacketIn(HeaderPacketBuilder.BuildBooksPacket(info));
        Flush(stream, output, force: true);

        ProcessingState state = ProcessingState.Create(info);
        float[] padded = new float[samples.Length + LostLead];
        Array.Copy(samples, 0, padded, LostLead, samples.Length);
        float[][] channels = [padded, padded];
        int read = 0;
        while (true)
        {
            int count = Math.Min(BlockSize, padded.Length - read);
            if (count > 0)
            {
                state.WriteData(channels, count, read);
                read += count;
            }
            else
            {
                state.WriteEndOfStream();
            }

            while (!stream.Finished && state.PacketOut(out OggPacket packet))
            {
                stream.PacketIn(packet);
                Flush(stream, output, force: false);
            }

            if (count == 0)
            {
                break;
            }
        }

        Flush(stream, output, force: true);
        return EndAt(output.ToArray(), samples.Length);
    }

    /// <summary>
    /// Sets the granule position of the last page to <paramref name="samples"/> and fixes its CRC. The encoder rounds the end
    /// of the stream up to its last block; by the Ogg Vorbis rules the last granule tells a decoder where the audio really ends,
    /// so with it the file decodes to exactly the rendered samples and a loop has no gap.
    /// </summary>
    private static byte[] EndAt(byte[] ogg, int samples)
    {
        int last = LastPage(ogg);
        int length = PageLength(ogg, last);
        System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(ogg.AsSpan(last + 6), samples);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(ogg.AsSpan(last + 22), 0);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(ogg.AsSpan(last + 22), Crc(ogg.AsSpan(last, length)));
        return ogg;
    }

    // The Ogg page checksum: CRC-32, polynomial 0x04C11DB7, not reflected, initial value and final XOR 0.
    private static uint Crc(ReadOnlySpan<byte> page)
    {
        uint crc = 0;
        foreach (byte b in page)
        {
            crc ^= (uint)b << 24;
            for (int k = 0; k < 8; k++)
            {
                crc = (crc & 0x80000000) != 0 ? (crc << 1) ^ 0x04C11DB7 : crc << 1;
            }
        }

        return crc;
    }

    /// <summary>
    /// Decodes an Ogg Vorbis file to mono samples (channels averaged) and its sample rate, cut at the last page's granule
    /// position like Godot plays it (NVorbis itself does not trim the end of the last block).
    /// </summary>
    public static (float[] Samples, int Rate) Decode(string path)
    {
        long end = LastGranule(File.ReadAllBytes(path));
        using var reader = new NVorbis.VorbisReader(path);
        int channels = reader.Channels;
        var all = new List<float>();
        var buffer = new float[4096 * channels];
        int read;
        while ((read = reader.ReadSamples(buffer, 0, buffer.Length)) > 0 && all.Count < end)
        {
            for (int i = 0; i < read && all.Count < end; i += channels)
            {
                float sum = 0;
                for (int c = 0; c < channels; c++)
                {
                    sum += buffer[i + c];
                }

                all.Add(sum / channels);
            }
        }

        return (all.ToArray(), reader.SampleRate);
    }

    /// <summary>The granule position of the last page: the number of samples a player plays.</summary>
    public static long LastGranule(byte[] ogg) => System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(ogg.AsSpan(LastPage(ogg) + 6));

    // Offset of the last "OggS" page.
    private static int LastPage(byte[] ogg)
    {
        int last = -1;
        for (int i = 0; i + 27 <= ogg.Length;)
        {
            if (ogg[i] != 'O' || ogg[i + 1] != 'g' || ogg[i + 2] != 'g' || ogg[i + 3] != 'S')
            {
                i++;
                continue;
            }

            last = i;
            i += PageLength(ogg, i);
        }

        return last;
    }

    // Header, segment table and body of the page at `at`.
    private static int PageLength(byte[] ogg, int at)
    {
        int segments = ogg[at + 26];
        int length = 27 + segments;
        for (int s = 0; s < segments; s++)
        {
            length += ogg[at + 27 + s];
        }

        return length;
    }

    private static void Flush(OggStream stream, Stream output, bool force)
    {
        while (stream.PageOut(out OggPage page, force))
        {
            output.Write(page.Header, 0, page.Header.Length);
            output.Write(page.Body, 0, page.Body.Length);
        }
    }
}
