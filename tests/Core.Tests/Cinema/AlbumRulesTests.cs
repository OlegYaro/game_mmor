using Core.Tests.Content;
using Game.Cinema;
using Game.Gameplay;

namespace Core.Tests.Cinema;

/// <summary>
/// The family album (VIS-34): a game's pictures lie in a folder beside its chronicle, named by their tick, so the album reads back
/// from the folder alone, hides what a loaded past has not lived yet and keeps the newest; the frame is cut to the largest centred
/// 16:9 rectangle; F12 is the photo mode's key in the town and in the battle.
/// </summary>
public sealed class AlbumRulesTests
{
    [Fact]
    [Trait("Req", "FR-UI")]
    public void APictureIsNamedByItsTickAndReadsBackFromTheFolderUpToTheLoadedTick()
    {
        Assert.Equal("album_42_512", AlbumRules.FolderName(42, 512));
        Assert.Equal("shot_0000001234_03.png", AlbumRules.FileName(1234, 3));
        Assert.True(AlbumRules.TryParse(AlbumRules.FileName(1234, 3), out long tick, out int index));
        Assert.Equal((1234L, 3), (tick, index));
        Assert.False(AlbumRules.TryParse("chronicle_42_512.json", out _, out _));
        Assert.False(AlbumRules.TryParse("shot_12x_00.png", out _, out _));
        Assert.False(AlbumRules.TryParse("shot_12.png", out _, out _));

        string folder = Path.Combine("saves", AlbumRules.FolderName(42, 512));
        List<string> files =
        [
            Path.Combine(folder, AlbumRules.FileName(900, 0)),
            Path.Combine(folder, AlbumRules.FileName(300, 1)),
            Path.Combine(folder, "notes.txt"),
            Path.Combine(folder, AlbumRules.FileName(300, 0)),
            Path.Combine(folder, AlbumRules.FileName(100, 0)),
        ];

        // Loaded at tick 500: the picture of tick 900 is a forgotten future; the rest come oldest first.
        List<AlbumShot> shots = AlbumRules.List(files, upTo: 500);
        Assert.Equal([(100L, 0), (300L, 0), (300L, 1)], shots.Select(s => (s.Tick, s.Index)));
        Assert.Equal(2, AlbumRules.NextIndex(shots, 300));
        Assert.Equal(0, AlbumRules.NextIndex(shots, 400));
    }

    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheAlbumKeepsTheNewestPicturesOnly()
    {
        List<string> files = [];
        for (int i = 0; i < AlbumRules.Limit + 5; i++)
        {
            files.Add(AlbumRules.FileName(i * 10, 0));
        }

        List<AlbumShot> shots = AlbumRules.List(files, long.MaxValue);
        Assert.Equal(AlbumRules.Limit, shots.Count);
        Assert.Equal(50L, shots[0].Tick);
        Assert.Equal((AlbumRules.Limit + 4) * 10L, shots[^1].Tick);
    }

    [Theory]
    [Trait("Req", "FR-UI")]
    [InlineData(1920, 1080, 0, 0, 1920, 1080)]
    [InlineData(1280, 800, 0, 40, 1280, 720)]
    [InlineData(2560, 1080, 320, 0, 1920, 1080)]
    [InlineData(0, 600, 0, 0, 0, 0)]
    public void TheFrameIsCutToTheLargestCentredSixteenByNine(int width, int height, int x, int y, int w, int h)
    {
        Assert.Equal((x, y, w, h), AlbumRules.Crop(width, height));
        Assert.Equal(16 * 540, 9 * AlbumRules.Width);
        Assert.Equal(540, AlbumRules.Height);
    }

    [Fact]
    [Trait("Req", "FR-UI")]
    public void FTwelveIsThePhotoModeInTheTownAndInTheBattle()
    {
        KeysFile keys = KeysFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, KeysFile.Folder, KeysFile.FileName)));
        Assert.Empty(keys.Duplicates());
        Assert.Equal("photo_mode", keys.ActionOf(KeyContext.City, "F12", selection: false));
        Assert.Equal("photo_mode", keys.ActionOf(KeyContext.City, "F12", selection: true));
        Assert.Equal("photo_mode", keys.ActionOf(KeyContext.Battle, "F12", selection: false));
    }
}
