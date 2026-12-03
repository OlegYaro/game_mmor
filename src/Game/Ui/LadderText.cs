using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;

namespace Game.Ui;

/// <summary>The Great Horde's strip on the world map: what is known, in numbers and words (the translation comes in as a function).</summary>
/// <param name="Stage">The Horde's stage; the strip shows for <see cref="HordeStage.Declared"/> and <see cref="HordeStage.Marching"/> only.</param>
/// <param name="ReadinessPermille">How far it is from marching (0..1000).</param>
/// <param name="DaysToMarch">Whole days until it marches (0 once it marches).</param>
/// <param name="Joiners">Camps that send a share of their garrison.</param>
/// <param name="Points">The raid points they would send.</param>
/// <param name="Fighters">Fighters it marched with (0 before it marched).</param>
/// <param name="Faction">Faction id of its chief (name in <c>faction.&lt;id&gt;.name</c>).</param>
public sealed record HordeStripInfo(HordeStage Stage, int ReadinessPermille, int DaysToMarch, int Joiners, int Points, int Fighters, string Faction)
{
    /// <summary>True while the strip is shown.</summary>
    public bool Visible => Stage is HordeStage.Declared or HordeStage.Marching;
}

/// <summary>
/// The words and the arithmetic of the development ladder's interface (wave 4b-4, 05_progression §2–§4, ADR 0037): the tavern's rumour
/// and veteran, the scout lodge's order, the stable's rider and the Horde's strip on the map. Godot-free, so the tests read what the panels
/// show. It decides nothing: every refusal is Core's (<see cref="TavernRules.WhyNotRumour"/>, <see cref="Scouting.WhyNot"/>,
/// <see cref="Stables.WhyNot"/>), only its text is made here.
/// </summary>
public static class LadderText
{
    /// <summary>Every refusal of the tavern's offers (<c>ui.tavern.why.*</c>).</summary>
    public static readonly IReadOnlyList<string> TavernReasons =
    [
        TavernRules.NotATavern, TavernRules.Cooldown, TavernRules.NoGold, TavernRules.NoRuins, TavernRules.EraTooLow, TavernRules.Full,
        TavernRules.NoBarracks, TavernRules.NoWeapon, TavernRules.Alarm,
    ];

    /// <summary>Every refusal of an order «Разведать» (<c>ui.scout.why.*</c>).</summary>
    public static readonly IReadOnlyList<string> ScoutReasons =
    [
        Scouting.NoScouting, Scouting.NotALodge, Scouting.UnknownCamp, Scouting.AlreadyOut, Scouting.LodgeBusy, Scouting.InAlarm, Scouting.NoScout,
    ];

    /// <summary>Every refusal of «Всадник» (<c>ui.stable.why.*</c>).</summary>
    public static readonly IReadOnlyList<string> StableReasons =
    [
        Stables.NoRiders, Stables.NotAStable, Stables.StableFull, Stables.NotASwordsman, Stables.InAlarm, Stables.NoGold,
    ];

    /// <summary>The key of the line for a refusal of <paramref name="area"/> (<c>tavern</c>, <c>scout</c>, <c>stable</c>).</summary>
    public static string WhyKey(string area, string why) => "ui." + area + ".why." + why;

    /// <summary>Whole game days from now to <paramref name="tick"/>, rounded up; 0 when it is not ahead.</summary>
    public static int DaysUntil(Simulation sim, long tick)
    {
        ArgumentNullException.ThrowIfNull(sim);
        long perDay = Math.Max(1, sim.Calendar.TicksPerDay);
        return tick <= sim.Tick ? 0 : (int)Math.Min(int.MaxValue, (tick - sim.Tick + perDay - 1) / perDay);
    }

    /// <summary>The tavern's rumour line: the price and the cooldown, and the days left while it rests.</summary>
    public static string RumourLine(Func<string, string> tr, Simulation sim, TavernDef offers)
    {
        ArgumentNullException.ThrowIfNull(tr);
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(offers);
        string line = string.Format(CultureInfo.InvariantCulture, tr("ui.tavern.rumour.line"), offers.RumourGold, offers.RumourCooldownDays);
        int left = DaysUntil(sim, TavernRules.NextRumourTick(sim, offers));
        return left > 0 ? line + " " + string.Format(CultureInfo.InvariantCulture, tr("ui.tavern.rest"), left) : line;
    }

    /// <summary>The tavern's veteran line: the price in this era and the cooldown, the days left while it rests; «в эту эпоху нет» when none is offered.</summary>
    public static string VeteranLine(Func<string, string> tr, Simulation sim, EntityId tavern, TavernDef offers)
    {
        ArgumentNullException.ThrowIfNull(tr);
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(offers);
        int gold = TavernRules.VeteranGold(sim, tavern);
        if (gold <= 0)
        {
            return tr("ui.tavern.veteran.none");
        }

        string line = string.Format(CultureInfo.InvariantCulture, tr("ui.tavern.veteran.line"), gold, offers.VeteranCooldownDays);
        int left = DaysUntil(sim, TavernRules.NextVeteranTick(sim, offers));
        return left > 0 ? line + " " + string.Format(CultureInfo.InvariantCulture, tr("ui.tavern.rest"), left) : line;
    }

    /// <summary>The camps a scout of <paramref name="lodge"/> may be sent to, nearest first (ties to the lower number); only camps Core calls known.</summary>
    public static IReadOnlyList<SettlementRecord> KnownCamps(Simulation sim, EntityId lodge)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Buildings.TryGet(lodge, out Building b))
        {
            return [];
        }

        return [.. world.Factions.Settlements.Where(s => Scouting.IsKnownCamp(sim, s.Id))
            .OrderBy(s => Math.Max(Math.Abs(s.X - b.X), Math.Abs(s.Y - b.Y))).ThenBy(s => s.Id)];
    }

    /// <summary>The first lodge of the player that could scout camp <paramref name="settlement"/> now, else the first lodge (its refusal is shown), else <see cref="EntityId.None"/>.</summary>
    public static EntityId LodgeFor(Simulation sim, int settlement, out string? why)
    {
        ArgumentNullException.ThrowIfNull(sim);
        why = Scouting.NotALodge;
        EntityId first = EntityId.None;
        if (sim.World is not { } world || sim.Content.Campaign.Scouting is not { } rules)
        {
            return first;
        }

        foreach (EntityId id in world.Buildings.Entities)
        {
            Building b = world.Buildings.Get(id);
            if (b.Settlement != Building.PlayerSettlement || !string.Equals(Construction.DefOf(sim.Content, b).Id, rules.Building, StringComparison.Ordinal))
            {
                continue;
            }

            string? refusal = Scouting.WhyNot(sim, id, settlement);
            if (refusal is null)
            {
                why = null;
                return id;
            }

            if (first == EntityId.None)
            {
                (first, why) = (id, refusal);
            }
        }

        return first;
    }

    /// <summary>The scouts line of a lodge: «Следопыты: 1 из 2 в пути».</summary>
    public static string ScoutsLine(Func<string, string> tr, Simulation sim, EntityId lodge)
    {
        ArgumentNullException.ThrowIfNull(tr);
        ArgumentNullException.ThrowIfNull(sim);
        int max = sim.Content.Campaign.Scouting?.ScoutsPerLodge ?? 0;
        int away = sim.World is { } world ? Scouting.OutOf(world, lodge) : 0;
        return string.Format(CultureInfo.InvariantCulture, tr("ui.scout.out"), away, max);
    }

    /// <summary>The scouts of <paramref name="lodge"/> now out, in the order they left.</summary>
    public static IReadOnlyList<ScoutTrip> TripsOf(Simulation sim, EntityId lodge)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world ? [.. world.Scouting.Trips.Where(t => t.Lodge == lodge)] : [];
    }

    /// <summary>Where a scout is on his trip: <c>going</c> to the camp, <c>watching</c> it, or <c>returning</c> (<c>ui.scout.phase.*</c>).</summary>
    public static string ScoutPhase(Simulation sim, ScoutTrip trip)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(trip);
        long look = sim.Content.Campaign.Scouting?.LookTicks ?? 0;
        return sim.Tick < trip.WatchEndTick - look ? "going" : sim.Tick < trip.WatchEndTick ? "watching" : "returning";
    }

    /// <summary>Game hours from now to the end of the phase a scout is in (the arrival at the camp, the end of the look, the return), at least 1.</summary>
    public static int ScoutHoursLeft(Simulation sim, ScoutTrip trip)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(trip);
        long look = sim.Content.Campaign.Scouting?.LookTicks ?? 0;
        long until = ScoutPhase(sim, trip) switch
        {
            "going" => trip.WatchEndTick - look,
            "watching" => trip.WatchEndTick,
            _ => trip.HomeTick,
        };
        long perHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
        return (int)Math.Max(1, Math.Min(int.MaxValue, (until - sim.Tick + perHour - 1) / perHour));
    }

    /// <summary>The name of resident <paramref name="entity"/> from the list residents draw from («?» when it has none).</summary>
    public static string ResidentName(Simulation sim, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        IReadOnlyList<string> names = sim.Content.Names.FirstOrDefault(n => string.Equals(n.Id, "human_names", StringComparison.Ordinal))?.Names ?? [];
        return sim.World is { } world && world.Residents.TryGet(entity, out Core.Residents.Resident resident) && (uint)resident.Name < (uint)names.Count ? names[resident.Name] : "?";
    }

    /// <summary>The line of a scout on the road: «Борис → лагерь орков: идёт, ещё 5 ч».</summary>
    public static string TripLine(Func<string, string> tr, Simulation sim, ScoutTrip trip, string scout)
    {
        ArgumentNullException.ThrowIfNull(tr);
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(trip);
        if (trip.OnTrack)
        {
            return TrackText.TripLine(tr, sim, trip, scout); // concept rework step 1: the camp on the track is not named, it is looked for
        }

        string camp = sim.World is { } world && StrategicSettlements.TryGet(world, trip.Settlement, out SettlementRecord record)
            ? tr("faction." + FactionIds.NameOf(sim.Content, record.Faction) + ".name")
            : "?";
        return string.Format(CultureInfo.InvariantCulture, tr("ui.scout.trip"), scout, camp, tr("ui.scout.phase." + ScoutPhase(sim, trip)), ScoutHoursLeft(sim, trip));
    }

    /// <summary>The stable's line: the riders held of the places, the price of one and the upkeep of them all a day.</summary>
    public static string StableLine(Func<string, string> tr, Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(tr);
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.Content.Combat.Riders is not { } riders)
        {
            return string.Empty;
        }

        return string.Format(CultureInfo.InvariantCulture, tr("ui.stable.line"), Stables.Riders(sim), riders.Places, riders.GoldCost, riders.UpkeepGoldPerDay, Stables.UpkeepPerDay(sim));
    }

    /// <summary>What the Horde's strip shows now (<see cref="HordeStripInfo.Visible"/> false without a declared or marching Horde).</summary>
    public static HordeStripInfo Horde(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return new HordeStripInfo(HordeStage.None, 0, 0, 0, 0, 0, string.Empty);
        }

        HordeState horde = world.Factions.Horde;
        int faction = horde.Faction;
        string name = faction > 0 ? FactionIds.NameOf(sim.Content, faction) : string.Empty;
        return new HordeStripInfo(horde.Stage, HordeRules.ReadinessPermille(sim), DaysUntil(sim, horde.MarchTick), HordeRules.Joiners(sim, faction).Count,
            HordeRules.Points(sim, faction), horde.Fighters, name);
    }

    /// <summary>The Horde strip's line: «Орда орков: рог протрубил. Выход через 5 дн. Присоединятся: 3 лагеря (≈40 очков).»</summary>
    public static string HordeLine(Func<string, string> tr, HordeStripInfo info)
    {
        ArgumentNullException.ThrowIfNull(tr);
        ArgumentNullException.ThrowIfNull(info);
        string who = tr(FactionKey(info.Faction));
        return info.Stage == HordeStage.Marching
            ? string.Format(CultureInfo.InvariantCulture, tr("ui.horde.marching"), who, info.Fighters)
            : string.Format(CultureInfo.InvariantCulture, tr("ui.horde.declared"), who, info.DaysToMarch, info.Joiners, info.Points);
    }

    private static string FactionKey(string faction) => "faction." + (faction.Length == 0 ? "orc" : faction) + ".name";
}
