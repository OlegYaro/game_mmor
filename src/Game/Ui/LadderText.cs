using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;

namespace Game.Ui;

/// <summary>Where a charter stands for the player (wave 4b-4).</summary>
public enum CharterStanding
{
    /// <summary>The settlement has not reached the charters' era.</summary>
    Locked = 0,

    /// <summary>It may be chosen now (or later, when the treasury lacks the price).</summary>
    Open = 1,

    /// <summary>Chosen and in force.</summary>
    InForce = 2,

    /// <summary>Chosen after a change: its effects start after the delay.</summary>
    Waiting = 3,
}

/// <summary>One charter as the town hall's picker shows it.</summary>
/// <param name="Id">Charter id (<c>charter.&lt;id&gt;.name</c>).</param>
/// <param name="State">Where it stands.</param>
/// <param name="Price">Gold choosing it costs now (0 for the first, free choice).</param>
/// <param name="DelayDays">Days a change waits before the new effects start (0 for the first choice).</param>
/// <param name="DaysLeft">Days until a waiting charter is in force (0 otherwise).</param>
/// <param name="WhyNot">The refusal of Core (<see cref="CharterRules.WhyNot"/>), or null.</param>
/// <param name="Effects">The lasting effects, in the data's order.</param>
public sealed record CharterCard(string Id, CharterStanding State, int Price, int DelayDays, int DaysLeft, string? WhyNot, IReadOnlyList<CharterEffectDef> Effects);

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
/// The words and the arithmetic of the development ladder's interface (wave 4b-4, 05_progression §2–§4, ADR 0037): the charters of the
/// town hall, the tavern's rumour and veteran, the scout lodge's order, the stable's rider and the Horde's strip on the map. Godot-free,
/// so the tests read what the panels show. It decides nothing: every refusal is Core's (<see cref="CharterRules.WhyNot"/>,
/// <see cref="TavernRules.WhyNotRumour"/>, <see cref="Scouting.WhyNot"/>, <see cref="Stables.WhyNot"/>), only its text is made here.
/// </summary>
public static class LadderText
{
    /// <summary>Every refusal of a charter, in Core's words (<c>ui.charter.why.*</c>).</summary>
    public static readonly IReadOnlyList<string> CharterReasons = [CharterRules.Unknown, CharterRules.EraTooLow, CharterRules.Same, CharterRules.NoGold];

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

    /// <summary>The effect kinds a charter may have (<c>ui.charter.effect.*</c>), the ones <see cref="CharterEffects"/> names.</summary>
    public static readonly IReadOnlyList<string> EffectKinds =
    [
        CharterEffects.WallHpPermille, CharterEffects.TowerHpPermille, CharterEffects.CauldronFree, CharterEffects.BallistaFitTicksPermille,
        CharterEffects.GarrisonMoraleStart, CharterEffects.MarchSupplyDays, CharterEffects.MarchSpeedPermille, CharterEffects.IntelAgePermille,
    ];

    /// <summary>The key of a charter's name.</summary>
    public static string NameKey(string charter) => "charter." + charter + ".name";

    /// <summary>The key of «Откроет»: what a charter lets the player do (its own words, not a number).</summary>
    public static string OpensKey(string charter) => "charter." + charter + ".opens";

    /// <summary>The key of a charter effect's line (<c>{0}</c> is the value).</summary>
    public static string EffectKey(string kind) => "ui.charter.effect." + kind;

    /// <summary>The key of the line for a refusal of <paramref name="area"/> (<c>charter</c>, <c>tavern</c>, <c>scout</c>, <c>stable</c>).</summary>
    public static string WhyKey(string area, string why) => "ui." + area + ".why." + why;

    /// <summary>The line of effect <paramref name="effect"/>: «Стены и башни +20 % прочности».</summary>
    public static string EffectLine(Func<string, string> tr, CharterEffectDef effect)
    {
        ArgumentNullException.ThrowIfNull(tr);
        ArgumentNullException.ThrowIfNull(effect);
        return string.Format(CultureInfo.InvariantCulture, tr(EffectKey(effect.Kind)), ShownValue(effect));
    }

    // Permille effects are shown as percent; a multiplier (500 = half) as the percent it saves; days and points as they are.
    private static int ShownValue(CharterEffectDef effect) => effect.Kind switch
    {
        CharterEffects.WallHpPermille or CharterEffects.TowerHpPermille or CharterEffects.MarchSpeedPermille => effect.Value / 10,
        CharterEffects.BallistaFitTicksPermille or CharterEffects.IntelAgePermille => (1000 - effect.Value) / 10,
        _ => effect.Value,
    };

    /// <summary>The cards of the charters on offer, in the data's order (empty without a world or the charters' data).</summary>
    public static IReadOnlyList<CharterCard> Charters(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return [];
        }

        CharterBalanceDef rules = sim.Content.Charters;
        bool eraReached = sim.Content.TryGet(rules.Era, out EraDef era) && Construction.CurrentEra(sim).Order >= era.Order;
        var cards = new List<CharterCard>(rules.Charters.Count);
        foreach (CharterDef charter in rules.Charters)
        {
            bool chosen = !world.Charter.IsDefault && string.Equals(world.Charter.Charter, charter.Id, StringComparison.Ordinal);
            CharterStanding state = !eraReached ? CharterStanding.Locked
                : !chosen ? CharterStanding.Open
                : CharterRules.InForce(sim) ? CharterStanding.InForce : CharterStanding.Waiting;
            int left = state == CharterStanding.Waiting ? DaysUntil(sim, world.Charter.ActiveFromTick) : 0;
            bool first = world.Charter.IsDefault;
            cards.Add(new CharterCard(charter.Id, state, CharterRules.PriceNow(sim), first ? 0 : rules.DelayDays, left, CharterRules.WhyNot(sim, charter.Id), charter.Effects));
        }

        return cards;
    }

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
