using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Heroes;
using Core.Jobs;
using Core.Logging;
using Core.Residents;
using Core.Save;
using Core.Sim;
using Core.Travel;

namespace Core.Raids;

/// <summary>
/// The scouts of the scout lodge (wave 4b, Г3, 05_progression §3.2, 06_plan Г3 and Р17; owner's question 10 = (а), MVP [решено, e3]
/// «отправляет жителя-разведчика»): the order «Разведать» (<see cref="ScoutCommand"/>) on the mark of a known camp sends a resident of the
/// player from a finished lodge to look at it, with no hero and no soldier. The ruins and the expeditions stay the hero's (crit. В6).
/// </summary>
/// <remarks>
/// <para><b>The order.</b> Refused (<see cref="WhyNot"/>) without the data's <see cref="ScoutingDef"/>, for anything but a finished lodge
/// of the player, for a lodge with <see cref="ScoutingDef.ScoutsPerLodge"/> scouts out, for a camp that is not known (an AI settlement with
/// a layout, not destroyed, whose site the player has seen or has intel of), for a camp a scout is already on its way to, in an alarm, and
/// with nobody to send. The scout (<see cref="PickScout"/>) is a resident of an ordinary profession that is no soldier, not in a party and
/// not away: a laborer first, then one without a job, then the nearest to the lodge (Chebyshev), then the lower id.</para>
/// <para><b>The trip</b> (<see cref="ScoutTrip"/>, <see cref="ScoutingState"/>). The scout leaves the map where it stands (like the hero's
/// companions, <see cref="TravelRules.TakeOff"/>) and needs <see cref="ScoutingDef.TicksPerTile"/> a tile from the lodge to the camp's
/// center (Chebyshev, at least one), each way, plus <see cref="ScoutingDef.LookTicks"/> at the camp. When its look ends it does not come
/// back with a chance of <see cref="ScoutingDef.LossPermille"/> (<see cref="ScoutingDef.GatheringLossPermille"/> while a war party of the
/// camp gathers): it dies (<see cref="ResidentRules.Die"/>). Otherwise it remembers what it saw: the garrison on the map of a camp on the
/// map (<see cref="Intel.CountCamp"/>), else the garrison the camp's points field, its shooters, the siege engines it knows, its layout
/// and what it prepares. Back next to its lodge (or where it left, the lodge gone), it hands in the report: the player's intel of the camp
/// becomes it unless the player saw the camp later.</para>
/// <para>Integers only; the loss is a hash of the seed, the scout and the tick it left, so no random stream moves. Part of every tick
/// after the travel (<see cref="Tick"/>).</para>
/// </remarks>
public static class Scouting
{
    /// <summary>Log category.</summary>
    public const string LogCategory = "scouting";

    /// <summary>Refusal: the data has no scouting (<see cref="CampaignBalanceDef.Scouting"/> omitted).</summary>
    public const string NoScouting = "no_scouting";

    /// <summary>Refusal: the building is no finished scout lodge of the player.</summary>
    public const string NotALodge = "not_a_lodge";

    /// <summary>Refusal: the settlement is no known camp.</summary>
    public const string UnknownCamp = "unknown_camp";

    /// <summary>Refusal: a scout is already on its way to the camp.</summary>
    public const string AlreadyOut = "scout_out";

    /// <summary>Refusal: the lodge has as many scouts out as it sends.</summary>
    public const string LodgeBusy = "lodge_busy";

    /// <summary>Refusal: the alarm is on.</summary>
    public const string InAlarm = "alarm";

    /// <summary>Refusal: no resident may go.</summary>
    public const string NoScout = "no_scout";

    private const int Permille = 1000;

    // Salt of the loss roll (any odd constant, fixed for the saves' sake).
    private const ulong LossSalt = 0x7F4A_7C15_5C0D_E5A1UL;

    /// <summary>The scouts of <paramref name="lodge"/> out now.</summary>
    public static int OutOf(GameWorld world, EntityId lodge)
    {
        ArgumentNullException.ThrowIfNull(world);
        int count = 0;
        foreach (ScoutTrip trip in world.Scouting.Trips)
        {
            count += trip.Lodge == lodge ? 1 : 0;
        }

        return count;
    }

    /// <summary>
    /// True for a known camp: a settlement of an AI faction with a camp layout, not destroyed, whose site the player has seen or has
    /// intel of (the mark on the map).
    /// </summary>
    public static bool IsKnownCamp(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && StrategicSettlements.TryGet(world, settlement, out SettlementRecord camp) && camp.State != SettlementState.Destroyed
            && FactionIds.IsAi(sim.Content, camp.Faction) && SettlementMaterializer.TemplateOf(sim.Content, camp) is not null
            && (world.Factions.Intel.TryGet(FactionIds.Player, settlement, out _) || world.Fog.GetState(camp.X, camp.Y) != FogState.Unknown);
    }

    /// <summary>Why <see cref="ScoutCommand"/> from <paramref name="lodge"/> to <paramref name="settlement"/> would be refused now (a reason above), or null.</summary>
    public static string? WhyNot(Simulation sim, EntityId lodge, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.Content.Campaign.Scouting is not { } rules)
        {
            return NoScouting;
        }

        if (sim.World is not { } world || !IsLodge(sim, world, lodge, rules, out _))
        {
            return NotALodge;
        }

        if (OutOf(world, lodge) >= rules.ScoutsPerLodge)
        {
            return LodgeBusy;
        }

        if (!IsKnownCamp(sim, settlement))
        {
            return UnknownCamp;
        }

        if (world.Scouting.Trips.Any(t => t.Settlement == settlement))
        {
            return AlreadyOut;
        }

        if (world.Combat.Alarm.On)
        {
            return InAlarm;
        }

        return PickScout(sim, lodge) == EntityId.None ? NoScout : null;
    }

    /// <summary>The resident the lodge would send now (see the class remarks), or <see cref="EntityId.None"/>.</summary>
    public static EntityId PickScout(Simulation sim, EntityId lodge)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Buildings.TryGet(lodge, out Building b))
        {
            return EntityId.None;
        }

        (int lx, int ly) = CenterOf(sim, b);
        DefId laborer = Wants.LaborerId(sim.Content);
        EntityId best = EntityId.None;
        (int Laborer, int Busy, int Distance) bestKey = (int.MaxValue, int.MaxValue, int.MaxValue);
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Resident r = residents[i];
            ProfessionDef profession = sim.Content.Get<ProfessionDef>(r.Profession);
            if (r.State is ResidentState.Arriving or ResidentState.Leaving or ResidentState.Sheltering or ResidentState.Sheltered or ResidentState.Defending
                    or ResidentState.Travelling
                || !string.Equals(profession.Kind, "ordinary", StringComparison.Ordinal) || WorkPriorities.IsSoldier(profession)
                || world.PartyMembers.Has(owners[i]) || !sim.Positions.TryGet(owners[i], out Position p))
            {
                continue;
            }

            (int, int, int) key = (r.Profession == laborer ? 0 : 1, world.Jobs.Get(owners[i]).Kind == JobKind.None ? 0 : 1, AgentMovement.Distance(p.TileX, p.TileY, lx, ly));
            if (key.CompareTo(bestKey) < 0)
            {
                (best, bestKey) = (owners[i], key);
            }
        }

        return best;
    }

    /// <summary>
    /// The scouting's part of every tick (wired after the travel): a scout whose look ends now is lost or remembers the camp; a scout whose
    /// way home ends is put down next to its lodge and hands in its report; a trip whose scout is gone or back on the map ends. Nothing
    /// without a world or while no scout is out.
    /// </summary>
    public static void Tick(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || world.Scouting.IsDefault)
        {
            return;
        }

        foreach (ScoutTrip trip in world.Scouting.Trips.ToArray())
        {
            if (!sim.Entities.IsAlive(trip.Scout) || !world.Residents.TryGet(trip.Scout, out Resident scout) || scout.State != ResidentState.Travelling)
            {
                world.Scouting.Remove(trip.Scout);
            }
            else if (sim.Tick == trip.WatchEndTick)
            {
                Watch(sim, world, trip);
            }
            else if (sim.Tick >= trip.HomeTick)
            {
                ComeHome(sim, world, trip);
            }
        }
    }

    /// <summary>
    /// What a scout sees of <paramref name="camp"/> now (see the class remarks): an intel record of the player seen and watched now; null for a
    /// camp without a layout.
    /// </summary>
    public static IntelRecord? Look(Simulation sim, SettlementRecord camp)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return null;
        }

        if (camp.State == SettlementState.Active)
        {
            return Intel.CountCamp(sim, world, camp);
        }

        if (SettlementMaterializer.TemplateOf(sim.Content, camp) is not { } template)
        {
            return null;
        }

        RaceDef race = FactionIds.RaceOf(sim.Content, camp.Faction);
        List<DefId> units = camp.IsSubjugated ? []
            : SettlementMaterializer.ComposeGarrison(sim.Content, race, camp.Level, camp.Garrison, t => CampGrowth.Knows(sim, camp.Id, race, camp.Level, t)).Units;
        int shooters = units.Count(u => sim.Content.Get<UnitDef>(u).IsRanged);
        var engines = new SortedSet<int>();
        foreach (ArmyEntryDef entry in race.Army)
        {
            if (!camp.IsSubjugated && entry.MinLevel <= camp.Level + 1 && sim.Content.TryGetId(entry.Unit, out DefId unit) && sim.Content.Get(unit) is UnitDef { Engine: not null }
                && (entry.Technology is not { } technology || CampGrowth.Knows(sim, camp.Id, race, camp.Level, technology)))
            {
                engines.Add(unit.Value);
            }
        }

        (byte gate, byte wall, byte towers) = CampaignEstimate.LayoutOf(sim.Content, template);
        return new IntelRecord(FactionIds.Player, camp.Id, sim.Tick, units.Count, units.Count, shooters, gate, wall, towers, template.GateCauldrons,
            [.. engines.Select(e => new DefId(e))], Intel.PrepOf(world, camp), sim.Tick);
    }

    /// <summary>Executes <see cref="ScoutCommand"/> (see the class remarks).</summary>
    internal static void Send(Simulation sim, EntityId lodge, int settlement)
    {
        if (WhyNot(sim, lodge, settlement) is { } why)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "{kind} ignored: {why}", LogField.Of("kind", ScoutCommand.KindName), LogField.Of("why", why));
            sim.World?.AddCombatEvent(sim.Tick, Combat.CombatEventKind.CommandRejected, lodge, EntityId.None, ScoutCommand.KindName, why, -1, -1);
            return;
        }

        GameWorld world = sim.World!;
        ScoutingDef rules = sim.Content.Campaign.Scouting!;
        EntityId scout = PickScout(sim, lodge);
        StrategicSettlements.TryGet(world, settlement, out SettlementRecord camp);
        (int lx, int ly) = CenterOf(sim, world.Buildings.Get(lodge));
        Position at = sim.Positions.Get(scout);
        long way = (long)Math.Max(1, AgentMovement.Distance(lx, ly, camp.X, camp.Y)) * rules.TicksPerTile;
        long watchEnd = sim.Tick + way + rules.LookTicks;
        TravelRules.TakeOff(sim, world, scout);
        world.Scouting.Set(new ScoutTrip(scout, lodge, settlement, (at.TileY * world.Size) + at.TileX, sim.Tick, watchEnd, watchEnd + way, null));
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Scout {scout} leaves lodge {lodge} for camp {camp}, back at {tick}",
            LogField.Of("scout", scout.ToString()), LogField.Of("lodge", lodge.ToString()), LogField.Of("camp", settlement), LogField.Of("tick", watchEnd + way));
    }

    // The look ends: the scout is lost (it dies) or remembers the camp; a camp that is gone shows nothing.
    private static void Watch(Simulation sim, GameWorld world, ScoutTrip trip)
    {
        if (!StrategicSettlements.TryGet(world, trip.Settlement, out SettlementRecord camp) || camp.State == SettlementState.Destroyed)
        {
            return;
        }

        int loss = sim.Content.Campaign.Scouting is not { } rules ? 0
            : (Intel.PrepOf(world, camp) & IntelFlags.Gathering) != 0 ? rules.GatheringLossPermille
            : rules.LossPermille;
        if (Roll(sim, trip) < loss)
        {
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Scout {scout} does not come back from camp {camp}",
                LogField.Of("scout", trip.Scout.ToString()), LogField.Of("camp", trip.Settlement));
            world.Scouting.Remove(trip.Scout);
            ResidentRules.Die(sim, trip.Scout);
            return;
        }

        world.Scouting.Set(trip with { Report = Look(sim, camp) });
    }

    // The scout is back next to its lodge (or where it left) and hands in its report unless the player saw the camp later.
    private static void ComeHome(Simulation sim, GameWorld world, ScoutTrip trip)
    {
        int center = trip.FromTile;
        if (world.Buildings.TryGet(trip.Lodge, out Building lodge) && lodge.Settlement == Building.PlayerSettlement)
        {
            (int lx, int ly) = CenterOf(sim, lodge);
            center = (ly * world.Size) + lx;
        }

        world.Scouting.Remove(trip.Scout);
        TravelRules.PutDownAround(sim, world, [trip.Scout], center, trip.FromTile, trip.FromTile, HeroStopReason.Arrived);
        if (trip.Report is { } report
            && (!world.Factions.Intel.TryGet(FactionIds.Player, trip.Settlement, out IntelRecord known) || known.SeenTick < report.SeenTick))
        {
            world.Factions.Intel.Set(report);
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Scout {scout} is back from camp {camp}{report}",
            LogField.Of("scout", trip.Scout.ToString()), LogField.Of("camp", trip.Settlement), LogField.Of("report", trip.Report is null ? " with nothing to tell" : string.Empty));
    }

    // 0–999 from the seed, the scout and the tick it left.
    internal static int Roll(Simulation sim, ScoutTrip trip) =>
        (int)(SplitMix64.Mix(sim.Seed ^ SplitMix64.Mix(LossSalt ^ ((ulong)(uint)trip.Scout.Index * SplitMix64.Gamma) ^ (ulong)trip.StartTick)) % Permille);

    // A finished scout lodge of the player.
    private static bool IsLodge(Simulation sim, GameWorld world, EntityId lodge, ScoutingDef rules, out Building building) =>
        world.Buildings.TryGet(lodge, out building) && building.Settlement == Building.PlayerSettlement && building.State == BuildingState.Active
        && string.Equals(Construction.DefOf(sim.Content, building).Id, rules.Building, StringComparison.Ordinal);

    // The middle tile of a building's footprint.
    private static (int X, int Y) CenterOf(Simulation sim, Building b)
    {
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        return (b.X + (width / 2), b.Y + (height / 2));
    }
}

/// <summary>
/// Wave 4b (Г3): the order «Разведать» — lodge <paramref name="Lodge"/> sends a scout to camp <paramref name="Settlement"/> (<see cref="Scouting"/>).
/// </summary>
/// <param name="Lodge">The player's finished scout lodge.</param>
/// <param name="Settlement">The known camp.</param>
public sealed record ScoutCommand(EntityId Lodge, int Settlement) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "scout_camp";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Scouting.Send(sim, Lodge, Settlement);
    }

    /// <summary>Writes the lodge and the settlement.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Lodge.WriteState(writer);
        writer.WriteInt32(Settlement);
    }
}

/// <summary>DTO of <see cref="ScoutCommand"/> (format v25, wave 4b, a new command kind without a bump).</summary>
/// <param name="Index">Lodge slot index.</param>
/// <param name="Generation">Lodge generation.</param>
/// <param name="Settlement">The camp's settlement number.</param>
public sealed record ScoutCommandDto(int Index, int Generation, int Settlement) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new ScoutCommand(new EntityId(Index, Generation), Settlement);
}
