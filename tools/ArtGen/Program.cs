using ArtGen;

string root = ArtGenerator.FindRepoRoot(AppContext.BaseDirectory);

if (args.Length >= 2 && args[0] == "preview")
{
    File.WriteAllBytes(args[1], PngWriter.Encode(Preview.Enlarge(Preview.Render(ArtGenerator.Generate()))));
    Console.WriteLine("artgen: preview -> " + args[1]);
    return;
}

if (args.Length >= 3 && args[0] == "buildings")
{
    // buildings <out.png> <zoom> [building id]...: the construction stages of every level of the given buildings (all if none).
    File.WriteAllBytes(args[1], PngWriter.Encode(Preview.Enlarge(Preview.Buildings(args[3..]), int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture))));
    Console.WriteLine("artgen: buildings -> " + args[1]);
    return;
}

if (args.Length >= 3 && args[0] == "houses")
{
    // houses <out.png> <zoom>: the house of every level in the village, town and fortress look.
    File.WriteAllBytes(args[1], PngWriter.Encode(Preview.Enlarge(Preview.HouseEras(), int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture))));
    Console.WriteLine("artgen: houses -> " + args[1]);
    return;
}

if (args.Length >= 4 && args[0] == "walls")
{
    // walls <out.png> <zoom> <row>...: a scene of fortifications, one string per tile row (see Preview.Walls).
    File.WriteAllBytes(args[1], PngWriter.Encode(Preview.Enlarge(Preview.Walls(args[3..]), int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture))));
    Console.WriteLine("artgen: walls -> " + args[1]);
    return;
}

if (args.Length >= 4 && args[0] == "sheet")
{
    // sheet <out.png> <ground tile id> <id prefix>...: enlarged contact sheet of object cells, for eyeballing new art.
    File.WriteAllBytes(args[1], PngWriter.Encode(Preview.Enlarge(Preview.Sheet(ArtGenerator.Generate(), args[3..], args[2]), 4)));
    Console.WriteLine("artgen: sheet -> " + args[1]);
    return;
}

if (args.Length >= 1 && args[0] == "ui")
{
    // ui: only the interface atlases, one per style (ADR 0019, UI v2 wave 1); quick, the other atlases are left as they are.
    WriteUi();
    return;
}

if (args.Length >= 1 && args[0] == "icons")
{
    // icons [out.png]: only the icon atlas; with a path the atlas is also written there (a review snapshot).
    Write(IconArt.AtlasPath, IconArt.Png());
    Write(PortraitArt.AtlasPath, PortraitArt.Png());
    if (args.Length >= 2)
    {
        File.WriteAllBytes(args[1], IconArt.Png());
        Console.WriteLine("artgen: icons -> " + args[1]);
    }

    return;
}

if (args.Length >= 1 && args[0] == "street")
{
    // street [out.png]: only the street atlas (VIS-16); with a path also an enlarged copy there, for review.
    Write(StreetArt.AtlasPath, StreetArt.Png());
    if (args.Length >= 2)
    {
        File.WriteAllBytes(args[1], PngWriter.Encode(Preview.Enlarge(StreetArt.Atlas(), 4)));
        Console.WriteLine("artgen: street -> " + args[1]);
    }

    return;
}

if (args.Length >= 2 && args[0] == "sprites")
{
    // sprites <out.png> [zoom]: a contact sheet of every icon and portrait over dark glass and light paper, for review.
    int zoom = args.Length >= 3 ? int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 3;
    File.WriteAllBytes(args[1], PngWriter.Encode(Preview.Enlarge(Preview.Sprites(), zoom)));
    Console.WriteLine("artgen: sprites -> " + args[1]);
    return;
}

ArtOutput art = ArtGenerator.Generate();
Write(ArtGenerator.TilesPath, art.TilesPng);
Write(ArtGenerator.ObjectsPath, art.ObjectsPng);
Write(ArtGenerator.BuildingsPath, art.BuildingsPng);
Write(ArtGenerator.BuildingsEmitPath, art.BuildingsEmitPng);
Write(ArtGenerator.CreaturesPath, art.CreaturesPng);
WriteUi();
Write(IconArt.AtlasPath, IconArt.Png());
Write(PortraitArt.AtlasPath, PortraitArt.Png());
Write(StreetArt.AtlasPath, StreetArt.Png());
// UTF-8 without BOM, LF endings on every OS.
Write(ArtGenerator.TablePath, new System.Text.UTF8Encoding(false).GetBytes(art.AtlasJson));
Write(ArtGenerator.SchemaPath, new System.Text.UTF8Encoding(false).GetBytes(art.SchemaJson));

void WriteUi()
{
    foreach (string style in Game.Ui.UiAtlasLayout.Styles)
    {
        Write(UiArt.AtlasPath(style), UiArt.Png(style));
    }
}

void Write(string relative, byte[] bytes)
{
    string path = Path.Combine(root, relative);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllBytes(path, bytes);
    Console.WriteLine("artgen: " + relative);
}
