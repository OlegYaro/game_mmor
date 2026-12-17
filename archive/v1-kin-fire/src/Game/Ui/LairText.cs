using System.Globalization;
using Core.Content;
using Core.Loot;
using Core.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The places of power in words (wave 4, Q9; Core says what they are, <see cref="LairSites.Describe"/>): the kind and its
/// guard («Стая волков: 3 волка»), the estimate against the force near the hero and the cache taking it finds once (step 2,
/// wave 2.4a: a one-time find). Shared by the click on a place, the map's markers and the toasts.
/// </summary>
public static class LairText
{
    /// <summary>The name of a kind of place (<c>lair.kind.&lt;id&gt;</c>).</summary>
    public static string KindName(Node owner, string kindId)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return owner.Tr(Cinema.MomentText.LairKey(kindId));
    }

    /// <summary>The guard's name and its fighters: «Стая волков: Волк ×3».</summary>
    public static string Guard(Node owner, LairInfo info)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(info);
        string units = string.Join(", ", info.GuardUnits.Select(u => owner.Tr("unit." + u.Unit + ".name") + " ×" + u.Count.ToString(CultureInfo.InvariantCulture)));
        return string.Format(CultureInfo.InvariantCulture, owner.Tr("ui.lair.guard"), owner.Tr("lair.guard." + info.Guard.Id), units);
    }

    /// <summary>The estimate in words («равный бой»).</summary>
    public static string Estimate(Node owner, LairEstimate estimate)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return owner.Tr("lair.estimate." + estimate.ToString().ToLowerInvariant());
    }

    /// <summary>What taking the place finds once: «клад: 40–80 зол., Слиток ×4–6».</summary>
    public static string Reward(Node owner, LairKindDef kind)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(kind);
        string items = string.Concat(kind.Cache.Items.Select(i => ", " + owner.Tr("item." + i.Item + ".name") + " ×"
            + (i.Min == i.Max ? i.Min.ToString(CultureInfo.InvariantCulture) : string.Create(CultureInfo.InvariantCulture, $"{i.Min}–{i.Max}"))));
        return string.Format(CultureInfo.InvariantCulture, owner.Tr("ui.lair.cache"), kind.Cache.GoldMin, kind.Cache.GoldMax, items);
    }

    /// <summary>The whole card of place <paramref name="point"/>: a guarded one — kind, guard, estimate, its cache; a taken one — that it is taken.</summary>
    public static string Card(Node owner, Simulation sim, int point)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(sim);
        LairInfo info = LairSites.Describe(sim, point);
        string name = KindName(owner, info.Kind.Id);
        return info.Taken
            ? string.Format(CultureInfo.InvariantCulture, owner.Tr("ui.lair.card.held"), name)
            : string.Format(CultureInfo.InvariantCulture, owner.Tr("ui.lair.card.guarded"), name, Guard(owner, info), Estimate(owner, info.Estimate), Reward(owner, info.Kind));
    }

    /// <summary>The short label of a place on the map: «Каменоломня · Стая (3)» or «Каменоломня · взято».</summary>
    public static string MapLabel(Node owner, Simulation sim, int point)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(sim);
        LairInfo info = LairSites.Describe(sim, point);
        string name = KindName(owner, info.Kind.Id);
        if (info.Taken)
        {
            return string.Format(CultureInfo.InvariantCulture, owner.Tr("ui.lair.map.held"), name);
        }

        int fighters = info.GuardUnits.Sum(u => u.Count);
        return string.Format(CultureInfo.InvariantCulture, owner.Tr("ui.lair.map.guarded"), name, owner.Tr("lair.guard_short." + info.Guard.Id), fighters);
    }
}
