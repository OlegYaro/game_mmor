using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Pathfinding;
using Core.Raids;
using Core.Save;
using Core.Siege;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;

namespace Core.Tests.War;

/// <summary>
/// The M4 framework (slice C0, ADR 0014): the war state is in every game, empty until the slices fill it; the hero and the
/// residents are combatants from the start; the systems, hooks and rules exist with neutral answers; M4 commands are
/// turned down with an event until their slice; the tables and components survive a save byte for byte.
/// </summary>
public sealed class M4FrameworkTests
{
    private static Simulation NewGame(ulong seed = 0xC0) =>
        Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(seed, 64, Difficulty.Normal));

    private static DefId Id(string id) => SimTestData.Real.TryGetId(id, out DefId def) ? def : throw new KeyNotFoundException(id);

    [Fact]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Req", "FR-HERO-09")]
    public void ANewGameHasEmptyWarStateAndAHeroAtFullHealth()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;

        // The factions' table is set up (C1): this 64² map has no settlement sites.
        Assert.True(world.Factions.IsSetUp);
        FactionTableState factions = world.Factions.CaptureState();
        Assert.Equal(new FactionTableState(90_000, [FactionState.Fresh(1), FactionState.Fresh(2)], [new RelationPair(0, 1, []), new RelationPair(0, 2, [])], [], [], 1), factions);
        Assert.Equal(CombatState.Empty, world.Combat.CaptureState());
        Assert.Equal([world.HeroEntity], world.Combatants.Entities.ToArray());
        Combatant hero = world.Combatants.Get(world.HeroEntity);
        Assert.Equal(Combatant.Fresh(Id("unit_hero"), FactionIds.Player, SimTestData.Real.Hero.Health), hero);
        Assert.Equal(SimTestData.Real.Hero.Health, Combatants.MaxHp(sim, world.HeroEntity));
        Assert.True(CombatRules.IsAlive(sim, world.HeroEntity));
        Assert.Equal(0, world.CombatOrders.Count + world.PartyMembers.Count + world.Durabilities.Count + world.Ladders.Count);
        Assert.Empty(world.FactionEvents);
        Assert.Empty(world.CombatEvents);

        // A day of the systems changes nothing of the war state (no settlements to grow, no modifiers to fade).
        sim.Step(9000);
        // (Only the caravan schedule moves: the first caravan day has come and, with no center, the next try is later.)
        FactionTableState later = world.Factions.CaptureState();
        Assert.Equal(9000 + SimTestData.Real.Trade.RetryTicks, later.NextCaravanTick);
        Assert.Equal(factions, later with { NextCaravanTick = factions.NextCaravanTick });
        Assert.Equal(CombatState.Empty, world.Combat.CaptureState());
        Assert.Equal(hero, world.Combatants.Get(world.HeroEntity));
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    public void ResidentsFightAsTheUnitOfTheirProfession()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        EntityId guard = JobTestWorld.Spawn(sim, "guard");
        EntityId archer = JobTestWorld.Spawn(sim, "archer");
        EntityId farmer = JobTestWorld.Spawn(sim, "farmer");
        GameWorld world = sim.World!;

        int guardHp = CombatTestWorld.UnitHp(sim, "unit_guard");
        Assert.Equal(Combatant.Fresh(Id("unit_guard"), FactionIds.Player, guardHp), world.Combatants.Get(guard));
        Assert.Equal(Combatant.Fresh(Id("unit_archer"), FactionIds.Player, CombatTestWorld.UnitHp(sim, "unit_archer")), world.Combatants.Get(archer));
        Assert.Equal(Combatant.Fresh(Id("unit_villager"), FactionIds.Player, CombatTestWorld.UnitHp(sim, "unit_villager")), world.Combatants.Get(farmer));
        Assert.Equal(guardHp, Combatants.MaxHp(sim, guard));
        Assert.Equal(Id("unit_villager"), Combatants.UnitOfProfession(SimTestData.Real, Id("blacksmith")));

        // The combatant goes with the entity.
        sim.Enqueue(new DestroyEntityCommand(farmer));
        sim.Step();
        Assert.False(world.Combatants.Has(farmer));
        Assert.Equal(0, Combatants.MaxHp(sim, farmer));
    }

    [Fact]
    [Trait("Req", "FR-WAR-01")]
    public void TheWarSystemsRunInTheirPlaceOfTheTick()
    {
        string[] names = NewGame().Systems.Select(s => s.Name).ToArray();

        Assert.Equal(["clock", "commands", "construction", "tiles", "economy", "factions", "travel", "residents", "raid", "movement", "combat", "battle", "lairs", "jobs", "gather", "fog", "chief"], names);
        Assert.Equal(
            [Simulation.CalendarHashName, Simulation.RngHashName, Simulation.EntitiesHashName, Simulation.ComponentsHashName, Simulation.CommandsHashName,
                Simulation.GameHashName, Simulation.FogHashName, Simulation.TilesHashName, Simulation.ResidentsHashName, Simulation.JobsHashName,
                Simulation.EconomyHashName, Simulation.PoisHashName, Simulation.FactionsHashName, Simulation.CombatHashName],
            NewGame().ComputeHashes().Entries.Select(e => e.Name));
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-FAC-02")]
    public void HooksAndRulesGiveNeutralAnswersUntilTheirSlices()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        byte human = 1;
        byte orc = 2;

        // Slice C4: two grids that share the connectivity and differ only at gates (SiegeTests).
        Assert.Same(world.Pathfinder, world.PathfinderFor(PathSide.Player));
        Assert.NotSame(world.Pathfinder, world.PathfinderFor(PathSide.Ai));
        Assert.Same(world.Pathfinder.Connectivity, world.PathfinderFor(PathSide.Ai).Connectivity);
        Assert.Throws<ArgumentOutOfRangeException>(() => world.PathfinderFor((PathSide)2));
        Assert.Equal((PathSide.Player, PathSide.Ai), (PathSides.Of(FactionIds.Player), PathSides.Of(orc)));

        // Without fortifications the hooks of slice C4 answer like the default ones.
        ISiegeHooks hooks = world.SiegeHooks;
        Assert.Same(world.Walls, hooks);
        Assert.Equal(0, NoWallsSiegeHooks.Instance.RaiseAt(0) + NoWallsSiegeHooks.Instance.RangeBonus(world.HeroEntity) + hooks.RaiseAt(0));
        Assert.True(hooks.CanEnter(PathSide.Ai, 0, 1));
        Assert.True(hooks.LineOfFire(0, 100));
        Assert.Equal(0, hooks.CoverPermille(world.HeroEntity, world.HeroEntity));
        Assert.Equal(0, hooks.HeightDefenseBonus(world.HeroEntity, world.HeroEntity));
        Assert.False(hooks.IsClimbing(world.HeroEntity));
        Assert.Empty(hooks.DefenderPosts(sim, 1, CompassDirection.North));
        Assert.Same(AssaultPlan.None, hooks.PlanAssault(sim, 1, 0));

        // Relations are the races' start relations until C1 adds the modifiers.
        Assert.Equal((human, orc), (FactionIds.TryOfRace(SimTestData.Real, "human", out byte h) ? h : (byte)0, FactionIds.TryOfRace(SimTestData.Real, "orc", out byte o) ? o : (byte)0));
        Assert.Equal((20, -80, 0, 100), (RelationRules.Get(sim, FactionIds.Player, human), RelationRules.Get(sim, orc, FactionIds.Player), RelationRules.Get(sim, human, orc), RelationRules.Get(sim, orc, orc)));
        Assert.True(FactionRules.IsHostile(sim, FactionIds.Player, orc));
        Assert.False(FactionRules.IsHostile(sim, FactionIds.Player, human));
        Assert.False(FactionRules.IsHostile(sim, orc, orc));
        Assert.Throws<ArgumentOutOfRangeException>(() => RelationRules.Get(sim, 0, 3));
        Assert.False(RelationRules.Add(sim, FactionIds.Player, orc, Id("debug"), 0));
        Assert.Equal(("player", "orc"), (FactionIds.NameOf(SimTestData.Real, 0), FactionIds.NameOf(SimTestData.Real, orc)));
        Assert.False(FactionIds.TryParse(SimTestData.Real, "elf", out _));

        Assert.Empty(StrategicSettlements.All(world));
        Assert.False(StrategicSettlements.TryGet(world, 2, out _));
        Assert.False(StrategicSettlements.TryGetNearest(world, orc, 0, 0, out _));
        // Slice C3: the alarm goes on once (a second raise changes nothing).
        Assert.False(AlarmRules.IsOn(sim));
        Assert.True(AlarmRules.Raise(sim, AlarmReason.Manual));
        Assert.False(AlarmRules.Raise(sim, AlarmReason.Raid));
        Assert.True(AlarmRules.IsOn(sim));
        Assert.Equal(0, RaidRules.PartyOf(world, world.HeroEntity));
        Assert.False(RaidRules.BeginRetreat(sim, 1));
        Assert.Equal(SimTestData.Real.Hero.Health, world.Combatants.Get(world.HeroEntity).Hp);
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "FR-WAR-14")]
    public void ARaidOnASettlementThatIsNotThereIsTurnedDownWithAnEvent()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        Assert.DoesNotContain(world.Factions.Settlements, s => s.Id == 99);

        // Every M4 command is carried out since slice C6; set_raid_mode refuses a settlement that does not exist.
        ISimCommand[] commands =
        [
            CampaignSetCommand.Raid(99, "plunder"), // step 4, wave 4.13: set_raid_mode is campaign_set with the hero's raid
        ];

        sim.Step();
        foreach (ISimCommand command in commands)
        {
            sim.Enqueue(command);
        }

        sim.Step();
        var quiet = NewGame();
        quiet.Step(2);

        Assert.Equal(commands.Select(c => c.Kind), world.CombatEvents.Select(e => e.Name));
        Assert.All(world.CombatEvents, e => Assert.Equal((CombatEventKind.CommandRejected, PlayerRaidRules.NoSettlement), (e.Kind, e.Reason)));
        Assert.Equal(quiet.ComputeHashes().Entries.Where(e => e.Name != Simulation.CommandsHashName),
            sim.ComputeHashes().Entries.Where(e => e.Name != Simulation.CommandsHashName));
    }

    [Fact]
    [Trait("Req", "NFR-04")]
    public void PendingM4CommandsAreHashedByTheirPayload()
    {
        var a = new UnitSelection([new EntityId(1, 1), new EntityId(2, 3)]);
        var b = new UnitSelection([new EntityId(1, 1), new EntityId(2, 3)]);
        Assert.True(a == b);
        Assert.False(a != b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.Equal(new EntityId(2, 3), a[1]);
        Assert.Equal([new EntityId(1, 1), new EntityId(2, 3)], a.ToArray());
        Assert.Empty(default(UnitSelection));
        Assert.NotEqual(a, new UnitSelection([new EntityId(2, 3), new EntityId(1, 1)]));
        Assert.False(a.Equals((object)"units"));

        ISimCommand[] commands =
        [
            UnitOrderCommand.Move(a, 65), UnitOrderCommand.Move(a, 97), UnitOrderCommand.Attack(a, new EntityId(4, 1)),
            UnitOrderCommand.Attack(a, new EntityId(4, 2)), UnitOrderCommand.Hold(a), UnitOrderCommand.Release(a), UnitOrderCommand.Follow(a),
            UnitOrderCommand.Follow(new UnitSelection([new EntityId(1, 1)])), new SetAlarmCommand(true), new SetAlarmCommand(false),
            new HeroShelterCommand(true), new HeroShelterCommand(false), CampaignSetCommand.Raid(2, "plunder"), CampaignSetCommand.Raid(2, "take"),
            new DevSpawnUnitCommand("orc_warrior", "orc", 3, 3), new DevSpawnUnitCommand("orc_archer", "orc", 3, 3), new DevRelationCommand("orc", 10),
            new DevRelationCommand("human", 10), new DevForceRaidCommand("orc", 0), new DevForceRaidCommand("orc", 100),
            new DevKillCommand(new EntityId(4, 1)), new DevKillCommand(new EntityId(4, 2)),
        ];
        var hashes = new HashSet<ulong>();
        foreach (ISimCommand command in commands)
        {
            var sim = new Simulation(5, SimTestData.Real);
            sim.Enqueue(command);
            Assert.True(sim.ComputeHashes().TryGetHash(Simulation.CommandsHashName, out ulong hash));
            Assert.True(hashes.Add(hash), command.ToString());
            Assert.Equal(command, CommandDto.FromCommand(command).ToCommand());
        }

        Assert.Throws<ArgumentException>(() => new UnitOrderCommandDto([1, 2], [1], "hold", -1, 0, 0).ToCommand());
        Assert.Throws<ArgumentException>(() => new UnitOrderCommandDto([1], [1], "march", -1, 0, 0).ToCommand());
    }

    [Fact]
    [Trait("Req", "FR-WAR-16")]
    public void TheLatestFactionAndCombatEventsAreKept()
    {
        GameWorld world = NewGame().World!;

        for (int i = 0; i < GameWorld.FactionEventCapacity + 6; i++)
        {
            world.AddFactionEvent(i, FactionEventKind.RaidWarning, 2, 2, string.Empty, 0, 0, CompassDirection.SouthWest, i + 1125);
            world.AddCombatEvent(i, CombatEventKind.EnemyKilled, new EntityId(i, 1), EntityId.None, string.Empty, string.Empty, i, -1);
        }

        Assert.Equal(GameWorld.FactionEventCapacity, world.FactionEvents.Count);
        Assert.Equal(GameWorld.CombatEventCapacity, world.CombatEvents.Count);
        Assert.Equal((7L, 70L), (world.FactionEvents[0].Sequence, world.LastFactionEventSequence));
        Assert.Equal((6L, 1131L, CompassDirection.SouthWest), (world.FactionEvents[0].Tick, world.FactionEvents[0].AtTick, world.FactionEvents[0].Direction));
        Assert.Equal((70L, 69), (world.LastCombatEventSequence, world.CombatEvents[^1].X));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void FilledWarStateSurvivesSaveAndLoadByteForByte()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        EntityId guard = JobTestWorld.Spawn(sim, "guard");
        sim.Step(3);
        sim.Enqueue(new SpawnMarkerCommand(Simulation.TileCenter(3, 3)));
        sim.Enqueue(new SpawnMarkerCommand(Simulation.TileCenter(4, 3)));
        sim.Enqueue(UnitOrderCommand.Hold(new UnitSelection([guard])));
        sim.Step();
        EntityId[] markers = sim.Entities.Registry.AliveEntities().TakeLast(2).ToArray();
        sim.Enqueue(new SetAlarmCommand(true));
        SimulationState state = WithWarState(sim, guard, markers[0], markers[1], storage);
        Simulation loaded = Simulation.Restore(SimTestData.Real, state);

        byte[] first = SaveGame.ToBytes(loaded);
        SaveLoadResult again = SaveGame.Read(first, SimTestData.Real);
        Assert.True(again.Succeeded, again.Error?.Message);
        Assert.Equal(first, SaveGame.ToBytes(again.Simulation!));
        Assert.Null(loaded.ComputeHashes().FindFirstMismatch(again.Simulation!.ComputeHashes()));
        Assert.Equal(state.World!.Factions, again.Simulation!.World!.Factions.CaptureState());
        Assert.Equal(state.World.Combat, again.Simulation.World!.Combat.CaptureState());
        Assert.Equal(state.World.Combatants, again.Simulation.World.Combatants.GetEntries());
        Assert.Equal(state.World.CombatOrders, again.Simulation.World.CombatOrders.GetEntries());
        Assert.Equal(state.World.PartyMembers, again.Simulation.World.PartyMembers.GetEntries());
        Assert.Equal(state.World.Durabilities, again.Simulation.World.Durabilities.GetEntries());
        Assert.Equal(state.World.Ladders, again.Simulation.World.Ladders.GetEntries());

        // The tables are hashed: a different anger is a different factions hash, a projectile a different combat hash.
        Assert.True(StrategicSettlements.TryGet(again.Simulation.World, 2, out SettlementRecord camp));
        Assert.Equal(("orc_camp", 240), (FactionIds.RaceOf(SimTestData.Real, camp.Faction).SettlementLevels[camp.Level].Id, camp.Garrison));
        Assert.True(StrategicSettlements.TryGetNearest(again.Simulation.World, 2, 0, 0, out SettlementRecord nearest));
        Assert.Equal(2, nearest.Id);
        Assert.Equal(7, RaidRules.PartyOf(again.Simulation.World, markers[0]));
        Simulation other = Simulation.Restore(SimTestData.Real, state with
        {
            World = state.World with { Factions = state.World.Factions with { States = [state.World.Factions.States[0] with { Anger = 11 }] } },
        });
        Assert.Equal(Simulation.FactionsHashName, other.ComputeHashes().FindFirstMismatch(loaded.ComputeHashes()));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void InconsistentWarStateIsRejectedOnLoad()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        EntityId guard = JobTestWorld.Spawn(sim, "guard");
        sim.Enqueue(new SpawnMarkerCommand(Simulation.TileCenter(3, 3)));
        sim.Enqueue(new SpawnMarkerCommand(Simulation.TileCenter(4, 3)));
        sim.Step();
        EntityId[] markers = sim.Entities.Registry.AliveEntities().TakeLast(2).ToArray();
        SimulationState good = WithWarState(sim, guard, markers[0], markers[1], storage);
        WorldState w = good.World!;
        Simulation.Restore(SimTestData.Real, good);

        Combatant guardFighter = w.Combatants.Single(c => c.Entity == guard).Value;
        SimulationState[] bad =
        [
            good with { World = w with { Combatants = Replace(w.Combatants, guard, guardFighter with { Hp = CombatTestWorld.UnitHp(sim, "unit_guard") + 1 }) } },
            good with { World = w with { Combatants = Replace(w.Combatants, guard, guardFighter with { Faction = 2 }) } },
            good with { World = w with { Combatants = Replace(w.Combatants, guard, guardFighter with { Unit = Id("wood") }) } },
            good with { World = w with { Combatants = Replace(w.Combatants, guard, guardFighter with { Flags = (CombatantConditions)16 }) } },
            good with { World = w with { CombatOrders = [new ComponentEntry<CombatOrder>(storage, new CombatOrder(CombatOrderKind.Hold, -1, EntityId.None, CombatStance.Hold, 0))] } },
            good with { World = w with { PartyMembers = [new ComponentEntry<PartyMember>(markers[0], new PartyMember(9, PartyRole.Fighter))] } },
            good with { World = w with { Durabilities = [new ComponentEntry<Durability>(guard, new Durability(5, -1))] } },
            good with { World = w with { Factions = w.Factions with { Relations = [.. w.Factions.Relations.Reverse()] } } },
            good with { World = w with { Factions = w.Factions with { NextPartyId = 7 } } },
            good with { World = w with { Factions = w.Factions with { Settlements = [w.Factions.Settlements[0] with { Level = 3 }] } } },
            good with { World = w with { Combat = w.Combat with { Alarm = AlarmState.Off with { Reason = AlarmReason.Raid } } } },
            good with { World = w with { Combat = w.Combat with { NextProjectileId = 1 } } },
        ];

        foreach (SimulationState state in bad)
        {
            Assert.Throws<ArgumentException>(() => Simulation.Restore(SimTestData.Real, state));
        }
    }

    // The settlement's state with every M4 part filled by hand (the slices that fill them come later): an orc camp, both
    // pairs of relations with a modifier, a marching raid of party 7 whose fighter is a marker with a combatant, an order for
    // the guard, a ladder (the second marker), the alarm on and a projectile in flight. The durability sits on the storage
    // only to fill the store (a gate will carry it, C4).
    private static SimulationState WithWarState(Simulation sim, EntityId guard, EntityId fighter, EntityId ladder, EntityId storage)
    {
        SimulationState state = sim.CaptureState();
        WorldState world = state.World!;
        long tick = state.Tick;
        int tile = (3 * world.MapSize) + 3;
        var factions = new FactionTableState(
            90_000,
            [new FactionState(1, 0, -1, 0, -1), new FactionState(2, 120, 1100, 0, -1)],
            [
                new RelationPair(0, 1, [new RelationModifier(Id("trade"), 0, 1, 0)]),
                new RelationPair(0, 2, [new RelationModifier(Id("debug"), 0, -10, 1), new RelationModifier(Id("raid_loot"), 2, -50, tick)]),
            ],
            [new SettlementRecord(2, 2, 40, 50, 0, 240, 20, SettlementState.Strategic, -1, AssaultMode.None, -1)],
            [new PartyRecord(7, 2, PartyKind.Raid, 2, 1, 90, [new PartyUnitCount(Id("orc_warrior"), 3)], PartyState.Marching, 1, 2, 5000, 3875, tile, 3, -1)],
            8);
        var combat = new CombatSnapshot(new AlarmState(true, AlarmReason.Manual, tick, -1),
            [new Projectile(3, guard, fighter, tile, tick + 4, 2, 2, 4)], 4);
        return state with
        {
            World = world with
            {
                Combatants =
                [
                    .. world.Combatants.Where(c => c.Entity != guard),
                    new ComponentEntry<Combatant>(guard, new Combatant(Id("unit_guard"), 0, 41, 3, fighter, tick + 2, tick, CombatantConditions.None)),
                    new ComponentEntry<Combatant>(fighter, new Combatant(Id("orc_warrior"), 2, 70, 0, EntityId.None, tick + 1, -1, CombatantConditions.Climbing | CombatantConditions.Fleeing)),
                ],
                CombatOrders = [new ComponentEntry<CombatOrder>(guard, new CombatOrder(CombatOrderKind.Move, tile, EntityId.None, CombatStance.Hold, tick))],
                PartyMembers = [new ComponentEntry<PartyMember>(fighter, new PartyMember(7, PartyRole.LadderCarrier))],
                Durabilities = [new ComponentEntry<Durability>(storage, new Durability(400, tick))],
                Ladders = [new ComponentEntry<Ladder>(ladder, new Ladder(tile + 1, tile, 40, 7, LadderState.Placing, 5))],
                Factions = factions,
                Combat = combat,
            },
        };
    }

    private static ComponentEntry<Combatant>[] Replace(IReadOnlyList<ComponentEntry<Combatant>> entries, EntityId entity, Combatant value) =>
        [.. entries.Select(e => e.Entity == entity ? new ComponentEntry<Combatant>(entity, value) : e)];
}
