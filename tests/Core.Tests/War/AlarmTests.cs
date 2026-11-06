using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Jobs;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The alarm (slice C3, FR-NPC-10, FR-HERO-12, command-mode.md): the bell and the raid warning raise it; villagers leave
/// their work and take shelter, soldiers take their posts, the hero shelters at the center and takes no orders; it ends
/// after a quiet while or by the bell, and everybody goes back to work.
/// </summary>
public sealed class AlarmTests
{
    private static ContentCatalog Data => SimTestData.Real;

    [Fact]
    [Trait("Req", "FR-NPC-10")]
    [Trait("Req", "FR-HERO-12")]
    public void TheAlarmSheltersVillagersAndTheHeroAndTakesThemOffWork()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        EntityId lumberjack = JobTestWorld.Spawn(sim, "lumberjack");
        EntityId farmer = JobTestWorld.Spawn(sim, "farmer");
        JobTestWorld.StepUntil(sim, () => JobTestWorld.JobOf(sim, lumberjack).Kind != JobKind.None);
        sim.Step(30);

        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step();
        Assert.True(AlarmRules.IsOn(sim));
        Assert.Equal((AlarmReason.Manual, sim.Tick), (world.Combat.Alarm.Reason, world.Combat.Alarm.SinceTick));
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.AlarmChanged && e.Name == "on" && e.Reason == "manual");
        Assert.Equal(JobKind.None, JobTestWorld.JobOf(sim, lumberjack).Kind);
        Assert.Equal(0, world.Reservations.Reservations.Count(r => r.Holder == lumberjack));
        Assert.Equal(HeroActivity.Sheltering, world.Heroes.Get(world.HeroEntity).Activity);

        CombatTestWorld.StepUntil(sim, () => new[] { lumberjack, farmer }.All(r => world.Residents.Get(r).State == ResidentState.Sheltered)
            && world.Heroes.Get(world.HeroEntity).Activity == HeroActivity.Sheltered, 2000);
        foreach (EntityId e in new[] { lumberjack, farmer, world.HeroEntity })
        {
            Assert.Equal(CombatantConditions.Sheltered, world.Combatants.Get(e).Flags & CombatantConditions.Sheltered);
            Assert.False(TargetIndex.CanFight(world.Combatants, e));
        }

        // The sheltered stand next to their shelter (their home or the center).
        EntityId center = Construction.FindCenter(sim);
        Position at = sim.Positions.Get(farmer);
        (int nx, int ny) = Core.Economy.Storages.NearestTile(Data, world.Buildings.Get(center), at.TileX, at.TileY);
        Assert.True(Core.Sim.AgentMovement.Distance(at.TileX, at.TileY, nx, ny) <= 1);

        // Nobody works while it lasts.
        sim.Step(200);
        Assert.Equal(JobKind.None, JobTestWorld.JobOf(sim, lumberjack).Kind);
        Assert.Equal(ResidentState.Sheltered, world.Residents.Get(lumberjack).State);

        // The bell calls it off: everybody comes out and works again.
        sim.Enqueue(new SetAlarmCommand(false));
        sim.Step();
        Assert.False(AlarmRules.IsOn(sim));
        Assert.DoesNotContain(world.Residents.Get(lumberjack).State, new[] { ResidentState.Sheltering, ResidentState.Sheltered, ResidentState.Defending });
        Assert.Equal(CombatantConditions.None, world.Combatants.Get(farmer).Flags);
        Assert.Equal(HeroActivity.Idle, world.Heroes.Get(world.HeroEntity).Activity);
        JobTestWorld.StepUntil(sim, () => JobTestWorld.JobOf(sim, lumberjack).Kind != JobKind.None);
        Assert.NotEqual(EntityId.None, storage);
    }

    [Fact]
    [Trait("Req", "FR-NPC-10")]
    public void SoldiersTakeTheirPostsAtTheCenterOnTheThreatsSide()
    {
        (Simulation sim, _) = NewTown(villagers: 1, guards: 2);
        GameWorld world = sim.World!;
        EntityId[] guards = [.. world.Residents.Entities.ToArray().Where(r => Data.Get(world.Residents.Get(r).Profession).Id == "guard")];
        PartyRecord party = ForceRaid(sim, 60);
        Factions.FactionTestWorld.StepTo(sim, party.WarnTick + 1);

        IReadOnlyList<int> meeting = Arrivals.MeetingTiles(sim);
        int ex = party.EntryTile % 64;
        int ey = party.EntryTile / 64;
        int[] nearest = [.. meeting.OrderBy(t => Squared((t % 64) - ex, (t / 64) - ey)).ThenBy(t => t).Take(2)];
        for (int k = 0; k < guards.Length; k++)
        {
            Assert.Equal(ResidentState.Defending, world.Residents.Get(guards[k]).State);
            CombatOrder order = world.CombatOrders.Get(guards[k]);
            Assert.Equal((CombatOrderKind.Hold, CombatStance.Defend, nearest[k]), (order.Kind, order.Stance, order.Tile));
        }

        CombatTestWorld.StepUntil(sim, () => guards.All(g => !world.Movers.Get(g).IsMoving), 500);
        Assert.All(guards, g =>
        {
            Position p = sim.Positions.Get(g);
            int post = world.CombatOrders.Get(g).Tile;
            Assert.Equal((post % 64, post / 64), (p.TileX, p.TileY));
        });

        // A released soldier gets its post again in the next tick.
        world.CombatOrders.Remove(guards[0]);
        sim.Step();
        Assert.True(world.CombatOrders.Has(guards[0]));
    }

    /// <summary>
    /// Seen in the raid bot run (<c>bot_raid_12</c>): a ring tile of the center shut in by the buildings next to it is passable but cut
    /// off, and a soldier with that post stood wherever the alarm found it (at the barracks, at the map's edge after a chase) for the
    /// whole raid. The posts are the meeting tiles the threat can get to.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-NPC-10")]
    public void NoSoldierTakesAPostShutInNextToTheCenter()
    {
        (Simulation sim, _) = NewTown(villagers: 1, guards: 2);
        GameWorld world = sim.World!;
        EntityId[] guards = [.. world.Residents.Entities.ToArray().Where(r => Data.Get(world.Residents.Get(r).Profession).Id == "guard")];
        PartyRecord party = ForceRaid(sim, 60);
        int ex = party.EntryTile % 64;
        int ey = party.EntryTile / 64;
        int shut = Arrivals.MeetingTiles(sim).OrderBy(t => Squared((t % 64) - ex, (t / 64) - ey)).ThenBy(t => t).First();
        world.Pathfinder.SetRaise(shut % 64, shut / 64, 2); // a cliff: still passable, but nobody gets onto it
        Assert.Contains(shut, Arrivals.MeetingTiles(sim));
        Assert.DoesNotContain(shut, Arrivals.MeetingTilesReachableFrom(sim, party.EntryTile));

        Factions.FactionTestWorld.StepTo(sim, party.WarnTick + 1);
        int[] nearest = [.. Arrivals.MeetingTilesReachableFrom(sim, party.EntryTile).OrderBy(t => Squared((t % 64) - ex, (t / 64) - ey)).ThenBy(t => t).Take(2)];
        for (int k = 0; k < guards.Length; k++)
        {
            CombatOrder order = world.CombatOrders.Get(guards[k]);
            Assert.Equal((CombatOrderKind.Hold, CombatStance.Defend, nearest[k]), (order.Kind, order.Stance, order.Tile));
        }

        CombatTestWorld.StepUntil(sim, () => guards.All(g => !world.Movers.Get(g).IsMoving), 500);
        Assert.All(guards, g => Assert.Equal(world.CombatOrders.Get(g).Tile, (sim.Positions.Get(g).TileY * 64) + sim.Positions.Get(g).TileX));
    }

    [Fact]
    [Trait("Req", "FR-NPC-10")]
    public void TheAlarmEndsAfterTwoQuietHoursAndThePlayersOrdersEndWithIt()
    {
        (Simulation sim, _) = NewTown(villagers: 1, guards: 1);
        GameWorld world = sim.World!;
        EntityId guard = world.Residents.Entities.ToArray().First(r => Data.Get(world.Residents.Get(r).Profession).Id == "guard");
        Territory territory = Construction.GetTerritory(sim)!.Value;
        // Far enough from the guard's post that neither sees the other, inside the alarm's zone.
        int dy = territory.CenterY > 32 ? -22 : 22;
        (int ox, int oy) = CombatTestWorld.PassableNear(sim, territory.CenterX, territory.CenterY + dy);
        Assert.True(Core.Sim.AgentMovement.Distance(ox, oy, territory.CenterX, territory.CenterY) <= territory.Radius + RaidTestWorld.Raids.EntryMarginTiles);
        EntityId orc = Orcish(sim, "orc_warrior", ox, oy);

        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step();
        long raised = sim.Tick;
        Assert.Equal(-1, world.Combat.Alarm.QuietSinceTick);
        sim.Step(Data.Combat.AlarmQuietTicks + 10);
        Assert.True(AlarmRules.IsOn(sim), "An enemy in the settlement keeps the alarm on.");

        // The orc dies: two quiet hours later the alarm ends by itself.
        sim.Enqueue(new DevKillCommand(orc));
        sim.Step(2);
        long quiet = world.Combat.Alarm.QuietSinceTick;
        Assert.True(quiet > raised);
        Factions.FactionTestWorld.StepTo(sim, quiet + Data.Combat.AlarmQuietTicks - 1);
        Assert.True(AlarmRules.IsOn(sim));
        sim.Step();
        Assert.False(AlarmRules.IsOn(sim));
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.AlarmChanged && e.Name == "off" && e.Reason == "quiet");
        Assert.False(world.CombatOrders.Has(guard));
        Assert.Equal(ResidentState.Idle, world.Residents.Get(guard).State);
        Assert.Equal(AlarmState.Off, world.Combat.Alarm);
    }

    [Fact]
    [Trait("Req", "FR-NPC-10")]
    public void AnAnnouncedRaidKeepsTheAlarmOnUntilItIsOver()
    {
        (Simulation sim, _) = NewTown(villagers: 1);
        PartyRecord party = ForceRaid(sim, 60);
        Factions.FactionTestWorld.StepTo(sim, party.WarnTick);
        Assert.True(AlarmRules.IsOn(sim));
        Factions.FactionTestWorld.StepTo(sim, party.ArriveTick - 1);
        Assert.True(AlarmRules.IsOn(sim));
        Assert.Equal(-1, sim.World!.Combat.Alarm.QuietSinceTick);
    }

    [Fact]
    [Trait("Req", "FR-HERO-12")]
    public void TheShelteredHeroTakesNoOrdersButLeavesTheShelterWhenTold()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        EntityId hero = world.HeroEntity;
        sim.Enqueue(new HeroShelterCommand(true));
        sim.Step();
        Assert.False(AlarmRules.IsOn(sim));
        Assert.Equal(HeroActivity.Sheltering, world.Heroes.Get(hero).Activity);
        CombatTestWorld.StepUntil(sim, () => world.Heroes.Get(hero).Activity == HeroActivity.Sheltered, 500);
        Assert.True(AlarmRules.IsHeroSheltered(world, hero));

        Position before = sim.Positions.Get(hero);
        (int tx, int ty) = CombatTestWorld.PassableAt(sim, before.TileX, before.TileY, 3);
        sim.Enqueue(new MoveHeroCommand(tx, ty));
        sim.Step(5);
        Assert.Equal(HeroActivity.Sheltered, world.Heroes.Get(hero).Activity);
        Assert.Equal(before, sim.Positions.Get(hero));

        // Items still reach the backpack.
        sim.Enqueue(new GiveItemCommand("wood", 3));
        sim.Step();
        Assert.Equal(3, world.Inventories.Get(hero).Count(JobTestWorld.Item(sim, "wood")));

        sim.Enqueue(new HeroShelterCommand(false));
        sim.Step();
        Assert.Equal(HeroActivity.Idle, world.Heroes.Get(hero).Activity);
        Assert.Equal(CombatantConditions.None, world.Combatants.Get(hero).Flags & CombatantConditions.Sheltered);
        sim.Enqueue(new MoveHeroCommand(tx, ty));
        sim.Step(30);
        Assert.NotEqual(before, sim.Positions.Get(hero));

        // Twice off and an alarm off when it is off are turned down with an event.
        sim.Enqueue(new HeroShelterCommand(false));
        sim.Enqueue(new SetAlarmCommand(false));
        sim.Step();
        Assert.Equal(2, world.CombatEvents.Count(e => e.Kind == CombatEventKind.CommandRejected && e.Reason == AlarmRules.RefusedReason));
    }

    [Fact]
    [Trait("Req", "FR-HERO-12")]
    public void AHeroThatLeftTheShelterStaysOutForTheRestOfTheAlarm()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step();
        Assert.Equal(HeroActivity.Sheltering, world.Heroes.Get(world.HeroEntity).Activity);
        sim.Enqueue(new HeroShelterCommand(false));
        sim.Step(20);
        Assert.Equal(HeroActivity.Idle, world.Heroes.Get(world.HeroEntity).Activity);
        Assert.True(AlarmRules.IsOn(sim));
    }

    [Fact]
    [Trait("Req", "FR-HERO-12")]
    public void AHeroOutsideTheTerritoryIsNotCalledIn()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        Territory territory = Construction.GetTerritory(sim)!.Value;
        int x = territory.CenterX + territory.Radius + 3 < 64 ? territory.CenterX + territory.Radius + 3 : territory.CenterX - territory.Radius - 3;
        (int hx, int hy) = CombatTestWorld.PassableNear(sim, Math.Clamp(x, 0, 63), territory.CenterY);
        if (territory.Contains(hx, hy))
        {
            return; // the small map is too small for this territory
        }

        CombatTestWorld.Put(sim, world.HeroEntity, hx, hy);
        Assert.True(AlarmRules.Raise(sim, AlarmReason.Raid));
        Assert.Equal(HeroActivity.Idle, world.Heroes.Get(world.HeroEntity).Activity);
    }

    private static long Squared(long dx, long dy) => (dx * dx) + (dy * dy);
}
