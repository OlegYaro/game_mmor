using Core.Logging;

namespace Core.Sim;

/// <summary>
/// First system: moves <see cref="Simulation.Now"/> and the tile layer's clock (<see cref="Tiles.TileChanges.Tick"/>:
/// fading trails and roads fall due) to the current tick and logs new days, seasons and years (FR-TIME-01 groundwork;
/// the game has no night, OD-B14).
/// </summary>
internal sealed class ClockSystem : ISimSystem
{
    public const string SystemName = "clock";
    private const string Category = "calendar";

    public string Name => SystemName;

    public void Update(Simulation sim)
    {
        CalendarDate previous = sim.Now;
        CalendarDate now = sim.Calendar.At(sim.Tick);
        sim.Now = now;
        sim.World?.Tiles.AdvanceTo(sim.Tick);

        SimLog log = sim.Log;
        if (now.Day != previous.Day)
        {
            if (now.Year != previous.Year)
            {
                log.Write(sim.Tick, LogLevel.Info, Category, "Year {year} begins", LogField.Of("year", now.Year));
            }

            if (now.Season != previous.Season)
            {
                log.Write(sim.Tick, LogLevel.Info, Category, "Season {season} begins", LogField.Of("season", now.Season));
            }

            log.Write(sim.Tick, LogLevel.Info, Category, "Day {day} begins", LogField.Of("day", now.Day));
        }
    }
}

/// <summary>Second system: executes the queued commands due in the current tick, in (tick, sequence) order.</summary>
internal sealed class CommandSystem : ISimSystem
{
    public const string SystemName = "commands";

    public string Name => SystemName;

    public void Update(Simulation sim) => sim.ExecuteDueCommands();
}

/// <summary>
/// Third system: constructions, upgrades and moves of buildings count down and finish (FR-BUILD-02, 09, 13). Runs after
/// the commands, so an order's tick counts as its first, and before the movement, so tiles a finished move frees are
/// walkable in the same tick. Simulations without a world skip it.
/// </summary>
internal sealed class ConstructionSystem : ISimSystem
{
    public const string SystemName = "construction";

    public string Name => SystemName;

    public void Update(Simulation sim) => Core.Buildings.BuildingRules.Update(sim);
}

/// <summary>
/// Fourth system: every tick the stumps felled the stump days ago disappear (P-70, exactly a day after the felling);
/// at the first tick of every game day the saplings whose time has come grow (FR-WORLD-04) and walked tiles that faded
/// back to plain ground are dropped from memory (FR-WORLD-15). Runs after the commands, so a building placed this tick
/// has already cleared the flora under it, and before the work, so the residents see the new trees and the freed tiles
/// in the same tick. Simulations without a world skip it.
/// </summary>
internal sealed class TileSystem : ISimSystem
{
    public const string SystemName = "tiles";

    public string Name => SystemName;

    public void Update(Simulation sim)
    {
        if (sim.World is not { } world || sim.Tick == 0)
        {
            return;
        }

        world.Tiles.RemoveOldStumps((long)sim.Content.Regrowth.StumpDays * sim.Calendar.TicksPerDay);
        if (sim.Now.TickOfDay != 0)
        {
            return;
        }

        int grown = world.Tiles.GrowFlora(sim.Content.Regrowth, sim.Content.WorldGen.Resources.Trees, sim.Calendar.TicksPerDay);
        world.Tiles.CompactWalks();
        if (grown > 0)
        {
            sim.Log.Write(sim.Tick, LogLevel.Info, SystemName, "{count} trees grew", LogField.Of("count", grown));
        }
    }
}

/// <summary>
/// Fifth system: at the first tick of every game day the residents eat from the storages, a shortage slows the work
/// and sends hungry residents away, and the tax arrives (FR-ECO-10, FR-ECO-06). Runs after the construction, so a
/// storage finished this tick already holds food, and before the residents, so a resident who leaves takes its first
/// step this tick. Simulations without a world skip it.
/// </summary>
internal sealed class EconomySystem : ISimSystem
{
    public const string SystemName = "economy";

    public string Name => SystemName;

    public void Update(Simulation sim) => Core.Economy.EconomyRules.Update(sim);
}

/// <summary>
/// Sixth system (M4, ADR 0014 в): the factions' strategic layer. Its hourly part runs in the first tick of every game hour
/// (relations fade, settlements grow, garrisons and treasuries, anger and the raid decision); its event part runs only
/// in the tick the table's next event falls due (parties gather, march, warn, arrive, return; retaliations). Runs after
/// the economy, so the wealth counts today's tax, and before the residents, so a newcomer sees the days without raids.
/// The rules are <see cref="Factions.FactionRules.Update"/> (slices C1, C3, C6). Simulations without a world skip it.
/// </summary>
internal sealed class FactionSystem : ISimSystem
{
    public const string SystemName = "factions";

    public string Name => SystemName;

    public void Update(Simulation sim) => Core.Factions.FactionRules.Update(sim);
}

/// <summary>
/// Seventh system (M5 slice C5): the travel across the world map. While the player's party travels it arrives at its tick, or a
/// threat at home (the alarm, an announced raid) stops it on its way. Runs after the factions, so a raid warning given this
/// tick stops it in the same tick, and before the residents and the raid, so the members are back on the map before the alarm
/// shelters and posts them. The rules are <see cref="Travel.TravelRules.Update"/>. Returns at once while nobody travels.
/// Wave 4b (Г3): the scouts of the scout lodges follow (<see cref="Raids.Scouting.Tick"/>), so a scout back this tick is on the map
/// before the residents and the alarm.
/// </summary>
internal sealed class TravelSystem : ISimSystem
{
    public const string SystemName = "travel";

    public string Name => SystemName;

    public void Update(Simulation sim)
    {
        Core.Travel.TravelRules.Update(sim);
        Core.Raids.Scouting.Tick(sim); // wave 4b (Г3)
    }
}

/// <summary>
/// Eighth system: homeless residents move into free house places, and once a day at the arrival hour a newcomer may
/// arrive (FR-NPC-01, E2). Runs after the construction, so a house finished this tick already offers its places, and
/// before the movement, so a newcomer takes its first step in the tick it appears. Simulations without a world skip it.
/// </summary>
internal sealed class ResidentSystem : ISimSystem
{
    public const string SystemName = "residents";

    public string Name => SystemName;

    public void Update(Simulation sim) => Core.Residents.ResidentRules.Update(sim);
}

/// <summary>
/// Ninth system (M4, ADR 0014 в): the raid on the map and the alarm. It runs only while a party's fighters are on the
/// map or the alarm is on, and returns at once otherwise: residents and the hero take shelter, defenders go to their
/// posts, the party's AI picks objectives, sets ladders, plunders and retreats, and the fighters with orders get new
/// path goals. Runs before the movement, so the goals are walked in the same tick. The rules are
/// <see cref="Raids.RaidRules.Update"/> (slice C3). Simulations without a world skip it.
/// </summary>
internal sealed class RaidSystem : ISimSystem
{
    public const string SystemName = "raid";

    public string Name => SystemName;

    public void Update(Simulation sim) => Core.Raids.RaidRules.Update(sim);
}

/// <summary>
/// Tenth system: walkers (the hero, residents) advance along their paths and heroes spend or regain stamina
/// (FR-HERO-01, FR-NPC-02). Runs after the commands, so an order moves the hero in the tick it executes, and before the
/// fog, so sight follows the new position. Simulations without a world skip it.
/// </summary>
internal sealed class MovementSystem : ISimSystem
{
    public const string SystemName = "movement";

    public string Name => SystemName;

    public void Update(Simulation sim) => AgentMovement.Update(sim);
}

/// <summary>
/// Eleventh system (M4, ADR 0014 в): the fight. It runs only while a combatant outside a shelter is near an enemy or a
/// projectile is in flight: residents' units follow their professions, fighters pick targets, strike and shoot,
/// projectiles hit, gates and ladders take damage, the dead are removed through the buffer, the hurt heal and broken gates
/// are restored. Runs after the movement, so a blow lands on whoever came close this tick, and before the jobs, so the
/// fallen and the sheltered take no work. The rules are <see cref="Combat.CombatRules.Update"/> (slice C2). Simulations
/// without a world skip it.
/// </summary>
internal sealed class CombatSystem : ISimSystem
{
    public const string SystemName = "combat";

    public string Name => SystemName;

    public void Update(Simulation sim) => Core.Combat.CombatRules.Update(sim);
}

/// <summary>
/// The places of power (wave 4, Q9, <see cref="Loot.LairRules"/>): a lair's guard comes onto the map near the player's
/// fighters and leaves it far from them, a place whose last guard fell in this tick's fight becomes the player's, and the
/// orcs' bands come for the held places. Runs right after the fight, in the tick of the death. Simulations without a world or
/// without places in the content skip it.
/// </summary>
internal sealed class LairSystem : ISimSystem
{
    public const string SystemName = "lairs";

    public string Name => SystemName;

    public void Update(Simulation sim) => Core.Loot.LairRules.Update(sim);
}

/// <summary>
/// Last system (wave 5a, frame K-3): the chief's clock: the smith hands over the gear that is ready, and every game hour the freed
/// captives waiting at their places join once a house has room or go to the people when their time is up. Fame itself is added
/// where the deeds happen. Wave 5b: the decrees end and finish their rest (<see cref="Core.Heroes.EdictRules"/>), and every game hour
/// the party counts its state milestones and its ruin clock (<see cref="Core.Heroes.PartyRules"/>). Wave 4b: the town hall's charter starts
/// its effects (<see cref="Core.Buildings.CharterRules"/>) and the tavern drops its fallen veterans (<see cref="Core.Economy.TavernRules"/>).
/// Simulations without a world skip it.
/// </summary>
internal sealed class ChiefSystem : ISimSystem
{
    public const string SystemName = "chief";

    public string Name => SystemName;

    public void Update(Simulation sim)
    {
        if (sim.World is not { } world)
        {
            return;
        }

        if (world.Chief.ForgeOrders.Count > 0)
        {
            Core.Heroes.GearRules.CompleteForge(sim, world);
        }

        int ticksPerHour = Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        if (world.Chief.WaitingCaptives.Count > 0 && sim.Tick % ticksPerHour == 0)
        {
            Core.Loot.LairRules.UpdateWaitingCaptives(sim, world);
        }

        if (world.Chief.Edicts.Count > 0)
        {
            Core.Heroes.EdictRules.Update(sim, world);
        }

        if (sim.Tick % ticksPerHour == 0)
        {
            Core.Heroes.PartyRules.Update(sim, world);
        }

        // Wave 4b-1: the charter's effects start in their tick (Г2); the tavern forgets the veterans who fell or left (Г4).
        Core.Buildings.CharterRules.Update(sim, world);
        Core.Economy.TavernRules.Update(sim, world);
    }
}

/// <summary>
/// Twelfth system: residents work (FR-NPC-06, FR-NPC-07, ADR 0009): a resident with a job checks it and moves it on
/// (arrived, a work cycle done, the load handed in), an idle one whose think tick has come looks for a job on the board
/// or walks to a free tile next to the center. Runs after the movement, so work starts in the tick a resident arrives.
/// Simulations without a world skip it.
/// </summary>
internal sealed class JobSystem : ISimSystem
{
    public const string SystemName = "jobs";

    public string Name => SystemName;

    public void Update(Simulation sim) => Core.Jobs.JobRules.Update(sim);
}

/// <summary>
/// Thirteenth system: heroes standing next to their node work on it and fill the backpack (FR-HERO-02, FR-WORLD-05). Runs
/// after the movement, so gathering starts in the tick the hero arrives. Simulations without a world skip it.
/// </summary>
internal sealed class GatherSystem : ISimSystem
{
    public const string SystemName = "gather";

    public string Name => SystemName;

    public void Update(Simulation sim) => HeroRules.UpdateGathering(sim);
}

/// <summary>
/// Last system: recomputes the visible fog layer from the revealers and the time of day (FR-WORLD-06). Runs after
/// the commands so circles reflect this tick's spawns and moves; cheap when nothing moved (one list compare).
/// Simulations without a world skip it.
/// </summary>
internal sealed class FogSystem : ISimSystem
{
    public const string SystemName = "fog";

    public string Name => SystemName;

    public void Update(Simulation sim) => sim.RefreshFog();
}
