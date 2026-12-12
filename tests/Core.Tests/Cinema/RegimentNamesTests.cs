using Game.Cinema;

namespace Core.Tests.Cinema;

/// <summary>
/// The names the player gives the regiments (concept rework step 4, wave 4.18, A3-28 [предложение]): a companion file next to the saves, no command
/// and no state of the simulation; a name is trimmed, an empty one takes it back, a broken file gives no names.
/// </summary>
public sealed class RegimentNamesTests
{
    [Fact]
    [Trait("Req", "A3-28")]
    public void ANameIsKeptInItsCompanionFileAndReadBack()
    {
        string dir = Path.Combine(Path.GetTempPath(), "regiment_names_" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, RegimentNames.FileName(42, 512));
        try
        {
            Assert.Equal("regiments_42_512.json", RegimentNames.FileName(42, 512));
            var names = new RegimentNames();
            int changed = 0;
            names.Changed += () => changed++;
            names.Open(path);
            Assert.Empty(names.All);
            names.Rename(7, "  Серые плащи  ");
            names.Rename(9, new string('x', 50));
            Assert.Equal("Серые плащи", names.NameOf(7));
            Assert.Equal(RegimentNames.MaxLength, names.NameOf(9)!.Length);
            Assert.Equal(2, changed);
            Assert.True(File.Exists(path));

            var again = new RegimentNames();
            again.Open(path);
            Assert.Equal(names.All, again.All);
            again.Rename(7, "   ");
            Assert.Null(again.NameOf(7));

            File.WriteAllText(path, "{ broken");
            var broken = new RegimentNames();
            broken.Open(path);
            Assert.Empty(broken.All);

            var unsaved = new RegimentNames();
            unsaved.Open(string.Empty);
            unsaved.Rename(3, "Без файла");
            Assert.Equal("Без файла", unsaved.NameOf(3));
            unsaved.Load("{\"0\":\"no\",\"x\":\"no\",\"4\":\"yes\"}");
            Assert.Equal([4], unsaved.All.Keys);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }
}
