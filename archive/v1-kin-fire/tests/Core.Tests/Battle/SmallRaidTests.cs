using Core.Battle;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Sim;
using Core.Tests.War;
using Game.Battle;
using static Core.Tests.Battle.BattleTestWorld;

namespace Core.Tests.Battle;

/// <summary>
/// Step 4, wave 4.3 (CUT-20, owner's decision Р15): a raid of up to <c>battle.json smallRaidMaxFighters</c> (10) without engines is small — its
/// theatre opens in Core as before (the losses, the loot, the result are booked), but the battle mode of the game stays shut unless the player
/// expands it with «К бою»; the scale is the theatre's, kept by the save, and the switch of the game changes nothing of Core.
/// </summary>
public sealed class SmallRaidTests
{
    private static ContentCatalog Data => SimTestData.Real;

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void TheThresholdIsTenFightersWithoutEngines()
    {
        Assert.Equal(10, Data.Battle.SmallRaidMaxFighters);
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        RaidTestWorld.EndGrace(sim);
        PartyRecord party = RaidTestWorld.ForceRaid(sim, 60);
        DefId warrior = RaidTestWorld.Id("orc_warrior");
        DefId ram = RaidTestWorld.Id("orc_ram");

        Assert.Equal(BattleScale.Small, BattleRules.ScaleOf(Data, party with { Composition = [new PartyUnitCount(warrior, 10)], InitialCount = 0 }));
        Assert.Equal(BattleScale.Full, BattleRules.ScaleOf(Data, party with { Composition = [new PartyUnitCount(warrior, 11)], InitialCount = 0 }));
        Assert.Equal(BattleScale.Full, BattleRules.ScaleOf(Data, party with { Composition = [new PartyUnitCount(warrior, 2), new PartyUnitCount(ram, 1)], InitialCount = 0 }));

        // The fighters that entered count once the raid is on the map; none set yet, the composition's.
        Assert.Equal(BattleScale.Full, BattleRules.ScaleOf(Data, party with { Composition = [new PartyUnitCount(warrior, 3)], InitialCount = 12 }));

        // No threshold in the data: every raid is a full battle.
        Assert.Equal(BattleScale.Full, BattleRules.ScaleOf(SimTestData.NoSmallRaid, party with { Composition = [new PartyUnitCount(warrior, 2)], InitialCount = 0 }));
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Req", "FR-UI")]
    public void ASmallRaidKeepsTheCityOpenAndBooksItsResultLikeAFullOne()
    {
        (Simulation sim, _, PartyRecord party, BattleTheatre theatre) = DefenceAtWarning(villagers: 3, guards: 2);
        GameWorld world = sim.World!;
        Assert.True(RaidParty.CountOf(party.Composition) <= Data.Battle.SmallRaidMaxFighters);
        Assert.Equal(BattleScale.Small, theatre.Scale);
        Assert.True(BattleModeRules.IsSmall(theatre));
        Assert.Same(theatre, BattleModeRules.Expandable(world, BattleSetup.None));
        Assert.Null(BattleModeRules.Expandable(world, theatre.Id)); // expanded already

        // The deployment and the fight open nothing: the windows stay, the guards go to their posts by themselves.
        StepUntil(sim, () => theatre.Phase == BattlePhase.Fight, 6_000);
        Assert.False(BattleModeRules.Opens(theatre));
        Assert.Null(BattleModeRules.Shown(world));
        Assert.True(BattleModeRules.Opens(theatre, theatre.Id));
        Assert.Same(theatre, BattleModeRules.Shown(world, expanded: theatre.Id));

        // The end is booked as ever: the result, the last raid.
        StepUntil(sim, () => BattleModeRules.Ended(world, theatre), 20_000);
        BattleResult result = Assert.IsType<BattleResult>(BattleRules.ResultOf(sim, theatre));
        Assert.NotNull(world.Factions.LastRaid);
        (string outcome, int ours, int theirs, int fled, int loads) = BattleModeRules.SmallSummary(theatre, result);
        Assert.Equal("ui.battle.outcome." + BattleNames.Outcomes[(int)result.Outcome], outcome);
        Assert.Equal(result.Fallen.Count, ours + theirs);
        Assert.Equal((theatre.Party.Survivors, result.Loot.Count), (fled, loads));
        Assert.Null(BattleModeRules.Expandable(world, BattleSetup.None));
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void ExpandingASmallRaidIsAGameSwitchThatChangesNothingInCore()
    {
        (Simulation shown, _, _, BattleTheatre theatre) = DefenceAtWarning(villagers: 3, guards: 2);
        (Simulation quiet, _, _, _) = DefenceAtWarning(villagers: 3, guards: 2);
        Assert.Equal(quiet.ComputeHashes().Combined, shown.ComputeHashes().Combined);

        // The game asks the rules what to show every frame with the theatre expanded; Core never hears of it.
        for (int i = 0; i < 3_000; i++)
        {
            _ = BattleModeRules.Shown(shown.World!, expanded: theatre.Id);
            _ = BattleModeRules.Expandable(shown.World!, theatre.Id);
            Step(shown);
            Step(quiet);
        }

        Assert.Equal(quiet.ComputeHashes().Combined, shown.ComputeHashes().Combined);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void ASaveInTheMiddleOfASmallRaidKeepsItsScaleTickForTick()
    {
        (Simulation sim, _, _, BattleTheatre theatre) = DefenceAtWarning(villagers: 3, guards: 2);
        StepUntil(sim, () => theatre.Phase == BattlePhase.Fight, 6_000);

        Simulation copy = SaveAndLoad(sim);
        Assert.Equal(BattleScale.Small, Theatre(copy).Scale);
        for (int i = 0; i < 500; i++)
        {
            Step(sim);
            Step(copy);
        }

        Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
    }

    // Review of 12.12.2026: Opens and Shown for a small raid in each phase, expanded or not, «dismissed» (an assault's) changing nothing for a defence, and
    // a full raid that opens the mode from its deployment by itself.
    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Req", "FR-UI")]
    public void TheModeOpensForAFullRaidFromItsDeploymentAndForASmallOneOnlyExpanded()
    {
        (Simulation sim, _, _, BattleTheatre small) = DefenceAtWarning(villagers: 3, guards: 2);
        GameWorld world = sim.World!;
        foreach (BattlePhase phase in new[] { BattlePhase.Threat, BattlePhase.Deploy, BattlePhase.Fight })
        {
            StepUntil(sim, () => small.Phase == phase, 6_000);
            bool open = phase != BattlePhase.Threat;
            Assert.False(BattleModeRules.Opens(small));
            Assert.Equal(open, BattleModeRules.Opens(small, small.Id));
            Assert.False(BattleModeRules.Opens(small, small.Id + 1)); // another theatre's expansion
            Assert.Null(BattleModeRules.Shown(world));
            Assert.Null(BattleModeRules.Shown(world, dismissed: small.Id));
            Assert.Equal(open ? small : null, BattleModeRules.Shown(world, expanded: small.Id));
            Assert.Equal(open ? small : null, BattleModeRules.Shown(world, dismissed: small.Id, expanded: small.Id));
        }

        // A full raid (no threshold in the data): the threat is the city's, the deployment opens the mode, no expansion asked or needed.
        (Simulation full, _) = RaidTestWorld.NewTown(villagers: 3, guards: 2, content: SimTestData.NoSmallRaid);
        RaidTestWorld.EndGrace(full);
        PartyRecord party = RaidTestWorld.ForceRaid(full, 60);
        StepTo(full, party.WarnTick);
        BattleTheatre big = Theatre(full);
        Assert.Equal((BattleScale.Full, BattlePhase.Threat), (big.Scale, big.Phase));
        Assert.False(BattleModeRules.Opens(big));
        Assert.Null(BattleModeRules.Shown(full.World!));
        Assert.Null(BattleModeRules.Expandable(full.World!, BattleSetup.None));
        full.Enqueue(new PrepareBattleCommand());
        Step(full);
        Assert.Equal(BattlePhase.Deploy, big.Phase);
        Assert.True(BattleModeRules.Opens(big));
        Assert.Same(big, BattleModeRules.Shown(full.World!));
        Assert.Same(big, BattleModeRules.Shown(full.World!, dismissed: big.Id, expanded: BattleSetup.None));
    }

    // The raid block's button (RaidButtonRules, what RaidBattleButton.Refresh and Press show and send): «К бою» on a small raid until expanded, with
    // «К обороне» in its threat; «К обороне» only in the threat of a full one; nothing once the raid is over.
    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheButtonIsToBattleOnASmallRaidAndToDefenceOnAFullOne()
    {
        (Simulation sim, _, _, BattleTheatre small) = DefenceAtWarning(villagers: 3, guards: 2);
        GameWorld world = sim.World!;
        Assert.Equal(BattlePhase.Threat, small.Phase);
        Assert.Equal(new RaidButtonView(true, RaidButtonRules.ExpandKey, "ui.battle.expand_tooltip"), RaidButtonRules.ViewOf(sim, BattleSetup.None));
        Assert.Equal(new RaidButtonPress(small.Id, true), RaidButtonRules.Press(sim, BattleSetup.None));
        Assert.False(RaidButtonRules.ViewOf(sim, small.Id).Visible);
        Assert.Equal(new RaidButtonPress(BattleSetup.None, true), RaidButtonRules.Press(sim, small.Id)); // expanded already: «К обороне» only

        StepUntil(sim, () => small.Phase == BattlePhase.Fight, 6_000);
        Assert.True(RaidButtonRules.ViewOf(sim, BattleSetup.None).Visible);
        Assert.Equal(new RaidButtonPress(small.Id, false), RaidButtonRules.Press(sim, BattleSetup.None));
        StepUntil(sim, () => BattleModeRules.Ended(world, small), 20_000);
        Assert.Equal(new RaidButtonView(false, RaidButtonRules.PrepareKey, "ui.battle.prepare_tooltip"), RaidButtonRules.ViewOf(sim, BattleSetup.None));
        Assert.Equal(new RaidButtonPress(BattleSetup.None, false), RaidButtonRules.Press(sim, BattleSetup.None));

        (Simulation full, _) = RaidTestWorld.NewTown(villagers: 3, guards: 2, content: SimTestData.NoSmallRaid);
        RaidTestWorld.EndGrace(full);
        PartyRecord party = RaidTestWorld.ForceRaid(full, 60);
        Assert.False(RaidButtonRules.ViewOf(full, BattleSetup.None).Visible); // no warning yet
        StepTo(full, party.WarnTick);
        Assert.Equal(new RaidButtonView(true, RaidButtonRules.PrepareKey, "ui.battle.prepare_tooltip"), RaidButtonRules.ViewOf(full, BattleSetup.None));
        Assert.Equal(new RaidButtonPress(BattleSetup.None, true), RaidButtonRules.Press(full, BattleSetup.None));
        full.Enqueue(new PrepareBattleCommand());
        Step(full);
        Assert.False(RaidButtonRules.ViewOf(full, BattleSetup.None).Visible);
        Assert.Equal(new RaidButtonPress(BattleSetup.None, false), RaidButtonRules.Press(full, BattleSetup.None));
    }

    // Review of 12.12.2026: «К бою» lived in GameRoot by the simulation's reference, so a load closed the mode of an expanded raid. Now the switch names
    // the theatre by the seed, its id and its opening tick: expanded, saved, loaded — the loaded raid is expanded and shown; a game without it, a full
    // raid or the next raid never are.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-UI")]
    public void AnExpandedSmallRaidStaysExpandedAfterASaveAndLoad()
    {
        (Simulation sim, _, _, BattleTheatre theatre) = DefenceAtWarning(villagers: 3, guards: 2);
        var expansion = new SmallRaidExpansion();
        Assert.Equal(BattleSetup.None, expansion.Of(sim));
        Assert.False(expansion.Expand(sim, theatre.Id + 1));
        Assert.True(expansion.Expand(sim, theatre.Id));
        Assert.Equal(theatre.Id, expansion.Of(sim));
        StepUntil(sim, () => theatre.Phase == BattlePhase.Fight, 6_000);
        Assert.Same(theatre, BattleModeRules.Shown(sim.World!, expanded: expansion.Of(sim)));

        Simulation copy = SaveAndLoad(sim);
        BattleTheatre loaded = Theatre(copy);
        Assert.NotSame(theatre, loaded);
        Assert.Equal(theatre.Id, expansion.Of(copy));
        Assert.Same(loaded, BattleModeRules.Shown(copy.World!, expanded: expansion.Of(copy)));
        Assert.False(RaidButtonRules.ViewOf(copy, expansion.Of(copy)).Visible); // «К бою» is not offered again

        // A game without that raid is not expanded, and asking about it forgets nothing.
        (Simulation other, _) = RaidTestWorld.NewTown(villagers: 3);
        Assert.Equal(BattleSetup.None, expansion.Of(other));
        Assert.Equal(theatre.Id, expansion.Of(copy));

        // The raid over, nothing is expanded; the next raid is small and not expanded.
        StepUntil(copy, () => BattleModeRules.Ended(copy.World!, loaded), 20_000);
        Assert.Equal(BattleSetup.None, expansion.Of(copy));
        copy.Enqueue(new DevTestRaidCommand(3, "auto", Ram: false));
        Step(copy);
        StepUntil(copy, () => BattleRules.CityTheatre(copy.World!) is not null, 2_000);
        BattleTheatre second = Assert.IsType<BattleTheatre>(BattleRules.CityTheatre(copy.World!));
        Assert.True(BattleModeRules.IsSmall(second));
        Assert.NotEqual(theatre.Id, second.Id);
        Assert.Equal(BattleSetup.None, expansion.Of(copy));
        Assert.True(RaidButtonRules.ViewOf(copy, expansion.Of(copy)).Visible);

        // A full raid cannot be expanded; Clear forgets every expansion.
        (Simulation full, _) = RaidTestWorld.NewTown(villagers: 3, guards: 2, content: SimTestData.NoSmallRaid);
        RaidTestWorld.EndGrace(full);
        StepTo(full, RaidTestWorld.ForceRaid(full, 60).WarnTick);
        Assert.False(expansion.Expand(full, Theatre(full).Id));
        Assert.True(expansion.Expand(copy, second.Id));
        expansion.Clear();
        Assert.Equal(BattleSetup.None, expansion.Of(copy));
    }

    // WatchSmallRaid of GameRoot (SmallRaidWatch): the small raid the mode does not show is told once at its end; one the mode shows is not; a new
    // simulation starts afresh.
    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheWatchTellsTheEndOfASmallRaidTheModeDidNotShow()
    {
        (Simulation sim, _, _, BattleTheatre theatre) = DefenceAtWarning(villagers: 3, guards: 2);
        var watch = new SmallRaidWatch();
        Assert.Null(watch.Step(sim, shown: null));
        Assert.Same(theatre, watch.Watched);

        (BattleTheatre Theatre, BattleResult Result)? told = null;
        for (int i = 0; i < 20_000 && told is null; i++)
        {
            Step(sim);
            told = watch.Step(sim, shown: null);
        }

        Assert.NotNull(told);
        Assert.Same(theatre, told.Value.Theatre);
        Assert.Equal(BattleRules.ResultOf(sim, theatre)?.Outcome, told.Value.Result.Outcome);
        Assert.Null(watch.Watched);
        Assert.Null(watch.Step(sim, shown: null)); // told once

        // Shown by the mode (expanded): the watch lets it go and the mode's card tells its end.
        (Simulation shownSim, _, _, BattleTheatre shown) = DefenceAtWarning(villagers: 3, guards: 2);
        Assert.Null(watch.Step(shownSim, shown: null));
        Assert.Same(shown, watch.Watched);
        Assert.Null(watch.Step(shownSim, shown));
        Assert.Null(watch.Watched);
        StepUntil(shownSim, () => BattleModeRules.Ended(shownSim.World!, shown), 20_000);
        Assert.Null(watch.Step(shownSim, shown));

        // A full raid is never watched.
        (Simulation full, _) = RaidTestWorld.NewTown(villagers: 3, guards: 2, content: SimTestData.NoSmallRaid);
        RaidTestWorld.EndGrace(full);
        StepTo(full, RaidTestWorld.ForceRaid(full, 60).WarnTick);
        Assert.Null(watch.Step(full, shown: null));
        Assert.Null(watch.Watched);
    }

    // Two theatres at once (03 §17.2) with a small raid: the storm stays shown, the small defence is watched and offers «К бою»; expanded, the defence
    // is shown with the storm as the second theatre, and the watch lets it go. A travel cannot start while the campaign is on (step 4 wave 4.9: no
    // guard of a travel in the battle mode).
    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Req", "FR-UI")]
    public void TwoTheatresWithASmallRaidKeepTheStormShownUntilToBattle()
    {
        (Simulation sim, _, SettlementRecord camp, _) = CampaignTestWorld.NewGame(guards: 6);
        GameWorld world = sim.World!;
        CampaignTestWorld.Start(sim, camp.Id);
        CampaignTestWorld.StepUntil(sim, CampaignPhase.Camp, 10_000);
        BattleTheatre assault = Assert.IsType<BattleTheatre>(BattleModeRules.Shown(world));
        Assert.Equal(Core.Travel.TravelRefusal.OwnRaid, Core.Travel.TravelRules.Plan(sim, camp.X, camp.Y, []).Refusal);

        sim.Enqueue(new DevTestRaidCommand(4, "auto", Ram: false));
        Step(sim);
        StepUntil(sim, () => BattleRules.CityTheatre(world) is { Phase: not BattlePhase.Threat }, 6_000);
        BattleTheatre defence = Assert.IsType<BattleTheatre>(BattleRules.CityTheatre(world));
        Assert.True(BattleModeRules.IsSmall(defence));

        var expansion = new SmallRaidExpansion();
        var watch = new SmallRaidWatch();
        Assert.Same(assault, BattleModeRules.Shown(world, expanded: expansion.Of(sim)));
        Assert.Null(watch.Step(sim, assault));
        Assert.Same(defence, watch.Watched);
        Assert.True(RaidButtonRules.ViewOf(sim, expansion.Of(sim)).Visible);
        Assert.Same(defence, BattleModeRules.Expandable(world, expansion.Of(sim)));

        RaidButtonPress press = RaidButtonRules.Press(sim, expansion.Of(sim));
        Assert.Equal(new RaidButtonPress(defence.Id, false), press);
        Assert.True(expansion.Expand(sim, press.Expand));
        BattleTheatre shown = Assert.IsType<BattleTheatre>(BattleModeRules.Shown(world, dismissed: assault.Id, expanded: expansion.Of(sim)));
        Assert.Same(defence, shown);
        Assert.Same(assault, BattleModeRules.Other(world, shown));
        Assert.False(RaidButtonRules.ViewOf(sim, expansion.Of(sim)).Visible);
        Assert.Null(watch.Step(sim, shown));
        Assert.Null(watch.Watched);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void TheSaveRefusesAScaleThatIsNotAnotherBattlesOrNotKnown()
    {
        (Simulation sim, _, _, _) = DefenceAtWarning(villagers: 3, guards: 2);
        BattleTheatresDto dto = Assert.IsType<BattleTheatresDto>(sim.World!.Combat.Battles.Write(sim.Content));
        BattleTheatreDto written = Assert.Single(dto.Theatres);
        Assert.Equal("small", written.Scale);

        foreach (string wrong in new[] { "full", "huge" })
        {
            (Simulation fresh, _) = RaidTestWorld.NewTown(villagers: 3);
            Assert.NotNull(BattleTheatreState.Read(fresh, dto with { Theatres = [written with { Scale = wrong }] }));
        }

        // A full battle writes none, and none reads as full.
        (Simulation full, _) = RaidTestWorld.NewTown(villagers: 3, content: SimTestData.NoSmallRaid);
        RaidTestWorld.EndGrace(full);
        PartyRecord party = RaidTestWorld.ForceRaid(full, 60);
        StepTo(full, party.WarnTick);
        Assert.Null(Assert.Single(Assert.IsType<BattleTheatresDto>(full.World!.Combat.Battles.Write(full.Content)).Theatres).Scale);
        Assert.Equal(BattleScale.Full, Theatre(full).Scale);
    }
}
