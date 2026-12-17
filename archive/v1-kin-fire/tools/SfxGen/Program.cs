using System.Text.Json;
using SfxGen;

// tools/sfxgen.sh                 renders every recipe into src/Game/audio/*.ogg, then runs the check
// tools/sfxgen.sh check           decodes the files and checks them (length, clipping, silence, DC, loop seams) and the
//                                 file references of data/audio/sounds.json; exit code 1 on any problem
// tools/sfxgen.sh sheet [dir]     spectrogram PNG of every file (default .tools/logs/sfx)
// tools/sfxgen.sh preview <id> [n] one variant as WAV into .tools/logs/sfx for listening
string root = FindRepoRoot(AppContext.BaseDirectory);
string audio = Path.Combine(root, "src", "Game", "audio");
string logs = Path.Combine(root, ".tools", "logs", "sfx");
string command = args.Length > 0 ? args[0] : "all";

switch (command)
{
    case "all":
        Directory.CreateDirectory(audio);
        foreach (Recipe recipe in Recipes.All)
        {
            int n = 0;
            foreach (string file in recipe.FileNames)
            {
                float[] samples = recipe.Render(n++);
                string path = Path.Combine(audio, file);
                File.WriteAllBytes(path, OggCodec.Encode(samples, Path.GetFileNameWithoutExtension(file)));
                int decoded = OggCodec.Decode(path).Samples.Length;
                if (decoded != samples.Length)
                {
                    Console.WriteLine($"FAIL {file}: rendered {samples.Length} samples, the file decodes to {decoded}");
                    return 1;
                }
            }
        }

        Console.WriteLine($"sfxgen: {Recipes.All.Sum(r => r.Variants)} file(s) -> src/Game/audio");
        return Check();
    case "check":
        return Check();
    case "sheet":
        string dir = args.Length > 1 ? args[1] : logs;
        Directory.CreateDirectory(dir);
        foreach (string file in Recipes.All.SelectMany(r => r.FileNames))
        {
            (float[] samples, int rate) = OggCodec.Decode(Path.Combine(audio, file));
            File.WriteAllBytes(Path.Combine(dir, Path.ChangeExtension(file, ".png")), Spectrogram.Render(samples, rate));
        }

        Console.WriteLine("sfxgen: sheets -> " + dir);
        return 0;
    case "preview" when args.Length > 1:
        Recipe? chosen = Recipes.All.FirstOrDefault(r => r.Id == args[1]);
        if (chosen is null)
        {
            Console.Error.WriteLine("sfxgen: unknown id " + args[1]);
            return 1;
        }

        int variant = args.Length > 2 ? int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 0;
        Directory.CreateDirectory(logs);
        string wav = Path.Combine(logs, $"{chosen.Id}_{variant}.wav");
        File.WriteAllBytes(wav, Wav(chosen.Render(variant)));
        Console.WriteLine("sfxgen: preview -> " + wav);
        return 0;
    default:
        Console.Error.WriteLine("usage: sfxgen [all | check | sheet [dir] | preview <id> [variant]]");
        return 2;
}

int Check()
{
    int failures = 0;
    foreach (Recipe recipe in Recipes.All)
    {
        foreach (string file in recipe.FileNames)
        {
            string path = Path.Combine(audio, file);
            if (!File.Exists(path))
            {
                Console.WriteLine($"FAIL {file}: missing");
                failures++;
                continue;
            }

            (float[] samples, int rate) = OggCodec.Decode(path);
            SoundStats stats = SoundStats.Measure(samples, rate, recipe.Loop);
            string[] problems = [.. stats.Problems(recipe)];
            Console.WriteLine((problems.Length == 0 ? "ok   " : "FAIL ") + stats.Line(file) + (problems.Length == 0 ? string.Empty : "  <- " + string.Join("; ", problems)));
            failures += problems.Length == 0 ? 0 : 1;
        }
    }

    failures += CheckSoundsJson();
    long bytes = Directory.GetFiles(audio, "*.ogg").Sum(f => new FileInfo(f).Length);
    Console.WriteLine($"sfxgen: {Recipes.All.Sum(r => r.Variants)} file(s), {bytes / 1024} KiB, {failures} problem(s)");
    return failures == 0 ? 0 : 1;
}

// Every file data/audio/sounds.json names must exist under src/Game/audio, and every generated file should be used.
int CheckSoundsJson()
{
    string data = Path.Combine(root, "data", "audio", "sounds.json");
    if (!File.Exists(data))
    {
        Console.WriteLine("note: data/audio/sounds.json not found, references not checked");
        return 0;
    }

    using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(data));
    var named = new HashSet<string>(StringComparer.Ordinal);
    foreach (JsonElement sound in doc.RootElement.GetProperty("sounds").EnumerateArray())
    {
        foreach (JsonElement file in sound.GetProperty("files").EnumerateArray())
        {
            named.Add(file.GetString()!);
        }
    }

    int problems = 0;
    foreach (string file in named.Where(f => !File.Exists(Path.Combine(audio, f))))
    {
        Console.WriteLine($"FAIL sounds.json names {file}, which does not exist");
        problems++;
    }

    foreach (string file in Recipes.All.SelectMany(r => r.FileNames).Where(f => !named.Contains(f)))
    {
        Console.WriteLine($"note: {file} is generated but not used by sounds.json");
    }

    return problems;
}

static byte[] Wav(float[] samples)
{
    using MemoryStream wav = new();
    using BinaryWriter w = new(wav);
    w.Write("RIFF"u8);
    w.Write(36 + (samples.Length * 2));
    w.Write("WAVEfmt "u8);
    w.Write(16);
    w.Write((short)1);
    w.Write((short)1);
    w.Write(Dsp.Rate);
    w.Write(Dsp.Rate * 2);
    w.Write((short)2);
    w.Write((short)16);
    w.Write("data"u8);
    w.Write(samples.Length * 2);
    foreach (float s in samples)
    {
        w.Write((short)Math.Clamp(Math.Round(s * 32767), -32768, 32767));
    }

    w.Flush();
    return wav.ToArray();
}

static string FindRepoRoot(string start)
{
    for (DirectoryInfo? dir = new(start); dir is not null; dir = dir.Parent)
    {
        if (File.Exists(Path.Combine(dir.FullName, "Game.sln")))
        {
            return dir.FullName;
        }
    }

    throw new InvalidOperationException("Game.sln not found above " + start);
}
