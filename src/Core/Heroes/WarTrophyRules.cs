using Core.Content;
using Core.Factions;
using Core.Logging;
using Core.Sim;

namespace Core.Heroes;

/// <summary>
/// The hall of trophies (concept rework step 4, wave 4.18, A3-30; <c>data/war/trophies.json</c>): what the war leaves the chief, kept in
/// <see cref="ChiefState"/> (hash marker <see cref="ChiefState.TrophyHashMarker"/>).
/// </summary>
/// <remarks>
/// <para><b>Camp banners.</b> The first time the player plunders, takes or destroys a camp (not a stand), its banner hangs in the hall: every
/// banner adds <see cref="WarTrophiesDef.CampBannerMoralePermille"/> to the start morale of the player's regiments, at most
/// <see cref="WarTrophiesDef.CampBannerMoraleMaxPermille"/> together (<see cref="Combat.Veterans.Morale(Simulation, int, int, byte, bool)"/>).</para>
/// <para><b>Chief banners.</b> A stronghold's hall won with its chief fallen or yielded (4.14; one who fled leaves no banner): the chief rises
/// <see cref="WarTrophiesDef.ChiefBannerLevels"/> levels (<see cref="ChiefRules.Level"/>), with the talents they owe.</para>
/// <para><b>The arsenal.</b> With <see cref="WarTrophiesDef.FreeEngines"/>, every engine the player takes over in a plundered camp
/// (<see cref="Siege.Engines.EngineTrophies"/>) also waits in the arsenal: the next build of its kind costs nothing and is ready at once.</para>
/// <para><b>Masters.</b> A captive of <see cref="ApprenticeDef.Units"/> made a master (<see cref="Raids.CaptiveOrder.Apprentice"/>) teaches the next
/// technology of <see cref="ApprenticeDef.Techs"/> (<see cref="Raids.CaptiveRules"/>); <c>mine_shoring</c> shortens a siege's mine.</para>
/// </remarks>
public static class WarTrophyRules
{
    /// <summary>The kind of a camp's banner (<see cref="ChiefEventKind.TrophyTaken"/>).</summary>
    public const string CampBanner = "camp_banner";

    /// <summary>The kind of a chief's banner.</summary>
    public const string ChiefBanner = "chief_banner";

    /// <summary>The kind of an engine of the arsenal.</summary>
    public const string Engine = "engine";

    /// <summary>The kind of a technology a master taught.</summary>
    public const string Tech = "tech";

    private const int Permille = 1000;

    /// <summary>The rules, or null without <c>data/war/trophies.json</c> (then the war leaves no trophy).</summary>
    public static WarTrophiesDef? Rules(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.WarTrophies;
    }

    /// <summary>What the camps' banners add to the start morale of the player's regiments, in thousandths; 0 without a world or rules.</summary>
    public static int MoralePermille(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && Rules(sim) is { } rules && world.Chief.CampBannerList.Count > 0
            ? Math.Min(rules.CampBannerMoraleMaxPermille, world.Chief.CampBannerList.Count * rules.CampBannerMoralePermille)
            : 0;
    }

    /// <summary>The levels the chiefs' banners add to the chief's level (<see cref="ChiefRules.Level"/>); 0 without a world or rules.</summary>
    public static int LevelBonus(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && Rules(sim) is { } rules ? world.Chief.ChiefBanners * rules.ChiefBannerLevels : 0;
    }

    /// <summary>The levels <paramref name="chiefBanners"/> banners add under <paramref name="content"/> (a save's check).</summary>
    public static int LevelBonus(ContentCatalog content, int chiefBanners)
    {
        ArgumentNullException.ThrowIfNull(content);
        return content.WarTrophies is { } rules ? Math.Max(0, chiefBanners) * rules.ChiefBannerLevels : 0;
    }

    /// <summary>True when the player knows the technology <paramref name="tech"/> (a master taught it).</summary>
    public static bool Knows(Simulation sim, string tech)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Chief.TechList.Contains(tech, StringComparer.Ordinal);
    }

    /// <summary>
    /// The days a siege's mine needs (step 4, wave 4.11, <see cref="CampaignSiegeDef.MineDays"/>) with what the masters taught: the least share of
    /// the known technologies (<see cref="ApprenticeTechDef.MineDaysPermille"/>), rounded up, at least 1.
    /// </summary>
    public static int MineDays(Simulation sim, int mineDays)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || Rules(sim) is not { } rules || world.Chief.TechList.Count == 0)
        {
            return mineDays;
        }

        int permille = Permille;
        foreach (string id in world.Chief.TechList)
        {
            permille = Math.Min(permille, rules.Tech(id)?.MineDaysPermille ?? Permille);
        }

        return Math.Max(1, (int)((((long)mineDays * permille) + Permille - 1) / Permille));
    }

    /// <summary>The next technology a master would teach, or null when none is left (or without rules).</summary>
    public static ApprenticeTechDef? NextTech(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && Rules(sim) is { } rules
            ? rules.Apprentice.Techs.FirstOrDefault(t => !world.Chief.TechList.Contains(t.Id, StringComparer.Ordinal))
            : null;
    }

    /// <summary>How many free builds of the engine <paramref name="unit"/> wait in the arsenal.</summary>
    public static int FreeEngines(Simulation sim, DefId unit)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && Rules(sim) is { FreeEngines: true } ? world.Chief.FreeEngineList.Count(e => e == unit) : 0;
    }

    /// <summary>Camp <paramref name="camp"/> fell to the player (plundered, taken or destroyed): its banner, the first time (not a stand's).</summary>
    internal static void OnCampFell(Simulation sim, GameWorld world, SettlementRecord camp)
    {
        if (Rules(sim) is null || camp.IsStand || world.Chief.CampBannerList.Contains(camp.Id))
        {
            return;
        }

        world.Chief.CampBannerList.Add(camp.Id);
        world.AddChiefEvent(sim.Tick, ChiefEventKind.TrophyTaken, CampBanner, FactionIds.NameOf(sim.Content, camp.Faction), world.Chief.CampBannerList.Count);
        sim.Log.Write(sim.Tick, LogLevel.Info, ChiefRules.LogCategory, "The banner of settlement {id} hangs in the hall ({count}, morale +{permille}‰)",
            LogField.Of("id", camp.Id), LogField.Of("count", world.Chief.CampBannerList.Count), LogField.Of("permille", MoralePermille(sim)));
    }

    /// <summary>The hall of a stronghold was won with its chief fallen or yielded: his banner, and the chief's levels it brings.</summary>
    internal static void OnChiefBanner(Simulation sim, GameWorld world, int settlement)
    {
        if (Rules(sim) is null)
        {
            return;
        }

        int before = ChiefRules.Level(sim);
        world.Chief.ChiefBanners++;
        int after = ChiefRules.Level(sim);
        world.AddChiefEvent(sim.Tick, ChiefEventKind.TrophyTaken, ChiefBanner, settlement.ToString(System.Globalization.CultureInfo.InvariantCulture),
            world.Chief.ChiefBanners);
        for (int level = before + 1; level <= after; level++)
        {
            world.AddChiefEvent(sim.Tick, ChiefEventKind.LevelUp, string.Empty, ChiefBanner, level);
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, ChiefRules.LogCategory, "The banner of the chief of settlement {id} hangs in the hall: level {level}",
            LogField.Of("id", settlement), LogField.Of("level", after));
    }

    /// <summary>The player took over the engine <paramref name="unit"/> in a camp: with free engines, it waits in the arsenal too.</summary>
    internal static void OnEngineTaken(Simulation sim, GameWorld world, DefId unit)
    {
        if (Rules(sim) is not { FreeEngines: true })
        {
            return;
        }

        world.Chief.FreeEngineList.Add(unit);
        world.AddChiefEvent(sim.Tick, ChiefEventKind.TrophyTaken, Engine, sim.Content.Get(unit).Id, world.Chief.FreeEngineList.Count(e => e == unit));
    }

    /// <summary>Takes one free build of <paramref name="unit"/> out of the arsenal; false when none waits.</summary>
    internal static bool TryUseFreeEngine(Simulation sim, GameWorld world, DefId unit)
    {
        if (FreeEngines(sim, unit) == 0)
        {
            return false;
        }

        world.Chief.FreeEngineList.Remove(unit);
        return true;
    }

    /// <summary>A master teaches <paramref name="tech"/>.</summary>
    internal static void Learn(Simulation sim, GameWorld world, ApprenticeTechDef tech, string unitId)
    {
        world.Chief.TechList.Add(tech.Id);
        world.AddChiefEvent(sim.Tick, ChiefEventKind.TrophyTaken, Tech, tech.Id, world.Chief.TechList.Count);
        sim.Log.Write(sim.Tick, LogLevel.Info, ChiefRules.LogCategory, "A captive master ({unit}) teaches {tech}", LogField.Of("unit", unitId),
            LogField.Of("tech", tech.Id));
    }
}
