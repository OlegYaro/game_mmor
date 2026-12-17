using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Siege;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The raid model V1-C on the map (wave 2, ADR 0022): the camp grows from what its raids bring home, a weakened camp sends a
/// smaller raid (К17), a broken raid leaves trophies and makes the camp send a stronger one next time, the treasury is robbed of
/// a fifth at most (К5), the habit «weak wall» picks the stretch with the fewest defenders, the raiders carry their ladders
/// there and set them up, the defenders run to the ladder, and the guards chase the thieves inside the territory.
/// </summary>
public sealed class RaidModelTests
{
    private static ContentCatalog Data => SimTestData.Real;

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void ARaidThatComesHomeWithLootMakesItsCampMightier()
    {
        (Simulation sim, EntityId storage) = NewTown(villagers: 2);
        GameWorld world = sim.World!;
        JobTestWorld.Fill(sim, storage, "wood", 200);
        PartyRecord raid = ForceRaid(sim, 90);
        int before = world.Factions.Settlements.Single(s => s.Id == raid.Source).Might;
        StepUntil(sim, PartyState.Retreating);
        StepUntil(sim, null);
        PartyRecord home = Party(sim);
        Assert.Equal(PartyState.Returning, home.State);
        Assert.True(home.StacksTaken > 0);

        // Iteration 2 (Б21): the theatre of the defence books the might at its result, once, when the survivors turn home; the flag that
        // keeps the homecoming from booking it again lives through a save.
        Assert.True(home.Booked);
        byte[] saved = Core.Save.SaveGame.ToBytes(sim);
        Core.Save.SaveLoadResult loaded = Core.Save.SaveGame.Read(saved, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.True(Assert.Single(loaded.Simulation!.World!.Factions.Parties).Booked);
        Assert.Equal(saved, Core.Save.SaveGame.ToBytes(loaded.Simulation));
        CombatTestWorld.StepUntil(sim, () => world.Factions.Parties.Count == 0, 30_000);
        CampGrowthDef growth = Data.Raids.CampGrowth;
        int expected = (home.StacksTaken * growth.PerStolenStack) + (home.ResidentsLost * growth.PerKilledResident);
        Assert.Equal(before + expected, world.Factions.Settlements.Single(s => s.Id == home.Source).Might);
    }

    // К17: what the player does to the camp shows in its next raid — a camp at half its garrison sends a smaller raid.
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void AWeakenedCampSendsASmallerRaid()
    {
        RaceDef orcs = Data.Races.Single(r => r.Id == "orc");
        int level = orcs.SettlementLevels.Count - 1;
        int full = orcs.SettlementLevels[level].Garrison;
        SettlementRecord camp = new(FactionTable.FirstSettlementId, Orc, 0, 0, level, full, 0, SettlementState.Strategic, FactionTable.Never,
            AssaultMode.None, FactionTable.Never);
        int strong = RaidDecision.RaidPoints(Data, orcs, camp, 60, Difficulty.Normal, FactionState.NoAdaptation, retaliation: false);
        int weak = RaidDecision.RaidPoints(Data, orcs, camp with { Garrison = full / 2 }, 60, Difficulty.Normal, FactionState.NoAdaptation, retaliation: false);
        Assert.True(weak < strong, $"{weak} < {strong}");
        Assert.True(weak <= full / 2 * Data.Raids.MaxGarrisonSharePermille / 1000);
    }

    // К18 and the adaptation: every raider killed — the raid is broken, leaves trophies by the common norm (an item per so many
    // killed of a unit, at most three) and makes the camp come stronger next time.
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void ABrokenRaidLeavesTrophiesAndTheCampComesStrongerNextTime()
    {
        (Simulation sim, _) = NewTown(villagers: 1, garrison: 1000);
        GameWorld world = sim.World!;
        PartyRecord party = ForceRaid(sim, 360);
        StepUntil(sim, PartyState.Engaged);
        party = Party(sim);
        TrophiesDef rules = Data.Raids.Trophies;
        int expected = 0;
        var items = new Dictionary<string, int>();
        foreach (TrophyDef trophy in rules.PerUnit)
        {
            int count = Math.Min(rules.MaxPerRaid - expected, party.Composition.Where(c => Data.Get(c.Unit).Id == trophy.Unit).Sum(c => c.Count) / trophy.PerKilled);
            expected += count;
            items[trophy.Item] = items.GetValueOrDefault(trophy.Item) + count;
        }

        Assert.True(expected > 0, "the raid is large enough for a trophy");
        Dictionary<string, int> stored = items.Keys.ToDictionary(i => i, i => JobTestWorld.StoredEverywhere(sim, i));
        int fame = world.Chief.Fame;
        foreach (EntityId member in Members(sim, party))
        {
            sim.Enqueue(new DevKillCommand(member));
        }

        CombatTestWorld.StepUntil(sim, () => world.Factions.Parties.Count == 0, 200);
        FactionEvent repelled = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.RaidRepelled);
        Assert.Equal(RaidParty.CountOf(party.Composition), repelled.Shift);
        Assert.Equal(expected, repelled.Total);
        foreach ((string item, int count) in items)
        {
            Assert.Equal(stored[item] + count, JobTestWorld.StoredEverywhere(sim, item));
        }

        FactionState orc = world.Factions.States.First(s => s.Faction == Orc);
        Assert.Equal(FactionState.NoAdaptation + Data.Raids.Adaptation.StepUpPermille, orc.AdaptPermille);
        Assert.Equal(fame + Data.Chief.Fame.RaidRepelled, world.Chief.Fame); // the theatre's result books the fame once (Б21)
    }

    // К5: the raiders rob the treasury of a fifth of what they found at most, a share per raider.
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheRaidersTakeAFifthOfTheTreasuryAtMost()
    {
        (Simulation sim, _) = NewTown(villagers: 1, garrison: 1000);
        GameWorld world = sim.World!;
        Treasury.Add(sim, 10_000 - world.Treasury, LedgerFlow.Taxed);
        int found = world.Treasury;
        PartyRecord party = ForceRaid(sim, 360);
        StepUntil(sim, PartyState.Engaged);
        Assert.True(RaidRules.BeginRetreat(sim, party.Id));
        StepUntil(sim, null);
        PartyRecord home = Party(sim);
        Assert.True(home.GoldTaken > 0);
        Assert.True(home.GoldTaken <= found * Data.Raids.TreasuryLoot.MaxPermille / 1000, $"{home.GoldTaken} of {found}");
        Assert.Equal(found - home.GoldTaken, world.Treasury);
    }

    // The habit «weak wall»: the wall whose foot has the fewest defenders and towers near it (the distance from the entry
    // breaks near ties); no wall without a settlement, an entry or walls.
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void TheWeakestWallIsTheStretchFarthestFromTheDefenders()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        ISiegeHooks hooks = sim.World!.SiegeHooks;
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 13, 13);
        int entry = SiegeTestWorld.Tile(sim, x + 6, Math.Min(sim.World.Size - 2, y + 24));
        Assert.Equal(-1, hooks.WeakestWall(sim, Building.PlayerSettlement, entry)); // no walls yet
        SiegeTestWorld.Ring(sim, x, y, 13);
        int size = sim.World.Size;

        // Nobody on the walls: some stretch of the ring (the nearest to the entry, ties to the lower tile).
        int open = hooks.WeakestWall(sim, Building.PlayerSettlement, entry);
        Assert.True(open >= 0);

        // Guards on the south side: the orcs look for a wall out of their reach.
        var guards = new List<(int X, int Y)> { (x + 2, y + 11), (x + 6, y + 11), (x + 10, y + 11) };
        foreach ((int gx, int gy) in guards)
        {
            CombatTestWorld.Soldier(sim, "guard", gx, gy);
        }

        int weak = hooks.WeakestWall(sim, Building.PlayerSettlement, entry);
        int foot = LadderRules.FootTileOf(sim, weak);
        Assert.True(open != weak, $"ring {x},{y} open {open % size},{open / size} foot {foot % size},{foot / size} entry {entry % size},{entry / size} center {CombatTestWorld.MeetingTile(sim)}");
        Assert.All(guards, g => Assert.True(Math.Max(Math.Abs((foot % size) - g.X), Math.Abs((foot / size) - g.Y)) > Data.Raids.WeakWall.DefenderRadiusTiles));
        Assert.Equal(-1, hooks.WeakestWall(sim, Building.PlayerSettlement, -1));
        Assert.Equal(-1, hooks.WeakestWall(sim, 99, entry));
    }

    // The plan of a raid of the habit «weak wall» puts its ladders at the chosen stretch and heads for the foot of the first;
    // the habit «direct» goes for the gate.
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void TheWeakWallRaidPlansItsLaddersAtTheChosenStretchAndTheDirectOneTheGate()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 9, 9);
        EntityId gate = SiegeTestWorld.Ring(sim, x, y, 9);
        int entry = SiegeTestWorld.Tile(sim, x + 4, Math.Min(world.Size - 2, y + 20));
        int north = SiegeTestWorld.Tile(sim, x + 4, y);
        DefId warrior = CombatTestWorld.Id(sim, "orc_warrior");
        PartyRecord Party(RaidHabit habit, int assault) => new(FactionTable.FirstPartyId, Orc, PartyKind.Raid, 2, Building.PlayerSettlement, 300,
            [new PartyUnitCount(warrior, 10)], PartyState.Engaged, 0, 0, 0, 0, entry, 10, -1, Habit: habit, AssaultTile: assault);

        world.Factions.PartiesList.Add(Party(RaidHabit.WeakWall, north));
        AssaultPlan weak = world.SiegeHooks.PlanAssault(sim, FactionTable.FirstPartyId, entry);
        Assert.Equal(EntityId.None, weak.ObjectiveBuilding);
        Assert.NotEmpty(weak.LadderWallTiles);
        Assert.Equal(y, weak.LadderWallTiles[0] / world.Size);
        Assert.Equal(LadderRules.FootTileOf(sim, weak.LadderWallTiles[0]), weak.ObjectiveTile);

        world.Factions.PartiesList[0] = Party(RaidHabit.Direct, -1);
        AssaultPlan direct = world.SiegeHooks.PlanAssault(sim, FactionTable.FirstPartyId, entry);
        Assert.Equal(gate, direct.ObjectiveBuilding);
        Assert.Equal(y + 8, direct.LadderWallTiles[0] / world.Size);
    }

    // The raiders that set up ladders carry them to the planned walls and set them up there; the defenders on the walls run to
    // the posts nearest the ladder.
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Req", "FR-WAR-05")]
    public void TheRaidersCarryTheirLaddersToTheWallAndTheDefendersRunThere()
    {
        (Simulation sim, _) = NewTown(villagers: 0, guards: 4, garrison: 1000);
        GameWorld world = sim.World!;
        Building center = world.Buildings.Get(Construction.FindCenter(sim));
        int walls = WallRing(sim, center.X, center.Y, 4);
        Assert.True(walls > 20, $"{walls} walls");
        EndGrace(sim);
        PartyRecord party = ForceRaid(sim, 360);
        Assert.Contains(party.Composition, c => Data.Get<UnitDef>(c.Unit).PlacesLadders);
        StepUntil(sim, PartyState.Engaged);
        party = Party(sim);
        CombatTestWorld.StepUntil(sim, () => world.Ladders.Values.ToArray().Any(l => l.Party == party.Id && l.State == LadderState.Up)
            || world.Factions.Parties.Count == 0 || world.Factions.Parties[0].State != PartyState.Engaged, 6000);

        // Iteration 2 (Б4): the commander of the assault climbs (its main front a stretch of wall), and the ladder stands at a stretch it
        // rated (the commander may have moved on to another stretch since: its fronts are looked at again every evaluateTicks).
        Ladder ladder = world.Ladders.Values.ToArray().First(l => l.Party == party.Id && l.State == LadderState.Up);
        Core.Factions.AssaultRecord assault = Assert.IsType<Core.Factions.AssaultRecord>(Party(sim).Assault);
        Assert.Contains(assault.Fronts, p => p.Tactic == Core.Siege.Assault.AssaultTactic.Escalade);
        List<Core.Siege.Assault.AssaultFront> fronts = Core.Siege.Assault.AssaultFronts.Of(sim, party.Target, Core.Factions.FactionIds.Player, party.EntryTile);
        Assert.Contains(fronts, f => f.Kind == Core.Siege.Assault.AssaultFrontKind.Wall && f.Walls.Contains(ladder.WallTile));
        EntityId wall = world.Tiles.GetOccupant(ladder.WallTile % world.Size, ladder.WallTile / world.Size);
        Assert.Equal("wall", Data.Get(world.Buildings.Get(wall).Def).Id);

        // The guards on the alarm's wall posts take the posts nearest the ladder.
        sim.Step();
        int size = world.Size;
        int nearest = world.Residents.Entities.ToArray()
            .Where(r => world.CombatOrders.TryGet(r, out CombatOrder o) && o is { Kind: CombatOrderKind.Hold, ByPlayer: false })
            .Select(r => world.CombatOrders.Get(r).Tile)
            .Min(t => Math.Max(Math.Abs((t % size) - (ladder.WallTile % size)), Math.Abs((t / size) - (ladder.WallTile / size))));
        Assert.True(nearest <= 1, $"the nearest defender's post is {nearest} tiles from the ladder");
    }

    // The thieves that turn back inside the territory are chased by the alarm's guards (not the archers, not the player's orders).
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheGuardsChaseTheThievesInsideTheTerritory()
    {
        (Simulation sim, EntityId storage) = NewTown(villagers: 1, guards: 2);
        GameWorld world = sim.World!;
        JobTestWorld.Fill(sim, storage, "wood", 100);
        PartyRecord party = ForceRaid(sim, 120);
        StepUntil(sim, PartyState.Engaged);
        Assert.True(world.Combat.Alarm.On);
        Assert.True(RaidRules.BeginRetreat(sim, party.Id));
        Territory territory = Construction.GetTerritory(sim)!.Value;
        bool Chased() => Members(sim, party).Any(m => sim.Positions.TryGet(m, out Position p) && territory.Contains(p.TileX, p.TileY)
            && world.Residents.Entities.ToArray().Any(r => world.CombatOrders.TryGet(r, out CombatOrder o) && o.Kind == CombatOrderKind.Attack && o.Target == m));
        CombatTestWorld.StepUntil(sim, () => Chased() || world.Factions.Parties.Count == 0 || world.Factions.Parties[0].State != PartyState.Retreating, 600);
        Assert.True(Chased());
    }

    // A ring of walls with side 2r+1 around (cx, cy) on every free passable tile, with a gate in the middle of the south side
    // (the raiders' way in); the number of wall tiles.
    private static int WallRing(Simulation sim, int cx, int cy, int r)
    {
        GameWorld world = sim.World!;
        int count = 0;
        for (int x = cx - 1; x <= cx; x++)
        {
            Assert.Equal(EntityId.None, world.Tiles.GetOccupant(x, cy + r));
        }

        SiegeTestWorld.Fort(sim, "gate", cx - 1, cy + r);
        (int sx, int sy) = (cx - r + 1, cy - r + 1);
        Assert.Equal(EntityId.None, world.Tiles.GetOccupant(sx, sy));
        for (int y = cy - r; y <= cy + r; y++)
        {
            for (int x = cx - r; x <= cx + r; x++)
            {
                if (Math.Max(Math.Abs(x - cx), Math.Abs(y - cy)) == r && world.Tiles.GetOccupant(x, y) == EntityId.None
                    && world.Pathfinder.Grid.IsPassable(x, y))
                {
                    SiegeTestWorld.Fort(sim, "wall", x, y);
                    count++;
                }
            }
        }

        SiegeTestWorld.Fort(sim, "wall_stairs", sx, sy);
        return count;
    }
}
