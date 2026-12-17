using Core.Tests.Content;
using Game.Gameplay;

namespace Core.Tests.Battle;

// Q20 (UX-04): the player's own keys over data/ui/keys.json — which bindings move, which keys are refused, what a stored set does.
public sealed class KeyRebindTests
{
    private static KeysFile Keys => KeysFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, KeysFile.Folder, KeysFile.FileName)));

    private static readonly Dictionary<string, string> _none = new(StringComparer.Ordinal);

    [Fact]
    public void TheIdsAreUniqueAndOnlyTheArmyOrdersMove()
    {
        KeysFile keys = Keys;
        Assert.Equal(keys.Keys.Count, keys.Keys.Select(KeyRebind.IdOf).Distinct().Count());
        Assert.Equal("city.selection.H", KeyRebind.IdOf(keys.Keys.Single(b => b.Context == KeyContext.City && b.Action == "hold")));

        Assert.Contains(keys.Keys, b => b.Action == "hold" && KeyRebind.CanRebind(b));
        Assert.Contains(keys.Keys, b => b.Action == "delegate" && KeyRebind.CanRebind(b));

        // The digits, Esc, the keys of the camera, the chief's W, A, S, D (the owner's rule of 12.12.2026, P-348) and the windows stay
        // the game's own.
        Assert.All(keys.Keys.Where(b => b.Key is KeysFile.DigitKey or "Escape"), b => Assert.False(KeyRebind.CanRebind(b)));
        Assert.All(keys.Keys.Where(b => b.Owner is "WorldCamera" or "PlayerInput" or "HubKeys" or "MapWindow" or "MinimapView"), b => Assert.False(KeyRebind.CanRebind(b)));
        Assert.Contains(keys.Keys, b => b.Owner == "HubKeys");
        Assert.Contains(keys.Keys, b => b.Owner == "PlayerInput");
    }

    [Fact]
    public void AFreeKeyIsTakenAndTheGamePlaysWithIt()
    {
        KeysFile keys = Keys;
        const string Hold = "city.selection.H";
        Assert.Equal(RebindRefusal.None, KeyRebind.WhyNot(keys, _none, Hold, "U", out _));
        Dictionary<string, string> mine = KeyRebind.With(keys, _none, Hold, "U");

        KeysFile played = KeyRebind.Apply(keys, mine, out bool dropped);
        Assert.False(dropped);
        Assert.Equal("hold", played.ActionOf(KeyContext.City, "U", selection: true));
        Assert.Equal(keys.ActionOf(KeyContext.City, "H", selection: false), played.ActionOf(KeyContext.City, "H", selection: true));
        Assert.NotEqual("hold", played.ActionOf(KeyContext.City, "H", selection: true));
        Assert.Empty(played.Duplicates());

        // The battle's own «hold» kept its key: one context's choice is not the other's.
        Assert.Equal("hold", played.ActionOf(KeyContext.Battle, "H", selection: true));

        // Back to the default key: the choice is dropped, the stored set stays empty.
        Assert.Empty(KeyRebind.With(keys, mine, Hold, "H"));
    }

    [Fact]
    public void AKeyOfTheSameContextAndConditionIsTakenAndTheGamesKeysAreReserved()
    {
        KeysFile keys = Keys;
        Assert.Equal(RebindRefusal.Taken, KeyRebind.WhyNot(keys, _none, "city.selection.H", "Q", out string? holder));
        Assert.Equal("attack", holder);

        // A selection order may take a key the city uses without a selection (06_plan К3: the order wins while fighters are chosen).
        Assert.Equal(RebindRefusal.None, KeyRebind.WhyNot(keys, _none, "city.selection.H", "B", out _));

        foreach (string reserved in new[] { KeysFile.DigitKey, "Escape", "F1", "Shift", "", "lower" })
        {
            Assert.Equal(RebindRefusal.Reserved, KeyRebind.WhyNot(keys, _none, "city.selection.H", reserved, out _));
        }

        Assert.Equal(RebindRefusal.Fixed, KeyRebind.WhyNot(keys, _none, "city.always.W", "U", out _));
        Assert.Equal(RebindRefusal.Fixed, KeyRebind.WhyNot(keys, _none, "city.always.nothing", "U", out _));

        // After moving «attack» off Q, «hold» may take it.
        Dictionary<string, string> mine = KeyRebind.With(keys, _none, "city.selection.Q", "U");
        Assert.Equal(RebindRefusal.None, KeyRebind.WhyNot(keys, mine, "city.selection.H", "Q", out _));
    }

    [Fact]
    public void AStoredSetThatBindsAKeyTwiceGivesTheDefaultsBackAndChoicesForFixedKeysAreIgnored()
    {
        KeysFile keys = Keys;
        var clash = new Dictionary<string, string>(StringComparer.Ordinal) { ["city.selection.H"] = "Q" };
        Assert.Same(keys, KeyRebind.Apply(keys, clash, out bool dropped));
        Assert.True(dropped);

        // A fixed key (the chief's W), a reserved new key (F1) and a binding the table no longer has (G, gone in step 2 wave 2.7).
        var ignored = new Dictionary<string, string>(StringComparer.Ordinal) { ["city.always.W"] = "U", ["city.selection.Q"] = "F1", ["city.selection.G"] = "U" };
        KeysFile played = KeyRebind.Apply(keys, ignored, out dropped);
        Assert.False(dropped);
        Assert.Equal(keys.Keys.Select(b => b.Key), played.Keys.Select(b => b.Key));
        Assert.Same(keys, KeyRebind.Apply(keys, _none, out _));
    }
}
