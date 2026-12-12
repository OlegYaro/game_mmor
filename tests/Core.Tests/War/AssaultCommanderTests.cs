using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Save;
using Core.Sim;
using Core.Siege;
using Core.Siege.Assault;
using Core.Tests.Sim;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The commander of the assault (iteration 2, Б4, Б6, ADR 0033 «Командир штурма и характер лагеря»): empty walls draw the ladders and the
/// climbers go down inside; a ram goes to the gate, never to the foot of a ladder; the raid's plan buys a ram for a whole gate when the camp
/// knows the technology; the camp's personality comes from the seed; what the commander decided lives through a save.
/// </summary>
public sealed class AssaultCommanderTests(ITestOutputHelper output)
{
    private static ContentCatalog Data => SimTestData.Real;

    // «Штурм!» of a whole campaign without a ram (06 Б4, 03 §7.4): the player's commander («cautious») takes a weakened palisade camp by its
    // best front in most runs (3a-1 had the plain storm at 0 of 6 once the gate's front took two).
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Category", "Simulation")]
    public void ThePlayersStormTakesAWeakenedCampByItsBestFront()
    {
        const int Runs = 6;
        int taken = 0;
        for (int seed = 0; seed < Runs; seed++)
        {
            CampaignStandOutcome outcome = new CampaignStand(CampaignStandTactic.Storm, seed, guards: 6, archers: 2, garrisonPoints: 120).Run();
            taken += outcome.Taken ? 1 : 0;
            output.WriteLine($"seed {seed}: {outcome.Report.Outcome}, lost {outcome.Report.Lost} of {outcome.Report.Out}, slain {outcome.Report.Slain}, {outcome.Ticks} ticks");
        }

        Assert.True(taken >= 4, $"the storm took the weakened camp in {taken} of {Runs}"); // 06 §2.4 (3a-2): at least 4 of 6, as before the gate's front of two
    }

    // A raid on walls it cannot take (no gate, nobody to set a ladder up) is no front: the commander leaves it to the old objectives
    // instead of a front of none (the bot `design` crashed on it once).
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void WallsWithoutAWayInLeaveTheRaidToItsObjectives()
    {
        (Simulation sim, GameWorld world, _, _, _) = WalledTown(guards: 0, gate: false);
        sim.Enqueue(new DevTestRaidCommand(6, "s", Ram: false));
        sim.Step();
        PartyRecord party = Party(sim);
        StepUntil(sim, PartyState.Engaged);

        // Only its shooters: nobody sets a ladder up, and there is no gate.
        var shooters = Members(sim, party).Where(m => Data.Get<UnitDef>(world.Combatants.Get(m).Unit).IsRanged).ToList();
        int index = world.Factions.PartiesList.FindIndex(p => p.Id == party.Id);
        var context = new AssaultContext(index, shooters, party.Target, FactionIds.Player, [], EntityId.None, AssaultCommander.PersonalityOf(sim, party.Source), Player: false);
        int budget = 4;
        Assert.Null(AssaultCommander.Command(sim, context, ref budget, out bool commanded));
        Assert.False(commanded);
        Assert.Empty(Assert.IsType<AssaultRecord>(world.Factions.PartiesList[index].Assault).Fronts);
    }

    // Scenario 1 (the key part): nobody on the walls — the commander takes a stretch of wall, the carriers set a ladder up, and a climber
    // gets down inside the ring (a jump from the wall or the stairs).
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void EmptyWallsDrawTheLaddersAndAClimberGetsDownInside()
    {
        (Simulation sim, GameWorld world, int cx, int cy, int r) = WalledTown(guards: 0);
        PartyRecord party = ForceRaid(sim, 360);
        Assert.Contains(party.Composition, c => Data.Get<UnitDef>(c.Unit).PlacesLadders);
        StepUntil(sim, PartyState.Engaged);
        CombatTestWorld.StepUntil(sim, () => Party(sim).Assault is not null, 50);
        AssaultRecord assault = Assert.IsType<AssaultRecord>(Party(sim).Assault);
        Assert.Equal(Core.Siege.Assault.AssaultTactic.Escalade, assault.Main.Tactic);
        Assert.Contains(Members(sim, party), m => world.PartyMembers.Get(m).Role == PartyRole.LadderCarrier);

        bool Inside() => Members(sim, party).Any(m => sim.Positions.TryGet(m, out Position p) && Math.Max(Math.Abs(p.TileX - cx), Math.Abs(p.TileY - cy)) < r
            && world.SiegeHooks.RaiseAt((p.TileY * world.Size) + p.TileX) == 0);
        CombatTestWorld.StepUntil(sim, () => world.Ladders.Values.ToArray().Any(l => l.State == LadderState.Up), 4000);
        for (int i = 0; i < 300 && !Inside(); i++)
        {
            sim.Step();
        }

        Assert.True(Inside(), "a climber got down inside the ring: " + Describe(sim, party));
        Assert.Contains(world.Ladders.Values.ToArray(), l => l.Party == party.Id && l.State == LadderState.Up);
    }

    // Scenario 2 (the key part): a raid with a ram — the ram is the crew of the gate, walks to it with the gate open in its path search, and
    // never stands at the foot of a ladder.
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void TheRamGoesToTheGateAndNeverToALadder()
    {
        (Simulation sim, GameWorld world, _, _, _) = WalledTown(guards: 2);
        sim.Enqueue(new DevTestRaidCommand(6, "s", Ram: true));
        sim.Step();
        PartyRecord party = Party(sim);
        StepUntil(sim, PartyState.Engaged);
        EntityId ram = Members(sim, party).Single(m => Data.Get<UnitDef>(world.Combatants.Get(m).Unit).Engine is not null);
        CombatTestWorld.StepUntil(sim, () => Party(sim).Assault is not null, 50);
        Assert.Equal(PartyRole.Crew, world.PartyMembers.Get(ram).Role);
        Assert.Equal(Core.Pathfinding.GateMode.Open, AgentMovement.GateModeOf(sim, world, ram));

        bool AtGate()
        {
            Position p = sim.Positions.Get(ram);
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (world.Walls.Layer.TryGetGate(((p.TileY + dy) * world.Size) + p.TileX + dx, out _, out _))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        CombatTestWorld.StepUntil(sim, () =>
        {
            Position p = sim.Positions.Get(ram);
            int own = (p.TileY * world.Size) + p.TileX;
            Assert.DoesNotContain(world.Ladders.Values.ToArray(), l => l.FootTile == own);
            return AtGate() || !CombatRules.IsAlive(sim, ram);
        }, 3000);
        Assert.True(AtGate(), "the ram reached the gate");
    }

    // Б6: the raid's plan puts a ram first for a whole gate when the camp knows siege_ram, never one without the gate or the technology, and
    // never a second by weight.
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void ThePlanBuysARamForAWholeGateWhenTheCampKnowsTheRam()
    {
        (Simulation sim, _) = NewTown(villagers: 1, content: Sim.SimTestData.WarReadyNoFirstRaidFloor); // step 4, wave 4.4: the plan without the readiness's gates
        RaceDef orcs = sim.Content.Races.Single(r => r.Id == "orc");
        int stronghold = orcs.SettlementLevels.Count - 1;
        Assert.True(orcs.Knows(stronghold, "siege_ram"));
        DefId ram = Id("orc_ram");
        for (int i = 0; i < 4; i++)
        {
            List<PartyUnitCount> planned = RaidParty.Compose(sim, orcs, stronghold, 330, wholeGate: true);
            Assert.Equal(1, planned.Where(c => c.Unit == ram).Sum(c => c.Count));
            Assert.DoesNotContain(RaidParty.Compose(sim, orcs, stronghold, 330, wholeGate: false), c => c.Unit == ram);
        }

        Assert.DoesNotContain(RaidParty.Compose(sim, orcs, 0, 330, wholeGate: true), c => c.Unit == ram);
    }

    // 03 §7.5: the camp's personality instead of a coin — by the seed and the camp, the same every time, and not one for every camp.
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void ACampsPersonalityComesFromTheSeed()
    {
        (Simulation sim, _) = NewTown(villagers: 1);
        string[] first = Enumerable.Range(2, 30).Select(s => AssaultCommander.PersonalityOf(sim, s).Id).ToArray();
        Assert.Equal(first, Enumerable.Range(2, 30).Select(s => AssaultCommander.PersonalityOf(sim, s).Id).ToArray());
        Assert.True(first.Distinct().Count() >= 2, string.Join(", ", first.Distinct()));
        Assert.Equal(Data.Assault.PlayerPersonality, AssaultCommander.PersonalityOf(sim, Building.PlayerSettlement).Id);
    }

    // The commander's decision and the roles live through a save: the copy goes on with the same fronts and hashes.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void TheCommandersDecisionLivesThroughASave()
    {
        (Simulation sim, _, _, _, _) = WalledTown(guards: 2);
        ForceRaid(sim, 360);
        StepUntil(sim, PartyState.Engaged);
        CombatTestWorld.StepUntil(sim, () => Party(sim).Assault is not null, 50);
        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(Party(sim).Assault, Party(copy).Assault);
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        for (int i = 0; i < 100; i++)
        {
            sim.Step();
            copy.Step();
        }

        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
    }

    // Stream 6-M (W4A4-B1): a mantlet of the storm is the shooters' shield, not a crew of the gate — it walks to a post in front of the
    // shooters' post, never next to a gate (the ram's escort stands there), and the storm with it lives through a save tick for tick.
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-SAVE-04")]
    public void AMantletShieldsTheShootersInsteadOfCrewingTheGate()
    {
        var stand = new CampaignStand(CampaignStandTactic.Storm, 0, guards: 6, archers: 2, garrisonPoints: 240, rams: 1, mantlets: 2);
        Simulation sim = stand.Sim;
        GameWorld world = sim.World!;
        List<EntityId> mantlets = [.. CampaignRules.DefaultFighters(sim).Where(f => Data.Get<UnitDef>(world.Combatants.Get(f).Unit).Engine == Core.Siege.Engines.Mantlets.Kind)];
        Assert.Equal(2, mantlets.Count);
        CampaignTestWorld.Start(sim, stand.CampId);
        CampaignTestWorld.StepUntil(sim, CampaignPhase.Camp);
        sim.Enqueue(new CampaignOrderCommand(CampaignRules.AssaultOrder));
        CombatTestWorld.StepUntil(sim, () => CampaignRules.TryGet(world, out PartyRecord p) && p.Assault is { Fronts.Count: > 0 }, 600);
        for (int i = 0; i < 100; i++)
        {
            sim.Step();
        }

        bool NextToAGate(int tile)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (world.Walls.Layer.TryGetGate(tile + (dy * world.Size) + dx, out _, out _))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        var posts = new HashSet<int>();
        foreach (EntityId mantlet in mantlets)
        {
            Assert.Equal(PartyRole.Crew, world.PartyMembers.Get(mantlet).Role);
            CombatOrder order = world.CombatOrders.Get(mantlet);
            Assert.Equal(CombatOrderKind.Move, order.Kind);
            Assert.False(NextToAGate(order.Tile), $"the mantlet {mantlet} was sent next to the gate, to {order.Tile}");
            posts.Add(order.Tile);
        }

        Assert.Equal(2, posts.Count); // side by side, not on one tile

        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        for (int i = 0; i < 200; i++)
        {
            sim.Step();
            copy.Step();
        }

        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
    }

    // What the party's fighters do (for a failing check's message).
    private static string Describe(Simulation sim, PartyRecord party)
    {
        GameWorld world = sim.World!;
        PartyRecord? now = world.Factions.Parties.FirstOrDefault(p => p.Id == party.Id);
        var lines = new List<string> { $"tick {sim.Tick} state {now?.State} main {now?.Assault?.Main} ladders " +
            string.Join(";", world.Ladders.Values.ToArray().Select(l => $"{l.WallTile}/{l.FootTile}/{l.State}")) };
        foreach (EntityId m in Members(sim, party))
        {
            Position p = sim.Positions.Get(m);
            string order = world.CombatOrders.TryGet(m, out CombatOrder o) ? $"{o.Kind}@{o.Tile}" : "-";
            lines.Add($"{m} {world.PartyMembers.Get(m).Role} at {(p.TileY * world.Size) + p.TileX} raise {world.SiegeHooks.RaiseAt((p.TileY * world.Size) + p.TileX)} {order} moving {world.Movers.Get(m).IsMoving}");
        }

        return string.Join(" | ", lines);
    }

    /// <summary>
    /// A town of <paramref name="guards"/> guards in a ring of walls of side 9 around its center with a gate in the middle of the south
    /// side and stairs inside the north-west corner (without <paramref name="stairs"/> none: the hole S11, 03 §12); the grace is over.
    /// </summary>
    internal static (Simulation Sim, GameWorld World, int Cx, int Cy, int R) WalledTown(int guards, int r = 4, bool gate = true, bool stairs = true, int gateLevel = 1)
    {
        (Simulation sim, _) = NewTown(villagers: 0, guards: guards, garrison: 1000);
        GameWorld world = sim.World!;
        Building center = world.Buildings.Get(Construction.FindCenter(sim));
        int cx = center.X;
        int cy = center.Y;
        if (gate)
        {
            SiegeTestWorld.Fort(sim, "gate", cx - 1, cy + r, level: gateLevel);
        }

        for (int y = cy - r; y <= cy + r; y++)
        {
            for (int x = cx - r; x <= cx + r; x++)
            {
                if (Math.Max(Math.Abs(x - cx), Math.Abs(y - cy)) == r && world.Tiles.GetOccupant(x, y) == EntityId.None && world.Pathfinder.Grid.IsPassable(x, y))
                {
                    SiegeTestWorld.Fort(sim, "wall", x, y);
                }
            }
        }

        if (stairs)
        {
            SiegeTestWorld.Fort(sim, "wall_stairs", cx - r + 1, cy - r + 1);
        }

        EndGrace(sim);
        return (sim, world, cx, cy, r);
    }
}
