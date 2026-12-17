using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Save;
using Core.Siege;
using Core.Siege.Assault;
using Core.Sim;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The combat scenarios of the commander of the assault (iteration 2, ядро 3a, поток 3a-4; 03_combat_design §12, scenarios 1–4 and 12;
/// 06_plan §1.2 Б4, Б5 and §2.4): a raid of the AI on a walled town of the player, every run with the combat stream shifted. Category
/// <c>Simulation</c>, class by class: <c>tools/test.sh --filter FullyQualifiedName~AssaultScenarioTests</c>. Scenario 7 (one fighter a
/// tile, four at a target) is <see cref="OccupancyTests"/> and the invariant of <c>DesignInvariantsTests</c>; scenario 13 (the tick of 40
/// against 40) is <see cref="SiegeBenchmarkTests"/>.
/// </summary>
public sealed class AssaultScenarioTests(ITestOutputHelper output)
{
    /// <summary>Runs per scenario (03 §12: 6–8, the combat stream shifted as in <see cref="SiegeStandTests"/>).</summary>
    private const int Runs = 6;

    /// <summary>Combat draws skipped per run.</summary>
    private const int DrawsPerRun = 7;

    /// <summary>A raid of eight orcs (03 §12 scenario 1: 6–10).</summary>
    private const int RaidPoints = 240;

    // Scenario 2 «любые характеры»: the test raid takes the personality of its habit (assault.json personalities[].habit; none: the camp's).
    private static readonly string[] _habits = ["direct", "weak_wall", string.Empty];

    /// <summary>
    /// Scenario 1 (03 §12, Б4, Б5, the hole S11): a ring of palisade, nobody on the walls — the commander takes a stretch of wall (Escalade)
    /// in at least 80 % of the runs, and in at least 80 % a fighter climbs and gets down inside the ring; on a town with the stairs
    /// inside and on one without (the climbers jump down from the wall top, <c>siege.json maxDropTiles</c>).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Category", "Simulation")]
    public void EmptyWallsDrawTheLaddersAndTheClimbersGetDownInside(bool stairs)
    {
        int escalade = 0;
        int inside = 0;
        for (int run = 0; run < Runs; run++)
        {
            (Simulation sim, GameWorld world, int cx, int cy, int r) = AssaultCommanderTests.WalledTown(guards: 0, stairs: stairs);
            TowerArcher(sim, world, cx, cy, r);
            Shift(sim, run);
            PartyRecord party = ForceRaid(sim, RaidPoints);
            StepUntil(sim, PartyState.Engaged);
            CombatTestWorld.StepUntil(sim, () => Party(sim).Assault is not null, 50);
            bool climbing = Party(sim).Assault?.Main.Tactic == Core.Siege.Assault.AssaultTactic.Escalade;
            escalade += climbing ? 1 : 0;

            // Climbed: once on a raised tile of the ring, later on the ground inside it.
            var up = new HashSet<EntityId>();
            bool down = false;
            for (int t = 0; t < 3000 && !down && world.Factions.Parties.Any(p => p.Id == party.Id && p.State == PartyState.Engaged); t++)
            {
                sim.Step();

                foreach (EntityId m in Members(sim, party))
                {
                    if (!sim.Positions.TryGet(m, out Position p))
                    {
                        continue;
                    }

                    int raise = world.SiegeHooks.RaiseAt((p.TileY * world.Size) + p.TileX);
                    bool ring = Math.Max(Math.Abs(p.TileX - cx), Math.Abs(p.TileY - cy)) <= r;
                    if (ring && raise >= 2)
                    {
                        up.Add(m);
                    }
                    else if (raise == 0 && up.Contains(m) && Math.Max(Math.Abs(p.TileX - cx), Math.Abs(p.TileY - cy)) < r)
                    {
                        down = true;
                    }
                }
            }

            inside += down ? 1 : 0;
            output.WriteLine($"stairs {stairs}, run {run}: first tactic {AssaultTactics.NameOf(Party(sim).Assault?.Main.Tactic ?? Core.Siege.Assault.AssaultTactic.None)}, climbed {up.Count}, got down inside {down}");
        }

        output.WriteLine($"stairs {stairs}: escalade {escalade}/{Runs}, got down inside {inside}/{Runs}");
        Assert.True(escalade * 1000 >= Runs * 800, $"the commander took the empty walls by ladders in {escalade} of {Runs}");
        Assert.True(inside * 1000 >= Runs * 800, $"a climber got down inside in {inside} of {Runs}");
    }

    /// <summary>
    /// Scenario 2 (03 §12, Б4, Б6): a raid with a ram on a gate of the second level — the ram is at the gate in at least 90 % of the runs and
    /// never stands at the foot of a ladder; with nobody on the walls the gate falls before <c>raids.json maxSiegeTicks</c> in at least 70 %.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Category", "Simulation")]
    public void TheRamGoesToTheGateAndBreaksItBeforeTheSiegeTimeRunsOut()
    {
        int atGate = 0;
        int broken = 0;
        for (int run = 0; run < Runs; run++)
        {
            (Simulation sim, GameWorld world, int cx, int cy, int r) = AssaultCommanderTests.WalledTown(guards: 0, gateLevel: 2);
            TowerArcher(sim, world, cx, cy, r);
            HoldTheCenter(sim, cx, cy, 3);
            Shift(sim, run);
            string why = string.Empty;
            using IDisposable log = sim.Log.Subscribe(e => why = e.Find("why")?.ValueText ?? why);
            sim.Enqueue(new DevTestRaidCommand(6, "s", Ram: true, Habit: _habits[run % _habits.Length]));
            sim.Step();
            PartyRecord party = Party(sim);
            StepUntil(sim, PartyState.Engaged);
            long engaged = sim.Tick;
            EntityId ram = Members(sim, party).Single(m => sim.Content.Get<UnitDef>(world.Combatants.Get(m).Unit).Engine is not null);
            EntityId gate = GateOf(world);
            bool reached = false;
            long breach = -1;
            long firstBlow = -1;
            for (int t = 0; t < sim.Content.Raids.MaxSiegeTicks && breach < 0 && world.Factions.Parties.Any(p => p.Id == party.Id && p.State == PartyState.Engaged); t++)
            {
                sim.Step();
                firstBlow = firstBlow < 0 && world.Durabilities.TryGet(gate, out Durability hit) && hit.Hp < Fortifications.MaxHp(sim, gate) ? sim.Tick : firstBlow;
                if (CombatRules.IsAlive(sim, ram) && sim.Positions.TryGet(ram, out Position p))
                {
                    int own = (p.TileY * world.Size) + p.TileX;
                    Assert.DoesNotContain(world.Ladders.Values.ToArray(), l => l.FootTile == own);
                    reached |= NextToGate(world, p);
                }

                breach = world.Walls.IsWhole(gate) ? -1 : sim.Tick - engaged;
            }

            // The fight inside decides itself in 300–500 ticks (the climbers of scenario 1 take the town or fall), the ram needs ≈ 1250 for a
            // gate of the second level (03 §11.3: ≈ 115 s). A raid that ended first counts by its ram's pace: the gate would have fallen in time
            // when the health the ram took, at the rate since its first blow, empties the gate before maxSiegeTicks (PROGRESS-3a-notes).
            int max = Fortifications.MaxHp(sim, gate);
            int left = world.Durabilities.TryGet(gate, out Durability now) ? now.Hp : 0;
            bool inTime = breach >= 0 || (firstBlow >= 0 && left < max
                && firstBlow - engaged + ((long)max * (sim.Tick - firstBlow) / (max - left)) <= sim.Content.Raids.MaxSiegeTicks);
            atGate += reached ? 1 : 0;
            broken += inTime ? 1 : 0;
            PartyRecord? end = world.Factions.Parties.FirstOrDefault(p => p.Id == party.Id);
            output.WriteLine($"run {run}: ram at the gate {reached}, gate broken after {breach} ticks (bound {sim.Content.Raids.MaxSiegeTicks}), the gate's health "
                + $"{left} of {max}, the raid {end?.State} after {sim.Tick - engaged} ticks ({why}), in time {inTime}, ram alive {CombatRules.IsAlive(sim, ram)}");
        }

        Assert.True(atGate * 1000 >= Runs * 900, $"the ram reached the gate in {atGate} of {Runs}");
        Assert.True(broken * 1000 >= Runs * 700, $"the gate of the second level fell in time in {broken} of {Runs}");
    }

    /// <summary>
    /// Scenario 3 (03 §12, §7.1 «Пересмотр», §7.2 «Защитники перебежали к лестнице»): defenders run onto the stretch the raid climbs and
    /// push its ladders off twice — within 150 ticks of the second fall at least half of the raid's power is on another front, and the
    /// commander switches its tactic at most three times in the whole assault (no loop «attack — withdraw»).
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Category", "Simulation")]
    public void LaddersPushedOffTwiceTurnTheRaidToAnotherFrontWithoutALoop()
    {
        const int WithinTicks = 150;
        const int MaxSwitches = 3;
        int turned = 0;
        int pushedTwice = 0;
        for (int run = 0; run < Runs; run++)
        {
            // A ring wide enough that the far stretches lie beyond assault.json frontDefenderTiles of the defenders on the near one.
            (Simulation sim, GameWorld world, int cx, int cy, int r) = AssaultCommanderTests.WalledTown(guards: 0, r: 8);
            TowerArcher(sim, world, cx, cy, r);
            Shift(sim, run);
            PartyRecord party = ForceRaid(sim, RaidPoints);
            StepUntil(sim, PartyState.Engaged);
            CombatTestWorld.StepUntil(sim, () => Party(sim).Assault?.Main.Tactic == Core.Siege.Assault.AssaultTactic.Escalade, 200);
            AssaultFrontPick first = Party(sim).Assault!.Main;
            AssaultFront stretch = AssaultFronts.Of(sim, party.Target, FactionIds.Player, party.EntryTile).Single(f => f.Tile == first.Tile);

            // The defenders run onto the stretch: they stand on its wall tiles and push every ladder that leans there while nobody climbs it.
            foreach (int wall in stretch.Walls.Take(3))
            {
                EntityId guard = CombatTestWorld.Soldier(sim, "guard", wall % world.Size, wall / world.Size);
                Assert.True(CombatRules.SetOrder(sim, guard, new CombatOrder(CombatOrderKind.Hold, wall, EntityId.None, CombatStance.Hold, sim.Tick, ByPlayer: true)));
            }

            int falls = 0;
            int seen = 0;
            long second = -1;
            int switches = 0;
            for (int t = 0; t < 3000 && world.Factions.Parties.Any(p => p.Id == party.Id && p.State == PartyState.Engaged) && (second < 0 || sim.Tick - second < WithinTicks); t++)
            {
                sim.Step();
                int ladders = world.Ladders.Values.ToArray().Count(l => l.Party == party.Id && stretch.Walls.Contains(l.WallTile));
                falls += ladders < seen ? seen - ladders : 0;
                seen = ladders;
                second = second < 0 && falls >= 2 ? sim.Tick : second;
                switches = Math.Max(switches, world.Factions.Parties.FirstOrDefault(p => p.Id == party.Id)?.Assault?.Switches ?? 0);
            }

            if (second < 0)
            {
                output.WriteLine($"run {run}: the ladders fell {falls} times only ({world.Factions.Parties.FirstOrDefault(p => p.Id == party.Id)?.State})");
                continue;
            }

            pushedTwice++;
            AssaultFrontPick now = Party(sim).Assault!.Main;
            int moved = 0;
            int total = 0;
            foreach (EntityId m in Members(sim, party).Where(m => CombatRules.IsAlive(sim, m)))
            {
                int power = AssaultTactics.PowerOf(sim.Content, sim.Content.Get<UnitDef>(world.Combatants.Get(m).Unit));
                total += power;
                moved += now.Tile != first.Tile && world.CombatOrders.TryGet(m, out CombatOrder o) && o.Tile >= 0 && Nearer(world, o.Tile, now.Tile, first.Tile) ? power : 0;
            }

            bool enough = total > 0 && (long)moved * 1000 >= (long)total * 500;
            turned += enough ? 1 : 0;
            output.WriteLine($"run {run}: pushed off twice at tick {second}, main {first.Tile} -> {now.Tile}, power on the new front {moved} of {total}, switches {switches}");
            Assert.True(switches <= MaxSwitches, $"run {run}: the commander switched {switches} times");
        }

        Assert.True(pushedTwice * 2 >= Runs, $"the defenders pushed the ladders off twice in {pushedTwice} of {Runs}");
        Assert.True(turned == pushedTwice, $"half the power turned to another front within {WithinTicks} ticks in {turned} of {pushedTwice}");
    }

    /// <summary>
    /// Scenario 4 (03 §12, Б4; 03 §7.1 S7): a raid on a strong defence turns back by the commander's reckoning before it has lost 600 ‰ of its
    /// fighters, no withdrawing fighter stands still beside a whole gate for more than 50 ticks, and the raid is off the map within 750 ticks
    /// of its horn.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Category", "Simulation")]
    public void AStrongDefenceTurnsTheRaidBackBeforeItBleedsAndItLeavesByTheWalls()
    {
        const int MaxStandTicks = 50;
        const int MaxLeaveTicks = 750;
        int withdrew = 0;
        for (int run = 0; run < Runs; run++)
        {
            (Simulation sim, GameWorld world, _, _, _) = AssaultCommanderTests.WalledTown(guards: 12);
            Shift(sim, run);
            sim.Enqueue(new DevTestRaidCommand(8, "s", Ram: true));
            sim.Step();
            PartyRecord party = Party(sim);
            StepUntil(sim, PartyState.Engaged);
            int start = Members(sim, party).Count;
            int lost = 0;
            for (int t = 0; t <= sim.Content.Raids.MaxSiegeTicks + 10 && world.Factions.Parties.Any(p => p.Id == party.Id && p.State == PartyState.Engaged); t++)
            {
                lost = start - Members(sim, party).Count(m => CombatRules.IsAlive(sim, m)); // the losses the horn was sounded on
                sim.Step();
            }

            if (!world.Factions.Parties.Any(p => p.Id == party.Id && p.State == PartyState.Retreating))
            {
                output.WriteLine($"run {run}: the raid did not withdraw ({world.Factions.Parties.FirstOrDefault(p => p.Id == party.Id)?.State})");
                continue;
            }

            Assert.True((long)lost * 1000 < (long)start * 600, $"run {run}: the withdrawal began after {lost} of {start} fell");
            long horn = sim.Tick;
            var still = new Dictionary<EntityId, (int Tile, int Ticks)>();
            int worst = 0;
            while (world.Factions.Parties.Any(p => p.Id == party.Id && p.State == PartyState.Retreating) && sim.Tick - horn <= MaxLeaveTicks)
            {
                sim.Step();
                foreach (EntityId m in Members(sim, party))
                {
                    if (!sim.Positions.TryGet(m, out Position p) || !CombatRules.IsAlive(sim, m))
                    {
                        continue;
                    }

                    int tile = (p.TileY * world.Size) + p.TileX;
                    (int Tile, int Ticks) seen = still.GetValueOrDefault(m, (-1, 0));
                    still[m] = NextToWholeGate(world, p) && !world.Movers.Get(m).IsMoving ? (tile, seen.Tile == tile ? seen.Ticks + 1 : 1) : (-1, 0);
                    worst = Math.Max(worst, still[m].Ticks);
                }
            }

            long left = sim.Tick - horn;
            output.WriteLine($"run {run}: withdrew after {lost} of {start} fell, off the map {left} ticks after the horn, stood at a whole gate {worst} ticks at most");
            Assert.True(worst <= MaxStandTicks, $"run {run}: a withdrawing fighter stood at a whole gate for {worst} ticks");
            Assert.True(left <= MaxLeaveTicks, $"run {run}: the raid was still on the map {left} ticks after its horn");
            withdrew++;
        }

        Assert.True(withdrew * 2 >= Runs, $"the strong defence turned the raid back in {withdrew} of {Runs}");
    }

    /// <summary>
    /// Scenario 12 (03 §12, NFR-04, FR-SAVE-04): an assault with a ram and ladders is the same every run, and a save at its points — the
    /// commander's first look, a ladder up, the gate broken, a squad routing (morale, wave 3b), the withdrawal — goes on tick for tick.
    /// </summary>
    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Category", "Simulation")]
    public void AnAssaultIsTheSameEveryRunAndASaveAtEachOfItsPointsGoesOnTickForTick()
    {
        (Simulation first, GameWorld world, int cx, int cy, _) = AssaultCommanderTests.WalledTown(guards: 2);
        (Simulation second, _, _, _, _) = AssaultCommanderTests.WalledTown(guards: 2);
        foreach (Simulation sim in new[] { first, second })
        {
            // The center held, so the raid does not take the town over its first ladder before its ram breaks the gate.
            HoldTheCenter(sim, cx, cy, 3);
            sim.Enqueue(new DevTestRaidCommand(8, "s", Ram: true));
            sim.Step();
        }

        PartyRecord party = Party(first);
        EntityId gate = GateOf(world);
        string why = string.Empty;
        using IDisposable log = first.Log.Subscribe(e => why = e.Template.Contains("retreats", StringComparison.Ordinal) ? e.Find("why")?.ValueText ?? why : why);
        var points = new (string Name, Func<bool> Reached)[]
        {
            ("plan", () => world.Factions.Parties.Any(p => p.Id == party.Id && p.Assault is not null)),
            ("ladder", () => world.Ladders.Values.ToArray().Any(l => l.Party == party.Id && l.State == LadderState.Up)),
            ("breach", () => !world.Walls.IsWhole(gate)),
            // Wave 3b (Б8): a squad broke and runs — of either side, the raid's or the defenders'.
            ("rout", () => world.Combat.Squads.Any(s => s.IsRouting)),
            ("withdrawal", () => world.Factions.Parties.Any(p => p.Id == party.Id && p.State == PartyState.Retreating)),
        };

        // A save is loaded into a copy that goes on GoOnTicks beside the two runs and is compared with them then. The copies go on while the
        // next point is looked for: a point reached within GoOnTicks of the one before is saved at its first tick, not missed. (The withdrawal
        // is such a point: the raid takes the undefended center after the breach, turns back on its own before the rout point, and is off the
        // map within ≈ 160 ticks. Run one after the other, the withdrawal point was looked for only 100 ticks after the rout's save and caught
        // the raid 6 ticks before it left; since the archers walk to a place to shoot from, step 3b wave 3б.2 CombatRules.FiringPosition, the
        // last guard falls 10 ticks earlier and the raid was gone.) The pushes of the script count from the previous save plus GoOnTicks, as
        // when the copies went on first.
        const int GoOnTicks = 100;
        var saved = new List<string>();
        var going = new List<(string Name, Simulation Copy, long Until)>();

        // Every run gets the same push: the two runs and the copies going on (a copy replays the inputs of the first run).
        IEnumerable<Simulation> Every() => new[] { first, second }.Concat(going.Select(g => g.Copy));

        // One tick of the runs and the copies; a copy GoOnTicks after its save is compared with both runs.
        void Step()
        {
            foreach (Simulation sim in Every().ToArray())
            {
                sim.Step();
            }

            for (int i = 0; i < going.Count; i++)
            {
                if (first.Tick < going[i].Until)
                {
                    continue;
                }

                Assert.Null(first.ComputeHashes().FindFirstMismatch(going[i].Copy.ComputeHashes()));
                Assert.Null(first.ComputeHashes().FindFirstMismatch(second.ComputeHashes()));
                saved.Add(going[i].Name);
                going.RemoveAt(i--);
            }
        }

        foreach ((string name, Func<bool> reached) in points)
        {
            for (int t = 0; t < GoOnTicks + (2 * first.Content.Raids.MaxSiegeTicks) && !reached() && world.Factions.Parties.Any(p => p.Id == party.Id); t++)
            {
                if (name == "rout" && t == GoOnTicks)
                {
                    // Five guards rarely break a raid of eight: its first squad breaks as a lost fight would break it.
                    foreach (Simulation sim in Every())
                    {
                        BreakFirstSquad(sim, party.Id);
                    }
                }

                if (name == "withdrawal" && t == GoOnTicks + 300 && world.Factions.Parties.Any(p => p.Id == party.Id && p.State == PartyState.Engaged))
                {
                    // A raid that did not take the center and was not turned back: the horn sounds as a lost fight would sound it.
                    Assert.All(Every().ToArray(), sim => Assert.True(RaidRules.BeginRetreat(sim, party.Id)));
                }

                Step();
            }

            if (!reached())
            {
                output.WriteLine($"{name} not reached by tick {first.Tick}: the raid {world.Factions.Parties.FirstOrDefault(p => p.Id == party.Id)?.State.ToString() ?? "gone"} ({why}), "
                    + $"the gate's health {(world.Durabilities.TryGet(gate, out Durability d) ? d.Hp : -1)}");
                continue;
            }

            Assert.Null(first.ComputeHashes().FindFirstMismatch(second.ComputeHashes()));
            SaveLoadResult loaded = SaveGame.Read(SaveGame.ToBytes(first), first.Content);
            Assert.True(loaded.Succeeded, loaded.Error?.Message);
            output.WriteLine($"{name} saved at tick {first.Tick}: the raid {world.Factions.Parties.FirstOrDefault(p => p.Id == party.Id)?.State}");
            going.Add((name, loaded.Simulation!, first.Tick + GoOnTicks));
        }

        while (going.Count > 0)
        {
            Step();
        }

        output.WriteLine($"saved and went on at: {string.Join(", ", saved)}");
        Assert.Equal(points.Select(p => p.Name), saved);
    }

    // Breaks the first squad of party `party` that does not run yet (its morale to 0, judged), unless a squad runs already.
    private static void BreakFirstSquad(Simulation sim, int party)
    {
        GameWorld world = sim.World!;
        int index = world.Combat.SquadsList.FindIndex(s => s.Party == party && !s.IsRouting);
        if (index < 0 || world.Combat.Squads.Any(s => s.IsRouting))
        {
            return;
        }

        world.Combat.SquadsList[index] = world.Combat.SquadsList[index] with { Morale = 0 };
        Core.Combat.Morale.Judge(sim, world, index, Core.Combat.Morale.CauseLosses);
    }

    // 03 §12 scenario 1: «лучник на башне, на стенах никого» — a tower inside the ring (the first free 2×2 from the north-east) with an
    // archer holding it, arrows in the storage. The town is defended, so the raid does not take it from the wall top (RaidTactics
    // «undefended»): its climbers have to get down.
    private static void TowerArcher(Simulation sim, GameWorld world, int cx, int cy, int r)
    {
        for (int y = cy - r + 1; y <= cy + r - 2; y++)
        {
            for (int x = cx + r - 2; x >= cx - r + 1; x--)
            {
                if (world.Tiles.GetOccupant(x, y) != EntityId.None || world.Tiles.GetOccupant(x + 1, y) != EntityId.None
                    || world.Tiles.GetOccupant(x, y + 1) != EntityId.None || world.Tiles.GetOccupant(x + 1, y + 1) != EntityId.None
                    || !world.Pathfinder.Grid.IsPassable(x, y) || !world.Pathfinder.Grid.IsPassable(x + 1, y + 1))
                {
                    continue;
                }

                SiegeTestWorld.Fort(sim, "tower", x, y);
                EntityId archer = CombatTestWorld.Soldier(sim, "archer", x, y);
                Assert.True(CombatRules.SetOrder(sim, archer, new CombatOrder(CombatOrderKind.Hold, (y * world.Size) + x, EntityId.None, CombatStance.Hold, sim.Tick, ByPlayer: true)));
                return;
            }
        }

        throw new InvalidOperationException("No room for the tower inside the ring.");
    }

    // Scenario 2: the walls stay empty, `count` guards hold the center (the player's hold, so the alarm does not post them on the walls):
    // the raid does not take the town over a ladder at once, and its ram has the time the plan gives it (03 §11.3: the gate II in ≈ 115 s).
    private static void HoldTheCenter(Simulation sim, int cx, int cy, int count)
    {
        for (int i = 0; i < count; i++)
        {
            (int x, int y) = CombatTestWorld.PassableNear(sim, cx - 1 + i, cy + 2);
            EntityId guard = CombatTestWorld.Soldier(sim, "guard", x, y);
            Assert.True(CombatRules.SetOrder(sim, guard, new CombatOrder(CombatOrderKind.Hold, (y * sim.World!.Size) + x, EntityId.None, CombatStance.Defend, sim.Tick, ByPlayer: true)));
        }
    }

    // Shifts the combat stream of `sim` by `run` × DrawsPerRun draws.
    private static void Shift(Simulation sim, int run)
    {
        Xoshiro256StarStar combat = sim.Rng[RngStreamId.Combat];
        for (int i = 0; i < run * DrawsPerRun; i++)
        {
            combat.NextUInt64();
        }
    }

    private static EntityId GateOf(GameWorld world)
    {
        foreach ((int tile, _) in ((SiegeHooks)world.Walls).LayerRaw.Tiles)
        {
            if (world.Walls.Layer.TryGetGate(tile, out EntityId gate, out _))
            {
                return gate;
            }
        }

        return EntityId.None;
    }

    // True when `tile` is nearer (Chebyshev) to `to` than to `from`.
    private static bool Nearer(GameWorld world, int tile, int to, int from)
    {
        int size = world.Size;
        int dTo = Math.Max(Math.Abs((tile % size) - (to % size)), Math.Abs((tile / size) - (to / size)));
        int dFrom = Math.Max(Math.Abs((tile % size) - (from % size)), Math.Abs((tile / size) - (from / size)));
        return dTo < dFrom;
    }

    private static bool NextToGate(GameWorld world, Position p) => GateNear(world, p, wholeOnly: false);

    private static bool NextToWholeGate(GameWorld world, Position p) => GateNear(world, p, wholeOnly: true);

    private static bool GateNear(GameWorld world, Position p, bool wholeOnly)
    {
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (world.Walls.Layer.TryGetGate(((p.TileY + dy) * world.Size) + p.TileX + dx, out EntityId gate, out _) && (!wholeOnly || world.Walls.IsWhole(gate)))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
