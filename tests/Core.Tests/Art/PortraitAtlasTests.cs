using System.Text.Json;
using ArtGen;
using Core.Tests.Content;
using Game.Ui;

namespace Core.Tests.Art;

/// <summary>
/// The resident portrait atlas (UI v2 wave 2, FINAL-SPEC §6): ArtGen draws it the same way every time and the committed PNG is
/// that drawing; the 23 named faces of the mockups are there and every portrait is a different picture; every profession of the
/// content has faces of men and of women; a resident's face is picked from its profession by its stable number, always the same.
/// </summary>
public sealed class PortraitAtlasTests
{
    private static readonly string[] _mockupFaces =
    [
        "cedric", "emmett", "fenna", "hale", "edric", "brina", "nolan", "petra", "varek", "maren", "orla", "gwen", "delia",
        "garrick", "tobin", "silas", "wistan", "rowen", "joren", "alden", "kira", "builder", "hero",
    ];

    private static List<string> Professions()
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "professions", "professions.json")));
        return doc.RootElement.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("id").GetString()!).ToList();
    }

    [Fact]
    [Trait("Req", "FR-UI-05")]
    public void TheCommittedAtlasIsWhatArtGenDraws()
    {
        byte[] drawn = PortraitArt.Png();

        Assert.Equal(drawn, PortraitArt.Png());
        PngContent.AssertCommittedMatches(PortraitArt.AtlasPath, drawn);
        Canvas atlas = PortraitArt.Generate();
        Assert.Equal((PortraitAtlasLayout.Width, PortraitAtlasLayout.Height), (atlas.Width, atlas.Height));
    }

    [Fact]
    [Trait("Req", "FR-UI-05")]
    public void EveryPortraitIsADifferentFaceAndTheMockupFacesAreThere()
    {
        IReadOnlyList<PortraitEntry> entries = PortraitAtlasLayout.Entries;
        Assert.Equal(entries.Count, entries.Select(e => e.Id).Distinct(StringComparer.Ordinal).Count());
        foreach (string id in _mockupFaces)
        {
            Assert.True(PortraitAtlasLayout.Has(id), $"no mockup face '{id}'");
        }

        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (PortraitEntry e in entries)
        {
            Canvas face = PortraitArt.Draw(e.Id).ToCanvas();
            int drawn = 0;
            for (int i = 3; i < face.Pixels.Length; i += 4)
            {
                drawn += face.Pixels[i] == 255 ? 1 : 0;
            }

            Assert.True(drawn > PortraitAtlasLayout.Logical * PortraitAtlasLayout.Logical / 2, $"{e.Id} is nearly empty ({drawn} pixels)");
            string key = Convert.ToBase64String(face.Pixels);
            Assert.False(seen.TryGetValue(key, out string? twin), $"{e.Id} looks exactly like {twin}");
            seen[key] = e.Id;
        }

        Assert.True(seen.Count >= _mockupFaces.Length);
        Assert.Throws<KeyNotFoundException>(() => PortraitAtlasLayout.IndexOf("no_such_face"));
    }

    [Fact]
    [Trait("Req", "FR-UI-05")]
    public void EveryProfessionHasFacesOfMenAndWomen()
    {
        foreach (string profession in Professions().Append(PortraitAtlasLayout.NoProfession))
        {
            IReadOnlyList<PortraitEntry> faces = PortraitAtlasLayout.Of(profession);
            Assert.All(faces, f => Assert.Equal(profession, f.Profession));
            Assert.True(faces.Count(f => !f.Feminine) >= 3, $"{profession}: fewer than three men");
            Assert.True(faces.Count(f => f.Feminine) >= 2, $"{profession}: fewer than two women");
        }

        Assert.Equal(PortraitAtlasLayout.NoProfession, PortraitAtlasLayout.Of("no_such_profession")[0].Profession);
        Assert.Equal(PortraitAtlasLayout.NoProfession, PortraitAtlasLayout.Of(null)[0].Profession);
        Assert.Equal("hero", Assert.Single(PortraitAtlasLayout.Of(PortraitAtlasLayout.Hero)).Id);
    }

    [Fact]
    [Trait("Req", "FR-UI-05")]
    public void AResidentAlwaysGetsTheSameFaceOfItsProfessionAndKind()
    {
        foreach (string profession in Professions())
        {
            var used = new HashSet<string>(StringComparer.Ordinal);
            for (int seed = 0; seed < 200; seed++)
            {
                string face = PortraitAtlasLayout.For(seed, profession);
                Assert.Equal(face, PortraitAtlasLayout.For(seed, profession));
                Assert.Equal(profession, PortraitAtlasLayout.Entry(face).Profession);
                Assert.True(PortraitAtlasLayout.Entry(PortraitAtlasLayout.For(seed, profession, feminine: true)).Feminine);
                Assert.False(PortraitAtlasLayout.Entry(PortraitAtlasLayout.For(seed, profession, feminine: false)).Feminine);
                used.Add(face);
            }

            // Neighbouring residents spread over all the faces of the profession.
            Assert.Equal(PortraitAtlasLayout.Of(profession).Count, used.Count);
        }

        Assert.Equal(PortraitAtlasLayout.NoProfession, PortraitAtlasLayout.Entry(PortraitAtlasLayout.For(-7, null)).Profession);
        Assert.Equal("hero", PortraitAtlasLayout.For(12345, PortraitAtlasLayout.Hero, feminine: true));
    }
}
