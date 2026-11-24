using Core.Buildings;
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
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.Buildings;

/// <summary>
/// The charters of the town hall (wave 4b, Г2, ADR 0037; 05_progression §2.3, §9 п. 4): one of a pair, chosen once the settlement is a
/// town; the first is free and acts at once, a change costs gold, stops the old effects at once and starts the new ones after the delay;
/// «Крепкие стены» strengthens the player's walls and towers, frees the cauldron, halves the ballista's fitting and steadies the garrison
/// behind its wall; «Вольные дружины» carries more supplies, marches faster and lets the intel age slower; the v25 tail block.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class CharterTests
{
    private const string Sturdy = "sturdy_walls";
    private const string Free = "free_companies";

    private static CharterBalanceDef Charters => SimTestData.Real.Charters;

    [Fact]
    [Trait("Req", "FR-PROG-01")]
    public void TheTownHallOffersOnePairOfChartersWithThePlannedNumbers()
    {
        Assert.Equal(("town", true, 300, 7), (Charters.Era, Charters.FirstFree, Charters.SwitchGold, Charters.DelayDays));
        Assert.Equal([Sturdy, Free], Charters.Charters.Select(c => c.Id));
        Assert.Equal((200, 200, 1, 500, 50), (Charters.EffectOf(Sturdy, CharterEffects.WallHpPermille), Charters.EffectOf(Sturdy, CharterEffects.TowerHpPermille),
            Charters.EffectOf(Sturdy, CharterEffects.CauldronFree), Charters.EffectOf(Sturdy, CharterEffects.BallistaFitTicksPermille),
            Charters.EffectOf(Sturdy, CharterEffects.GarrisonMoraleStart)));
        Assert.Equal((2, 200, 500), (Charters.EffectOf(Free, CharterEffects.MarchSupplyDays), Charters.EffectOf(Free, CharterEffects.MarchSpeedPermille),
            Charters.EffectOf(Free, CharterEffects.IntelAgePermille)));
        Assert.Equal(0, Charters.EffectOf(Free, CharterEffects.WallHpPermille)); // each charter has a situation it is worse in
        Assert.Equal(0, Charters.EffectOf("crown", CharterEffects.WallHpPermille));
        Assert.NotEmpty((Charters with { Charters = [Charters.Charters[0]] }).CheckConsistency());
    }

    [Fact]
    [Trait("Req", "FR-PROG-01")]
    public void TheFirstCharterIsFreeOnceTheSettlementIsATownAndActsAtOnce()
    {
        (Simulation sim, _) = Jobs.JobTestWorld.NewSettlement(SimTestData.Real);
        GameWorld world = sim.World!;
        world.Treasury = 50;
        Assert.Equal(CharterRules.EraTooLow, CharterRules.WhyNot(sim, Sturdy)); // a camp: the town hall II is not there yet
        Assert.Equal(CharterRules.Unknown, CharterRules.WhyNot(sim, "crown"));
        sim.Enqueue(new ChooseCharterCommand(Sturdy));
        sim.Step();
        Assert.True(world.Charter.IsDefault);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.Refused && e.Name == ChooseCharterCommand.KindName && e.Reason == CharterRules.EraTooLow);

        world.ReachedEra = Town(sim);
        Assert.Equal(0, CharterRules.PriceNow(sim));
        Assert.Null(CharterRules.WhyNot(sim, Sturdy));
        sim.Enqueue(new ChooseCharterCommand(Sturdy));
        sim.Step();
        Assert.Equal(Sturdy, CharterRules.Chosen(sim)!.Id);
        Assert.True(CharterRules.InForce(sim));
        Assert.Equal(sim.Tick, world.Charter.ActiveFromTick);
        Assert.Equal(50, world.Treasury);
        Assert.Equal(200, CharterRules.Effect(sim, CharterEffects.WallHpPermille));
        Assert.Equal(0, CharterRules.Effect(sim, CharterEffects.MarchSupplyDays));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.CharterChosen && e.Name == Sturdy && e.Reason == "now" && e.Amount == 0);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.CharterInForce && e.Name == Sturdy);
        Assert.Equal(CharterRules.Same, CharterRules.WhyNot(sim, Sturdy));
        Assert.Equal(Charters.SwitchGold, CharterRules.PriceNow(sim));
        Assert.Equal(CharterRules.NoGold, CharterRules.WhyNot(sim, Free));
    }

    // Critic В1: «take the strong walls, build, switch» pays nothing — the old effects go at once, the new ones come a week later.
    [Fact]
    [Trait("Req", "FR-PROG-01")]
    public void AChangeCostsGoldStopsTheOldEffectsAtOnceAndStartsTheNewAfterTheDelay()
    {
        (Simulation sim, _) = Jobs.JobTestWorld.NewSettlement(SimTestData.Real);
        GameWorld world = sim.World!;
        world.ReachedEra = Town(sim);
        sim.Enqueue(new ChooseCharterCommand(Sturdy));
        sim.Step();
        world.Treasury = Charters.SwitchGold + 7;

        sim.Enqueue(new ChooseCharterCommand(Free));
        sim.Step();
        long from = sim.Tick + ((long)Charters.DelayDays * sim.Calendar.TicksPerDay);
        Assert.Equal((Free, from), (world.Charter.Charter, world.Charter.ActiveFromTick));
        Assert.Equal(7, world.Treasury);
        Assert.False(CharterRules.InForce(sim));
        Assert.Equal((0, 0), (CharterRules.Effect(sim, CharterEffects.WallHpPermille), CharterRules.Effect(sim, CharterEffects.MarchSupplyDays)));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.CharterChosen && e.Name == Free && e.Reason == "later" && e.Amount == Charters.SwitchGold);

        Residents.ResidentTestWorld.StepTo(sim, from - 1);
        Assert.Equal(0, CharterRules.Effect(sim, CharterEffects.MarchSupplyDays));
        Assert.DoesNotContain(world.ChiefEvents, e => e.Kind == ChiefEventKind.CharterInForce && e.Name == Free);
        sim.Step();
        Assert.Equal(2, CharterRules.Effect(sim, CharterEffects.MarchSupplyDays));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.CharterInForce && e.Name == Free && e.Tick == from);
    }

    [Fact]
    [Trait("Req", "FR-PROG-01")]
    [Trait("Req", "FR-WAR-12")]
    public void SturdyWallsStrengthenThePlayersWallsAndTowersFreeTheCauldronAndHalveTheBallistasFitting()
    {
        Simulation sim = NewSiege(Jobs.JobTestWorld.Quiet);
        GameWorld world = sim.World!;
        world.ReachedEra = Town(sim);
        (int x, int y) = FlatArea(sim, 6, 4, level: false);
        EntityId wall = Fort(sim, "wall", x + 1, y + 1, level: 2);
        EntityId tower = Fort(sim, "tower", x + 3, y + 1, level: 2);
        int wallHp = world.Durabilities.Get(wall).Hp;
        int towerHp = world.Durabilities.Get(tower).Hp;
        Assert.Equal(wallHp, Fortifications.MaxHp(sim, wall));
        OilDef oil = sim.Content.Siege.Oil!;
        BallistaFitDef fit = sim.Content.Siege.BallistaFit!;
        Assert.Equal(oil.FitCost, SiegeWorks.CauldronCost(sim, oil));
        Assert.Equal(fit.FitTicks, BallistaFits.FitTicks(sim, fit));

        // A damaged tower gains the added health too; nothing rises above the new full health.
        world.Durabilities.Get(tower) = world.Durabilities.Get(tower) with { Hp = towerHp - 10 };
        sim.Enqueue(new ChooseCharterCommand(Sturdy));
        sim.Step();
        Assert.Equal(Plus20(wallHp), world.Durabilities.Get(wall).Hp);
        Assert.Equal(Plus20(towerHp) - 10, world.Durabilities.Get(tower).Hp);
        Assert.Equal(Plus20(wallHp), Fortifications.MaxHp(sim, wall));
        Assert.Empty(SiegeWorks.CauldronCost(sim, oil));
        Assert.Equal(fit.FitTicks / 2, BallistaFits.FitTicks(sim, fit));

        // A wall finished under the charter starts at its full health.
        EntityId later = Fort(sim, "wall", x + 2, y + 1, level: 2);
        Assert.Equal(Plus20(wallHp), world.Durabilities.Get(later).Hp);

        // A change takes the added health back at once.
        world.Treasury = Charters.SwitchGold;
        sim.Enqueue(new ChooseCharterCommand(Free));
        sim.Step();
        Assert.Equal(wallHp, world.Durabilities.Get(wall).Hp);
        Assert.Equal(towerHp, world.Durabilities.Get(tower).Hp);
        Assert.Equal(oil.FitCost, SiegeWorks.CauldronCost(sim, oil));
    }

    [Fact]
    [Trait("Req", "FR-PROG-01")]
    [Trait("Req", "FR-WAR-15")]
    public void SturdyWallsSteadiesThePlayersSquadThatFormsOnItsWall()
    {
        MoraleDef morale = SimTestData.Real.Combat.MoraleRules;
        Assert.Equal(morale.StartOf("unit_archer") + morale.WallStartBonus, StartOnWall(charter: false));
        Assert.Equal(morale.StartOf("unit_archer") + morale.WallStartBonus + 50, StartOnWall(charter: true));

        static int StartOnWall(bool charter)
        {
            Simulation sim = NewSiege(Jobs.JobTestWorld.Quiet);
            GameWorld world = sim.World!;
            world.ReachedEra = Town(sim);
            if (charter)
            {
                sim.Enqueue(new ChooseCharterCommand(Sturdy));
                sim.Step();
            }

            (int x, int y) = FlatArea(sim, 4, 3, level: false);
            Fort(sim, "wall", x + 1, y + 1);
            EntityId archer = Spawn(sim, "unit_archer", FactionIds.Player, x + 1, y + 1);
            Squads.Form(sim, world);
            return world.Combat.Squads.Single(s => s.Members.Contains(archer)).Morale;
        }
    }

    [Fact]
    [Trait("Req", "FR-PROG-01")]
    [Trait("Req", "FR-WAR-10")]
    public void FreeCompaniesCarryMoreSuppliesMarchFasterAndLetThePlayersIntelAgeSlower()
    {
        (Simulation sim, _) = Jobs.JobTestWorld.NewSettlement(SimTestData.Real);
        GameWorld world = sim.World!;
        world.ReachedEra = Town(sim);
        int perFighter = sim.Content.Campaign.FoodPerFighterPerDay;
        long day = sim.Calendar.TicksPerDay;
        var seen = new IntelRecord(FactionIds.Player, 1, sim.Tick - (4 * day), 100, 100, 0, 0, 0, 0, false, [], 0, sim.Tick);
        var theirs = seen with { Observer = (byte)(FactionIds.Player + 1) };
        Assert.Equal(3, CampaignRules.SupplyDays(sim));
        Assert.Equal(6L * perFighter * 3, CampaignRules.FoodNeed(sim, 6));
        Assert.Equal(1200, CampaignRules.MarchTicks(sim, 1200));
        (int low, int high) = Intel.GarrisonNow(sim, seen);
        Assert.Equal(Intel.GarrisonNow(sim, theirs), (low, high));

        sim.Enqueue(new ChooseCharterCommand(Free));
        sim.Step();
        Assert.Equal(5, CampaignRules.SupplyDays(sim));
        Assert.Equal(6L * perFighter * 5, CampaignRules.FoodNeed(sim, 6));
        Assert.Equal(1000, CampaignRules.MarchTicks(sim, 1200));
        Assert.Equal(1, CampaignRules.MarchTicks(sim, 1));
        (int freeLow, int freeHigh) = Intel.GarrisonNow(sim, seen);
        Assert.True(freeLow > low && freeHigh < high, $"the player's intel aged as fast: {freeLow}-{freeHigh} against {low}-{high}");
        Assert.Equal((low, high), Intel.GarrisonNow(sim, theirs)); // another faction's intel ages as before
    }

    // The v25 tail block (ADR 0007, 06_plan §1.7): written only once a charter was chosen, loaded alike, and a change waiting out its delay starts
    // in the same tick in both runs.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void TheCharterBlockIsSavedOnlyWhileUsedAndAChangeStartsTickForTickAfterALoad()
    {
        Simulation sim = NewSiege(Jobs.JobTestWorld.Quiet);
        GameWorld world = sim.World!;
        Assert.DoesNotContain("\"charter\"", Json(sim), StringComparison.Ordinal);
        world.ReachedEra = Town(sim);
        (int x, int y) = FlatArea(sim, 4, 3, level: false);
        EntityId wall = Fort(sim, "wall", x + 1, y + 1, level: 2);
        int wallHp = world.Durabilities.Get(wall).Hp;
        sim.Enqueue(new ChooseCharterCommand(Free));
        sim.Step();
        world.Treasury = Charters.SwitchGold;
        sim.Enqueue(new ChooseCharterCommand(Sturdy));
        sim.Step();
        Assert.Contains("\"charter\"", Json(sim), StringComparison.Ordinal);

        Simulation copy = War.SiegeWorksTests.RoundTrip(sim);
        Assert.Equal((world.Charter.Charter, world.Charter.ActiveFromTick), (copy.World!.Charter.Charter, copy.World.Charter.ActiveFromTick));
        Residents.ResidentTestWorld.StepTo(sim, world.Charter.ActiveFromTick - 5);
        Residents.ResidentTestWorld.StepTo(copy, world.Charter.ActiveFromTick - 5);
        for (int i = 0; i < 20; i++)
        {
            sim.Step();
            copy.Step();
            Assert.True(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()) is null, $"Tick {sim.Tick} differs after the load.");
        }

        Assert.Equal(Plus20(wallHp), copy.World.Durabilities.Get(wall).Hp);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void ABrokenCharterBlockIsRefused()
    {
        (Simulation sim, _) = Jobs.JobTestWorld.NewSettlement(SimTestData.Real);
        sim.World!.ReachedEra = Town(sim);
        sim.Enqueue(new ChooseCharterCommand(Sturdy));
        sim.Step();
        string json = Json(sim);
        Assert.Contains($"\"{Sturdy}\"", json, StringComparison.Ordinal);
        SaveLoadResult loaded = SaveGame.Read(System.Text.Encoding.UTF8.GetBytes(json.Replace($"\"{Sturdy}\"", "\"crown\"", StringComparison.Ordinal)), sim.Content);
        Assert.False(loaded.Succeeded);
        Assert.Equal(SaveErrorKind.InvalidState, loaded.Error!.Kind);
    }

    // The health with the charter's 200 ‰ on top.
    private static int Plus20(int hp) => hp + (hp * Charters.EffectOf(Sturdy, CharterEffects.WallHpPermille) / 1000);

    // The era «town» of the simulation's content (the town hall of the second level).
    private static DefId Town(Simulation sim) => Id(sim, "town");

    private static string Json(Simulation sim) => System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)));
}
