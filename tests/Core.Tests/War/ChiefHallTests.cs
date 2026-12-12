using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using static Core.Tests.War.CampaignTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Concept rework step 4, wave 4.14 (A3-33): the chief's hall — the stronghold comes onto the map with its chief by the hall; under 60 % of his
/// health he rallies the garrison, under 30 % he runs for the back gate and gets away; killed he falls; his aura; the hold of the plunder ends
/// at once once he is done with; the duel with both outcomes; the hall won is «stronghold taken»; the save in the middle.
/// </summary>
public sealed class ChiefHallTests
{
    private const int Stronghold = 2;

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void TheDataHasThePlansNumbers()
    {
        ContentCatalog data = Core.Tests.Sim.SimTestData.Real;
        ChiefHallDef def = Assert.IsType<ChiefHallDef>(data.Campaign.ChiefHall);
        Assert.Equal(("orc_chief", 600, 300), (def.Unit, def.RallyBelowPermille, def.FleeBelowPermille));
        Assert.Equal(["orc_stronghold"], def.Levels);
        Assert.Empty(def.CheckConsistency());
        Assert.NotEmpty((def with { FleeBelowPermille = 600 }).CheckConsistency());
        Assert.NotEmpty((def with { DuelMinPermille = 950 }).CheckConsistency());
        Assert.NotEmpty((def with { Levels = [] }).CheckConsistency());

        // The chief has five times a warrior's health, gives no points back and is no unit of the race's army.
        UnitDef chief = data.Get<UnitDef>(data.TryGetId(def.Unit, out DefId id) ? id : default);
        UnitDef warrior = data.Get<UnitDef>(data.TryGetId("orc_warrior", out DefId w) ? w : default);
        Assert.Equal(5 * warrior.Hp, chief.Hp);
        Assert.Equal((0, false, false), (chief.Power, chief.IsRanged, chief.Flees));
        Assert.DoesNotContain(FactionIds.RaceOf(data, CombatTestWorld.Orc).Army, a => a.Unit == def.Unit);
        Assert.Contains(ChiefHallRules.DuelOrder, CampaignRules.Orders);
    }

    // The stronghold comes onto the map with its chief holding his hall; a lower camp has none; off the map he goes, and back he comes whole.
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void AStrongholdComesOntoTheMapWithItsChiefByTheHall()
    {
        (Simulation low, _, SettlementRecord lowCamp) = PlayerRaidTestWorld.NewGame();
        SettlementRecord lowNow = PlayerRaidTestWorld.Materialize(low, lowCamp, 30);
        Assert.False(ChiefHallRules.IsChiefLevel(low.Content, lowNow));
        Assert.Equal(EntityId.None, ChiefHallRules.ChiefOf(low, low.World!, lowNow));

        (Simulation sim, SettlementRecord camp, EntityId chief) = OnTheMap();
        GameWorld world = sim.World!;
        Assert.True(ChiefHallRules.IsChief(sim, world, chief));
        Assert.Contains(chief, SettlementMaterializer.GarrisonOf(sim, world, camp));
        CombatOrder order = world.CombatOrders.Get(chief);
        Assert.Equal((CombatOrderKind.Hold, CombatStance.Defend), (order.Kind, order.Stance));
        Assert.Contains(order.Tile, SettlementMaterializer.WalkingSpots(sim, world, camp, hallOnly: true));
        Assert.True(world.Factions.ChiefHalls.IsDefault); // nothing happened in the hall yet: the hash is as before

        CombatRules.Damage(sim, chief, 50, EntityId.None);
        PlayerRaidTestWorld.HeroHome(sim);
        CombatTestWorld.StepUntil(sim, () => !SettlementMaterializer.IsMaterialized(world, camp.Id), 4000);
        Assert.Equal(EntityId.None, ChiefHallRules.ChiefOf(sim, world, PlayerRaidTestWorld.Record(sim, camp.Id)));
        SettlementRecord again = PlayerRaidTestWorld.Materialize(sim, camp, 30);
        EntityId back = ChiefHallRules.ChiefOf(sim, world, again);
        Assert.NotEqual(EntityId.None, back);
        Assert.Equal(Combatants.MaxHp(sim, back), world.Combatants.Get(back).Hp);
    }

    // Under 60 % he rallies the garrison to his hall (a stronger aura), under 30 % he runs and the hold is over; he gets away in time.
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void TheChiefRalliesThenRunsAndGetsAway()
    {
        (Simulation sim, SettlementRecord camp, EntityId chief) = OnTheMap();
        GameWorld world = sim.World!;
        ChiefHallDef def = sim.Content.Campaign.ChiefHall!;
        EntityId guard = NearestOfGarrison(sim, camp, chief);
        Assert.Equal(1000 + def.AuraDamagePermille, ChiefHallRules.Aura(sim, world, guard, 1000));
        Assert.Equal(1000, ChiefHallRules.Aura(sim, world, world.HeroEntity, 1000)); // the player's are no fighters of his

        int max = Combatants.MaxHp(sim, chief);
        CombatRules.Damage(sim, chief, max - (max * 59 / 100), EntityId.None);
        sim.Step();
        ChiefHall hall = world.Factions.ChiefHalls.Of(camp.Id);
        Assert.True(hall.Rallied);
        Assert.Equal(0, hall.FleeUntil);
        CampaignEvent rallied = Assert.Single(world.CampaignEvents, e => e.Kind == CampaignEventKind.ChiefRallied);
        Assert.True(rallied.Ticks > 0, "the rally calls fighters to the hall");
        Assert.Equal(1000 + def.RallyAuraDamagePermille, ChiefHallRules.Aura(sim, world, NearestOfGarrison(sim, camp, chief), 1000));
        Assert.False(ChiefHallRules.HoldIsOver(sim, world, camp));

        CombatRules.Damage(sim, chief, world.Combatants.Get(chief).Hp - (max * 29 / 100), EntityId.None);
        sim.Step();
        hall = world.Factions.ChiefHalls.Of(camp.Id);
        Assert.True(hall.FleeUntil > sim.Tick);
        Assert.Equal(CombatOrderKind.Retreat, world.CombatOrders.Get(chief).Kind);
        Assert.Contains(world.CampaignEvents, e => e.Kind == CampaignEventKind.ChiefFleeing);
        Assert.True(ChiefHallRules.HoldIsOver(sim, world, camp));
        Assert.True(ChiefHallRules.IsFleeing(sim, world, camp, chief));
        Assert.Equal(1000, ChiefHallRules.Aura(sim, world, NearestOfGarrison(sim, camp, chief), 1000)); // on the run he gives no heart

        CombatTestWorld.StepUntil(sim, () => world.Factions.ChiefHalls.Of(camp.Id).Fate != ChiefFate.None, def.EscapeTicks + 5);
        Assert.Equal(ChiefFate.Fled, world.Factions.ChiefHalls.Of(camp.Id).Fate);
        Assert.False(sim.Entities.IsAlive(chief));
        Assert.Contains(world.CampaignEvents, e => e.Kind == CampaignEventKind.ChiefEscaped);
        Assert.False(world.Factions.ChiefHalls.Of(camp.Id).Won); // the stronghold has not fallen yet
    }

    // Killed he falls (no second fate); an empty hall holds nothing up and comes back empty.
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void TheChiefFallsAndHisHallStaysEmpty()
    {
        (Simulation sim, SettlementRecord camp, EntityId chief) = OnTheMap();
        GameWorld world = sim.World!;
        EntityId guard = NearestOfGarrison(sim, camp, chief);
        (int cx, int cy) = CombatTestWorld.TileOf(sim, chief);
        (int fx, int fy) = CombatTestWorld.PassableNear(sim, cx + 20, cy);
        CombatTestWorld.Put(sim, guard, fx, fy);
        Assert.Equal(1000, ChiefHallRules.Aura(sim, world, guard, 1000)); // too far from him

        CombatRules.Damage(sim, chief, 100000, world.HeroEntity);
        Assert.Equal(ChiefFate.Fallen, world.Factions.ChiefHalls.Of(camp.Id).Fate);
        Assert.Contains(world.CampaignEvents, e => e.Kind == CampaignEventKind.ChiefFell);
        Assert.True(ChiefHallRules.HoldIsOver(sim, world, camp));
        sim.Step();
        Assert.Equal(EntityId.None, ChiefHallRules.ChiefOf(sim, world, PlayerRaidTestWorld.Record(sim, camp.Id)));

        PlayerRaidTestWorld.HeroHome(sim);
        CombatTestWorld.StepUntil(sim, () => !SettlementMaterializer.IsMaterialized(world, camp.Id), 4000);
        SettlementRecord again = PlayerRaidTestWorld.Materialize(sim, camp, 30);
        Assert.Equal(EntityId.None, ChiefHallRules.ChiefOf(sim, world, again));
        Assert.Equal(ChiefFate.Fallen, world.Factions.ChiefHalls.Of(camp.Id).Fate);
    }

    // The duel only in the storm, with the hall surrounded; won, the chief and his garrison yield, the stronghold is plundered at once and
    // the hall won is the party's «stronghold taken».
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void AWonDuelMakesTheGarrisonYieldAndWinsTheHall()
    {
        (Simulation sim, SettlementRecord camp, EntityId chief) = InTheStorm();
        GameWorld world = sim.World!;
        Assert.Equal(ChiefHallRules.NotSurrounded, CampaignRules.WhyNotOrder(sim, ChiefHallRules.DuelOrder, -1));
        Surround(sim, chief);
        Assert.Null(CampaignRules.WhyNotOrder(sim, ChiefHallRules.DuelOrder, -1));
        ChiefHallView view = ChiefHallRules.View(sim, camp.Id);
        Assert.Equal((chief, false, false), (view.Chief, view.Rallied, view.Fleeing));
        Assert.InRange(view.Chance, sim.Content.Campaign.ChiefHall!.DuelMinPermille, sim.Content.Campaign.ChiefHall!.DuelMaxPermille);

        ChiefHallRules.Duel(sim, world, world.Factions.PartiesList.FindIndex(p => p.Target == camp.Id), fixedRoll: 0);
        ChiefHall hall = world.Factions.ChiefHalls.Of(camp.Id);
        Assert.Equal((ChiefFate.Yielded, ChiefDuel.Won, true), (hall.Fate, hall.Duel, hall.Won));
        Assert.False(sim.Entities.IsAlive(chief));
        Assert.Contains(world.CampaignEvents, e => e.Kind == CampaignEventKind.ChiefDuel && e.Reason == ChiefHallRules.WonReason);
        Assert.True(PlunderRules.Recovering(sim, PlayerRaidTestWorld.Record(sim, camp.Id)), "the stronghold is plundered at once");
        Assert.True(ChiefHallRules.HallWon(sim));
        Assert.Empty(SettlementMaterializer.GarrisonOf(sim, world, PlayerRaidTestWorld.Record(sim, camp.Id)));
    }

    // Lost, the player's chief goes down and leaves the campaign, which storms on; the hall cannot be called out twice.
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void ALostDuelDownsTheChiefAndTheStormGoesOn()
    {
        (Simulation sim, SettlementRecord camp, EntityId chief) = InTheStorm();
        GameWorld world = sim.World!;
        Surround(sim, chief);
        ChiefHallRules.Duel(sim, world, world.Factions.PartiesList.FindIndex(p => p.Target == camp.Id), fixedRoll: 999);
        ChiefHall hall = world.Factions.ChiefHalls.Of(camp.Id);
        Assert.Equal((ChiefFate.None, ChiefDuel.Lost), (hall.Fate, hall.Duel));
        Assert.True(sim.Entities.IsAlive(chief));
        Assert.Equal(Core.Heroes.HeroActivity.Downed, world.Heroes.Get(world.HeroEntity).Activity);
        Assert.False(world.PartyMembers.Has(world.HeroEntity));
        Assert.Contains(world.CampaignEvents, e => e.Kind == CampaignEventKind.ChiefDuel && e.Reason == ChiefHallRules.LostReason);

        for (int i = 0; i < 20; i++)
        {
            sim.Step();
        }

        Assert.Equal(CampaignPhase.Assault, Phase(sim));
        Assert.Equal(CampaignRules.HeroDown, CampaignRules.WhyNotOrder(sim, ChiefHallRules.DuelOrder, -1));
    }

    // The order goes through the command: the roll is the hash's and the event tells the chance it was rolled against.
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void TheDuelOrderRollsTheHash()
    {
        (Simulation sim, SettlementRecord camp, EntityId chief) = InTheStorm();
        GameWorld world = sim.World!;
        Surround(sim, chief);
        Order(sim, ChiefHallRules.DuelOrder);
        CampaignEvent duel = Assert.Single(world.CampaignEvents, e => e.Kind == CampaignEventKind.ChiefDuel);
        bool won = ChiefHallRules.DuelRoll(sim, camp.Id, duel.Tick) < duel.Ticks;
        Assert.Equal(won ? ChiefHallRules.WonReason : ChiefHallRules.LostReason, duel.Reason);
        Assert.Equal(won ? ChiefDuel.Won : ChiefDuel.Lost, world.Factions.ChiefHalls.Of(camp.Id).Duel);
        Assert.NotEqual(ChiefHallRules.DuelRoll(sim, camp.Id, duel.Tick), ChiefHallRules.DuelRoll(sim, camp.Id + 1, duel.Tick));
    }

    // Saved while he runs, the hall reads back and both games go on the same; a bad block is refused.
    [Fact]
    [Trait("Req", "FR-SAVE-01")]
    public void TheHallIsSavedAndReadBack()
    {
        (Simulation sim, SettlementRecord camp, EntityId chief) = OnTheMap();
        GameWorld world = sim.World!;
        CombatRules.Damage(sim, chief, Combatants.MaxHp(sim, chief) * 80 / 100, EntityId.None);
        sim.Step();
        Assert.True(world.Factions.ChiefHalls.Of(camp.Id) is { Rallied: true, FleeUntil: > 0 });

        Simulation copy = SiegeWorksTests.RoundTrip(sim);
        Assert.Equal(world.Factions.ChiefHalls.Halls, copy.World!.Factions.ChiefHalls.Halls);
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        for (int i = 0; i < 400; i++)
        {
            sim.Step();
            copy.Step();
        }

        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        Assert.Equal(ChiefFate.Fled, copy.World!.Factions.ChiefHalls.Of(camp.Id).Fate);

        Assert.Null(ChiefHallState.Read(copy, null));
        Assert.True(copy.World!.Factions.ChiefHalls.IsDefault);
        Assert.NotNull(ChiefHallState.Read(copy, [new ChiefHallDto(camp.Id, "lost", false, 0, "none", false)]));
        Assert.NotNull(ChiefHallState.Read(copy, [new ChiefHallDto(camp.Id, "fled", false, -1, "none", false)]));
        Assert.NotNull(ChiefHallState.Read(copy, [new ChiefHallDto(camp.Id, "none", false, 0, "none", false)]));
        Assert.NotNull(ChiefHallState.Read(copy, [new ChiefHallDto(999999, "fled", false, 0, "none", false)]));
        Assert.NotNull(ChiefHallState.Read(copy, [new ChiefHallDto(camp.Id, "fled", false, 0, "none", false), new ChiefHallDto(camp.Id, "fled", false, 0, "none", false)]));
        Assert.True(copy.World!.Factions.ChiefHalls.IsDefault);
    }

    // The game tells the hall in words: the news of each event, the refusals, the duel as a scene of ten seconds with its chance in words.
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void TheHallIsToldInWordsAndTheDuelIsAScene()
    {
        Dictionary<string, string[]> strings = Core.Tests.Content.LocalizationTests.ReadCsv(out _);
        void Translated(string key)
        {
            Assert.True(strings.TryGetValue(key, out string[]? cells), $"'{key}' is not in locale/strings.csv");
            Assert.NotEmpty(cells![1]);
            Assert.NotEmpty(cells[2]);
        }

        foreach (string why in new[] { ChiefHallRules.NoChief, ChiefHallRules.Dueled, ChiefHallRules.NotSurrounded })
        {
            Translated("ui.campaign.refused." + why);
        }

        foreach (string key in new[] { "rallied", "fleeing", "escaped", "fell", "yielded", "duel_won", "duel_lost" })
        {
            Translated("ui.chief_hall.event." + key);
        }

        foreach (string fate in ChiefHallState.FateNames.Skip(1))
        {
            Translated("ui.chief_hall.fate." + fate);
        }

        (Simulation sim, _, SettlementRecord camp) = PlayerRaidTestWorld.NewGame();
        var watcher = new Game.Cinema.MomentWatcher();
        watcher.Collect(sim, []);
        sim.World!.AddCampaignEvent(sim.Tick, CampaignEventKind.ChiefDuel, camp.Id, ChiefHallRules.WonReason, camp.Y * sim.World.Size + camp.X, 640);
        var moments = new List<Game.Cinema.Moment>();
        watcher.Collect(sim, moments);
        Game.Cinema.Moment duel = Assert.Single(moments, m => m.Kind == Game.Cinema.MomentKind.ChiefDuel);
        Assert.Equal((ChiefHallRules.WonReason, 640), (duel.Reason, duel.Amount));
        Game.Cinema.MomentCard card = Game.Cinema.MomentText.For(duel, "village", 100, Core.Tests.Sim.SimTestData.Real);
        foreach (string key in new[] { card.Herald!.Key, card.Chronicle!.Key, card.Title!.Key, card.Subtitle!.Key })
        {
            Translated(key);
        }

        Game.Cinema.CinemaFile cinema = Game.Cinema.CinemaFile.Parse(File.ReadAllText(Path.Combine(Core.Tests.Content.TestPaths.Root, "data", "ui", "cinema.json")));
        Assert.Equal(Game.Cinema.CinemaFile.SceneLevel, cinema.LevelOf(Game.Cinema.MomentKind.ChiefDuel));
        Assert.Equal(10f, cinema.Scenes.DuelSeconds);
    }

    // A new game whose first orc camp is a stronghold of a few warriors, on the map with the hero 30 tiles before it.
    private static (Simulation Sim, SettlementRecord Camp, EntityId Chief) OnTheMap()
    {
        (Simulation sim, _, SettlementRecord camp) = PlayerRaidTestWorld.NewGame();
        sim.Enqueue(new DevStrongholdCommand(camp.Id, 120)); // the developer's helper of the screenshots
        sim.Step();
        Assert.Equal((Stronghold, 120), (PlayerRaidTestWorld.Record(sim, camp.Id).Level, PlayerRaidTestWorld.Record(sim, camp.Id).Garrison));
        SettlementRecord now = PlayerRaidTestWorld.Materialize(sim, camp, 30);
        Assert.False(ChiefHallRules.DevMakeStronghold(sim, camp.Id, 10)); // not while it stands on the map
        Assert.True(ChiefHallRules.IsChiefLevel(sim.Content, now));
        EntityId chief = ChiefHallRules.ChiefOf(sim, sim.World!, now);
        Assert.NotEqual(EntityId.None, chief);
        return (sim, now, chief);
    }

    // A campaign of eight guards storming the stronghold of a few warriors (in its storm phase, the stronghold on the map).
    private static (Simulation Sim, SettlementRecord Camp, EntityId Chief) InTheStorm()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(8, food: 1200);
        MakeStronghold(sim, camp.Id, 60);
        Assert.Equal(CampaignRules.NoCampaign, CampaignRules.WhyNotOrder(sim, ChiefHallRules.DuelOrder, -1));
        Start(sim, camp.Id);
        StepUntil(sim, CampaignPhase.Camp, 8000);
        Assert.Equal(CampaignRules.NotNow, CampaignRules.WhyNotOrder(sim, ChiefHallRules.DuelOrder, -1));
        Order(sim, CampaignRules.AssaultOrder);
        Assert.Equal(CampaignPhase.Assault, Phase(sim));
        CombatTestWorld.StepUntil(sim, () => SettlementMaterializer.IsMaterialized(sim.World!, camp.Id), 200);
        SettlementRecord now = PlayerRaidTestWorld.Record(sim, camp.Id);
        EntityId chief = ChiefHallRules.ChiefOf(sim, sim.World!, now);
        Assert.NotEqual(EntityId.None, chief);
        return (sim, now, chief);
    }

    private static void MakeStronghold(Simulation sim, int camp, int garrison)
    {
        List<SettlementRecord> settlements = sim.World!.Factions.SettlementsList;
        int at = settlements.FindIndex(s => s.Id == camp);
        Assert.NotEqual(SettlementState.Active, settlements[at].State);
        settlements[at] = settlements[at] with { Level = Stronghold, Garrison = garrison };
    }

    // Four of the campaign and the hero put right around the chief.
    private static void Surround(Simulation sim, EntityId chief)
    {
        (int cx, int cy) = CombatTestWorld.TileOf(sim, chief);
        List<EntityId> fighters = Fighters(sim);
        Assert.True(fighters.Count >= 4, $"only {fighters.Count} of the campaign live");
        for (int i = 0; i < 4; i++)
        {
            (int x, int y) = CombatTestWorld.PassableNear(sim, cx + (i % 2 == 0 ? 1 : -1), cy + (i < 2 ? 1 : -1));
            CombatTestWorld.Put(sim, fighters[i], x, y);
        }

        (int hx, int hy) = CombatTestWorld.PassableNear(sim, cx, cy + 2);
        CombatTestWorld.Put(sim, sim.World!.HeroEntity, hx, hy);
    }

    // The garrison's first melee fighter (not the chief), put next to him.
    private static EntityId NearestOfGarrison(Simulation sim, SettlementRecord camp, EntityId chief)
    {
        GameWorld world = sim.World!;
        EntityId guard = SettlementMaterializer.GarrisonOf(sim, world, camp).First(f => f != chief && !sim.Content.Get<UnitDef>(world.Combatants.Get(f).Unit).IsRanged);
        (int cx, int cy) = CombatTestWorld.TileOf(sim, chief);
        (int x, int y) = CombatTestWorld.PassableNear(sim, cx + 2, cy);
        CombatTestWorld.Put(sim, guard, x, y);
        return guard;
    }
}
