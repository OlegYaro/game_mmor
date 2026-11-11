using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Jobs;
using Core.Raids;
using Core.Save;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using Core.Tests.War;
using static Core.Tests.War.CampaignTestWorld;

namespace Core.Tests.Factions;

/// <summary>
/// The general's Core of iteration 2, wave 3b (stream 3b-2; 06_plan §2.6, 03_combat_design §4, §11, §16): the one power formula (Б19), the
/// intel without cheats both ways (Б10), the campaign's ceiling by era (Б18), the army falling back when broken, the muster's count and
/// «march without them» (Б9, Б12), the militia's price in work (Б11), the squad recruit (Б12) and the subjugation held or melting (Б20).
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class GeneralCoreTests
{
    private static ContentCatalog Real => SimTestData.Real;

    private static UnitDef Unit(string id) => Real.Get<UnitDef>(Id(Real, id));

    private static DefId Id(ContentCatalog content, string id) => content.TryGetId(id, out DefId found) ? found : throw new InvalidOperationException(id);

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void TheOnePowerFormulaGivesTheTableOfTheDesign()
    {
        // 03 §11.2: the orc warrior is the reference 30; a swordsman with sword I ≈ 31; an archer with bow I ≈ 16, doubled out of melee;
        // the wolf rider ≈ 39 (overpriced at 60 points); a ram has no field power.
        Assert.Equal(30, CampaignEstimate.UnitPower(Real, Unit("orc_warrior"), 0));
        Assert.InRange(CampaignEstimate.UnitPower(Real, Unit("unit_guard"), 1), 29, 33);
        Assert.InRange(CampaignEstimate.UnitPower(Real, Unit("unit_archer"), 1), 28, 36);
        Assert.InRange(CampaignEstimate.UnitPower(Real, Unit("wolf_rider"), 0), 36, 42);
        Assert.Equal(0, CampaignEstimate.UnitPower(Real, Unit("orc_ram"), 0));
        Assert.True(CampaignEstimate.UnitPower(Real, Unit("unit_guard"), 3) > CampaignEstimate.UnitPower(Real, Unit("unit_guard"), 0));

        // A squad's strength: Σ power × (500 + morale / 2) / 1000.
        Assert.Equal(60, CampaignEstimate.SquadPower([30, 30, 30, 30], 0));
        Assert.Equal(120, CampaignEstimate.SquadPower([30, 30, 30, 30], 1000));
        Assert.Equal(CampaignEstimate.SquadPower([31, 29], 600), CampaignEstimate.SquadPower([31, 29], 600));
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheCampaignCeilingFollowsTheEra()
    {
        (Simulation sim, _, _, List<EntityId> soldiers) = NewGame(guards: 30);
        Assert.Equal(1, Construction.CurrentEra(sim).Order);
        Assert.Equal(24, CampaignRules.FighterCap(sim));
        Assert.Equal(24, CampaignRules.DefaultFighters(sim).Count);
        Assert.Equal(24, CampaignRules.FightersFor(sim, new UnitSelection(soldiers)).Count);
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void ThePlayerCountsACampInSightAndTheRecordAgesByTheDay()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 2);
        GameWorld world = sim.World!;
        Assert.True(world.Factions.Intel.IsDefault);
        (int x, int y) = PlayerRaidTestWorld.InFront(sim, camp, 6);
        CombatTestWorld.Put(sim, world.HeroEntity, x, y);
        sim.Step(2);
        Assert.Equal(Core.Fog.FogState.Visible, world.Fog.GetState(camp.X, camp.Y));
        Intel.Tick(sim);

        Assert.True(world.Factions.Intel.TryGet(FactionIds.Player, camp.Id, out IntelRecord record));
        List<EntityId> garrison = PlayerRaidTestWorld.Garrison(sim, camp.Id);
        int fighters = garrison.Count(f => sim.Content.Get<UnitDef>(world.Combatants.Get(f).Unit).Engine is null);
        Assert.Equal((fighters, fighters), (record.GarrisonLow, record.GarrisonHigh));
        Assert.Equal(garrison.Count(f => sim.Content.Get<UnitDef>(world.Combatants.Get(f).Unit).IsRanged), record.Shooters);
        Assert.Equal(sim.Tick, record.SeenTick);

        // Out of sight it ages by 25 ‰ a day on each side, the same way every time; the estimate tells the aged range, not the truth.
        PlayerRaidTestWorld.HeroHome(sim);
        sim.Step(sim.Calendar.TicksPerDay * 4);
        Intel.Tick(sim);
        Assert.True(world.Factions.Intel.TryGet(FactionIds.Player, camp.Id, out IntelRecord old));
        Assert.Equal(record.SeenTick, old.SeenTick);
        (int low, int high) = Intel.GarrisonNow(sim, old);
        Assert.Equal(Intel.GarrisonNow(sim, old), (low, high));
        long widen = (sim.Tick - old.SeenTick) * 25 / sim.Calendar.TicksPerDay;
        Assert.Equal((int)(fighters * (1000 - widen) / 1000), low);
        Assert.True(high > fighters && low < fighters);
        CampaignEstimate estimate = CampaignEstimate.Of(sim, camp.Id, CampaignRules.DefaultFighters(sim))!;
        Assert.False(estimate.Seen);
        Assert.Equal((low, high), (estimate.GarrisonLow, estimate.GarrisonHigh));
        Assert.Equal(sim.Tick - old.SeenTick, estimate.IntelAgeTicks);
        Assert.Contains(CampaignEstimate.ScoutHint, estimate.Hints!); // older than staleIntelDays
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void WithoutIntelTheEstimateTellsTheUsualGarrisonOfTheLevelAndAsksForScouts()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 2);
        CampaignEstimate estimate = CampaignEstimate.Of(sim, camp.Id, CampaignRules.DefaultFighters(sim))!;
        Assert.False(estimate.Seen);
        Assert.Equal(-1, estimate.IntelAgeTicks);
        int usual = Intel.FightersOfPoints(sim.Content, camp, StrategicSettlements.LevelOf(sim.Content, camp).Garrison);
        Assert.InRange(usual, estimate.GarrisonLow, estimate.GarrisonHigh);
        Assert.Contains(CampaignEstimate.ScoutHint, estimate.Hints!);
        Assert.True(estimate.FoodNeed > 0);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheCampStrikesMoreOftenOnlyWhenItsScoutSawTheArmyLeave()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 3);
        GameWorld world = sim.World!;
        byte orc = camp.Faction;
        int Weight() => Intel.AwayWeightPermille(sim, orc);

        // The army is out, but the camp is calm: no scout, no weight.
        Start(sim, camp.Id);
        StepUntil(sim, CampaignPhase.March);
        Assert.True(CampaignRules.IsOut(world));
        StepToHour(sim);
        Intel.Tick(sim);
        Assert.False(world.Factions.Intel.TryGet(orc, Building.PlayerSettlement, out _));
        Assert.Equal(1000, Weight());

        // Angry enough: the wolf scout watches the town and sees the army away.
        SetAnger(world, orc, sim.Content.Raids.AngerThreshold);
        StepToHour(sim);
        Intel.Tick(sim);
        Assert.True(world.Factions.Intel.TryGet(orc, Building.PlayerSettlement, out IntelRecord seen));
        Assert.True(seen.ArmyAway);
        Assert.False(seen.GarrisonKnown); // the scout sees the army leave, not the archers on the towers
        Assert.Equal(sim.Content.Raids.Intel!.AwayRaidWeightPermille, Weight());

        // Calm again, the scout stops looking: an hour without a look and the weight is gone.
        SetAnger(world, orc, 0);
        sim.Step((sim.Calendar.TicksPerDay / Calendar.HoursPerDay) + 1);
        Assert.Equal(1000, Weight());
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void TheIntelAndTheTributeHoldsGoThroughTheirSaveBlocksAndHashAlike()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 1);
        GameWorld world = sim.World!;
        DefId ram = Id(sim.Content, "orc_ram");
        world.Factions.Intel.Set(new IntelRecord(FactionIds.Player, camp.Id, sim.Tick, 5, 7, 2, 1, 0, 2, true, [ram], IntelFlags.Gathering, sim.Tick));
        world.Factions.Intel.Set(new IntelRecord(camp.Faction, Building.PlayerSettlement, sim.Tick, 3, 3, 1, 1, 1, 1, false, [], IntelFlags.ArmyAway, sim.Tick));
        Subjugate(world, camp.Id, sim.Tick);
        world.Factions.TributeHolds.Set(camp.Id, 700);

        SaveLoadResult loaded = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(world.Factions.Intel.Records, copy.World!.Factions.Intel.Records);
        Assert.Equal(700, copy.World.Factions.TributeHolds.PermilleOf(camp.Id));
        Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        sim.Step(30);
        copy.Step(30);
        Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));

        // A game in which nothing is known writes neither block.
        (Simulation fresh, _, _, _) = NewGame(guards: 1);
        string json = System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(fresh, new SaveWriteOptions(Indented: true)));
        Assert.DoesNotContain("\"intel\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"tributeHolds\"", json, StringComparison.Ordinal);

        // The read side of the file refuses a broken block.
        Assert.Null(IntelState.Read(copy, world.Factions.Intel.Write(sim.Content)));

        // A broken block is refused and leaves nothing behind.
        IntelRecordDto future = world.Factions.Intel.Write(sim.Content)![0] with { SeenTick = sim.Tick + 1 };
        Assert.NotNull(IntelState.Read(copy, [future]));
        Assert.True(copy.World.Factions.Intel.IsDefault);
        Assert.NotNull(TributeHoldState.Read(copy, [new TributeHold(camp.Id, 1000)]));
    }

    [Fact]
    [Trait("Req", "FR-FACT")]
    public void AnUnheldSubjugatedCampPaysLessEachDayAndASoldierNearHoldsItAgain()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 0);
        GameWorld world = sim.World!;
        SubjugationDef rules = sim.Content.Factions.Subjugation;
        Assert.Equal((-30, 24, 100), (rules.HoldRelation, rules.HoldTiles, rules.UnheldDecayPermille));
        Subjugate(world, camp.Id, sim.Tick - 1);
        camp = PlayerRaidTestWorld.Record(sim, camp.Id);
        int full = SubjugationRules.TributeOf(sim.Content, camp);

        // Hostile and nobody near: not held, the share falls by 100 ‰ a day.
        Assert.True(RelationRules.Get(sim, FactionIds.Player, camp.Faction) < rules.HoldRelation);
        Assert.False(SubjugationRules.IsHeld(sim, camp));
        Assert.True(SubjugationRules.JoinsHorde(sim, camp.Id));
        long treasury = world.Treasury;
        SubjugationRules.PayTribute(sim, world);
        Assert.Equal(900, world.Factions.TributeHolds.PermilleOf(camp.Id));
        Assert.Equal((long)full * 900 / 1000, world.Treasury - treasury);
        SubjugationRules.PayTribute(sim, world);
        Assert.Equal(800, world.Factions.TributeHolds.PermilleOf(camp.Id));
        Assert.Equal(full * 800 / 1000, SubjugationRules.TributeNow(sim, camp.Id));

        // A soldier of the player within 24 tiles holds it: the next day it pays in full.
        (int x, int y) = PlayerRaidTestWorld.InFront(sim, camp, 20);
        CombatTestWorld.Soldier(sim, "guard", x, y);
        Assert.True(SubjugationRules.IsHeld(sim, camp));
        treasury = world.Treasury;
        SubjugationRules.PayTribute(sim, world);
        Assert.True(world.Factions.TributeHolds.IsDefault);
        Assert.Equal((long)full, world.Treasury - treasury);

        // Territory: the subjugated camp no longer holds its land.
        Assert.False(SubjugationRules.HoldsLand(camp));
        Assert.False(Construction.IsForeignSite(sim, camp.X, camp.Y));
    }

    [Fact]
    [Trait("Req", "FR-FACT")]
    public void AGoodRelationHoldsASubjugatedCampWithoutASoldier()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 0);
        GameWorld world = sim.World!;
        Subjugate(world, camp.Id, sim.Tick - 1);
        sim.Enqueue(new DevRelationCommand(FactionIds.NameOf(sim.Content, camp.Faction), 100));
        sim.Step();
        Assert.True(RelationRules.Get(sim, FactionIds.Player, camp.Faction) >= sim.Content.Factions.Subjugation.HoldRelation);
        Assert.True(SubjugationRules.IsHeld(sim, PlayerRaidTestWorld.Record(sim, camp.Id)));
        Assert.False(SubjugationRules.JoinsHorde(sim, camp.Id));
        SubjugationRules.PayTribute(sim, world);
        Assert.True(world.Factions.TributeHolds.IsDefault);
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void ABrokenArmyFallsBackToItsCampAndAStormOrderedBelowTheLineIsThePlayersWord()
    {
        (Simulation sim, _, SettlementRecord camp, List<EntityId> soldiers) = NewGame(guards: 7);
        Start(sim, camp.Id);
        StepUntil(sim, CampaignPhase.Camp);
        Order(sim, CampaignRules.AssaultOrder);
        sim.Step(5);
        Assert.Equal(CampaignPhase.Assault, Phase(sim));
        (long start, long now) = CampaignRules.ArmyPower(sim, Party(sim));
        Assert.True(start > 0 && now == start);

        // One holds its ground; four of seven fall at once, below the losses horn (600 ‰): the power is below half, the army falls back.
        EntityId holder = soldiers[6];
        sim.Enqueue(new CommandHoldCommand(new UnitSelection([holder])));
        sim.Step();
        for (int i = 0; i < 4; i++)
        {
            sim.Enqueue(new DevKillCommand(soldiers[i]));
        }

        sim.Step(2);
        PartyRecord party = Party(sim);
        Assert.True(CampaignRules.ArmyPower(sim, party).Now * 1000 < start * sim.Content.Campaign.ArmyRetreatPermille);
        Assert.Equal(CampaignPhase.Camp, party.Phase);
        Assert.Contains(sim.World!.CampaignEvents, e => e.Kind == CampaignEventKind.FellBack && e.Reason == CampaignRules.ArmyRetreatReason);
        Assert.True(sim.World.CombatOrders.TryGet(holder, out CombatOrder held) && held.Kind != CombatOrderKind.Follow);

        // «Новый штурм» below the line: the player's word, it does not fall back again.
        Order(sim, CampaignRules.AssaultOrder);
        Assert.True(Party(sim).AutoRetreatOff);
        sim.Step(5);
        Assert.Equal(CampaignPhase.Assault, Phase(sim));
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheMusterCountsWhoIsLateAndMarchesWithoutThemOnTheWord()
    {
        (Simulation sim, _, SettlementRecord camp, List<EntityId> soldiers) = NewGame(guards: 3);
        Assert.Equal(0, CampaignRules.DepartsInTicks(sim));
        Assert.Null(CampaignRules.MusterOf(sim));
        Start(sim, camp.Id);
        Assert.Equal(CampaignRules.NotNow, CampaignRules.WhyNotOrder(sim, CampaignRules.MarchOrder, -1)); // the hero is not at the banner yet
        EntityId late = soldiers[2];
        (int hx, int hy) = CombatTestWorld.TileOf(sim, sim.World!.HeroEntity);
        (int fx, int fy) = CombatTestWorld.PassableAt(sim, hx, hy, 30);
        CombatTestWorld.Put(sim, late, fx, fy);
        sim.Enqueue(new CommandHoldCommand(new UnitSelection([late]))); // it stays where it is, far from the banner
        for (int i = 0; i < 300 && !(CampaignRules.MusterOf(sim) is { Gathered: 2 } m && m.Late.Contains(late)); i++)
        {
            sim.Step();
        }

        CampaignMuster muster = CampaignRules.MusterOf(sim)!;
        Assert.Equal((2, 3), (muster.Gathered, muster.Total));
        Assert.Equal([late], muster.Late);
        Assert.True(muster.TicksLeft > 0);
        Assert.Equal(0, muster.DepartsIn);

        Assert.Null(CampaignRules.WhyNotOrder(sim, CampaignRules.MarchOrder, -1));
        Order(sim, CampaignRules.MarchOrder);
        Assert.Equal(CampaignPhase.March, Phase(sim));
        Assert.Equal(2, Party(sim).InitialCount);
        Assert.Equal(CampaignRules.NotNow, CampaignRules.WhyNotOrder(sim, CampaignRules.MarchOrder, -1));
    }

    [Fact]
    [Trait("Req", "FR-WAR-11")]
    public void TheMilitiaIsPricedInTheWorkItLeaves()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        EntityId a = JobTestWorld.SpawnIdle(sim, "lumberjack");
        EntityId b = JobTestWorld.SpawnIdle(sim, "farmer");
        int day = sim.Calendar.TicksPerDay;
        Assert.Equal(45 + 34, MilitiaPrice.WorkGold(sim, [a, b], day));
        Assert.Equal((45 + 34) / 4, MilitiaPrice.WorkGold(sim, [a, b], day / 4));
        Assert.Equal(0, MilitiaPrice.WorkGold(sim, [a, b], 0));

        // On a campaign (крит. М5): the work of the days plus 100 × the chance to fall; at most as many as the soldiers (500 ‰ of all).
        Assert.Equal((4 * 45 * 3) + (4 * 100 * 250 / 1000), MilitiaPrice.OnCampaign(sim.Content, 4, 3, 250));
        Assert.Equal(6, MilitiaPrice.CampaignRoom(sim.Content, 6));
        Assert.Equal(0, MilitiaPrice.CampaignRoom(sim.Content, 0));
        Assert.Equal(5, MilitiaPrice.Fame(sim.Content, 10, 1, 1));
        Assert.Equal(30 * 3000 / 4000, MilitiaPrice.Fame(sim.Content, 30, 2, 4)); // half the fighters are villagers: three quarters of the fame
        Assert.Equal(30, MilitiaPrice.Fame(sim.Content, 30, 0, 4));
    }

    [Fact]
    [Trait("Req", "FR-WAR-11")]
    public void TheMilitiaGoesWithTheCampaignWithinItsShareAndComesBackAVillager()
    {
        (Simulation sim, _, SettlementRecord camp, List<EntityId> soldiers) = NewGame(guards: 2);
        GameWorld world = sim.World!;
        for (int i = 0; i < 8; i++)
        {
            JobTestWorld.SpawnIdle(sim, "lumberjack");
        }

        // At most half of all who go (as many as the soldiers), at most the militia's share of the residents, priced in work.
        CampaignMilitia quote = CampaignRules.MilitiaFor(sim, soldiers, 10);
        Assert.Null(quote.Refusal);
        Assert.Equal(2, quote.Room);
        Assert.Equal(2, quote.Villagers.Count);
        Assert.Equal(2L * 45 * sim.Content.Campaign.SupplyDays, quote.WorkGold);
        Assert.Single(CampaignRules.MilitiaFor(sim, soldiers, 1).Villagers);

        sim.Enqueue(new CampaignSetCommand(camp.Id, "plunder", new UnitSelection([]), Militia: 5));
        sim.Step();
        PartyRecord party = Party(sim);
        List<EntityId> villagers = [.. RaidTactics.MembersOf(world, party.Id).Where(m => Combatants.IsVillager(sim, m))];
        Assert.Equal(quote.Villagers, villagers);
        Assert.All(villagers, v => Assert.True(AlarmRules.IsCampaignMilitia(sim, v)));
        Assert.All(villagers, v => Assert.True(AlarmRules.IsMilitia(sim, v) && CommandOrders.IsCommandable(sim, v)));
        Assert.All(villagers, v => Assert.True(Core.Battle.BattleRules.City(sim).IsCalledToArms(v)));
        Assert.DoesNotContain(villagers[0], AlarmRules.MilitiaCandidates(sim, world, sim.Content.Combat.MilitiaRules));
        Assert.Equal(0, CampaignRules.MilitiaFor(sim, soldiers, 5).Villagers.Count(villagers.Contains));

        // The muster called off: villagers again, back to their work.
        Order(sim, CampaignRules.WithdrawOrder);
        Assert.Equal(CampaignPhase.None, Phase(sim));
        Assert.All(villagers, v => Assert.False(AlarmRules.IsMilitia(sim, v)));
        Assert.All(villagers, v => Assert.False(world.CombatOrders.Has(v)));
    }

    [Fact]
    [Trait("Req", "FR-WAR-11")]
    public void TheCampaignMilitiaMarchesOutAndHomeWithTheSoldiers()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 3);
        GameWorld world = sim.World!;
        for (int i = 0; i < 8; i++)
        {
            JobTestWorld.SpawnIdle(sim, "lumberjack");
        }

        sim.Enqueue(new CampaignSetCommand(camp.Id, "plunder", new UnitSelection([]), Militia: 2));
        sim.Step();
        List<EntityId> villagers = [.. RaidTactics.MembersOf(world, Party(sim).Id).Where(m => Combatants.IsVillager(sim, m))];
        Assert.Equal(2, villagers.Count);
        StepUntil(sim, CampaignPhase.March);
        Assert.Equal(5, Party(sim).InitialCount);
        DefId villager = Id(sim.Content, sim.Content.Combat.VillagerUnit);
        Assert.Equal(2, Party(sim).Composition.Single(c => c.Unit == villager).Count);

        // The militia at home cannot call them while they are out; the horn brings them home as villagers.
        Assert.All(villagers, v => Assert.True(AlarmRules.IsCampaignMilitia(sim, v)));
        Order(sim, CampaignRules.WithdrawOrder);
        StepUntilHome(sim);
        Assert.All(villagers, v => Assert.False(AlarmRules.IsMilitia(sim, v)));
        Assert.All(villagers, v => Assert.True(sim.Positions.Has(v) && world.Residents.Get(v).State != Core.Residents.ResidentState.Travelling));
        Assert.Contains(villagers[0], AlarmRules.MilitiaCandidates(sim, world, sim.Content.Combat.MilitiaRules));
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheSquadRecruitProposesTheFreeWorkersFirstAndOnlyAsManyAsThePlaces()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        Residents.ResidentTestWorld.StoreFood(sim, storage, 400);
        CombatTestWorld.Village(sim); // four idle farmers and a town hall: the barracks needs a village
        EntityId barracks = Buildings.BuildingTestWorld.Build(sim, "barracks");
        CombatTestWorld.Arm(sim, 10);
        EntityId farmer = sim.World!.Residents.Entities.ToArray().First(r => sim.Content.Get(sim.World.Residents.Get(r).Profession).Id == "farmer");
        EntityId lumberjack = JobTestWorld.SpawnIdle(sim, "lumberjack");
        EntityId builder = JobTestWorld.SpawnIdle(sim, "builder");
        int places = SquadRecruit.FreePlaces(sim, barracks);
        Assert.True(places >= 3);

        IReadOnlyList<EntityId> proposed = SquadRecruit.Suggest(sim, barracks, "guard", 2);
        Assert.Equal(2, proposed.Count);
        Assert.DoesNotContain(farmer, proposed); // the farmers come last
        Assert.Equal([farmer], SquadRecruit.Alternatives(sim, barracks, "guard", [.. proposed]).Where(e => e == farmer));
        Assert.Empty(SquadRecruit.Suggest(sim, EntityId.None, "guard", 2));

        // One confirmation: one recruit command per resident.
        foreach (EntityId resident in proposed)
        {
            sim.Enqueue(new RecruitSoldierCommand(barracks, resident, "guard"));
        }

        sim.Step();
        Assert.Equal(places - 2, SquadRecruit.FreePlaces(sim, barracks));
        Assert.DoesNotContain(lumberjack, SquadRecruit.Suggest(sim, barracks, "guard", 5));
        Assert.DoesNotContain(builder, SquadRecruit.Suggest(sim, barracks, "guard", 5));
    }

    private static void Subjugate(GameWorld world, int camp, long since)
    {
        // Off the map a subjugated camp is in its own state (the table's check); on it, it stays active.
        int at = world.Factions.SettlementsList.FindIndex(s => s.Id == camp);
        SettlementRecord record = world.Factions.SettlementsList[at];
        world.Factions.SettlementsList[at] = record with
        {
            SubjugatedSinceTick = since,
            State = record.State == SettlementState.Active ? SettlementState.Active : SettlementState.Subjugated,
        };
    }

    private static void SetAnger(GameWorld world, byte faction, int anger)
    {
        int at = world.Factions.StatesList.FindIndex(s => s.Faction == faction);
        world.Factions.StatesList[at] = world.Factions.StatesList[at] with { Anger = anger };
    }

    // Steps to the first tick of the next game hour.
    private static void StepToHour(Simulation sim)
    {
        do
        {
            sim.Step();
        }
        while (sim.Calendar.FirstTickOf(sim.Now.Day, sim.Now.Hour) != sim.Tick);
    }
}
