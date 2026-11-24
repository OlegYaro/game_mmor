using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Logging;
using Core.Residents;
using Core.Save;
using Core.Sim;

namespace Core.Buildings;

/// <summary>
/// The stable's simplified cavalry (wave 4b, Г5, 05_progression §3.2, 06_plan Г5; owner's question 8 = (а): no fodder, no draught teams):
/// a swordsman becomes a rider for <see cref="RidersDef.GoldCost"/> (<see cref="TrainRiderCommand"/>), and every rider costs
/// <see cref="RidersDef.UpkeepGoldPerDay"/> on top of a soldier's wage.
/// </summary>
/// <remarks>
/// <para>The stable (<see cref="RidersDef.Building"/>) is the riders' barracks: its garrison takes the rider's profession and holds
/// <see cref="RidersDef.Places"/> of them (the content check holds the two equal), so the riders train there, are its squad and keep their place
/// in it like any soldier (<see cref="JobBoard"/>). The swordsman (a soldier of the profession of <see cref="RidersDef.From"/>, living, not
/// leaving, away or in a party, not fleeing) leaves his barracks' crew, takes the rider's profession (<see cref="RidersDef.Unit"/>, keeping his
/// sword, his training and the trade he had) and his squad; he fights as the rider at once, with the same share of his health, and finds a
/// squad of riders at the next think. Refused (<see cref="WhyNot"/>) without the data's riders, for anything but a finished stable of the
/// player, a full stable, anybody but such a swordsman, in an alarm and without the gold.</para>
/// <para>The keep goes with the soldiers' wages (<see cref="FoodSupply.WagesPerDay"/>, <see cref="UpkeepPerDay"/>): what the treasury cannot
/// pay makes the army grumble (<see cref="ArmyMorale"/>). No state of its own: the riders are residents of their profession.</para>
/// </remarks>
public static class Stables
{
    /// <summary>Refusal: the data has no riders (<see cref="CombatBalanceDef.Riders"/> omitted).</summary>
    public const string NoRiders = "no_riders";

    /// <summary>Refusal: the building is no finished stable of the player.</summary>
    public const string NotAStable = "not_a_stable";

    /// <summary>Refusal: the stable has a rider in every place.</summary>
    public const string StableFull = "stable_full";

    /// <summary>Refusal: the resident is no swordsman who may become a rider now.</summary>
    public const string NotASwordsman = "not_a_swordsman";

    /// <summary>Refusal: the alarm is on.</summary>
    public const string InAlarm = "alarm";

    /// <summary>Refusal: the treasury holds less than the rider's price.</summary>
    public const string NoGold = "no_gold";

    /// <summary>The riders of the settlement now: residents of the rider's profession that are not leaving.</summary>
    public static int Riders(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || RiderProfession(sim.Content) is not { } rider)
        {
            return 0;
        }

        int count = 0;
        foreach (Resident resident in world.Residents.Values)
        {
            count += resident.Profession == rider && resident.State != ResidentState.Leaving ? 1 : 0;
        }

        return count;
    }

    /// <summary>The gold the riders cost a day on top of the soldiers' wages: <see cref="Riders"/> × <see cref="RidersDef.UpkeepGoldPerDay"/>.</summary>
    public static int UpkeepPerDay(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.Combat.Riders is { } riders ? riders.UpkeepGoldPerDay * Riders(sim) : 0;
    }

    /// <summary>
    /// The swordsmen who may become riders of <paramref name="stable"/> now (<see cref="WhyNot"/> says nothing but the gold), nearest to the
    /// stable first (Chebyshev to its top-left tile), ties to the lower id; empty for anything but a finished stable with a free place.
    /// </summary>
    public static IReadOnlyList<EntityId> Candidates(Simulation sim, EntityId stable)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Buildings.TryGet(stable, out Building b))
        {
            return [];
        }

        var found = new List<(int Distance, int Index, EntityId Entity)>();
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            string? why = WhyNot(sim, stable, owners[i]);
            if ((why is null || why == NoGold) && sim.Positions.TryGet(owners[i], out Position p))
            {
                found.Add((AgentMovement.Distance(p.TileX, p.TileY, b.X, b.Y), owners[i].Index, owners[i]));
            }
        }

        found.Sort((x, y) => (x.Distance, x.Index).CompareTo((y.Distance, y.Index)));
        return [.. found.Select(f => f.Entity)];
    }

    /// <summary>Why <see cref="TrainRiderCommand"/> would be refused now (a reason above), or null.</summary>
    public static string? WhyNot(Simulation sim, EntityId stable, EntityId swordsman)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.Content.Combat.Riders is not { } riders || RiderProfession(sim.Content) is null || ProfessionOf(sim.Content, riders.From) is not { } from)
        {
            return NoRiders;
        }

        if (sim.World is not { } world || !world.Buildings.TryGet(stable, out Building b) || b.Settlement != Building.PlayerSettlement
            || b.State != BuildingState.Active || !string.Equals(Construction.DefOf(sim.Content, b).Id, riders.Building, StringComparison.Ordinal)
            || Construction.LevelOf(sim.Content, b).Garrison is not { } garrison)
        {
            return NotAStable;
        }

        if (JobRules.RosterCount(world, stable) >= Math.Min(garrison.Slots, riders.Places))
        {
            return StableFull;
        }

        if (!sim.Entities.IsAlive(swordsman) || !world.Residents.TryGet(swordsman, out Resident resident) || resident.Profession != from
            || resident.State is ResidentState.Arriving or ResidentState.Leaving or ResidentState.Travelling || world.PartyMembers.Has(swordsman)
            || !world.Combatants.TryGet(swordsman, out Combatant c) || c.Hp <= 0 || Squads.IsFleeing(c))
        {
            return NotASwordsman;
        }

        if (world.Combat.Alarm.On)
        {
            return InAlarm;
        }

        return Treasury.GoldOf(sim) < riders.GoldCost ? NoGold : null;
    }

    /// <summary>Executes <see cref="TrainRiderCommand"/> (see the class remarks); the outcome is a building event of the command's kind.</summary>
    internal static void Remount(Simulation sim, EntityId stable, EntityId swordsman)
    {
        if (WhyNot(sim, stable, swordsman) is { } why)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, JobRules.LogCategory, "{kind} ignored: {why}", LogField.Of("kind", TrainRiderCommand.KindName), LogField.Of("why", why));
            sim.World?.AddCombatEvent(sim.Tick, CombatEventKind.CommandRejected, swordsman, stable, TrainRiderCommand.KindName, why, -1, -1);
            return;
        }

        GameWorld world = sim.World!;
        RidersDef riders = sim.Content.Combat.Riders!;
        Treasury.Pay(sim, riders.GoldCost);
        JobRules.Remount(sim, world, stable, swordsman, sim.Content.Get<ProfessionDef>(RiderProfession(sim.Content)!.Value));

        // He fights as the rider at once (CombatRules keeps a resident's unit in step with its profession), with the same share of health.
        DefId unit = sim.Content.TryGetId(riders.Unit, out DefId id) ? id : default;
        ref Combatant c = ref world.Combatants.Get(swordsman);
        int oldMax = sim.Content.Get<UnitDef>(c.Unit).Hp;
        int newMax = sim.Content.Get<UnitDef>(unit).Hp;
        c = c with { Unit = unit, Hp = oldMax <= 0 ? newMax : Math.Clamp((int)((long)c.Hp * newMax / oldMax), 1, newMax) };
        LeaveSquad(world, swordsman);

        Building b = world.Buildings.Get(stable);
        world.AddBuildingEvent(sim.Tick, TrainRiderCommand.KindName, BuildResult.Ok, stable, riders.Building, b.X, b.Y, []);
        sim.Log.Write(sim.Tick, LogLevel.Info, JobRules.LogCategory, "{swordsman} becomes a rider of stable {stable} for {gold} gold",
            LogField.Of("swordsman", swordsman.ToString()), LogField.Of("stable", stable.ToString()), LogField.Of("gold", riders.GoldCost));
    }

    // The swordsman's squad is of swordsmen: he leaves it (a squad left empty is gone) and finds one of riders at the next think.
    private static void LeaveSquad(GameWorld world, EntityId rider)
    {
        CombatState combat = world.Combat;
        int at = combat.SquadIndexOf(rider);
        if (at < 0)
        {
            return;
        }

        SquadRecord squad = combat.SquadsList[at];
        EntityId[] left = [.. squad.Members.Where(m => m != rider)];
        if (left.Length == 0)
        {
            combat.SquadsList.RemoveAt(at);
            combat.RoutCauses.Remove(squad.Id);
        }
        else
        {
            combat.SquadsList[at] = squad with { Members = left };
        }

        combat.TouchSquads();
    }

    // The profession the unit of `unit` fights for, or null.
    private static DefId? ProfessionOf(ContentCatalog content, string unit) =>
        content.TryGet(unit, out UnitDef def) && def.Profession is { } profession && content.TryGetId(profession, out DefId id) ? id : null;

    private static DefId? RiderProfession(ContentCatalog content) => content.Combat.Riders is { } riders ? ProfessionOf(content, riders.Unit) : null;
}

/// <summary>
/// Wave 4b (Г5): swordsman <paramref name="Swordsman"/> becomes a rider of stable <paramref name="Stable"/> for <see cref="RidersDef.GoldCost"/>
/// (<see cref="Stables"/>).
/// </summary>
/// <param name="Stable">The player's finished stable with a free place.</param>
/// <param name="Swordsman">A soldier of the swordsman's profession.</param>
public sealed record TrainRiderCommand(EntityId Stable, EntityId Swordsman) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "train_rider";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Stables.Remount(sim, Stable, Swordsman);
    }

    /// <summary>Writes the stable and the swordsman.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Stable.WriteState(writer);
        Swordsman.WriteState(writer);
    }
}

/// <summary>DTO of <see cref="TrainRiderCommand"/> (format v25, wave 4b, a new command kind without a bump).</summary>
/// <param name="Index">Stable slot index.</param>
/// <param name="Generation">Stable generation.</param>
/// <param name="SwordsmanIndex">Swordsman slot index.</param>
/// <param name="SwordsmanGeneration">Swordsman generation.</param>
public sealed record TrainRiderCommandDto(int Index, int Generation, int SwordsmanIndex, int SwordsmanGeneration) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new TrainRiderCommand(new EntityId(Index, Generation), new EntityId(SwordsmanIndex, SwordsmanGeneration));
}
