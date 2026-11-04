using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Sim;

namespace Core.Raids;

/// <summary>How the strength of a campaign against its target is told in words (06_siege_research §3.5). Append only.</summary>
public enum StrengthBand : byte
{
    /// <summary>«Безнадёжно».</summary>
    Hopeless = 0,

    /// <summary>«Опасно».</summary>
    Risky = 1,

    /// <summary>«Равные силы».</summary>
    Even = 2,

    /// <summary>«Перевес».</summary>
    Advantage = 3,
}

/// <summary>
/// What the campaign window tells before the march and while it is out (wave 5b-2, 06_siege_research §3.5: an estimate, not an exact
/// number — no ratio is printed; С19: what stays at home). Read only, computed on demand; never rolls and never changes the state.
/// </summary>
/// <param name="Band">The strength in words.</param>
/// <param name="GarrisonLow">The garrison told as a range: its low end.</param>
/// <param name="GarrisonHigh">Its high end (the same as the low end when <paramref name="Seen"/>).</param>
/// <param name="Seen">True when the camp stands on the map in sight now: the garrison is counted, not guessed.</param>
/// <param name="Walled">True when the camp's layout has a gate (a wall to get over).</param>
/// <param name="Towers">Towers of the camp's layout.</param>
/// <param name="Cauldron">True when the camp's gate has a cauldron of boiling oil.</param>
/// <param name="Fighters">Fighters that go (or went: the living ones while out).</param>
/// <param name="Ram">True when an engine goes with them.</param>
/// <param name="FoodDays">Days of food they carry (or would carry).</param>
/// <param name="StayHome">The player's soldiers that stay at home.</param>
/// <param name="RaidPossible">True when a raid on the settlement may come while the campaign is out (С19).</param>
/// <param name="ArmyAway">True when the camp's own war party is out (a raid of it on its way or on the map): «лагерь ушёл в набег».</param>
/// <param name="Razed">True while the camp's huts are razed (its garrison regrows slower).</param>
public sealed record CampaignEstimate(StrengthBand Band, int GarrisonLow, int GarrisonHigh, bool Seen, bool Walled, int Towers, bool Cauldron, int Fighters,
    bool Ram, int FoodDays, int StayHome, bool RaidPossible, bool ArmyAway, bool Razed)
{
    private const int Permille = 1000;

    /// <summary>
    /// The estimate of a campaign on <paramref name="settlement"/> with <paramref name="fighters"/> (the hero goes too); null when the
    /// settlement is unknown or has no camp layout.
    /// </summary>
    public static CampaignEstimate? Of(Simulation sim, int settlement, IReadOnlyList<EntityId> fighters)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(fighters);
        if (sim.World is not { } world || !StrategicSettlements.TryGet(world, settlement, out SettlementRecord camp)
            || SettlementMaterializer.TemplateOf(sim.Content, camp) is not { } template)
        {
            return null;
        }

        ContentCatalog content = sim.Content;
        CampaignEstimateDef rules = content.Campaign.Estimate;

        // The camp's side: its garrison on the map when it stands there (counted only when seen), else its points.
        bool onMap = camp.State == SettlementState.Active;
        List<EntityId> garrison = onMap ? SettlementMaterializer.GarrisonOf(sim, world, camp) : [];
        long campPower = onMap ? garrison.Sum(f => (long)content.Get<UnitDef>(world.Combatants.Get(f).Unit).Power) : camp.Garrison;
        int count = onMap ? garrison.Count : (int)(camp.Garrison / Math.Max(1, MeanPower(content, camp)));
        bool seen = onMap && world.Fog.GetState(camp.X, camp.Y) == FogState.Visible;
        int low = seen ? count : (int)((long)count * (Permille - rules.SpreadPermille) / Permille);
        int high = seen ? count : (int)(((long)count * (Permille + rules.SpreadPermille) + Permille - 1) / Permille);

        (bool walled, int towers) = Fortifications(content, template);
        bool ram = fighters.Any(f => Siege.SiegeWorks.IsEngine(sim, f));
        long walls = walled ? (ram ? rules.RamWallPermille : rules.WallPermille) : Permille;
        long factor = walls + ((long)towers * rules.TowerPermille) + (template.GateCauldrons ? rules.CauldronPermille : 0);
        long defended = campPower * factor / Permille;

        long ours = rules.PowerOf(content.Combat.HeroUnit);
        int residents = 0;
        foreach (EntityId fighter in fighters)
        {
            if (world.Combatants.TryGet(fighter, out Combat.Combatant c))
            {
                ours += rules.PowerOf(content.Get<UnitDef>(c.Unit).Id);
            }

            residents += world.Residents.Has(fighter) ? 1 : 0;
        }

        long ratio = defended <= 0 ? long.MaxValue : ours * Permille / defended;
        StrengthBand band = ratio >= rules.AdvantagePermille ? StrengthBand.Advantage
            : ratio >= rules.EvenPermille ? StrengthBand.Even
            : ratio >= rules.RiskyPermille ? StrengthBand.Risky
            : StrengthBand.Hopeless;

        int foodDays = CampaignRules.TryGet(world, out PartyRecord party) && party.Target == settlement && party.Phase != CampaignPhase.Muster
            ? DaysLeft(sim, party, residents)
            : CampaignRules.FoodDays(sim, residents);
        bool armyAway = world.Factions.Parties.Any(p => p.Source == settlement && p.Kind != PartyKind.Player && p.State != PartyState.Scheduled);
        bool razed = camp.RazedUntilTick != FactionTable.Never && sim.Tick < camp.RazedUntilTick;
        return new CampaignEstimate(band, low, high, seen, walled, towers, template.GateCauldrons, fighters.Count, ram, foodDays,
            CampaignRules.StayHome(sim, [.. fighters]), RaidPossibleWhileAway(sim), armyAway, razed);
    }

    /// <summary>
    /// True when a raid may reach the settlement while a campaign is out (С19: «Пока вас нет, набег возможен»): one is coming or on the
    /// map, or the anger would send one within the campaign's supply days at this hour's pace.
    /// </summary>
    public static bool RaidPossibleWhileAway(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        RaidForecast forecast = RaidForecast.Of(sim);
        long horizon = (long)sim.Content.Campaign.SupplyDays * sim.Calendar.TicksPerDay;
        return forecast.Outlook is RaidOutlook.Coming or RaidOutlook.OnMap
            || (forecast.Outlook == RaidOutlook.Brewing && forecast.ArrivalTick >= 0 && forecast.ArrivalTick - sim.Tick <= horizon);
    }

    // Whether the layout has a gate, and how many towers it has.
    private static (bool Walled, int Towers) Fortifications(ContentCatalog content, SettlementTemplateDef template)
    {
        bool walled = false;
        int towers = 0;
        foreach (TemplateBuildingDef entry in template.Buildings)
        {
            if (!content.TryGetId(entry.Building, out DefId id) || content.Get(id) is not BuildingDef def || entry.Level < 1 || entry.Level > def.Levels.Count)
            {
                continue;
            }

            string? kind = def.Levels[entry.Level - 1].Defense?.Kind;
            walled |= kind == "gate";
            towers += kind == "tower" ? 1 : 0;
        }

        return (walled, towers);
    }

    // The mean power of the units the camp's level fields (an unseen garrison's points read as fighters).
    private static int MeanPower(ContentCatalog content, SettlementRecord camp)
    {
        RaceDef race = FactionIds.RaceOf(content, camp.Faction);
        long sum = 0;
        int units = 0;
        foreach (ArmyEntryDef entry in race.Army)
        {
            if (entry.MinLevel <= camp.Level + 1 && content.TryGetId(entry.Unit, out DefId unit) && content.Get(unit) is UnitDef { Power: > 0, StructuresOnly: false } def)
            {
                sum += def.Power;
                units++;
            }
        }

        return units == 0 ? 1 : (int)(sum / units);
    }

    // Days the campaign's food lasts for its living residents.
    private static int DaysLeft(Simulation sim, PartyRecord party, int residents)
    {
        long perDay = (long)residents * sim.Content.Campaign.FoodPerFighterPerDay;
        return perDay <= 0 ? sim.Content.Campaign.SupplyDays : (int)(CampaignRules.FoodLeft(sim.Content, party) / perDay);
    }
}
