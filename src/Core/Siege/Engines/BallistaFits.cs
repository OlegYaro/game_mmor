using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Sim;

namespace Core.Siege.Engines;

/// <summary>
/// The ballista fitted to a tower (wave 4a, Б15, 03_combat_design §6.4, §16 п. 5; crit. К3): the player fits one to a finished
/// <see cref="BallistaFitDef.Tower"/> of at least <see cref="BallistaFitDef.TowerLevel"/> (<see cref="FitBallistaCommand"/>) for
/// <see cref="BallistaFitDef.FitCost"/>, out of the storages at once; it is ready <see cref="BallistaFitDef.FitTicks"/> later. The settlement
/// may have as many as <see cref="BallistaFitDef.EraLimits"/> allows in its era.
/// </summary>
/// <remarks>
/// A ready ballista shoots once in its unit's <see cref="UnitDef.CooldownTicks"/> while at least <see cref="BallistaFitDef.CrewMin"/> shooters
/// of the tower's side stand on the tower (its crew: the first ones in entity order; they shoot no arrows of their own,
/// <see cref="IsCrewing"/>). Its target is the hostile fighter within the unit's range plus <see cref="BallistaFitDef.RangeBonus"/> of the
/// tower that the bolt harms most by the counters table (an engine before a rider before the infantry), then the nearest, then the first in
/// entity order. The bolt flies from the first crew member's tile with the tower as its shooter (<see cref="Projectiles"/>). State:
/// <see cref="SiegeEngineState.Fits"/>; the fits run in the construction system, after the engines on order.
/// </remarks>
public static class BallistaFits
{
    /// <summary>Refusal: the data has no fits (<see cref="SiegeBalanceDef.BallistaFit"/> omitted).</summary>
    public const string NoFits = "no_ballista_fit";

    /// <summary>Refusal: the building is no finished tower of the player of the fit's level.</summary>
    public const string NotATower = "not_a_tower";

    /// <summary>Refusal: the tower has a ballista already.</summary>
    public const string HasBallista = "has_ballista";

    /// <summary>Refusal: the settlement has as many fits as its era allows.</summary>
    public const string FitLimit = "ballista_limit";

    /// <summary>True when <paramref name="tower"/> has a fitted ballista (ready or not).</summary>
    public static bool HasFit(GameWorld world, EntityId tower)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Engines.TryGetFit(tower, out _);
    }

    /// <summary>Most fits the player's settlement may have in its current era.</summary>
    public static int Limit(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.Content.Siege.BallistaFit is not { EraLimits.Count: > 0 } fit)
        {
            return 0;
        }

        int order = Construction.CurrentEra(sim).Order;
        return fit.EraLimits[Math.Clamp(order, 1, fit.EraLimits.Count) - 1];
    }

    /// <summary>Why <see cref="FitBallistaCommand"/> on <paramref name="tower"/> would be refused now (a reason above or <see cref="SiegeWorks.NoMaterials"/>), or null.</summary>
    public static string? WhyNotFit(Simulation sim, EntityId tower)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.Content.Siege.BallistaFit is not { } fit)
        {
            return NoFits;
        }

        if (sim.World is not { } world || !world.Buildings.TryGet(tower, out Building b) || b.Settlement != Building.PlayerSettlement
            || !string.Equals(Construction.DefOf(sim.Content, b).Id, fit.Tower, StringComparison.Ordinal) || WorkingLevelNumber(b) < fit.TowerLevel)
        {
            return NotATower;
        }

        if (world.Engines.TryGetFit(tower, out _))
        {
            return HasBallista;
        }

        if (world.Engines.Fits.Count >= Limit(sim))
        {
            return FitLimit;
        }

        return Construction.CanPay(sim, fit.FitCost) ? null : SiegeWorks.NoMaterials;
    }

    /// <summary>Executes <see cref="FitBallistaCommand"/> (see the class remarks).</summary>
    internal static void Fit(Simulation sim, EntityId tower)
    {
        if (WhyNotFit(sim, tower) is { } why)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, Fortifications.LogCategory, "{kind} ignored: {why}", LogField.Of("kind", FitBallistaCommand.KindName), LogField.Of("why", why));
            sim.World?.AddCombatEvent(sim.Tick, CombatEventKind.CommandRejected, tower, EntityId.None, FitBallistaCommand.KindName, why, -1, -1);
            return;
        }

        GameWorld world = sim.World!;
        BallistaFitDef fit = sim.Content.Siege.BallistaFit!;
        BuildingRules.Spend(sim, fit.FitCost);
        long ready = sim.Tick + FitTicks(sim, fit);
        world.Engines.SetFit(new BallistaFitRecord(tower, ready, BallistaFitRecord.NeverShot));
        Building b = world.Buildings.Get(tower);
        sim.Log.Write(sim.Tick, LogLevel.Info, Fortifications.LogCategory, "A ballista is fitted to tower {tower} at {x},{y}, ready at {tick}",
            LogField.Of("tower", tower.ToString()), LogField.Of("x", b.X), LogField.Of("y", b.Y), LogField.Of("tick", ready));
    }

    /// <summary>Ticks a fit takes now: the data's <see cref="BallistaFitDef.FitTicks"/>, scaled by the charter in force (wave 4b, Г2: half under «Крепкие стены»).</summary>
    public static long FitTicks(Simulation sim, BallistaFitDef fit)
    {
        ArgumentNullException.ThrowIfNull(fit);
        return Buildings.CharterRules.Scale(sim, CharterEffects.BallistaFitTicksPermille, fit.FitTicks);
    }

    /// <summary>
    /// True when <paramref name="fighter"/> works a ready fitted ballista: it stands on the tower and is one of its first
    /// <see cref="BallistaFitDef.CrewMin"/> shooters of the tower's side (entity order). Such an archer shoots no arrows.
    /// </summary>
    public static bool IsCrewing(Simulation sim, GameWorld world, EntityId fighter)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        if (world.Engines.Fits.Count == 0 || sim.Content.Siege.BallistaFit is not { } fit || !sim.Positions.TryGet(fighter, out Position p)
            || (uint)p.TileX >= (uint)world.Size || (uint)p.TileY >= (uint)world.Size)
        {
            return false;
        }

        WallTile entry = world.Walls.Layer.At((p.TileY * world.Size) + p.TileX);
        if (entry.Kind != WallTileKind.Tower || !world.Engines.TryGetFit(entry.Owner, out BallistaFitRecord record) || sim.Tick < record.ReadyTick
            || !world.Buildings.TryGet(entry.Owner, out Building b))
        {
            return false;
        }

        List<EntityId> crew = Crew(sim, world, b, fit.CrewMin);
        return crew.Count >= fit.CrewMin && crew.Contains(fighter);
    }

    /// <summary>The fits shoot (see the class remarks); a fit whose tower is gone leaves the list. Part of the construction system.</summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        List<BallistaFitRecord> fits = world.Engines.FitList;
        if (sim.Content.Siege.BallistaFit is not { } fit || !sim.Content.TryGet(fit.Unit, out UnitDef bolt))
        {
            fits.Clear();
            return;
        }

        for (int i = 0; i < fits.Count;)
        {
            BallistaFitRecord record = fits[i];
            if (!world.Buildings.TryGet(record.Tower, out Building b) || !string.Equals(Construction.DefOf(sim.Content, b).Id, fit.Tower, StringComparison.Ordinal))
            {
                fits.RemoveAt(i); // the tower is pulled down
                continue;
            }

            if (sim.Tick >= record.ReadyTick && (record.LastShotTick == BallistaFitRecord.NeverShot || sim.Tick - record.LastShotTick >= bolt.CooldownTicks)
                && TryShoot(sim, world, record.Tower, b, fit, bolt))
            {
                fits[i] = record with { LastShotTick = sim.Tick };
            }

            i++;
        }
    }

    // One bolt from the tower when its crew is up and a target in reach; true when it shot.
    private static bool TryShoot(Simulation sim, GameWorld world, EntityId tower, Building b, BallistaFitDef fit, UnitDef bolt)
    {
        if (SiegeHooks.WorkingLevel(sim.Content, b) is null)
        {
            return false;
        }

        List<EntityId> crew = Crew(sim, world, b, fit.CrewMin);
        if (crew.Count < fit.CrewMin || !sim.Positions.TryGet(crew[0], out Position from))
        {
            return false;
        }

        byte owner = EngineRules.OwnerOf(world, b);
        int range = bolt.Range + fit.RangeBonus;
        (EntityId target, int distance) = PickTarget(sim, world, b, owner, bolt, range);
        if (target == EntityId.None)
        {
            return false;
        }

        int fromTile = (from.TileY * world.Size) + from.TileX;
        var stats = new FighterStats(bolt.Attack, bolt.Defense, bolt.DamageMin, bolt.DamageMax, range, bolt.CooldownTicks, bolt.SightTiles, WeaponTiers.DefaultProjectileTicksPerTile);
        if (!Projectiles.TryFire(sim, world, tower, target, fromTile, distance, stats))
        {
            return false;
        }

        world.AddCombatEvent(sim.Tick, CombatEventKind.EngineFired, tower, target, bolt.Id, "tower", from.TileX, from.TileY);
        return true;
    }

    // The hostile fighter the bolt harms most (counter), then the nearest to the tower's footprint, then the first in entity order.
    private static (EntityId Target, int Distance) PickTarget(Simulation sim, GameWorld world, Building b, byte owner, UnitDef bolt, int range)
    {
        if (owner == byte.MaxValue)
        {
            return (EntityId.None, 0);
        }

        EntityId best = EntityId.None;
        int bestCounter = -1;
        int bestDistance = int.MaxValue;
        int size = world.Size;
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (c.Hp <= 0 || (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) != 0 || !FactionRules.IsHostile(sim, owner, c.Faction)
                || !sim.Positions.TryGet(owners[i], out Position p) || (uint)p.TileX >= (uint)size || (uint)p.TileY >= (uint)size)
            {
                continue;
            }

            int distance = EngineRules.Nearest(sim, b, p.TileX, p.TileY, size).Distance;
            if (distance > range)
            {
                continue;
            }

            int counter = DamageFormula.CounterPermille(sim.Content.Combat, bolt, sim.Content.Get<UnitDef>(c.Unit));
            if (counter > bestCounter || (counter == bestCounter && distance < bestDistance))
            {
                (best, bestCounter, bestDistance) = (owners[i], counter, distance);
            }
        }

        return bestCounter > 0 ? (best, bestDistance) : (EntityId.None, 0);
    }

    // The first `count` shooters of the tower's side on its footprint (alive, not down or sheltered, ranged, no engine), in entity order.
    private static List<EntityId> Crew(Simulation sim, GameWorld world, Building b, int count)
    {
        var crew = new List<EntityId>(count);
        byte owner = EngineRules.OwnerOf(world, b);
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length && crew.Count < count; i++)
        {
            Combatant c = values[i];
            if (c.Faction == owner && c.Hp > 0 && (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) == 0
                && sim.Positions.TryGet(owners[i], out Position p) && p.TileX >= b.X && p.TileX < b.X + width && p.TileY >= b.Y && p.TileY < b.Y + height
                && sim.Content.Get(c.Unit) is UnitDef { IsRanged: true, Engine: null })
            {
                crew.Add(owners[i]);
            }
        }

        return crew;
    }

    // The 1-based level a building works with now (the old one while upgrading); 0 while it is built or moved.
    private static int WorkingLevelNumber(Building b) => b.State switch
    {
        BuildingState.Active => b.Level,
        BuildingState.Upgrading => b.Level - 1,
        _ => 0,
    };
}

/// <summary>
/// Wave 4a (Б15, 03_combat_design §6.4): fits a ballista to the player's tower <paramref name="Tower"/> (<see cref="BallistaFits"/>) for
/// <see cref="BallistaFitDef.FitCost"/>; it shoots once ready, worked by the archers of the tower's post.
/// </summary>
/// <param name="Tower">The player's finished tower of the fit's level.</param>
public sealed record FitBallistaCommand(EntityId Tower) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "fit_ballista";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        BallistaFits.Fit(sim, Tower);
    }

    /// <summary>Writes the tower.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Tower.WriteState(writer);
    }
}
