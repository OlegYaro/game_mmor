using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.DevConsole;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Logging;
using Core.Raids;
using Core.Residents;
using Core.Save;
using Core.Sim;
using Core.Tests.Factions;
using Core.Tests.Trade;
using Core.Tests.War;
using Core.Trade;
using Core.Travel;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;
using ConsoleType = Core.DevConsole.DevConsole;

namespace Core.Tests.Sim;

/// <summary>
/// M5 acceptance (GDD §18: "игрок находит, грабит и уничтожает лагерь; через 3–7 дней приходит ответная армия"; ADR 0015,
/// slice C6) on the real 512² map with the real data, driven by the console and the commands the game sends: the hero
/// travels with soldiers across the world map to the explored orc camp, plunders and destroys it (−50, −80), travels home
/// and the retaliation comes 3–7 game days later; a caravan comes, a deal changes the gold and the storage, a specialist is
/// hired; the hero travels to a human town (it comes onto the map at the hero), trades at its market and poaches a
/// specialist (−5); a save on the way, in the assault and at the market goes on with the same hashes. Split into three tests
/// so each stays well under a minute.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
[Trait("Category", "Simulation")]
public sealed class M5AcceptanceTests(ITestOutputHelper output)
{
    /// <summary>Guards that travel with the hero to the camp (the M4 scenario's eight).</summary>
    private const int RaidGuards = 8;

    /// <summary>
    /// Garrison points of the camp the guards raid: the weakened camp of <c>CampaignStandTests</c> (half the full 240). Since the
    /// combat core 3a a gate of 2×1 is struck by two from its front (Б1, М1) and a full camp is not taken without engines (06_plan
    /// Б13, Б14; PROGRESS-3a-notes, step 3a-4); eight guards used to take it only by all striking the gate from one tile.
    /// </summary>
    private const int WeakenedGarrison = 120;

    private readonly SimLog _log = new();

    private ConsoleType Console(Simulation sim) =>
        new(new DevConsoleContext(new SimulationHolder(sim), new TickScheduler(10), _log, sim.Content, Path.GetTempPath()));

    // Runs a console line that must be accepted, then the tick that executes its command.
    private static ConsoleResult Run(ConsoleType console, Simulation sim, string line)
    {
        ConsoleResult result = console.Execute(line);
        Assert.True(result.Success, line + ": " + result.Text);
        sim.Step();
        return result;
    }

    // The real game with every tile explored (console «reveal»), a campfire, two storages (food, gold), three houses and the
    // village era (the hero still reaches the whole map).
    private (Simulation Sim, EntityId Storage, ConsoleType Console) Village(int gold)
    {
        Simulation sim = FactionTestWorld.NewRealGame();
        ConsoleType console = Console(sim);
        Run(console, sim, "reveal");
        Build(sim, "campfire");
        EntityId storage = Build(sim, "storage");
        EntityId food = Build(sim, "storage");
        for (int i = 0; i < 3; i++)
        {
            Build(sim, "house", minDistance: 8); // away from the hero: three houses next to it would close it in a pocket
        }

        Residents.ResidentTestWorld.StoreFood(sim, food, 400);
        if (gold > 0)
        {
            Fill(sim, storage, "gold", gold);
        }

        CombatTestWorld.Village(sim);
        return (sim, storage, console);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-WAR-10")]
    [Trait("Req", "FR-FAC-04")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void TheHeroTravelsToTheCampPlundersAndDestroysItAndTheRetaliationComesThreeToSevenDaysLater()
    {
        (Simulation sim, _, ConsoleType console) = Village(gold: 0);
        GameWorld world = sim.World!;
        var events = new EventLog();
        SettlementRecord camp = world.Factions.Settlements.First(s => s.Faction == FactionTestWorld.Orc);
        Assert.NotEqual(Core.Fog.FogState.Unknown, world.Fog.GetState(camp.X, camp.Y)); // the camp is explored (found)
        int campIndex = world.Factions.SettlementsList.FindIndex(s => s.Id == camp.Id);
        world.Factions.SettlementsList[campIndex] = world.Factions.SettlementsList[campIndex] with { Garrison = WeakenedGarrison };

        // A forge of level II for the soldiers' weapons, as in the M4 scenario (console «upgrade»).
        EntityId forge = Build(sim, "forge", minDistance: 8);
        GiveCost(sim, "forge", 2);
        Run(console, sim, $"upgrade {forge.Index}");
        StepUntilActive(sim, forge);
        Assert.Equal(2, world.Buildings.Get(forge).Level);
        List<EntityId> guards = [];
        for (int i = 0; i < RaidGuards; i++)
        {
            Run(console, sim, "spawnresident guard");
            guards.Add(Residents.ResidentTestWorld.Newest(sim));
        }

        Assert.All(guards, g => Assert.Contains(g, TravelRules.Candidates(sim)));
        (int homeX, int homeY) = CombatTestWorld.MeetingTile(sim);

        // (a) The hero and eight guards travel to a tile in front of the camp (console «travel x y residents…»).
        (int tx, int ty) = PlayerRaidTestWorld.InFront(sim, camp, 20); // within the raid's assault radius (24)
        string line = $"travel {tx} {ty} " + string.Join(' ', guards.Select(g => g.Index));
        ConsoleResult queued = Run(console, sim, line);
        Assert.True(queued.Text.Contains(" ticks to ", StringComparison.Ordinal), queued.Text);
        TravelRecord travel = Assert.IsType<TravelRecord>(world.Factions.Travel);
        Assert.Equal(guards.Count + 1, travel.Members.Count);
        Assert.Equal(SettlementState.Strategic, PlayerRaidTestWorld.Record(sim, camp.Id).State); // the camp is not on the map on the way
        (int hx0, int hy0) = Heroes.HeroTestWorld.HeroTile(sim);
        output.WriteLine($"camp {camp.Id} at {camp.X},{camp.Y}, {AgentMovement.Distance(hx0, hy0, camp.X, camp.Y)} tiles from the hero; travel "
            + $"{travel.ArriveTick - travel.StartTick} ticks");

        // (e) A save half way goes on like the run without it, through the arrival.
        Step(sim, events, (int)((travel.ArriveTick - travel.StartTick) / 2));
        AssertLoadGoesOnAlike(sim, events, (int)(travel.ArriveTick - sim.Tick));
        Assert.Null(world.Factions.Travel);
        TravelEvent arrived = world.TravelEvents.Last(e => e.Kind == TravelEventKind.Arrived);
        Assert.Equal(travel.ArriveTick, arrived.Tick);
        (int hx, int hy) = Heroes.HeroTestWorld.HeroTile(sim);
        Assert.Equal((travel.TargetTile % world.Size, travel.TargetTile / world.Size), (hx, hy));
        Assert.All(guards, g => Assert.True(AgentMovement.Distance(hx, hy, CombatTestWorld.TileOf(sim, g).X, CombatTestWorld.TileOf(sim, g).Y) <= sim.Content.Travel.PlaceRadiusTiles));
        Step(sim, events, 1); // the factions run before the travel: the camp comes onto the map in the next tick
        Assert.Equal(SettlementState.Active, PlayerRaidTestWorld.Record(sim, camp.Id).State); // the camp came onto the map at the hero

        // (b) The guards follow the hero, the raid plunders the camp: the gate, the garrison, then four hours.
        sim.Enqueue(new CommandFollowCommand(new UnitSelection(guards)));
        sim.Enqueue(new SetRaidModeCommand(camp.Id, "plunder"));
        Step(sim, events, 1);
        Assert.True(PlayerRaidRules.HasParty(world));
        StepUntil(sim, events, () => events.Any(FactionEventKind.PlunderStarted) || !PlayerRaidRules.HasParty(world), 30_000);
        Assert.True(events.Any(FactionEventKind.PlunderStarted), "the raid ended before the plunder: " + events.Describe());

        // (e) A save in the middle of the plunder goes on alike.
        Step(sim, events, 700);
        AssertLoadGoesOnAlike(sim, events, 300);
        StepUntil(sim, events, () => events.Any(FactionEventKind.SettlementPlundered) || !PlayerRaidRules.HasParty(world), 2000);
        FactionEvent plunderStart = events.Single(FactionEventKind.PlunderStarted);
        FactionEvent plundered = events.Single(FactionEventKind.SettlementPlundered);
        Assert.Equal(plunderStart.Tick + 1500, plundered.Tick);

        // Then the hall.
        sim.Enqueue(new SetRaidModeCommand(camp.Id, "destroy"));
        Step(sim, events, 1);
        StepUntil(sim, events, () => PlayerRaidTestWorld.Record(sim, camp.Id).State == SettlementState.Destroyed || !PlayerRaidRules.HasParty(world), 20_000);
        Assert.Equal(SettlementState.Destroyed, PlayerRaidTestWorld.Record(sim, camp.Id).State);
        FactionEvent destroyed = events.Single(FactionEventKind.SettlementDestroyed);
        IReadOnlyList<RelationPart> reasons = RelationRules.Breakdown(sim, FactionIds.Player, camp.Faction);
        Assert.Contains(reasons, p => p.Reason == "raid_loot" && p.Delta == -50 && p.Param == camp.Id && p.CreatedTick == plundered.Tick);
        Assert.Contains(reasons, p => p.Reason == "settlement_destroyed" && p.Delta == -80 && p.Param == camp.Id && p.CreatedTick == destroyed.Tick);
        PartyRecord retaliation = Assert.Single(world.Factions.Parties, p => p.Kind == PartyKind.Retaliation);
        long day = sim.Calendar.TicksPerDay;
        Assert.InRange(retaliation.DecisionTick - destroyed.Tick, 3 * day, 7 * day);

        // Home by the world map with the guards still standing.
        StepUntil(sim, events, () => TravelRules.Plan(sim, homeX, homeY, []).CanStart, 2000);
        List<EntityId> back = guards.Where(g => CombatRules.IsAlive(sim, g) && TravelRules.Candidates(sim).Contains(g)).ToList();
        Run(console, sim, $"travel {homeX} {homeY} " + string.Join(' ', back.Select(g => g.Index)));
        Assert.NotNull(world.Factions.Travel);
        StepUntil(sim, events, () => world.Factions.Travel is null, 20_000);
        Assert.Equal(TravelEventKind.Arrived, world.TravelEvents[^1].Kind);
        if (back.Count > 0)
        {
            sim.Enqueue(new CommandReleaseCommand(new UnitSelection(back)));
            Step(sim, events, 1);
        }

        // (c) The retaliation comes: the warning, then the party on the map 3–7 days after the destruction.
        StepUntil(sim, events, () => events.All.Any(e => e.Kind == FactionEventKind.RaidArrived && e.Shift == retaliation.Id)
            || !world.Factions.Parties.Any(p => p.Id == retaliation.Id), (int)(8 * day));
        FactionEvent came = events.All.Single(e => e.Kind == FactionEventKind.RaidArrived && e.Shift == retaliation.Id);
        Assert.Contains(events.All, e => e.Kind == FactionEventKind.RetaliationWarning && e.Tick < came.Tick);
        Assert.InRange(came.Tick - destroyed.Tick, 3 * day, (7 * day) + (day / 2));
        Assert.True(came.Total > 0, "the retaliation brought nobody onto the map");
        output.WriteLine($"plunder {plunderStart.Tick}→{plundered.Tick}, destroyed {destroyed.Tick}, retaliation decided {retaliation.DecisionTick} "
            + $"({(retaliation.DecisionTick - destroyed.Tick) / (double)day:F2} days), on the map {came.Tick} with {came.Total} fighters "
            + $"({(came.Tick - destroyed.Tick) / (double)day:F2} days); {back.Count}/{guards.Count} guards came home; relation with the orcs "
            + $"{RelationRules.Get(sim, FactionIds.Player, camp.Faction)}; tick {sim.Tick}");
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    [Trait("Req", "FR-EXP-06")]
    [Trait("Req", "FR-NPC-14")]
    [Trait("Req", "FR-FAC-04")]
    public void ACaravanComesOnItsOwnTradesForGoldAndBringsASpecialist()
    {
        (Simulation sim, EntityId storage, ConsoleType console) = Village(gold: 500);
        GameWorld world = sim.World!;
        var events = new EventLog();
        long setOut = CaravanRules.NextDepartureTick(sim);
        Assert.Equal(sim.Content.Trade.FirstCaravanDay * (long)sim.Calendar.TicksPerDay, setOut);

        // (d) The first caravan sets out on day 3 by itself and stands at the storage.
        StepUntil(sim, events, () => CaravanRules.Standing(world) is not null, 12 * sim.Calendar.TicksPerDay);
        CaravanRecord caravan = CaravanRules.Standing(world)!;
        Assert.Contains(world.TradeEvents, e => e.Kind == TradeEventKind.CaravanArrived);
        ConsoleResult shown = console.Execute("caravan");
        Assert.True(shown.Success, shown.Text);
        output.WriteLine(string.Join(Environment.NewLine, shown.Lines));
        Assert.Equal(TradePartnerKind.Caravan, TradePartners.Current(sim)!.Kind);

        // Buy 10 wood, sell 20 berries: the gold and the storage change by the market's prices (wave 3: a lot of ten at today's
        // price, К11), the relation by one trade bonus a day for a deal of 30 gold or more.
        int gold = TradeRules.GoldOf(sim);
        int wood = StoredEverywhere(sim, "wood");
        int berries = StoredEverywhere(sim, "berries");
        int relation = TradeTestWorld.Relation(sim);
        Assert.Equal(TradeRefusal.None, TradeRules.CheckBuy(sim, "wood", 10, out int woodPrice));
        Run(console, sim, "buy wood 10");
        Assert.Equal(TradeEventKind.Bought, world.TradeEvents[^1].Kind);
        Assert.Equal((gold - woodPrice, wood + 10), (TradeRules.GoldOf(sim), StoredEverywhere(sim, "wood")));
        Assert.Equal(TradeRefusal.None, TradeRules.CheckSell(sim, "berries", 20, out int berriesGold));
        Run(console, sim, "sell berries 20");
        Assert.Equal(TradeEventKind.Sold, world.TradeEvents[^1].Kind);
        Assert.Equal((gold - woodPrice + berriesGold, berries - 20), (TradeRules.GoldOf(sim), StoredEverywhere(sim, "berries")));
        int bonuses = (woodPrice >= sim.Content.Trade.MinBonusGold ? 1 : 0) + (berriesGold >= sim.Content.Trade.MinBonusGold ? 1 : 0);
        Assert.Equal(relation + Math.Min(bonuses, sim.Content.Trade.BonusesPerDay), TradeTestWorld.Relation(sim));

        // A specialist: the one the caravan brought, or (when the throw gave none) the healer put into its offer.
        if (caravan.Specialists.Count == 0)
        {
            output.WriteLine("the caravan brought no specialist; a healer is put into its offer");
            caravan = TradeTestWorld.WithSpecialists(sim, "healer");
        }

        string profession = sim.Content.Get(caravan.Specialists[0]).Id;
        Build(sim, "house", minDistance: 8); // wave 2, BUG-1: the specialist needs a free place in the houses
        int residents = world.Residents.Count;
        gold = TradeRules.GoldOf(sim);
        Run(console, sim, $"hire {profession}");
        TradeEvent hired = world.TradeEvents[^1];
        Assert.True(hired.Kind == TradeEventKind.Hired, $"hire refused: {hired.Reason}");
        int price = sim.Content.Trade.SpecialistOf(profession)!.Price * (100 + sim.Content.Trade.SpecialistMarkupPercent) / 100;
        Assert.Equal((residents + 1, gold - price), (world.Residents.Count, TradeRules.GoldOf(sim)));
        EntityId newcomer = Residents.ResidentTestWorld.Newest(sim);
        Assert.Equal(profession, sim.Content.Get(world.Residents.Get(newcomer).Profession).Id);
        Assert.True(Stored(sim, storage, "gold") < 500);

        // The caravan leaves after its day at the storage.
        StepUntil(sim, events, () => CaravanRules.Standing(world) is null, sim.Content.Trade.StandTicks + 10);
        Assert.Contains(world.TradeEvents, e => e.Kind == TradeEventKind.CaravanLeft);
        output.WriteLine($"caravan set out {setOut}, stood {caravan.ArriveTick}; hired {profession} for {price}; tick {sim.Tick}");
    }

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-ECO-07")]
    [Trait("Req", "FR-NPC-14")]
    [Trait("Req", "FR-FAC-04")]
    [Trait("Req", "FR-SAVE-04")]
    public void TheHeroTravelsToAHumanTownTradesAtItsMarketAndPoachesASpecialist()
    {
        (Simulation sim, EntityId storage, ConsoleType console) = Village(gold: 900);
        GameWorld world = sim.World!;
        var events = new EventLog();
        SettlementRecord town = TownTestWorld.HumanAbroad(sim);
        Assert.Empty(SettlementMaterializer.BuildingsOf(world, town.Id));

        // (d) The hero travels alone to a tile in front of the town.
        (int tx, int ty) = PlayerRaidTestWorld.InFront(sim, town, 20);
        ConsoleResult toTown = Run(console, sim, $"travel {tx} {ty}");
        Assert.True(toTown.Text.Contains(" ticks to ", StringComparison.Ordinal), toTown.Text);
        TravelRecord travel = Assert.IsType<TravelRecord>(world.Factions.Travel);
        (int hx0, int hy0) = Heroes.HeroTestWorld.HeroTile(sim);
        output.WriteLine($"town {town.Id} level {town.Level} at {town.X},{town.Y}, {AgentMovement.Distance(hx0, hy0, town.X, town.Y)} tiles; travel "
            + $"{travel.ArriveTick - travel.StartTick} ticks");
        Step(sim, events, (int)((travel.ArriveTick - travel.StartTick) / 3));
        Assert.Empty(SettlementMaterializer.BuildingsOf(world, town.Id)); // not on the map while the hero is away from it
        AssertLoadGoesOnAlike(sim, events, (int)(travel.ArriveTick - sim.Tick) + 5);
        Assert.Null(world.Factions.Travel);
        Assert.Equal(SettlementState.Active, TownTestWorld.Record(sim, town.Id).State);
        EntityId market = TownTestWorld.Market(sim, town);
        Assert.NotEmpty(TownTestWorld.Civilians(sim, town));

        // The hero walks to the market (console «herogo»): the town is the trade partner.
        Run(console, sim, NextTo(sim, market));
        StepUntil(sim, events, () => !world.Movers.Get(world.HeroEntity).IsMoving, 3000);
        TradePartner partner = Assert.IsType<TradePartner>(TradePartners.Current(sim));
        Assert.Equal((TradePartnerKind.Town, town.Id, true), (partner.Kind, partner.Settlement, partner.Closed == TradeRefusal.None));

        // Trade at the market: 5 bread bought, 30 berries sold at the market's prices... the storage at home and the gold change.
        int gold = TradeRules.GoldOf(sim);
        int bread = StoredEverywhere(sim, "bread");
        Assert.Equal(TradeRefusal.None, TradeRules.CheckBuy(sim, "bread", 5, out int breadPrice));
        Run(console, sim, "buy bread 5");
        Assert.Equal((TradeEventKind.Bought, town.Id), (world.TradeEvents[^1].Kind, world.TradeEvents[^1].Settlement));
        Assert.Equal((gold - breadPrice, bread + 5), (TradeRules.GoldOf(sim), StoredEverywhere(sim, "bread")));
        int berries = StoredEverywhere(sim, "berries");
        Assert.Equal(TradeRefusal.None, TradeRules.CheckSell(sim, "berries", 30, out int berriesGold));
        Run(console, sim, "sell berries 30");
        Assert.Equal(TradeEventKind.Sold, world.TradeEvents[^1].Kind);
        Assert.Equal((gold - breadPrice + berriesGold, berries - 30), (TradeRules.GoldOf(sim), StoredEverywhere(sim, "berries")));

        // Poach a healer: a new resident for gold, the town has one fewer, −5 with the town as the subject.
        DefId healer = Item(sim, "healer");
        int healers = SettlementSpecialists.CountOf(sim, TownTestWorld.Record(sim, town.Id), healer);
        PoachOffer offer = PoachRules.Offers(sim).Single(o => o.Profession == "healer");
        Assert.Equal(TradeRefusal.None, offer.Refusal);
        int residents = world.Residents.Count;
        int relation = TradeTestWorld.Relation(sim);
        gold = TradeRules.GoldOf(sim);
        Run(console, sim, "poach healer");
        TradeEvent poached = world.TradeEvents[^1];
        Assert.True(poached.Kind == TradeEventKind.Poached, $"poach refused: {poached.Reason}");
        Assert.Equal((residents + 1, gold - offer.Price), (world.Residents.Count, TradeRules.GoldOf(sim)));
        Assert.Equal(healers - 1, SettlementSpecialists.CountOf(sim, TownTestWorld.Record(sim, town.Id), healer));
        Assert.Equal(relation - 5, TradeTestWorld.Relation(sim));
        RelationPart part = Assert.Single(RelationRules.Breakdown(sim, FactionIds.Player, TownTestWorld.Human), p => p.Reason == sim.Content.Trade.Poaching!.Reason);
        Assert.Equal((town.Id, -5), (part.Param, part.Delta));

        // (e) A save at the market goes on alike: the poached healer walks home, the town and its market go on.
        AssertLoadGoesOnAlike(sim, events, 600);
        Assert.True(Stored(sim, storage, "gold") < 900);
        output.WriteLine($"bought 5 bread, sold 30 berries, poached a healer for {offer.Price}; relation with the humans {TradeTestWorld.Relation(sim)}; tick {sim.Tick}");
    }

    // The console line that walks the hero to the first passable tile next to the building.
    private static string NextTo(Simulation sim, EntityId building)
    {
        MoveHeroCommand walk = Replay.M3aScenario.WalkNextTo(sim, building);
        return $"herogo {walk.X} {walk.Y}";
    }

    // Saves, checks the load writes the same bytes, then steps the game and the loaded copy `ticks` together, comparing the
    // subsystem hashes every 25 ticks and at the end.
    private static void AssertLoadGoesOnAlike(Simulation sim, EventLog events, int ticks)
    {
        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.Equal(SaveFormat.CurrentVersion, loaded.SourceFormatVersion);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        for (int i = 1; i <= ticks; i++)
        {
            Step(sim, events, 1);
            copy.Step();
            if (i % 25 == 0 || i == ticks)
            {
                SubsystemHashes a = sim.ComputeHashes();
                SubsystemHashes b = copy.ComputeHashes();
                Assert.True(a.FindFirstMismatch(b) is null, $"tick {sim.Tick}: {a.FindFirstMismatch(b)} differs after the load");
                Assert.Equal(a.Combined, b.Combined);
            }
        }
    }

    private static void Step(Simulation sim, EventLog events, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            sim.Step();
            events.Collect(sim.World!);
        }
    }

    private static void StepUntil(Simulation sim, EventLog events, Func<bool> done, int limit)
    {
        for (int i = 0; i < limit; i++)
        {
            if (done())
            {
                return;
            }

            Step(sim, events, 1);
        }

        Assert.True(done(), $"condition not met within {limit} ticks (tick {sim.Tick}): {events.Describe()}");
    }

    // Every faction event of the run (the world keeps only the latest 64).
    private sealed class EventLog
    {
        private long _last;

        public List<FactionEvent> All { get; } = [];

        public void Collect(GameWorld world)
        {
            foreach (FactionEvent e in world.FactionEvents)
            {
                if (e.Sequence > _last)
                {
                    All.Add(e);
                    _last = e.Sequence;
                }
            }
        }

        public bool Any(FactionEventKind kind) => All.Any(e => e.Kind == kind);

        public FactionEvent Single(FactionEventKind kind) => Assert.Single(All, e => e.Kind == kind);

        public string Describe() => string.Join(", ", All.Where(e => e.Kind != FactionEventKind.RelationChanged).TakeLast(20).Select(e => $"{e.Tick}:{e.Kind}:{e.Reason}"));
    }
}
