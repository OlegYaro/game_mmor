using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Logging;
using Core.Residents;
using Core.Sim;
using Core.WorldGen;

namespace Core.Economy;

/// <summary>
/// The tavern's rumour and veteran (wave 4b, Г4, 05_progression §3.1–3.2 and §9 п. 5, 06_plan Г4, critic В2, ADR 0037; <see cref="TavernDef"/>
/// on the tavern's level in <c>data/buildings/buildings.json</c>): two sinks of gold at a finished tavern of the player.
/// </summary>
/// <remarks>
/// <para><b>Rumour</b> (<see cref="BuyRumourCommand"/>, <see cref="WhyNotRumour"/>): «where are ruins with a blueprint», one kind only. For
/// <see cref="TavernDef.RumourGold"/> out of the treasury, at most once in <see cref="TavernDef.RumourCooldownDays"/> days, it names the ruins
/// nearest to the settlement's center (Chebyshev, ties to the lower point) that are neither opened nor explored and explores the circle of
/// <see cref="TavernDef.RumourRevealTiles"/> around them (<see cref="ChiefEventKind.RumourBought"/>). It sells no blueprint: the hero still has
/// to walk there and open the ruins, whose roll stays theirs (critic В3: the catapult's blueprint is not bought cheaply).</para>
/// <para><b>Veteran</b> (<see cref="HireVeteranCommand"/>, <see cref="WhyNotVeteran"/>): in an era whose <see cref="TavernDef.VeteranGoldIn"/>
/// is above 0, at most once in <see cref="TavernDef.VeteranCooldownDays"/> days, a resident comes next to the center for that gold and is
/// recruited at once as <see cref="TavernDef.VeteranProfession"/> into the nearest barracks with room, taking its weapon out of the storages
/// (<see cref="JobRules.OrderRecruitSoldier"/>; the soldiers are residents, MVP [решено, b2]). He does not count towards the population
/// threshold of the eras (<see cref="Construction.EraPopulation"/>): gold buys no era (critic В2). He needs a barracks with a free place, its
/// weapon in a storage, no alarm and the settlement below <see cref="EconomyBalanceDef.MaxResidents"/>.</para>
/// <para>The <c>chief</c> system drops the veterans who fell or left (<see cref="Update"/>). Integers only, nothing rolls.</para>
/// </remarks>
public static class TavernRules
{
    /// <summary>Log category of the tavern.</summary>
    public const string LogCategory = "tavern";

    /// <summary>Refusal: the building is no finished tavern of the player.</summary>
    public const string NotATavern = "not_a_tavern";

    /// <summary>Refusal: the last rumour or veteran is too recent.</summary>
    public const string Cooldown = "cooldown";

    /// <summary>Refusal: the treasury holds less than the price.</summary>
    public const string NoGold = "no_gold";

    /// <summary>Refusal of a rumour: every ruins is opened or explored already.</summary>
    public const string NoRuins = "no_ruins";

    /// <summary>Refusal of a veteran: none is offered in this era.</summary>
    public const string EraTooLow = "era";

    /// <summary>Refusal of a veteran: the settlement has as many residents as the data allow.</summary>
    public const string Full = "full";

    /// <summary>Refusal of a veteran: no barracks of the player has a free place for him.</summary>
    public const string NoBarracks = "no_barracks";

    /// <summary>Refusal of a veteran: no storage holds his weapon.</summary>
    public const string NoWeapon = "no_weapon";

    /// <summary>Refusal of a veteran: the alarm is on (no recruit walks into a fight).</summary>
    public const string Alarm = "alarm";

    /// <summary>The offers of the tavern <paramref name="tavern"/> when it is a finished tavern of the player, or null.</summary>
    public static TavernDef? OffersOf(Simulation sim, EntityId tavern)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Buildings.TryGet(tavern, out Building b) && b.Settlement == Building.PlayerSettlement
            && b.State == BuildingState.Active
            ? Construction.LevelOf(sim.Content, b).Tavern
            : null;
    }

    /// <summary>Gold a veteran costs now at <paramref name="tavern"/> (by the current era); 0 when none is offered.</summary>
    public static int VeteranGold(Simulation sim, EntityId tavern) =>
        OffersOf(sim, tavern) is { } offers ? offers.VeteranGoldIn(Construction.CurrentEra(sim).Order) : 0;

    /// <summary>The first tick a rumour may be bought again (the last one plus the cooldown); 0 before the first.</summary>
    public static long NextRumourTick(Simulation sim, TavernDef offers)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(offers);
        long last = sim.World?.Tavern.LastRumourTick ?? TavernState.Never;
        return last == TavernState.Never ? 0 : last + ((long)offers.RumourCooldownDays * sim.Calendar.TicksPerDay);
    }

    /// <summary>The first tick a veteran may be hired again (the last one plus the cooldown); 0 before the first.</summary>
    public static long NextVeteranTick(Simulation sim, TavernDef offers)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(offers);
        long last = sim.World?.Tavern.LastVeteranTick ?? TavernState.Never;
        return last == TavernState.Never ? 0 : last + ((long)offers.VeteranCooldownDays * sim.Calendar.TicksPerDay);
    }

    /// <summary>
    /// The index of the ruins a rumour would name now (see the class remarks), or -1 when every ruins is opened or explored. Read only.
    /// </summary>
    public static int RumouredRuins(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || Construction.CenterTile(sim) is not { } center)
        {
            return -1;
        }

        int best = -1;
        int bestDistance = int.MaxValue;
        for (int i = 0; i < world.Pois.Count; i++)
        {
            PointOfInterest point = world.Pois.Get(i);
            if (point.Kind != PoiKind.Ruins || world.Pois.IsOpened(i) || world.Fog.IsExplored(point.X, point.Y))
            {
                continue;
            }

            int distance = Math.Max(Math.Abs(point.X - center.X), Math.Abs(point.Y - center.Y));
            if (distance < bestDistance)
            {
                (best, bestDistance) = (i, distance);
            }
        }

        return best;
    }

    /// <summary>Why <see cref="BuyRumourCommand"/> at <paramref name="tavern"/> would be refused now (a reason above), or null.</summary>
    public static string? WhyNotRumour(Simulation sim, EntityId tavern)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (OffersOf(sim, tavern) is not { } offers)
        {
            return NotATavern;
        }

        if (sim.Tick < NextRumourTick(sim, offers))
        {
            return Cooldown;
        }

        if (RumouredRuins(sim) < 0)
        {
            return NoRuins;
        }

        return Treasury.GoldOf(sim) < offers.RumourGold ? NoGold : null;
    }

    /// <summary>Why <see cref="HireVeteranCommand"/> at <paramref name="tavern"/> would be refused now (a reason above), or null.</summary>
    public static string? WhyNotVeteran(Simulation sim, EntityId tavern) => WhyNotVeteran(sim, tavern, out _);

    /// <summary>Executes <see cref="BuyRumourCommand"/> (see the class remarks), or refuses it with an event.</summary>
    internal static void BuyRumour(Simulation sim, EntityId tavern)
    {
        if (WhyNotRumour(sim, tavern) is { } why)
        {
            ChiefRules.Refuse(sim, BuyRumourCommand.KindName, why);
            return;
        }

        GameWorld world = sim.World!;
        TavernDef offers = OffersOf(sim, tavern)!;
        PointOfInterest ruins = world.Pois.Get(RumouredRuins(sim));
        Treasury.Pay(sim, offers.RumourGold);
        world.Tavern.LastRumourTick = sim.Tick;
        world.Fog.Explore(ruins.X, ruins.Y, offers.RumourRevealTiles);
        string where = string.Create(CultureInfo.InvariantCulture, $"{ruins.X},{ruins.Y}");
        world.AddChiefEvent(sim.Tick, ChiefEventKind.RumourBought, WorldNames.ToName(ruins.Kind), where, offers.RumourGold);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "A rumour for {gold} gold names the ruins at {where}", LogField.Of("gold", offers.RumourGold),
            LogField.Of("where", where));
    }

    /// <summary>Executes <see cref="HireVeteranCommand"/> (see the class remarks), or refuses it with an event.</summary>
    internal static void HireVeteran(Simulation sim, EntityId tavern)
    {
        if (WhyNotVeteran(sim, tavern, out EntityId barracks) is { } why)
        {
            ChiefRules.Refuse(sim, HireVeteranCommand.KindName, why);
            return;
        }

        GameWorld world = sim.World!;
        TavernDef offers = OffersOf(sim, tavern)!;
        int gold = offers.VeteranGoldIn(Construction.CurrentEra(sim).Order);
        Treasury.Pay(sim, gold);
        world.Tavern.LastVeteranTick = sim.Tick;
        EntityId veteran = ResidentRules.SpawnVeteran(sim, Wants.LaborerId(sim.Content), Arrivals.MeetingTiles(sim)[0]);
        JobRules.OrderRecruitSoldier(sim, barracks, veteran, offers.VeteranProfession);
        world.AddChiefEvent(sim.Tick, ChiefEventKind.VeteranHired, offers.VeteranProfession, string.Empty, gold);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "A veteran {veteran} comes for {gold} gold into barracks {barracks}",
            LogField.Of("veteran", veteran.ToString()), LogField.Of("gold", gold), LogField.Of("barracks", barracks.ToString()));
    }

    /// <summary>The <c>chief</c> system's part: the veterans who fell or left are no veterans any more.</summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        if (world.Tavern.Veterans.Count > 0)
        {
            world.Tavern.Prune(sim, world);
        }
    }

    // The refusal of a veteran and the barracks he would join.
    private static string? WhyNotVeteran(Simulation sim, EntityId tavern, out EntityId barracks)
    {
        ArgumentNullException.ThrowIfNull(sim);
        barracks = EntityId.None;
        if (OffersOf(sim, tavern) is not { } offers)
        {
            return NotATavern;
        }

        GameWorld world = sim.World!;
        int gold = offers.VeteranGoldIn(Construction.CurrentEra(sim).Order);
        if (gold <= 0)
        {
            return EraTooLow;
        }

        if (sim.Tick < NextVeteranTick(sim, offers))
        {
            return Cooldown;
        }

        if (Construction.SettlementPopulation(sim) >= sim.Content.Economy.MaxResidents || Arrivals.MeetingTiles(sim).Count == 0)
        {
            return Full;
        }

        barracks = JobRules.BarracksWithRoom(sim, world, world.Buildings.Get(tavern), offers.VeteranProfession);
        BuildResult check = barracks == EntityId.None ? BuildResult.NotAWorkplace : JobRules.RecruitCheck(sim, world, barracks, EntityId.None, offers.VeteranProfession);
        string? refusal = check switch
        {
            BuildResult.Ok => null,
            BuildResult.NoWeapon or BuildResult.NoBow => NoWeapon,
            BuildResult.RecruitInAlarm => Alarm,
            _ => NoBarracks,
        };

        if (refusal is not null)
        {
            barracks = EntityId.None;
            return refusal;
        }

        return Treasury.GoldOf(sim) < gold ? NoGold : null;
    }
}

/// <summary>The player buys a rumour of ruins at the tavern <paramref name="Tavern"/> (wave 4b, Г4, <see cref="TavernRules.BuyRumour"/>).</summary>
/// <param name="Tavern">The tavern building.</param>
public sealed record BuyRumourCommand(EntityId Tavern) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "buy_rumour";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        TavernRules.BuyRumour(sim, Tavern);
    }

    /// <summary>Writes the tavern.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Tavern.WriteState(writer);
    }
}

/// <summary>The player hires a veteran at the tavern <paramref name="Tavern"/> (wave 4b, Г4, <see cref="TavernRules.HireVeteran"/>).</summary>
/// <param name="Tavern">The tavern building.</param>
public sealed record HireVeteranCommand(EntityId Tavern) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "hire_veteran";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        TavernRules.HireVeteran(sim, Tavern);
    }

    /// <summary>Writes the tavern.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Tavern.WriteState(writer);
    }
}
