using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Raids;
using Core.Save;
using Core.Siege;
using Core.Siege.Engines;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.War.PlayerRaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The hall of trophies (concept rework step 4, wave 4.18, A3-30, <see cref="WarTrophyRules"/>): a camp's banner the first time it falls
/// (+5 % start morale each, at most +30 %), a stronghold chief's banner (+1 level of the chief), the engines taken over wait in the arsenal for
/// a free build, a master's technology shortens the siege's mine by half; the save keeps it all and refuses a strange one.
/// </summary>
public sealed class TrophyTests
{
    private static WarTrophiesDef Rules => SimTestData.Real.WarTrophies!;

    [Fact]
    [Trait("Req", "A3-30")]
    public void TheDataHasThePlansNumbersAndIsChecked()
    {
        Assert.Equal((50, 300, 1, true), (Rules.CampBannerMoralePermille, Rules.CampBannerMoraleMaxPermille, Rules.ChiefBannerLevels, Rules.FreeEngines));
        Assert.Equal(["orc_warrior", "orc_archer", "wolf_rider"], Rules.Apprentice.Units);
        Assert.Equal(("mine_shoring", 500), (Rules.Apprentice.Techs.Single().Id, Rules.Apprentice.Techs.Single().MineDaysPermille));
        Assert.Null(Rules.Tech("fire_arrows")); // only with wave 4.27
        Assert.Empty(Rules.CheckConsistency());
        Assert.NotEmpty((Rules with { CampBannerMoraleMaxPermille = 10 }).CheckConsistency());
        Assert.NotEmpty((Rules with { Apprentice = Rules.Apprentice with { Techs = [.. Rules.Apprentice.Techs, Rules.Apprentice.Techs[0]] } }).CheckConsistency());
    }

    [Fact]
    [Trait("Req", "A3-30")]
    public void APlunderedCampHangsItsBannerOnceAndTheBannersRaiseTheStartMoraleUpToTheirTop()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        Assert.Equal(0, WarTrophyRules.MoralePermille(sim));
        Materialize(sim, camp, distance: 11);
        KillGarrison(sim, camp.Id);
        Followers(sim, 1);
        Aim(sim, camp.Id, "plunder");
        int ticks = SettlementMaterializer.TemplateOf(sim.Content, camp)!.PlunderTicks;
        CombatTestWorld.StepUntil(sim, () => world.FactionEvents.Any(e => e.Kind == FactionEventKind.SettlementPlundered), ticks + 60);

        Assert.Equal([camp.Id], world.Chief.CampBanners);
        ChiefEvent banner = Assert.Single(world.ChiefEvents, e => e.Kind == ChiefEventKind.TrophyTaken);
        Assert.Equal((WarTrophyRules.CampBanner, 1), (banner.Name, banner.Amount));
        Assert.Equal(Rules.CampBannerMoralePermille, WarTrophyRules.MoralePermille(sim));
        Assert.Equal(525, Veterans.Morale(sim, 0, 500, FactionIds.Player, bannerLost: false)); // +5 % of the start morale
        Assert.Equal(Veterans.Morale(sim, 0, 500), Veterans.Morale(sim, 0, 500, camp.Faction, bannerLost: false)); // the player's regiments only

        // The same camp again hangs nothing; a stand hangs nothing; seven camps give the top, not more.
        WarTrophyRules.OnCampFell(sim, world, Record(sim, camp.Id));
        Assert.Single(world.Chief.CampBanners);
        world.Chief.CampBannerList.AddRange([901, 902, 903, 904, 905, 906]);
        Assert.Equal(Rules.CampBannerMoraleMaxPermille, WarTrophyRules.MoralePermille(sim));
    }

    [Fact]
    [Trait("Req", "A3-30")]
    public void AChiefsBannerRaisesTheChiefALevelWithItsTalent()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        int level = ChiefRules.Level(sim);
        int next = ChiefRules.FameForNext(sim);
        WarTrophyRules.OnChiefBanner(sim, world, camp.Id);
        Assert.Equal((1, level + 1), (world.Chief.ChiefBanners, ChiefRules.Level(sim)));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.LevelUp && e.Amount == level + 1);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.TrophyTaken && e.Name == WarTrophyRules.ChiefBanner);
        Assert.Equal(next, ChiefRules.FameForNext(sim)); // the fame for the next level stays the fame's

        // Never above the top.
        world.Chief.ChiefBanners = 99;
        Assert.Equal(sim.Content.Chief.LevelFame.Count, ChiefRules.Level(sim));
        Assert.Equal(-1, ChiefRules.FameForNext(sim));
    }

    [Fact]
    [Trait("Req", "A3-30")]
    public void AnEngineTakenOverWaitsInTheArsenalAndItsNextBuildIsFreeAndAtOnce()
    {
        Simulation sim = SiegeTestWorld.NewSiege(Jobs.JobTestWorld.Quiet);
        GameWorld world = sim.World!;
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 8, 8);
        EntityId workshop = SiegeTestWorld.Fort(sim, "siege_workshop", x + 2, y + 2);
        foreach (string item in new[] { "lumber", "ingot", "stone" })
        {
            Buildings.BlueprintTests.TakeAll(sim, item);
        }

        Assert.Equal(SiegeWorks.NoMaterials, SiegeWorks.WhyNotBuild(sim, workshop, "siege_mantlet"));
        Assert.True(sim.Content.TryGetId("siege_mantlet", out DefId mantlet));
        WarTrophyRules.OnEngineTaken(sim, world, mantlet);
        Assert.Equal(1, WarTrophyRules.FreeEngines(sim, mantlet));
        Assert.Null(SiegeWorks.WhyNotBuild(sim, workshop, "siege_mantlet"));

        sim.Enqueue(new BuildEngineCommand(workshop, "siege_mantlet"));
        CombatTestWorld.StepUntil(sim, () => world.CombatEvents.Any(e => e.Kind == CombatEventKind.EngineBuilt && e.Name == "siege_mantlet"), 3);
        Assert.Equal(1, SiegeWorks.CountEngines(sim, mantlet));
        Assert.Equal(0, WarTrophyRules.FreeEngines(sim, mantlet));
        Assert.Empty(world.Chief.FreeEngines);
        Assert.Equal(SiegeWorks.NoMaterials, SiegeWorks.WhyNotBuild(sim, workshop, "siege_mantlet")); // the next is paid again
    }

    [Fact]
    [Trait("Req", "A3-30")]
    [Trait("Req", "FR-WAR-10")]
    public void ARamTakenInAPlunderedCampGoesIntoTheArsenal()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        camp = Materialize(sim, camp, 16);
        (int rx, int ry) = CombatTestWorld.PassableNear(sim, camp.X + 2, camp.Y + 2);
        CombatTestWorld.Spawn(sim, "orc_ram", camp.Faction, rx, ry);
        Assert.Equal(1, EngineTrophies.TakeFrom(sim, world, camp));
        Assert.True(sim.Content.TryGetId("orc_ram", out DefId ram));
        Assert.Equal([ram], world.Chief.FreeEngines);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.TrophyTaken && e.Name == WarTrophyRules.Engine && e.Reason == "orc_ram");
    }

    [Fact]
    [Trait("Req", "A3-30")]
    public void TheMastersShoringHalvesTheMine()
    {
        (Simulation sim, _, _) = NewGame();
        GameWorld world = sim.World!;
        Assert.Equal(4, WarTrophyRules.MineDays(sim, 4));
        Assert.False(WarTrophyRules.Knows(sim, "mine_shoring"));
        WarTrophyRules.Learn(sim, world, WarTrophyRules.NextTech(sim)!, "orc_warrior");
        Assert.True(WarTrophyRules.Knows(sim, "mine_shoring"));
        Assert.Null(WarTrophyRules.NextTech(sim));
        Assert.Equal((2, 2, 1), (WarTrophyRules.MineDays(sim, 4), WarTrophyRules.MineDays(sim, 3), WarTrophyRules.MineDays(sim, 1)));
    }

    [Fact]
    [Trait("Req", "A3-30")]
    [Trait("Req", "FR-SAVE-04")]
    public void TheTrophiesGoThroughTheSaveAndAStrangeOneIsRefused()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        var plain = sim.ComputeHashes();
        Assert.False(world.Chief.HasTrophies);
        Assert.Null(world.Chief.Snapshot().Trophies);

        WarTrophyRules.OnCampFell(sim, world, Record(sim, camp.Id));
        world.Chief.ChiefBanners = 1;
        Assert.True(sim.Content.TryGetId("orc_ram", out DefId ram));
        world.Chief.FreeEngineList.Add(ram);
        world.Chief.TechList.Add("mine_shoring");
        Assert.NotNull(plain.FindFirstMismatch(sim.ComputeHashes()));

        SaveLoadResult loaded = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation twin = loaded.Simulation!;
        Assert.Equal(world.Chief.Snapshot().Trophies, twin.World!.Chief.Snapshot().Trophies, new TrophyComparer());
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(twin.ComputeHashes()));
        sim.Step(100);
        twin.Step(100);
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(twin.ComputeHashes()));

        // A technology the data does not teach, a camp twice or a non-engine in the arsenal are refused.
        world.Chief.TechList.Add("fire_arrows");
        Assert.False(SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Succeeded);
        world.Chief.TechList.RemoveAt(1);
        world.Chief.CampBannerList.Add(camp.Id);
        Assert.False(SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Succeeded);
        world.Chief.CampBannerList.RemoveAt(1);
        Assert.True(sim.Content.TryGetId("orc_warrior", out DefId warrior));
        world.Chief.FreeEngineList.Add(warrior);
        Assert.False(SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Succeeded);
    }

    private sealed class TrophyComparer : IEqualityComparer<WarTrophies?>
    {
        public bool Equals(WarTrophies? x, WarTrophies? y) =>
            x is not null && y is not null && x.CampBanners.SequenceEqual(y.CampBanners) && x.ChiefBanners == y.ChiefBanners
            && x.FreeEngines.SequenceEqual(y.FreeEngines) && x.Techs.SequenceEqual(y.Techs);

        public int GetHashCode(WarTrophies? obj) => 0;
    }
}
