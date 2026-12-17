using Core.Army;
using Core.Battle;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Jobs;
using Core.Raids;
using Core.Residents;
using Core.Save;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.Battle.BattleTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The wounded and the infirmary (concept rework step 4, wave 4.17, A3-29, P-346, ADR 0043): a share of the player's fallen fighters is carried
/// off by a hash roll and keeps its places; in the wagons of a campaign (none without room), in a bed of the infirmary (twice as fast with a healer)
/// or at home (longer, and it may die of its wounds); it rises again as the same person in its barracks; the hash and the save carry it.
/// </summary>
public sealed class WoundedTests
{
    private static WoundedDef Rules => SimTestData.Real.Combat.Wounded!;

    private static readonly Lazy<ContentCatalog> _allCarried = new(() => Combat("\"shareOfFallenPermille\": 400", "\"shareOfFallenPermille\": 1000"));
    private static readonly Lazy<ContentCatalog> _noneCarried = new(() => Combat("\"shareOfFallenPermille\": 400", "\"shareOfFallenPermille\": 0"));
    private static readonly Lazy<ContentCatalog> _homeDies = new(() => Combat("\"homeDeathPermille\": 200", "\"homeDeathPermille\": 1000"));
    private static readonly Lazy<ContentCatalog> _homeLives = new(() => Combat("\"homeDeathPermille\": 200", "\"homeDeathPermille\": 0"));

    [Fact]
    [Trait("Req", "A3-29")]
    public void TheDataIsTheProposal()
    {
        Assert.Equal((400, 2, 4, 6, 200, 2000, 6), (Rules.ShareOfFallenPermille, Rules.MinDays, Rules.MaxDays, Rules.HomeDays, Rules.HomeDeathPermille,
            Rules.HealerSpeedPermille, Rules.PlacesPerWagon));
        BuildingDef infirmary = SimTestData.Real.Buildings.Single(b => b.Id == "infirmary");
        Assert.Equal((3, 3), (infirmary.Footprint.Width, infirmary.Footprint.Height));
        Assert.Equal([6, 12], infirmary.Levels.Select(l => l.Beds));
        Assert.Equal(["town", "fortress"], infirmary.Levels.Select(l => l.Requirements.Single(r => r.Kind == Core.Buildings.Construction.EraRequirement).Value));
        Assert.All(SimTestData.Real.Buildings.Where(b => b.Id != "infirmary").SelectMany(b => b.Levels), l => Assert.Equal(0, l.Beds));
    }

    // The roll is a hash of the seed, the fighter and the tick: about the share is carried off, the days fall between the two ends, all of them.
    [Fact]
    [Trait("Req", "A3-29")]
    public void TheRollIsAHashAndHitsTheShare()
    {
        (Simulation sim, _, _) = Town();
        int carried = 0;
        var days = new HashSet<int>();
        for (int i = 1; i <= 2000; i++)
        {
            var entity = new EntityId(i, 1);
            carried += (int)(WoundedRules.Roll(sim, entity, 0) % 1000) < Rules.ShareOfFallenPermille ? 1 : 0;
            days.Add(Rules.MinDays + (int)(WoundedRules.Roll(sim, entity, 1) % (ulong)(Rules.MaxDays - Rules.MinDays + 1)));
            Assert.Equal(WoundedRules.Roll(sim, entity, 0), WoundedRules.Roll(sim, entity, 0));
        }

        Assert.InRange(carried, 700, 900);
        Assert.Equal([2, 3, 4], days.Order());
        Assert.NotEqual(WoundedRules.Roll(sim, new EntityId(5, 1), 0), WoundedRules.Roll(sim, new EntityId(5, 1), 1));
    }

    // In the city's defence a guard struck down is carried off (the share at 1000): the entity leaves, its record keeps its name, trade, house and
    // barracks; the events say «wounded», not «killed»; the battle's result counts it with the carried, not the fallen.
    [Fact]
    [Trait("Req", "A3-29")]
    public void AGuardStruckDownInTheDefenceIsCarriedOffAndTheResultCountsHim()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3, guards: 2, content: _allCarried.Value);
        GameWorld world = sim.World!;
        PartyRecord party = RaidTestWorld.ForceRaid(sim, 60);
        StepTo(sim, party.WarnTick - 1);
        BattleTheatre theatre = Assert.IsType<BattleTheatre>(BattleRules.OpenDefense(sim, party.Id));
        EntityId guard = world.Residents.Entities.ToArray().First(r => WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(world.Residents.Get(r).Profession)));
        Resident before = world.Residents.Get(guard);
        Assert.False(WoundedRules.WillCarry(sim, world, world.HeroEntity)); // the hero only goes down
        Assert.True(WoundedRules.WillCarry(sim, world, guard));
        Assert.True(WoundedRules.WillCarry(sim, world, guard)); // it only reads

        CombatRules.Damage(sim, guard, 100_000, EntityId.None);
        Assert.False(CombatRules.IsAlive(sim, guard));
        Step(sim); // the entity leaves with the tick's buffer
        Assert.False(world.Residents.Has(guard));
        WoundedRecord record = Assert.Single(world.Wounded.Records);
        Assert.Equal((before.Name, before.Profession, before.Home, before.HomeBarracks, WoundedPlace.Home, -1), (record.Name, record.Profession, record.Home,
            record.Barracks, record.Place, record.Party));
        Assert.InRange(record.Days, Rules.MinDays, Rules.MaxDays);
        Assert.Contains(world.ResidentEvents, e => e.Kind == ResidentEventKind.Wounded && e.Resident == guard);
        Assert.DoesNotContain(world.ResidentEvents, e => e.Kind == ResidentEventKind.Killed && e.Resident == guard);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.ResidentWounded && e.Subject == guard && e.Reason == "home");
        Assert.Equal(1, world.Wounded.Carried);

        StepUntil(sim, () => theatre.Phase == BattlePhase.Result, 2 * sim.Content.Raids.MaxSiegeTicks + 100);
        BattleResult result = Assert.IsType<BattleResult>(theatre.Result);
        Assert.Contains(result.Carried, c => c.Entity == guard);
        Assert.DoesNotContain(result.Fallen, c => c.Entity == guard);
        Assert.Equal(theatre.Ledger.CountOf(BattleLedgerKind.Fell), result.Fallen.Count + result.Carried.Count);
    }

    // With the share at 0 the fighter dies as before the wave.
    [Fact]
    [Trait("Req", "A3-29")]
    public void WithoutTheShareTheFallenDieAsBefore()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3, guards: 2, content: _noneCarried.Value);
        GameWorld world = sim.World!;
        PartyRecord party = RaidTestWorld.ForceRaid(sim, 60);
        StepTo(sim, party.WarnTick - 1);
        Assert.NotNull(BattleRules.OpenDefense(sim, party.Id));
        EntityId guard = world.Residents.Entities.ToArray().First(r => WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(world.Residents.Get(r).Profession)));
        Assert.False(WoundedRules.WillCarry(sim, world, guard));
        CombatRules.Damage(sim, guard, 100_000, EntityId.None);
        Assert.Equal(0, world.Wounded.Count);
        Assert.Contains(world.ResidentEvents, e => e.Kind == ResidentEventKind.Killed && e.Resident == guard);
    }

    // Outside a battle (no open theatre) a fighter dies as before.
    [Fact]
    [Trait("Req", "A3-29")]
    public void OutsideABattleNobodyIsCarriedOff()
    {
        (Simulation sim, _, EntityId guard) = Town(_allCarried.Value);
        Assert.False(WoundedRules.WillCarry(sim, sim.World!, guard));
    }

    // In a bed of the infirmary the wounded rises after its rolled days, in its barracks again; it kept its place there all along.
    [Fact]
    [Trait("Req", "A3-29")]
    public void InABedTheWoundedRisesAfterItsDaysAndIsBackInTheBarracks()
    {
        (Simulation sim, EntityId barracks, EntityId guard) = Town();
        EntityId infirmary = Infirmary(sim);
        GameWorld world = sim.World!;
        int roster = JobRules.RosterCount(world, barracks);
        int population = Core.Buildings.Construction.SettlementPopulation(sim);
        Resident before = world.Residents.Get(guard);

        Assert.Equal(WoundedPlace.Infirmary, WoundedRules.CarryOff(sim, world, guard, EntityId.None));
        sim.Step(); // the entity leaves with the tick's buffer
        WoundedRecord record = Assert.Single(world.Wounded.Records);
        Assert.Equal(infirmary, record.Bed);
        Assert.Equal((1, 6), (WoundedRules.BedsTaken(sim, infirmary), WoundedRules.BedsOf(sim, infirmary)));
        Assert.Equal(roster, JobRules.RosterCount(world, barracks)); // the place in the barracks is kept
        Assert.Equal(population - 1, Core.Buildings.Construction.SettlementPopulation(sim)); // the wounded is nobody in the town

        long hours = HoursUntil(sim, () => world.Wounded.Count == 0, record.Days * Calendar.HoursPerDay + 2);
        Assert.InRange(hours, (record.Days * Calendar.HoursPerDay) - 1, (record.Days * Calendar.HoursPerDay) + 1);
        EntityId risen = Risen(sim, before);
        Resident after = world.Residents.Get(risen);
        Assert.Equal((before.Name, before.Profession, before.Skills, barracks), (after.Name, after.Profession, after.Skills, after.HomeBarracks));
        Assert.Equal(roster, JobRules.RosterCount(world, barracks));
        Assert.Contains(world.ResidentEvents, e => e.Kind == ResidentEventKind.Recovered && e.Resident == risen);
        Assert.Equal(1, world.Wounded.Risen);
    }

    // A healer at work in the town halves the time in a bed.
    [Fact]
    [Trait("Req", "A3-29")]
    public void AHealerAtWorkHealsTheBedTwiceAsFast()
    {
        (Simulation sim, _, EntityId guard) = Town();
        Infirmary(sim);
        JobTestWorld.SpawnIdle(sim, sim.Content.Combat.Specialists!.Healer);
        GameWorld world = sim.World!;
        Assert.NotEmpty(Healing.Healers(sim));
        WoundedRules.CarryOff(sim, world, guard, EntityId.None);
        WoundedRecord record = Assert.Single(world.Wounded.Records);
        int half = record.Days * Calendar.HoursPerDay * 1000 / Rules.HealerSpeedPermille;
        long hours = HoursUntil(sim, () => world.Wounded.Count == 0, half + 2);
        Assert.InRange(hours, half - 1, half + 1);
    }

    // Without an infirmary the wounded lies at home homeDays, then rises — or dies of its wounds, as its roll said.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Req", "A3-29")]
    public void AtHomeTheWoundedLiesLongerAndMayDie(bool dies)
    {
        (Simulation sim, _, EntityId guard) = Town(dies ? _homeDies.Value : _homeLives.Value);
        GameWorld world = sim.World!;
        Resident before = world.Residents.Get(guard);
        int residents = world.Residents.Count;
        Assert.Equal(WoundedPlace.Home, WoundedRules.CarryOff(sim, world, guard, EntityId.None));
        Assert.Equal(dies, Assert.Single(world.Wounded.Records).DiesAtHome);

        int need = Rules.HomeDays * Calendar.HoursPerDay;
        long hours = HoursUntil(sim, () => world.Wounded.Count == 0, need + 2);
        Assert.InRange(hours, need - 1, need + 1);
        if (dies)
        {
            Assert.Equal((residents - 1, 1, 0), (world.Residents.Count, world.Wounded.Died, world.Wounded.Risen));
            Assert.Contains(world.ResidentEvents, e => e.Kind == ResidentEventKind.DiedOfWounds);
        }
        else
        {
            Assert.Equal((residents, 0, 1), (world.Residents.Count, world.Wounded.Died, world.Wounded.Risen));
            Assert.Equal(before.Name, world.Residents.Get(Risen(sim, before)).Name);
        }
    }

    // A wounded at home takes a bed once an infirmary stands; one whose infirmary is torn down lies at home again.
    [Fact]
    [Trait("Req", "A3-29")]
    public void TheWoundedAtHomeTakesABedThatFreesUp()
    {
        (Simulation sim, _, EntityId guard) = Town();
        GameWorld world = sim.World!;
        Assert.Equal(WoundedPlace.Home, WoundedRules.CarryOff(sim, world, guard, EntityId.None));
        EntityId infirmary = Infirmary(sim);
        HoursUntil(sim, () => world.Wounded.Records[0].Place == WoundedPlace.Infirmary, 2);
        Assert.Equal(infirmary, world.Wounded.Records[0].Bed);
        Assert.Equal((1, 6), WoundedRules.BedsInTown(sim));
    }

    // A serviceman of the levy rises a serviceman again.
    [Fact]
    [Trait("Req", "A3-29")]
    public void AServicemanRisesAServicemanAgain()
    {
        (Simulation sim, EntityId barracks, _) = Town(_homeLives.Value);
        GameWorld world = sim.World!;
        Assert.True(sim.Content.TryGetId("guard", out DefId guardId));
        int tile = Arrivals.MeetingTiles(sim)[0];
        EntityId man = ResidentRules.SpawnServiceman(sim, world, tile, guardId, 99);
        world.Levy.AddServiceman(man);
        Resident before = world.Residents.Get(man);
        WoundedRules.CarryOff(sim, world, man, EntityId.None);
        Assert.False(world.Levy.IsServiceman(man));
        Assert.True(Assert.Single(world.Wounded.Records).Serviceman);
        HoursUntil(sim, () => world.Wounded.Count == 0, (Rules.HomeDays * Calendar.HoursPerDay) + 2);
        Assert.True(world.Levy.IsServiceman(Risen(sim, before)));
        _ = barracks;
    }

    // A save in the middle of the care goes on tick for tick.
    [Fact]
    [Trait("Req", "A3-29")]
    [Trait("Req", "FR-SAVE-04")]
    public void ASaveInTheMiddleOfTheCareGoesOnAlike()
    {
        (Simulation sim, _, EntityId guard) = Town();
        Infirmary(sim);
        GameWorld world = sim.World!;
        EntityId other = world.Residents.Entities.ToArray().First(r => r != guard && !world.Levy.IsServiceman(r));
        WoundedRules.CarryOff(sim, world, guard, EntityId.None);
        WoundedRules.CarryOff(sim, world, other, EntityId.None);
        HoursUntil(sim, () => false, 10, fail: false);

        SaveLoadResult loaded = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation twin = loaded.Simulation!;
        Assert.Equal(world.Wounded.Records, twin.World!.Wounded.Records);
        Assert.Equal(sim.ComputeHashes().Entries, twin.ComputeHashes().Entries);
        long end = sim.Tick + (5L * sim.Calendar.TicksPerDay);
        while (sim.Tick < end)
        {
            sim.Step();
            twin.Step();
            if (sim.Tick % 50 == 0 || world.Wounded.Count != twin.World.Wounded.Count)
            {
                Assert.Equal(sim.ComputeHashes().Entries, twin.ComputeHashes().Entries);
            }
        }

        Assert.Equal(0, twin.World.Wounded.Count);
        Assert.Equal(sim.ComputeHashes().Entries, twin.ComputeHashes().Entries);
    }

    // A strange record is refused by the load.
    [Fact]
    [Trait("Req", "A3-29")]
    public void AStrangeRecordIsRefused()
    {
        (Simulation sim, _, EntityId guard) = Town();
        WoundedRules.CarryOff(sim, sim.World!, guard, EntityId.None);
        IReadOnlyList<WoundedDto> dto = Assert.IsAssignableFrom<IReadOnlyList<WoundedDto>>(sim.World!.Wounded.Write(sim.Content));
        Assert.Null(WoundedState.Read(sim, dto));
        Assert.NotNull(WoundedState.Read(sim, [dto[0] with { Place = "tent" }]));
        Assert.NotNull(WoundedState.Read(sim, [dto[0] with { Profession = "nobody" }]));
        Assert.NotNull(WoundedState.Read(sim, [dto[0] with { Days = 0 }]));
        Assert.NotNull(WoundedState.Read(sim, [dto[0] with { Party = 3 }])); // at home but with a campaign
        Assert.NotNull(WoundedState.Read(sim, [dto[0] with { Tick = sim.Tick + 1 }]));
        Assert.Null(WoundedState.Read(sim, null));
        Assert.Equal(0, sim.World.Wounded.Count);
    }

    // A campaign with a train carries its wounded in the wagons, never more than their places, and brings them home; a campaign without a train
    // leaves its fallen to die.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Req", "A3-29")]
    public void TheWagonsCarryTheCampaignsWoundedHome(bool train)
    {
        (Simulation sim, _, SettlementRecord camp, _) = CampaignTestWorld.NewGame(guards: 13, food: 1200);
        GameWorld world = sim.World!;
        PartyRecord party = CampaignTestWorld.Start(sim, camp.Id, wagon: train ? WagonSize.Medium : WagonSize.None);
        int most = 0;
        CampaignTestWorld.StepUntil(sim, CampaignPhase.March);
        int places = WoundedRules.WagonPlaces(sim, party.Id);
        Assert.Equal(train ? CampaignTestWorld.Party(sim).Train!.Wagons * Rules.PlacesPerWagon : 0, places);
        CampaignTestWorld.StepUntil(sim, CampaignPhase.Camp);
        CampaignTestWorld.Order(sim, CampaignRules.AssaultOrder);
        for (int tick = 0; tick < 40_000 && CampaignRules.TryGet(world, out _); tick++)
        {
            if (tick == 2500 && CampaignTestWorld.Phase(sim) == CampaignPhase.Assault)
            {
                CampaignTestWorld.Order(sim, CampaignRules.WithdrawOrder); // the fight long enough: home
            }

            sim.Step();
            most = Math.Max(most, WoundedRules.InWagon(sim, party.Id));
            Assert.All(world.Wounded.Records, r => Assert.Equal((WoundedPlace.Wagon, party.Id), (r.Place, r.Party)));
            Assert.True(WoundedRules.InWagon(sim, party.Id) <= places);
        }

        Assert.False(CampaignRules.TryGet(world, out _));
        if (!train)
        {
            Assert.Equal(0, world.Wounded.Carried);
            return;
        }

        Assert.True(world.Wounded.Carried > 0, "the assault carried somebody off");
        Assert.Equal(world.Wounded.Carried, most);
        HoursUntil(sim, () => world.Wounded.Records.All(r => r.Place != WoundedPlace.Wagon), 2);
        Assert.Equal(0, WoundedRules.CountAt(sim, WoundedPlace.Wagon));
        Assert.Equal(world.Wounded.Count, WoundedRules.CountAt(sim, WoundedPlace.Home));
    }

    private static ContentCatalog Combat(string from, string to) => SimTestData.WithFiles(("balance/combat.json", json =>
    {
        string edited = json.Replace(from, to, StringComparison.Ordinal);
        Assert.NotEqual(json, edited);
        return edited;
    }));

    // A village with a barracks and one guard of it (food for the days of care).
    private static (Simulation Sim, EntityId Barracks, EntityId Guard) Town(ContentCatalog? content = null)
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement(content);
        Residents.ResidentTestWorld.StoreFood(sim, storage, 400);
        CombatTestWorld.Village(sim);
        EntityId barracks = Buildings.BuildingTestWorld.Build(sim, "barracks");
        CombatTestWorld.Arm(sim, 1);
        Assert.Equal(1, JobTestWorld.Recruit(sim, barracks, 1));
        GameWorld world = sim.World!;
        EntityId guard = world.Residents.Entities.ToArray().First(r => world.Residents.Get(r).HomeBarracks == barracks);
        return (sim, barracks, guard);
    }

    private static EntityId Infirmary(Simulation sim)
    {
        Buildings.BuildingTestWorld.UnlockEraOf(sim, "infirmary");
        return Buildings.BuildingTestWorld.Build(sim, "infirmary");
    }

    // Steps whole hours until `done` (checked after each hour's tick of care); returns the hours taken.
    private static long HoursUntil(Simulation sim, Func<bool> done, int limit, bool fail = true)
    {
        long hour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
        for (int h = 1; h <= limit; h++)
        {
            long next = ((sim.Tick / hour) + 1) * hour;
            while (sim.Tick <= next)
            {
                sim.Step();
            }

            if (done())
            {
                return h;
            }
        }

        Assert.False(fail, $"not done within {limit} hours (tick {sim.Tick})");
        return limit;
    }

    // The resident risen from the wounds of `before`: its name and trade.
    private static EntityId Risen(Simulation sim, Resident before) =>
        sim.World!.Residents.Entities.ToArray().Last(r => sim.World.Residents.Get(r) is { } now && now.Name == before.Name && now.Profession == before.Profession);
}
