using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Loot;
using Core.Residents;
using Core.Save;
using Core.Sim;
using Core.Tests.Buildings;
using Core.Tests.Factions;
using Core.Tests.Heroes;
using Core.Tests.Sim;
using Core.WorldGen;

namespace Core.Tests.Loot;

/// <summary>
/// The places of power (wave 4, Q9, MOT-016, CON-005; ADR 0025): every lair is a guarded place on a resource, its guard grows
/// with the calendar, comes onto the map near the player's fighters and leaves when they go; the last guard's death hands the
/// place over with its cache and captive; a held place pays every morning and the orcs come for it.
/// </summary>
[Collection(LootTestWorld.Collection)]
public sealed class LairTests
{
    private static readonly Lazy<ContentCatalog> _captives = new(() => SimTestData.WithFiles(("balance/loot.json",
        json => json.Replace("\"captivePermille\": 0,", "\"captivePermille\": 1000,", StringComparison.Ordinal)
            .Replace("\"captivePermille\": 400,", "\"captivePermille\": 1000,", StringComparison.Ordinal)
            .Replace("\"captivePermille\": 700,", "\"captivePermille\": 1000,", StringComparison.Ordinal))));

    private static LairBalanceDef Lairs => SimTestData.Real.Loot.Lairs!;

    // A new game on the 512² map with both races and a campfire; the lair nearest to the center.
    private static (Simulation Sim, int Point) NewGame(ContentCatalog? content = null)
    {
        Simulation sim = content is null ? FactionTestWorld.NewRealGame()
            : Simulation.CreateNewGame(content, new NewGameOptions(FactionTestWorld.RealMap.Seed, FactionTestWorld.RealSize, Difficulty.Normal), null,
                FactionTestWorld.RealMap);
        BuildingTestWorld.Build(sim, "campfire");
        (int hx, int hy) = HeroTestWorld.HeroTile(sim);
        int point = LairSites.All(sim).OrderBy(p => Math.Max(Math.Abs(sim.World!.Pois.Get(p).X - hx), Math.Abs(sim.World.Pois.Get(p).Y - hy))).First();
        return (sim, point);
    }

    private static PointOfInterest Poi(Simulation sim, int point) => sim.World!.Pois.Get(point);

    // Brings the hero next to the place, runs until its guard stands there and returns the guard.
    private static List<EntityId> Approach(Simulation sim, int point, int distance = 6)
    {
        LootTestWorld.PlaceHeroNear(sim, Poi(sim, point).X, Poi(sim, point).Y, distance);
        HeroTestWorld.StepUntil(sim, () => LairSites.OccupantsOf(sim, point).Count > 0, 50);
        return LairSites.OccupantsOf(sim, point);
    }

    private static void KillAll(Simulation sim, IEnumerable<EntityId> fighters)
    {
        foreach (EntityId fighter in fighters)
        {
            CombatRules.Damage(sim, fighter, 100_000, HeroTestWorld.Hero(sim));
        }
    }

    // Takes the place by killing its guard; returns the treasury before.
    private static int Take(Simulation sim, int point)
    {
        int before = sim.World!.Treasury;
        KillAll(sim, Approach(sim, point));
        sim.Step();
        Assert.True(sim.World.Pois.IsOpened(point));
        return before;
    }

    [Fact]
    [Trait("Req", "FR-WORLD-07")]
    public void TheLairDataHasTheAgreedValues()
    {
        Assert.Empty(SimTestData.Real.Loot.CheckConsistency());
        Assert.Equal(["old_mine", "quarry", "grove", "farmstead"], Lairs.Kinds.Select(k => k.Id));
        Assert.Equal(["ore_vein", "stone", "tree", "none"], Lairs.Kinds.Select(k => k.Near));
        Assert.Equal([12, 8, 3, 6], Lairs.Kinds.Select(k => k.IncomeGold));
        Assert.Equal(8, Lairs.Kinds.Single(k => k.Id == "grove").ArrivalPoints);
        Assert.Equal(["pack", "squad"], Lairs.Guards.Select(g => g.Id));
        Assert.Equal(["blacksmith", "healer"], Lairs.Captives);
        Assert.All(Lairs.Kinds, k => Assert.True(k.Cache.GoldMin > 0 && k.Cache.Items.Count > 0, k.Id)); // MOT-016: never empty
        Assert.All(SimTestData.Real.Loot.Tables, t => Assert.True(t.GoldMin > 0, t.Poi)); // a chest and ruins always hold gold
        Assert.Equal((14, 300, 14, 6, 12, 500), (Lairs.Attacks.FromDay, Lairs.Attacks.ChancePermillePerWeek, Lairs.Attacks.Hour, Lairs.Attacks.WarnHours,
            Lairs.Attacks.HoldHours, Lairs.Attacks.CampPointsPermille));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-07")]
    public void EveryLairIsAPlaceOfAKindDerivedFromTheMap()
    {
        (Simulation sim, _) = NewGame();
        IReadOnlyList<int> lairs = LairSites.All(sim);
        Assert.Equal(sim.World!.Map.PointsOfInterest.Count(p => p.Kind == PoiKind.Lair), lairs.Count);
        Assert.NotEmpty(lairs);
        foreach (int point in lairs)
        {
            LairKindDef kind = LairSites.KindOf(sim, point);
            Assert.Same(kind, LairSites.KindOf(sim, point));
            LairInfo info = LairSites.Describe(sim, point);
            Assert.NotEmpty(info.GuardUnits);
            Assert.False(info.Taken);
            Assert.Equal(0, info.OnMap);
            if (kind.Near == "ore_vein")
            {
                Assert.Contains(sim.World.Map.Veins, v => Math.Max(Math.Abs(v.X - info.X), Math.Abs(v.Y - info.Y)) <= kind.Radius);
            }
        }

        // A second game on the same map derives the same kinds and captives.
        (Simulation again, _) = NewGame();
        Assert.Equal(lairs.Select(p => (LairSites.KindOf(sim, p).Id, LairSites.CaptiveOf(sim, p))),
            LairSites.All(again).Select(p => (LairSites.KindOf(again, p).Id, LairSites.CaptiveOf(again, p))));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-07")]
    public void TheGuardGrowsEveryWeekUpToItsCap()
    {
        Simulation sim = FactionTestWorld.NewRealGame();
        LairGuardDef pack = Lairs.GuardOf("pack")!;
        LairGuardDef squad = Lairs.GuardOf("squad")!;
        Assert.Equal([24, 24, 36, 48, 96], new long[] { 0, 6, 7, 14, 1000 }.Select(d => LairSites.GuardPointsOn(sim, pack, d)));
        Assert.Equal([60, 75, 90, 180], new long[] { 0, 7, 14, 1000 }.Select(d => LairSites.GuardPointsOn(sim, squad, d)));
        Assert.Equal(["wolf", "wolf"], LairSites.Compose(sim.Content, pack.Units, 24).Select(u => sim.Content.Get(u).Id));
        Assert.Equal(["orc_warrior", "orc_warrior"], LairSites.Compose(sim.Content, squad.Units, 75).Select(u => sim.Content.Get(u).Id));
        Assert.Equal(["orc_warrior", "orc_warrior", "orc_archer"], LairSites.Compose(sim.Content, squad.Units, 90).Select(u => sim.Content.Get(u).Id));
        Assert.Equal(["wolf"], LairSites.Compose(sim.Content, pack.Units, 5).Select(u => sim.Content.Get(u).Id)); // never an empty guard
        Assert.Equal(8, LairSites.Compose(sim.Content, pack.Units, 96).Count);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-07")]
    public void TheEstimateWeighsTheGuardAgainstTheForce()
    {
        LairAssessDef assess = Lairs.Assess;
        Assert.Equal(LairEstimate.Even, LairSites.Estimate(assess, 24, 36)); // a young pack against the hero alone
        Assert.Equal(LairEstimate.Hard, LairSites.Estimate(assess, 48, 36));
        Assert.Equal(LairEstimate.Deadly, LairSites.Estimate(assess, 60, 36)); // a squad: the hero needs soldiers
        Assert.Equal(LairEstimate.Easy, LairSites.Estimate(assess, 60, 126));
        Assert.Equal(LairEstimate.Deadly, LairSites.Estimate(assess, 10, 0));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-07")]
    [Trait("Req", "FR-WAR-01")]
    public void TheGuardComesWithTheHeroAndLeavesUnharmedWhenHeGoes()
    {
        (Simulation sim, int point) = NewGame();
        List<EntityId> guard = Approach(sim, point);
        Assert.Equal(LairSites.GuardToday(sim, point).Count, guard.Count);
        LairEvent seen = Assert.Single(sim.World!.LairEvents, e => e.Kind == LairEventKind.GuardSeen);
        Assert.Equal((point, guard.Count), (seen.Point, seen.Amount));
        Assert.All(guard, g => Assert.True(LairSites.IsOccupant(sim, g, out int at) && at == point));
        Assert.All(StrategicSettlements.All(sim.World), s => Assert.DoesNotContain(SettlementMaterializer.GarrisonOf(sim, sim.World, s), guard.Contains));

        // The hero walks away (put far off): the quiet guard leaves the map, the place stays guarded.
        PointOfInterest poi = Poi(sim, point);
        (int fx, int fy) = BuildingTestWorld.FindTile(sim, (x, y) => Math.Max(Math.Abs(x - poi.X), Math.Abs(y - poi.Y)) > Lairs.DematerializeTiles + 4
            && sim.World.Pathfinder.Grid.IsPassable(x, y));
        sim.Positions.Get(HeroTestWorld.Hero(sim)) = Simulation.TileCenter(fx, fy);
        HeroTestWorld.StepUntil(sim, () => LairSites.OccupantsOf(sim, point).Count == 0, Lairs.QuietTicks + 200);
        Assert.False(sim.World.Pois.IsOpened(point));
        Assert.All(guard, g => Assert.False(sim.Entities.IsAlive(g)));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-07")]
    [Trait("Req", "FR-ECO-02")]
    public void TheLastGuardsDeathHandsThePlaceOverWithItsCache()
    {
        (Simulation sim, int point) = NewGame();
        LairKindDef kind = LairSites.KindOf(sim, point);
        int before = Take(sim, point);
        GameWorld world = sim.World!;
        LairEvent taken = Assert.Single(world.LairEvents, e => e.Kind == LairEventKind.Taken);
        Assert.Equal((point, kind.Id, kind.IncomeGold), (taken.Point, taken.Name, taken.Amount));
        Assert.InRange(world.Treasury - before, kind.Cache.GoldMin, kind.Cache.GoldMax);
        foreach (LootItemDef item in kind.Cache.Items)
        {
            Assert.InRange(world.EconomyEvents.Where(e => e.Kind == Core.Economy.EconomyEventKind.Found && e.Item == item.Item).Sum(e => e.Amount), item.Min, item.Max);
        }

        // Taken for good: the hero stays, no guard comes back, the order to "open" it is refused.
        sim.Step(100);
        Assert.Empty(LairSites.OccupantsOf(sim, point));
        sim.Enqueue(new OpenPointOfInterestCommand(Poi(sim, point).X, Poi(sim, point).Y));
        sim.Step();
        Assert.Equal(HeroOrderResult.AlreadyOpened, HeroTestWorld.HeroOf(sim).LastOrder);
    }

    /// <summary>
    /// Wave 5a (AP5, frame K-3): a guard that leaves the map short of fighters keeps the loss for placeRecoverDays: it comes back
    /// as weak as it left (the estimate too), is whole again after them, and the taken place forgets the wound.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WORLD-07")]
    [Trait("Req", "FR-SAVE-04")]
    public void AGuardThatLeftShortComesBackAsWeakUntilItRecovers()
    {
        (Simulation sim, int point) = NewGame();
        List<EntityId> guard = Approach(sim, point);
        int full = LairSites.PointsOf(sim.Content, LairSites.GuardToday(sim, point));
        Assert.True(guard.Count >= 2, "the guard has fighters to lose");
        CombatRules.Damage(sim, guard[0], 100_000, HeroTestWorld.Hero(sim));
        int lost = sim.Content.Get<UnitDef>(sim.World!.Combatants.Get(guard[0]).Unit).Power;
        sim.Step();

        PointOfInterest poi = Poi(sim, point);
        (int fx, int fy) = BuildingTestWorld.FindTile(sim, (x, y) => Math.Max(Math.Abs(x - poi.X), Math.Abs(y - poi.Y)) > Lairs.DematerializeTiles + 4
            && sim.World.Pathfinder.Grid.IsPassable(x, y));
        sim.Positions.Get(HeroTestWorld.Hero(sim)) = Simulation.TileCenter(fx, fy);
        HeroTestWorld.StepUntil(sim, () => LairSites.OccupantsOf(sim, point).Count == 0, Lairs.QuietTicks + 200);
        PlaceWound wound = Assert.Single(sim.World.Chief.Wounds);
        Assert.Equal((point, lost), (wound.Point, wound.LostPoints));
        Assert.Equal(sim.Tick + ((long)sim.Content.Chief.PlaceRecoverDays * sim.Calendar.TicksPerDay), wound.UntilTick);
        Assert.Equal(lost, LairSites.WoundOf(sim, point));
        Assert.True(LairSites.PointsOf(sim.Content, LairSites.GuardToday(sim, point)) <= full - lost);

        // It comes back short; once the days have passed it is whole again.
        Assert.Equal(guard.Count - 1, Approach(sim, point).Count);
        List<PlaceWound> wounds = sim.World.Chief.WoundList;
        wounds[0] = wounds[0] with { UntilTick = sim.Tick };
        Assert.Equal(0, LairSites.WoundOf(sim, point));
        Assert.Equal(full, LairSites.PointsOf(sim.Content, LairSites.GuardToday(sim, point)));

        // Taken: the wound is over.
        KillAll(sim, LairSites.OccupantsOf(sim, point));
        sim.Step();
        Assert.True(sim.World.Pois.IsOpened(point));
        Assert.Empty(sim.World.Chief.Wounds);
    }

    /// <summary>
    /// Wave 5a (MOT-009, AP11): a taken place gives the chief its piece of gear and its blueprint and the fame of the deed; the
    /// treasure seeker's talent makes its gold richer.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WORLD-07")]
    [Trait("Req", "FR-HERO-04")]
    public void ATakenPlaceGivesTheChiefItsGearItsBlueprintAndFame()
    {
        (Simulation sim, int point) = NewGame();
        LairKindDef kind = LairSites.KindOf(sim, point);
        int fame = ChiefRules.Fame(sim);
        Take(sim, point);
        GameWorld world = sim.World!;
        Assert.Equal(fame + sim.Content.Chief.Fame.PlaceTaken, ChiefRules.Fame(sim));
        if (kind.Cache.Gear is { } gear)
        {
            Assert.True(GearRules.Owns(sim, Id(sim, gear)));
            Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.GearFound && e.Name == gear && e.Reason == kind.Id);
        }

        if (kind.Cache.Blueprint is { } blueprint)
        {
            Assert.Contains(Id(sim, blueprint), world.Chief.Blueprints);
        }

        Assert.True(kind.Cache.Gear is not null || kind.Cache.Blueprint is not null, $"{kind.Id}: every place holds something for the chief");
    }

    private static DefId Id(Simulation sim, string id) => sim.Content.TryGetId(id, out DefId found) ? found : throw new InvalidOperationException(id);

    [Fact]
    [Trait("Req", "FR-WORLD-07")]
    [Trait("Req", "FR-ECO-02")]
    public void AHeldPlacePaysEveryMorningAndAGroveDrawsWanderers()
    {
        (Simulation sim, int point) = NewGame();
        LairKindDef kind = LairSites.KindOf(sim, point);
        Take(sim, point);
        Assert.Equal((kind.IncomeGold, kind.ArrivalPoints), LairSites.Yield(sim));
        Assert.Equal(kind.ArrivalPoints, LairSites.ArrivalPoints(sim));
        Assert.Equal(kind.ArrivalPoints, Arrivals.ComputeOdds(sim).PlacePoints);

        long morning = sim.Calendar.FirstTickOf(sim.Now.Day + 1, 0);
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, morning);
        LairEvent income = sim.World!.LairEvents.Last(e => e.Kind == LairEventKind.Income);
        Assert.Equal((morning, kind.IncomeGold, -1), (income.Tick, income.Amount, income.Point));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-07")]
    [Trait("Req", "FR-NPC-14")]
    public void AFreedCaptiveJoinsWhenAHouseHasRoomElseGoesToThePeople()
    {
        (Simulation sim, int point) = NewGame(_captives.Value);
        string captive = Assert.IsType<string>(LairSites.CaptiveOf(sim, point));
        BuildingTestWorld.Build(sim, "house");
        int residents = sim.World!.Residents.Count;
        Take(sim, point);
        Assert.Equal(residents + 1, sim.World.Residents.Count);
        Assert.Single(sim.World.LairEvents, e => e.Kind == LairEventKind.CaptiveFreed && e.Name == captive);
        Assert.Contains(sim.World.Residents.Values.ToArray(), r => sim.Content.Get(r.Profession).Id == captive);
        Assert.Null(LairSites.Describe(sim, point).Captive);

        // No house at all: wave 5a (AP6) the next captive waits at its place for captiveWaitDays; a house built meanwhile takes it
        // in within the hour.
        (Simulation waiting, int other) = NewGame(_captives.Value);
        Take(waiting, other);
        GameWorld world = waiting.World!;
        Assert.Empty(world.Residents.Values.ToArray());
        WaitingCaptive held = Assert.Single(world.Chief.WaitingCaptives);
        Assert.Equal((other, waiting.Tick + ((long)waiting.Content.Chief.CaptiveWaitDays * waiting.Calendar.TicksPerDay)), (held.Point, held.UntilTick));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.CaptiveWaiting && e.Amount == waiting.Content.Chief.CaptiveWaitDays);
        Assert.DoesNotContain(world.LairEvents, e => e.Kind == LairEventKind.CaptiveLeft);
        BuildingTestWorld.Build(waiting, "house");
        waiting.Step(waiting.Calendar.TicksPerDay / Calendar.HoursPerDay);
        Assert.Empty(world.Chief.WaitingCaptives);
        Assert.Single(world.LairEvents, e => e.Kind == LairEventKind.CaptiveFreed);
        Assert.Contains(world.Residents.Values.ToArray(), r => waiting.Content.Get(r.Profession).Id == LairSites.CaptiveOf(waiting, other));

        // Still no house when its time is up: it goes to the people, who are grateful.
        (Simulation homeless, int third) = NewGame(_captives.Value);
        byte human = FactionTestWorld.Human;
        int relation = RelationRules.Get(homeless, FactionIds.Player, human);
        Take(homeless, third);
        List<WaitingCaptive> list = homeless.World!.Chief.CaptiveList;
        list[0] = list[0] with { UntilTick = homeless.Tick + 1 };
        homeless.Step(homeless.Calendar.TicksPerDay / Calendar.HoursPerDay);
        Assert.Empty(homeless.World.Residents.Values.ToArray());
        Assert.Empty(homeless.World.Chief.WaitingCaptives);
        Assert.Single(homeless.World.LairEvents, e => e.Kind == LairEventKind.CaptiveLeft);
        Assert.True(RelationRules.Get(homeless, FactionIds.Player, human) > relation);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-07")]
    [Trait("Req", "FR-WAR-05")]
    public void TheOrcsComeForAHeldPlaceAndGoHomeWithItsIncome()
    {
        (Simulation sim, int point) = NewGame();
        LairKindDef kind = LairSites.KindOf(sim, point);
        Take(sim, point);
        GameWorld world = sim.World!;
        int garrison = StrategicSettlements.All(world).Where(s => s.Faction == FactionTestWorld.Orc).Sum(s => s.Garrison);
        Assert.True(LairRules.DevAttack(sim, point, out string? reason), reason);
        List<EntityId> band = LairSites.OccupantsOf(sim, point);
        Assert.NotEmpty(band);
        Assert.Equal(band.Count, Assert.Single(world.LairEvents, e => e.Kind == LairEventKind.Attacked).Amount);
        int spent = band.Sum(f => sim.Content.Get<UnitDef>(world.Combatants.Get(f).Unit).Power);
        Assert.Equal(garrison - spent, StrategicSettlements.All(world).Where(s => s.Faction == FactionTestWorld.Orc).Sum(s => s.Garrison));
        Assert.Equal(0, LairSites.Yield(sim).Gold); // occupied: no income
        Assert.True(LairSites.Describe(sim, point).Occupied);
        Assert.False(LairRules.DevAttack(sim, point, out _));

        // Far from the hero the band holds the place and goes home after the hold with five days of income.
        PointOfInterest poi = Poi(sim, point);
        (int fx, int fy) = BuildingTestWorld.FindTile(sim, (x, y) => Math.Max(Math.Abs(x - poi.X), Math.Abs(y - poi.Y)) > 40 && world.Pathfinder.Grid.IsPassable(x, y));
        sim.Positions.Get(HeroTestWorld.Hero(sim)) = Simulation.TileCenter(fx, fy);
        world.Treasury = 1000;
        int hour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
        int OrcGarrison() => StrategicSettlements.All(world).Where(s => s.Faction == FactionTestWorld.Orc).Sum(s => s.Garrison);
        int last = OrcGarrison();
        int lastTreasury = world.Treasury;
        for (int i = 0; i < (Lairs.Attacks.HoldHours + 2) * hour && LairSites.OccupantsOf(sim, point).Count > 0; i++)
        {
            (last, lastTreasury) = (OrcGarrison(), world.Treasury);
            sim.Step();
        }

        Assert.Empty(LairSites.OccupantsOf(sim, point));
        LairEvent plundered = Assert.Single(world.LairEvents, e => e.Kind == LairEventKind.Plundered);
        Assert.Equal(kind.IncomeGold * Lairs.Attacks.PlunderDaysOfIncome, plundered.Amount);
        Assert.True(sim.Tick - plundered.Tick <= 1);
        Assert.Equal(lastTreasury - plundered.Amount, world.Treasury); // out of the treasury in the tick it went home
        Assert.True(OrcGarrison() >= last + spent, $"the band's {spent} points go back to its camp ({last} → {OrcGarrison()})");
        Assert.True(world.Pois.IsOpened(point)); // the place stays the player's
        Assert.Equal(kind.IncomeGold, LairSites.Yield(sim).Gold);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-07")]
    [Trait("Req", "FR-WAR-05")]
    public void ABeatenBandIsLostToItsCamp()
    {
        (Simulation sim, int point) = NewGame();
        Take(sim, point);
        GameWorld world = sim.World!;
        Assert.True(LairRules.DevAttack(sim, point, out _));
        int garrison = StrategicSettlements.All(world).Where(s => s.Faction == FactionTestWorld.Orc).Sum(s => s.Garrison);
        KillAll(sim, LairSites.OccupantsOf(sim, point));
        sim.Step();
        Assert.Single(world.LairEvents, e => e.Kind == LairEventKind.Defended);
        Assert.Empty(LairSites.OccupantsOf(sim, point));
        Assert.Equal(garrison, StrategicSettlements.All(world).Where(s => s.Faction == FactionTestWorld.Orc).Sum(s => s.Garrison));
        Assert.True(world.Pois.IsOpened(point));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-07")]
    [Trait("Req", "NFR-04")]
    public void TheAttacksFollowTheSeedTheWeekAndTheSeasons()
    {
        (Simulation sim, int point) = NewGame();
        long[] ticks = [.. Enumerable.Range(0, 20).Select(w => LairSites.AttackTickOfWeek(sim, point, w))];
        (Simulation again, _) = NewGame();
        Assert.Equal(ticks, Enumerable.Range(0, 20).Select(w => LairSites.AttackTickOfWeek(again, point, w)));
        int daysPerWeek = sim.Calendar.Balance.DaysPerWeek;
        for (int week = 0; week < ticks.Length; week++)
        {
            if (ticks[week] < 0)
            {
                continue;
            }

            Core.Sim.CalendarDate date = sim.Calendar.At(ticks[week]);
            Assert.Equal((week, Lairs.Attacks.Hour, 0), (date.Day / daysPerWeek, date.Hour, date.Minute));
            Assert.True(date.Day >= Lairs.Attacks.FromDay);
            Assert.True(Core.Economy.Seasons.RaidsAllowed(sim, ticks[week]));
        }

        Assert.Contains(ticks, t => t >= 0);
        Assert.Equal(-1, LairSites.AttackTickOfWeek(sim, point, -1));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-07")]
    public void TheHeroSentToAPlaceWalksUpToIt()
    {
        (Simulation sim, int point) = NewGame();
        PointOfInterest poi = Poi(sim, point);
        LootTestWorld.PlaceHeroNear(sim, poi.X, poi.Y, Lairs.MaterializeTiles + 6);
        sim.Enqueue(new OpenPointOfInterestCommand(poi.X, poi.Y));
        sim.Step();
        Hero hero = HeroTestWorld.HeroOf(sim);
        Assert.Equal((HeroOrderResult.Accepted, HeroActivity.Opening), (hero.LastOrder, hero.Activity));
        HeroTestWorld.StepUntil(sim, () => LairSites.OccupantsOf(sim, point).Count > 0, 2000);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-07")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void ASaveWithAGuardOnTheMapLoadsAndGoesOnLikeTheRun()
    {
        (Simulation sim, int point) = NewGame();
        List<EntityId> guard = Approach(sim, point, 9);
        CombatRules.Damage(sim, guard[0], 5, HeroTestWorld.Hero(sim));

        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        Assert.Equal(guard, LairSites.OccupantsOf(copy, point));
        for (int i = 0; i < 1500; i++)
        {
            sim.Step();
            copy.Step();
            Core.Determinism.SubsystemHashes a = sim.ComputeHashes();
            Core.Determinism.SubsystemHashes b = copy.ComputeHashes();
            Assert.True(a.FindFirstMismatch(b) is null, $"Tick {sim.Tick}: {a.FindFirstMismatch(b)} differs after the load.");
        }

        Assert.Equal(sim.World!.Pois.IsOpened(point), copy.World!.Pois.IsOpened(point));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-07")]
    [Trait("Req", "FR-HERO-09")]
    public void TheHeroAloneTakesAYoungPackButNotAGrownOne()
    {
        ContentCatalog packs = SimTestData.WithFiles(("balance/loot.json", json => json.Replace("\"guard\": \"squad\"", "\"guard\": \"pack\"", StringComparison.Ordinal)));

        // Day 0: two wolves; the hero wins and stays on its feet.
        Simulation young = Simulation.CreateNewGame(packs, new NewGameOptions(FactionTestWorld.RealMap.Seed, FactionTestWorld.RealSize, Difficulty.Normal), null,
            FactionTestWorld.RealMap);
        int point = LairSites.All(young)[0];
        Assert.Equal(2, Approach(young, point, 4).Count);
        HeroTestWorld.StepUntil(young, () => young.World!.Pois.IsOpened(point), 3000);
        Assert.False(HeroTestWorld.HeroOf(young).Activity == HeroActivity.Downed);
        Assert.DoesNotContain(young.World!.CombatEvents, e => e.Kind == CombatEventKind.HeroDowned);

        // Day 21: five wolves; the hero alone goes down and the place stays guarded.
        Simulation grown = Simulation.CreateNewGame(packs, new NewGameOptions(FactionTestWorld.RealMap.Seed, FactionTestWorld.RealSize, Difficulty.Normal), null,
            FactionTestWorld.RealMap);
        FactionTestWorld.StepTo(grown, grown.Calendar.FirstTickOf(21, 8));
        Assert.Equal(5, Approach(grown, point, 4).Count);
        HeroTestWorld.StepUntil(grown, () => grown.World!.CombatEvents.Any(e => e.Kind == CombatEventKind.HeroDowned), 3000);
        Assert.False(grown.World!.Pois.IsOpened(point));
    }
}
