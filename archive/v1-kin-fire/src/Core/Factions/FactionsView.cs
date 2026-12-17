using Core.Content;
using Core.Fog;
using Core.Sim;

namespace Core.Factions;

/// <summary>One reason in the relation of the player with a faction, as the factions window lists it (FR-FAC-05).</summary>
/// <param name="Reason">Relation reason id, or <see cref="FactionsView.OtherReason"/> for the grouped rest.</param>
/// <param name="Param">What it is about (the evil faction of <c>friend_of_evil</c> and so on); 0 for the grouped rest.</param>
/// <param name="Value">What it adds now (signed); for the grouped rest the sum.</param>
/// <param name="Count">How many modifiers it stands for: 1, or the number grouped.</param>
public readonly record struct FactionReasonView(string Reason, int Param, int Value, int Count);

/// <summary>A settlement of a faction as the player may know it. An unexplored one shows nothing but that it exists.</summary>
/// <param name="Id">Settlement number.</param>
/// <param name="Explored">True when the player has seen the center tile of the site (fog of war).</param>
/// <param name="LevelId">Level id; empty while unexplored.</param>
/// <param name="Level">Level number, 1 for the first; 0 while unexplored.</param>
/// <param name="X">Column of the center; 0 while unexplored.</param>
/// <param name="Y">Row of the center; 0 while unexplored.</param>
/// <param name="State">
/// Name of the <see cref="SettlementState"/> (<c>subjugated</c> for a subjugated one, on the map too, wave 6); empty while unexplored.
/// </param>
/// <param name="TributePerDay">The gold it pays a day while subjugated (wave 6); 0 otherwise.</param>
public readonly record struct FactionSettlementView(int Id, bool Explored, string LevelId, int Level, int X, int Y, string State, int TributePerDay = 0);

/// <summary>A captive of the faction the player holds (wave 6, К18, <see cref="Raids.CaptiveRules"/>), as the factions window lists it.</summary>
/// <param name="Id">Captive number (the argument of <c>captive_order</c>).</param>
/// <param name="RaceId">Race id of the captive's faction.</param>
/// <param name="Unit">Unit id of the captive.</param>
/// <param name="DaysHeld">Whole days it has been held.</param>
/// <param name="DaysLeft">Days until it is let go without a bonus, rounded up (at least 0).</param>
/// <param name="Ransom">The gold its faction pays for it.</param>
/// <param name="RansomRefusal">Why the ransom is refused now (<see cref="Raids.CaptiveRules.WhyNotRansom"/>), or null.</param>
public readonly record struct FactionCaptiveView(int Id, string RaceId, string Unit, int DaysHeld, int DaysLeft, int Ransom, string? RansomRefusal);

/// <summary>One AI faction in the factions window.</summary>
/// <param name="Faction">Faction id.</param>
/// <param name="RaceId">Race id (the name key of the window is built from it).</param>
/// <param name="Side"><c>good</c> or <c>evil</c>.</param>
/// <param name="Relation">Relation with the player now, −100…100.</param>
/// <param name="Base">The race's start relation (what the modifiers add to).</param>
/// <param name="Stance">See <see cref="FactionsView.StanceOf"/>.</param>
/// <param name="Reasons">The largest reasons by size, then the grouped rest as the last line.</param>
/// <param name="Settlements">All settlements of the faction in number order.</param>
/// <param name="Captives">The faction's captives the player holds, in number order (wave 6).</param>
public sealed record FactionView(
    byte Faction,
    string RaceId,
    string Side,
    int Relation,
    int Base,
    string Stance,
    IReadOnlyList<FactionReasonView> Reasons,
    IReadOnlyList<FactionSettlementView> Settlements,
    IReadOnlyList<FactionCaptiveView> Captives);

/// <summary>
/// Read-only snapshot of the factions for the factions window (FR-FAC-05, FR-UI-04): the same figures as the console
/// commands <c>factions</c> and <c>settlements</c> (<see cref="RelationRules"/>, <see cref="StrategicSettlements"/>), but
/// with the reasons cut to <see cref="MaxReasons"/> and the settlements hidden behind the fog; wave 6 adds the captives the player holds.
/// Changes no state.
/// </summary>
public static class FactionsView
{
    /// <summary>Most reasons listed one by one; the rest is grouped into one <see cref="OtherReason"/> line.</summary>
    public const int MaxReasons = 8;

    /// <summary>Reason id of the grouped line.</summary>
    public const string OtherReason = "other";

    /// <summary>Stance names, worst first.</summary>
    public const string Hostile = "hostile";

    /// <summary>Between hostile and neutral.</summary>
    public const string Unfriendly = "unfriendly";

    /// <summary>Within the neutral band.</summary>
    public const string Neutral = "neutral";

    /// <summary>Friendly band.</summary>
    public const string Friendly = "friendly";

    /// <summary>Alliance band.</summary>
    public const string Alliance = "alliance";

    /// <summary>The stance of <paramref name="relation"/> with <paramref name="faction"/> by the bands of the balance (between the bands: unfriendly; friendly from <c>friendlyMin</c> on, as <see cref="FriendPerks"/>).</summary>
    public static string StanceOf(Simulation sim, int faction, int relation)
    {
        ArgumentNullException.ThrowIfNull(sim);
        FactionBalanceDef balance = sim.Content.Factions;
        if (FactionRules.IsHostile(sim, FactionIds.Player, faction))
        {
            return Hostile;
        }

        // Wave 6: the friendly band starts at FriendlyMin itself (FriendPerks.IsFriend uses the same threshold), so the label and the discount
        // agree at exactly that value; the neutral band is then the rest of NeutralMin..NeutralMax below it.
        return relation >= balance.AllianceMin ? Alliance
            : relation >= balance.FriendlyMin ? Friendly
            : relation >= balance.NeutralMin ? Neutral
            : Unfriendly;
    }

    /// <summary>Every AI faction in id order; empty before the faction table is set up or without a world.</summary>
    public static IReadOnlyList<FactionView> Build(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Factions.IsSetUp)
        {
            return [];
        }

        ContentCatalog content = sim.Content;
        var result = new List<FactionView>(FactionIds.Count(content) - 1);
        for (int faction = FactionIds.Player + 1; faction < FactionIds.Count(content); faction++)
        {
            RaceDef race = FactionIds.RaceOf(content, faction);
            int relation = RelationRules.Get(sim, FactionIds.Player, faction);
            result.Add(new FactionView(
                (byte)faction,
                race.Id,
                race.Side,
                relation,
                RelationRules.BaseOf(content, FactionIds.Player, faction),
                StanceOf(sim, faction, relation),
                Reasons(sim, faction),
                Settlements(world, content, faction),
                Captives(sim, world, race, faction)));
        }

        return result;
    }

    private static List<FactionReasonView> Reasons(Simulation sim, int faction)
    {
        // Spent modifiers (value 0) say nothing; the stable sort keeps the older of two equal ones first.
        List<RelationPart> parts = RelationRules.Breakdown(sim, FactionIds.Player, faction)
            .Where(p => p.Value != 0)
            .OrderByDescending(p => Math.Abs(p.Value))
            .ToList();
        var lines = new List<FactionReasonView>(Math.Min(parts.Count, MaxReasons + 1));
        int shown = Math.Min(parts.Count, MaxReasons);
        for (int i = 0; i < shown; i++)
        {
            lines.Add(new FactionReasonView(parts[i].Reason, parts[i].Param, parts[i].Value, 1));
        }

        if (parts.Count > shown)
        {
            lines.Add(new FactionReasonView(OtherReason, 0, parts.Skip(shown).Sum(p => p.Value), parts.Count - shown));
        }

        return lines;
    }

    private static List<FactionCaptiveView> Captives(Simulation sim, GameWorld world, RaceDef race, int faction)
    {
        var list = new List<FactionCaptiveView>();
        long ticksPerDay = sim.Calendar.TicksPerDay;
        foreach (CaptiveRecord c in Raids.CaptiveRules.Held(world))
        {
            if (c.Origin != faction)
            {
                continue;
            }

            long left = Math.Max(0, Raids.CaptiveRules.ReleaseTickOf(sim, c) - sim.Tick);
            list.Add(new FactionCaptiveView(c.Id, race.Id, sim.Content.Get(c.Unit).Id, (int)((sim.Tick - c.TakenTick) / ticksPerDay),
                (int)((left + ticksPerDay - 1) / ticksPerDay), sim.Content.Captives.RansomGoldPerUnit, Raids.CaptiveRules.WhyNotRansom(sim, c.Id)));
        }

        return list;
    }

    private static List<FactionSettlementView> Settlements(GameWorld world, ContentCatalog content, int faction)
    {
        var list = new List<FactionSettlementView>();
        foreach (SettlementRecord s in StrategicSettlements.All(world))
        {
            if (s.Faction != faction || s.IsStand)
            {
                continue; // step 3b, wave 3б.8: the dossier lists the camps; the raids' stands have their own marks (wave 3б.10)
            }

            if (world.Fog.GetState(s.X, s.Y) == FogState.Unknown)
            {
                list.Add(new FactionSettlementView(s.Id, false, string.Empty, 0, 0, 0, string.Empty));
                continue;
            }

            SettlementState state = s.IsSubjugated ? SettlementState.Subjugated : s.State;
            list.Add(new FactionSettlementView(s.Id, true, StrategicSettlements.LevelOf(content, s).Id, s.Level + 1, s.X, s.Y,
                FactionNames.SettlementStates[(int)state], s.IsSubjugated ? Raids.TakeRules.IncomeOf(content, s) : 0));
        }

        return list;
    }
}
