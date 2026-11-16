using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Save;
using Core.Siege;
using Core.Sim;
using Core.Tests.Jobs;
using static Core.Tests.War.PlayerRaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The player's own raid (slice C6, ADR 0014 ж; FR-WAR-09, FR-WAR-10, FR-FAC-04): the camp comes onto the map the same way
/// every time and goes back to points, the plunder takes exactly four game hours and costs −50, the destruction costs −80,
/// ends the camp's raids and plans the retaliation 3–7 days ahead, the raid breaks the gate and the hall, and a save in the
/// middle of the assault goes on like the run without it.
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class PlayerRaidTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "NFR-04")]
    public void TheCampComesOntoTheMapTheSameWayEveryTimeFacingTheTown()
    {
        (Simulation a, _, SettlementRecord camp) = NewGame();
        (Simulation b, _, _) = NewGame();
        SettlementTemplateDef template = SettlementMaterializer.TemplateOf(a.Content, camp)!;

        // At home the camp stays numbers.
        a.Step(5);
        b.Step(5);
        Assert.Equal(SettlementState.Strategic, Record(a, camp.Id).State);

        SettlementRecord ca = Materialize(a, camp);
        SettlementRecord cb = Materialize(b, camp);
        GameWorld wa = a.World!;
        Assert.Null(a.ComputeHashes().FindFirstMismatch(b.ComputeHashes()));

        // Every building of the layout stands, with the camp's number; the garrison is the points' fighters.
        List<EntityId> buildings = SettlementMaterializer.BuildingsOf(wa, camp.Id);
        Assert.Equal(template.Buildings.Count, buildings.Count);
        Assert.All(buildings, e => Assert.Equal((camp.Id, BuildingState.Active), (wa.Buildings.Get(e).Settlement, wa.Buildings.Get(e).State)));
        (List<DefId> units, int spent) = SettlementMaterializer.ComposeGarrison(a.Content, FactionIds.RaceOf(a.Content, camp.Faction), camp.Level, camp.Garrison);
        List<EntityId> garrison = Garrison(a, camp.Id);
        Assert.Equal(units.Count, garrison.Count);
        Assert.Equal(units.Select(u => u.Value).Order(), garrison.Select(g => wa.Combatants.Get(g).Unit.Value).Order());
        Assert.Equal(camp.Garrison - spent, ca.Garrison);
        Assert.Equal(ca, cb);
        output.WriteLine($"camp {camp.Id} at {camp.X},{camp.Y}: {buildings.Count} buildings, {garrison.Count} fighters ({spent} points), {ca.Garrison} kept");

        // The gate faces the town: it is nearer to the settlement center than the hall.
        Territory home = Construction.GetTerritory(a)!.Value;
        Building gate = wa.Buildings.Get(buildings.Single(e => Construction.DefOf(a.Content, wa.Buildings.Get(e)).Id == "gate"));
        Building hall = wa.Buildings.Get(PlunderRules.HallOf(a, wa, camp.Id));
        Assert.True(Squared(gate.X - home.CenterX, gate.Y - home.CenterY) < Squared(hall.X - home.CenterX, hall.Y - home.CenterY));
        Assert.Equal(Fortifications.MaxHp(a, PlunderRules.HallOf(a, wa, camp.Id)), wa.Durabilities.Get(PlunderRules.HallOf(a, wa, camp.Id)).Hp);
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void ACampLeavesTheMapAfterAQuietHourAndItsSurvivorsBecomePointsAgain()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        Materialize(sim, camp);
        GameWorld world = sim.World!;
        List<EntityId> garrison = Garrison(sim, camp.Id);
        int killed = 0;
        foreach (EntityId fighter in garrison.Take(3))
        {
            killed += sim.Content.Get<UnitDef>(world.Combatants.Get(fighter).Unit).Power;
            sim.Enqueue(new DevKillCommand(fighter));
        }

        sim.Step();
        EntityId hurt = Garrison(sim, camp.Id)[0];
        CombatRules.Damage(sim, hurt, 1, EntityId.None);
        long damaged = sim.Tick;
        HeroHome(sim);
        CombatTestWorld.StepUntil(sim, () => Record(sim, camp.Id).State != SettlementState.Active, 1000);

        long quiet = sim.Content.Factions.DematerializeQuietTicks;
        Assert.InRange(sim.Tick - damaged, quiet, quiet + 2);
        SettlementRecord after = Record(sim, camp.Id);
        Assert.Equal(SettlementState.Strategic, after.State);
        Assert.Equal(camp.Garrison - killed, after.Garrison);
        Assert.Empty(SettlementMaterializer.BuildingsOf(world, camp.Id));
        Assert.DoesNotContain(world.Combatants.Values.ToArray(), c => c.Faction == camp.Faction);
        Assert.Equal(EntityId.None, world.Tiles.GetOccupant(camp.X, camp.Y));
        Assert.Equal(0, world.Walls.Layer.RaiseAt(camp.X - 7, camp.Y));
    }

    [Fact]
    [Trait("Req", "FR-WAR-10")]
    [Trait("Req", "FR-FAC-04")]
    public void APlunderTakesExactlyFourHoursAfterTheGarrisonFellThenTheLootComesHomeAndTheOrcsHateIt()
    {
        (Simulation sim, EntityId storage, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        int i = world.Factions.SettlementsList.FindIndex(s => s.Id == camp.Id);
        world.Factions.SettlementsList[i] = camp with { Treasury = 100 };
        Materialize(sim, camp, distance: 11);
        KillGarrison(sim, camp.Id);
        int goldBefore = JobTestWorld.StoredEverywhere(sim, "gold") + Buildings.BuildingTestWorld.BackpackCount(sim, "gold");
        List<EntityId> guards = Followers(sim, 1); // a raid does not set out without a fighter (P-126)
        Aim(sim, camp.Id, "plunder");
        Assert.True(PlayerRaidRules.TryGetParty(world, out PartyRecord party));
        Assert.Equal((PartyKind.Player, camp.Id), (party.Kind, party.Target));

        CombatTestWorld.StepUntil(sim, () => world.FactionEvents.Any(e => e.Kind == FactionEventKind.PlunderStarted), 50);
        FactionEvent started = world.FactionEvents.Last(e => e.Kind == FactionEventKind.PlunderStarted);
        int ticks = SettlementMaterializer.TemplateOf(sim.Content, camp)!.PlunderTicks;
        Assert.Equal(1500, ticks);
        Assert.Equal(started.Tick + ticks, started.AtTick);
        Assert.Equal(started.AtTick, Record(sim, camp.Id).PlunderEndTick);

        CombatTestWorld.StepUntil(sim, () => world.FactionEvents.Any(e => e.Kind == FactionEventKind.SettlementPlundered), ticks + 10);
        FactionEvent plundered = world.FactionEvents.Last(e => e.Kind == FactionEventKind.SettlementPlundered);
        Assert.Equal(started.Tick + ticks, plundered.Tick);
        Assert.InRange(plundered.Total, 100, 150); // the treasury kept filling by the hour during the plunder

        // The treasury and the layout's gold came home; −50 with the camp as the reason's subject.
        int goldAfter = JobTestWorld.StoredEverywhere(sim, "gold") + Buildings.BuildingTestWorld.BackpackCount(sim, "gold");
        PlunderLootDef gold = SettlementMaterializer.TemplateOf(sim.Content, camp)!.PlunderLoot.Single(l => l.Item == "gold");
        Assert.InRange(goldAfter - goldBefore, plundered.Total + gold.Min, plundered.Total + gold.Max);
        RelationPart reason = Assert.Single(RelationRules.Breakdown(sim, FactionIds.Player, camp.Faction), p => p.Reason == "raid_loot");
        Assert.Equal((-50, camp.Id, plundered.Tick), (reason.Delta, reason.Param, reason.CreatedTick));

        SettlementRecord after = Record(sim, camp.Id);
        Assert.Equal((0, AssaultMode.None, FactionTable.Never), (after.Treasury, after.AssaultMode, after.PlunderEndTick));
        Assert.Equal(plundered.Tick + (sim.Content.Factions.PlunderRecoveryDays * (long)sim.Calendar.TicksPerDay), after.StateUntilTick);
        Assert.False(PlayerRaidRules.HasParty(world));
        Assert.Contains(world.FactionEvents, e => e.Kind == FactionEventKind.PlayerRaidEnded && e.Reason == PlunderRules.Plundered);
        Assert.Equal(PlayerRaidRules.AlreadyPlundered, PlayerRaidRules.WhyNot(sim, camp.Id, AssaultMode.Plunder));
        Assert.Null(PlayerRaidRules.WhyNot(sim, camp.Id, AssaultMode.Destroy));
        Assert.True(goldAfter > goldBefore && JobTestWorld.Stored(sim, storage, "gold") > 0);

        // Back home the plundered camp goes back to the strategic layer as plundered (it sends no raid).
        sim.Enqueue(new DevKillCommand(guards[0])); // the guard would stay by the camp and keep it on the map
        HeroHome(sim);
        // The guard struck the gate on its way in: the camp leaves the map after its quiet hour.
        CombatTestWorld.StepUntil(sim, () => Record(sim, camp.Id).State != SettlementState.Active, sim.Content.Factions.DematerializeQuietTicks + 10);
        Assert.Equal(SettlementState.Plundered, Record(sim, camp.Id).State);
    }

    [Fact]
    [Trait("Req", "FR-WAR-10")]
    public void APlunderStartsOverWhenNobodyOfTheRaidIsAtTheCamp()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        Materialize(sim, camp, distance: 11);
        KillGarrison(sim, camp.Id);
        List<EntityId> guards = Followers(sim, 1);
        Aim(sim, camp.Id, "plunder");
        CombatTestWorld.StepUntil(sim, () => Record(sim, camp.Id).PlunderEndTick != FactionTable.Never, 50);
        sim.Step(100);
        sim.Enqueue(new DevKillCommand(guards[0])); // only the hero is left at the camp
        sim.Step();

        // The hero walks off (still engaged, but out of the plunder's reach): the plunder stops and starts over on return.
        (int fx, int fy) = InFront(sim, camp, 22);
        CombatTestWorld.Put(sim, world.HeroEntity, fx, fy);
        sim.Step();
        Assert.Equal(FactionTable.Never, Record(sim, camp.Id).PlunderEndTick);
        (int nx, int ny) = InFront(sim, camp, 11);
        CombatTestWorld.Put(sim, world.HeroEntity, nx, ny);
        sim.Step();
        Assert.Equal(sim.Tick + 1500, Record(sim, camp.Id).PlunderEndTick);
    }

    [Fact]
    [Trait("Req", "FR-WAR-10")]
    [Trait("Req", "FR-FAC-04")]
    public void DestroyingTheHallCostsEightyEndsTheCampsRaidsAndPlansTheRetaliationThreeToSevenDaysAhead()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        Materialize(sim, camp, distance: 11);
        KillGarrison(sim, camp.Id);
        Followers(sim, 1);
        Aim(sim, camp.Id, "destroy");
        EntityId hall = PlunderRules.HallOf(sim, world, camp.Id);
        Fortifications.Damage(sim, hall, Fortifications.MaxHp(sim, hall), world.HeroEntity);
        sim.Step();

        SettlementRecord after = Record(sim, camp.Id);
        Assert.Equal((SettlementState.Destroyed, 0, 0), (after.State, after.Garrison, after.Treasury));
        Assert.Empty(SettlementMaterializer.BuildingsOf(world, camp.Id));
        Assert.Contains(world.FactionEvents, e => e.Kind == FactionEventKind.SettlementDestroyed && e.Settlement == camp.Id);
        RelationPart reason = Assert.Single(RelationRules.Breakdown(sim, FactionIds.Player, camp.Faction), p => p.Reason == "settlement_destroyed");
        Assert.Equal((-80, camp.Id), (reason.Delta, reason.Param));
        Assert.False(PlayerRaidRules.HasParty(world));

        // The retaliation is planned 3–7 days ahead from the camp's site.
        PartyRecord retaliation = Assert.Single(world.Factions.Parties, p => p.Kind == PartyKind.Retaliation);
        long day = sim.Calendar.TicksPerDay;
        Assert.Equal((camp.Id, PartyState.Scheduled), (retaliation.Source, retaliation.State));
        Assert.InRange(retaliation.DecisionTick - sim.Tick + 1, 3 * day, 7 * day);

        // The camp sends no raid any more and does not come back onto the map.
        Assert.True(!RaidParty.TryLaunch(sim, world, camp.Faction, PartyKind.Raid, 120, 0, out PartyRecord? raid, out _) || raid!.Source != camp.Id);
        sim.Step(3);
        Assert.Equal(SettlementState.Destroyed, Record(sim, camp.Id).State);
        Assert.Equal(PlayerRaidRules.NotAttackable, PlayerRaidRules.WhyNot(sim, camp.Id, AssaultMode.Destroy));
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-WAR-10")]
    public void TheRaidGoesForTheLastOrcThatHoldsThePlunderFarFromTheHall()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        Materialize(sim, camp, distance: 22);

        // One warrior of the garrison is left, holding a tile of the camp far from the hall (beyond the objective's contact radius) but
        // within the plunder radius: while it lives the plunder does not start (PlunderRules.GarrisonHolds).
        List<EntityId> garrison = Garrison(sim, camp.Id);
        EntityId last = garrison.First(g => sim.Content.Get(world.Combatants.Get(g).Unit).Id == "orc_warrior");
        foreach (EntityId fighter in garrison.Where(g => g != last))
        {
            sim.Enqueue(new DevKillCommand(fighter));
        }

        sim.Step();
        SettlementTemplateDef template = SettlementMaterializer.TemplateOf(sim.Content, Record(sim, camp.Id))!;
        IReadOnlyList<int> hall = PlunderRules.TilesAround(sim, world, PlunderRules.HallOf(sim, world, camp.Id), -1);
        int size = world.Size;
        int far = sim.Content.Combat.ContactTiles + 2;
        Core.Pathfinding.PassabilityGrid grid = world.PathfinderFor(Core.Pathfinding.PathSide.Player).Grid;
        int r = template.PlunderRadiusTiles;
        Building gate = world.Buildings.Get(SettlementMaterializer.BuildingsOf(world, camp.Id).Single(e => Construction.DefOf(sim.Content, world.Buildings.Get(e)).Id == "gate"));
        (int X, int Y) spot = (-1, -1);
        int best = -1;
        for (int y = camp.Y - r; y <= camp.Y + r; y++)
        {
            for (int x = camp.X - r; x <= camp.X + r; x++)
            {
                int fromHall = hall.Min(t => AgentMovement.Distance(x, y, t % size, t / size));
                int score = fromHall + AgentMovement.Distance(x, y, gate.X, gate.Y); // off the raid's way in from the gate to the hall
                if (((x - camp.X) * (x - camp.X)) + ((y - camp.Y) * (y - camp.Y)) <= r * r && grid.Contains(x, y) && grid.IsPassable(x, y)
                    && world.SiegeHooks.RaiseAt((y * size) + x) == 0 && fromHall >= far && score > best
                    && world.PathfinderFor(Core.Pathfinding.PathSide.Player).IsReachable(hall[0], (y * size) + x))
                {
                    (spot, best) = ((x, y), score);
                }
            }
        }

        Assert.True(spot.X >= 0, "no tile of the camp far from the hall");
        CombatTestWorld.Put(sim, last, spot.X, spot.Y);
        Assert.True(CombatRules.SetOrder(sim, last, new CombatOrder(CombatOrderKind.Hold, (spot.Y * size) + spot.X, EntityId.None, CombatStance.Hold, sim.Tick)));

        List<EntityId> guards = Followers(sim, 4);
        Aim(sim, camp.Id, "plunder");
        bool hunted = false;
        CombatTestWorld.StepUntil(sim, () =>
        {
            hunted |= guards.Any(g => world.CombatOrders.TryGet(g, out CombatOrder o) && o is { Kind: CombatOrderKind.Attack, ByPlayer: false } && o.Target == last);
            return !CombatRules.IsAlive(sim, last);
        }, 6000);

        Assert.True(hunted, "a fighter of the raid went for the last orc by the commander's order");
        CombatTestWorld.StepUntil(sim, () => world.FactionEvents.Any(e => e.Kind == FactionEventKind.PlunderStarted), 200);
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-WAR-10")]
    public void TheRaidBreaksTheGateThenTheHall()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        Materialize(sim, camp, distance: 22);
        KillGarrison(sim, camp.Id);
        List<EntityId> guards = Followers(sim, 8);
        Aim(sim, camp.Id, "destroy");
        Assert.Equal(guards.Count + 1, PlayerRaidRules.Members(world).Count);
        CombatTestWorld.StepUntil(sim, () => PlayerRaidRules.TryGetParty(world, out PartyRecord p) && p.State == PartyState.Engaged, 20);

        // Iteration 2 (Б4): the commander of the assault leads the storm of the palisade — its gate or a stretch of its wall, whichever rates
        // best; every fighter gets an order of its role.
        sim.Step((guards.Count / PlayerRaidRules.OrdersPerTick) + 1);
        EntityId gate = SettlementMaterializer.BuildingsOf(world, camp.Id).Single(e => Construction.DefOf(sim.Content, world.Buildings.Get(e)).Id == "gate");
        Assert.True(PlayerRaidRules.TryGetParty(world, out PartyRecord stormed));
        Core.Siege.Assault.AssaultTactic main = Assert.IsType<Core.Factions.AssaultRecord>(stormed.Assault).Main.Tactic;
        Assert.Contains(main, new[] { Core.Siege.Assault.AssaultTactic.Gate, Core.Siege.Assault.AssaultTactic.Escalade });
        Assert.All(guards, g => Assert.True(world.CombatOrders.Has(g)));

        int took = CombatTestWorld.StepUntil(sim, () => Record(sim, camp.Id).State == SettlementState.Destroyed, 20_000);
        output.WriteLine($"{main}: gate broken at {world.CombatEvents.FirstOrDefault(e => e.Kind == CombatEventKind.GateBroken)?.Tick}, camp destroyed after {took} ticks");
        if (main == Core.Siege.Assault.AssaultTactic.Gate)
        {
            Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.GateBroken && e.Subject == gate);
        }

        Assert.Contains(world.FactionEvents, e => e.Kind == FactionEventKind.PlayerRaidEnded && e.Reason == PlunderRules.Destroyed);

        // After the raid the fighters follow the hero again and are out of the party.
        sim.Step();
        Assert.All(guards, g => Assert.Equal(CombatOrderKind.Follow, world.CombatOrders.Get(g).Kind));
        Assert.All(guards, g => Assert.False(world.PartyMembers.Has(g)));
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void AtMostTheDataCapOfFightersJoinTheHerosRaidAndNoneCalledOff()
    {
        // Wave 5a (К32): the raid takes the soldiers there are, up to the data's ceiling (40), no third scale of growth.
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        // Iteration 2 (Б18): the ceiling is the era's (24 / 40 / 64), never above the data's 64.
        Assert.Equal(64, sim.Content.Factions.PlayerRaidFighters);
        int cap = CampaignRules.FighterCap(sim);
        Assert.Equal(24, cap);
        Followers(sim, cap + 2);
        Aim(sim, camp.Id, "plunder");
        Assert.Equal(cap + 1, PlayerRaidRules.Members(world).Count);
        Assert.Contains(world.HeroEntity, PlayerRaidRules.Members(world));
        Assert.Equal(AssaultMode.Plunder, Record(sim, camp.Id).AssaultMode);
        sim.Step(); // the raid's camp comes onto the map wherever the hero is
        Assert.Equal(SettlementState.Active, Record(sim, camp.Id).State);

        Aim(sim, camp.Id, "destroy"); // the aim changes
        Assert.Equal(AssaultMode.Destroy, Record(sim, camp.Id).AssaultMode);
        Aim(sim, camp.Id + 100, "plunder");
        Assert.Equal(PlayerRaidRules.NoSettlement, world.CombatEvents[^1].Reason);
        Aim(sim, camp.Id, "none");
        Assert.False(PlayerRaidRules.HasParty(world));
        Assert.Empty(world.PartyMembers.Entities.ToArray());
        Assert.Equal(AssaultMode.None, Record(sim, camp.Id).AssaultMode);
        Assert.Contains(world.FactionEvents, e => e.Kind == FactionEventKind.PlayerRaidEnded && e.Reason == PlayerRaidRules.CalledOff);
    }

    [Theory]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-WAR-09")]
    [InlineData(150)]
    [InlineData(600)]
    public void ASaveInTheMiddleOfTheAssaultOnTheCampGoesOnLikeTheRunWithoutIt(int ticksInto)
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        Materialize(sim, camp, distance: 22);
        Followers(sim, 8);
        Aim(sim, camp.Id, "destroy");
        CombatTestWorld.StepUntil(sim, () => PlayerRaidRules.TryGetParty(world, out PartyRecord p) && p.State == PartyState.Engaged, 20);
        sim.Step(ticksInto);
        Assert.True(PlayerRaidRules.HasParty(world));

        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        for (int i = 0; i < 1000; i++)
        {
            sim.Step();
            copy.Step();
            SubsystemHashes a = sim.ComputeHashes();
            SubsystemHashes b = copy.ComputeHashes();
            Assert.True(a.FindFirstMismatch(b) is null, $"Tick {sim.Tick}: {a.FindFirstMismatch(b)} differs after the load.");
        }

        output.WriteLine($"{world.CombatEvents.Count(e => e.Kind == CombatEventKind.EnemyKilled)} orcs killed, "
            + $"{Garrison(sim, camp.Id).Count} left, gate whole: {world.Walls.IsWhole(SettlementMaterializer.BuildingsOf(world, camp.Id).FirstOrDefault())}");
    }

    private static long Squared(long dx, long dy) => (dx * dx) + (dy * dy);
}
