using Core.Content;
using Core.Determinism;
using Core.Factions;
using Core.Logging;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// «Отпустить и проследить» (concept rework step 3b, wave 3б.6, A2-21; <see cref="CaptiveOrder.ReleaseFollow"/>): the player sets a captive free and
/// sends a scout after it — the captive walks home and shows the way to its camp, unless it notices him.
/// </summary>
/// <remarks>
/// <para><b>Who goes.</b> As for the track of a raid (<see cref="Scouting.WhyNotFollow"/>): a scout of a lodge with room, or a resident on his own;
/// refused while the camp is gone or found, somebody is on its track already, the alarm sounds or nobody can go — and for a captive that cannot be set
/// free (<see cref="CaptiveRules.WhyNotRelease"/>).</para>
/// <para><b>The way home.</b> The captive goes from the town's center over the route of the world travel and lays a trail of its own
/// (<see cref="TrailLeg.Released"/>, every mark of <see cref="CaptivesBalanceDef.ReleasedStrength"/>, <see cref="TrailRules.LayReleased"/>); the scout
/// follows it by the rules of the track (<see cref="TrackReading"/>) with <see cref="CaptivesBalanceDef.FollowBonusPermille"/> more of the chance
/// (<see cref="TrackReading.FollowChance"/>), and at its end stands at the camp as on a raid's trail.</para>
/// <para><b>The tail noticed.</b> With <see cref="CaptivesBalanceDef.NoticePermille"/> (a captive of a cunning clan:
/// <see cref="CaptivesBalanceDef.CunningNoticePermille"/>) the captive notices the scout as it is set free: it walks to an abandoned site instead (one of
/// the evil races' sites with no camp, chosen by a roll), or, with none, to an empty place as far from the town on the other side; the scout comes
/// there, looks around (an abandoned site is crossed out by the fog) and the letter says he was deceived (<see cref="Scouting.TrackDeceived"/>). Such a
/// captive owes nothing: the relation does not grow. Otherwise the relation gets <see cref="CaptivesBalanceDef.ReleasedReason"/> as for «Отпустить».</para>
/// <para>Integers only; the rolls are hashes of the seed, a salt, the captive's number and the tick it was taken.</para>
/// </remarks>
public static class CaptiveFollow
{
    private const int Permille = 1000;
    private const ulong NoticeSalt = 0x2545_F491_4F6C_DD1DUL;

    /// <summary>Why <see cref="CaptiveOrder.ReleaseFollow"/> of captive <paramref name="captive"/> would be refused now (see the class remarks), or null.</summary>
    public static string? WhyNot(Simulation sim, int captive)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (CaptiveRules.WhyNotRelease(sim, captive) is { } why)
        {
            return why;
        }

        CaptiveRules.TryGet(sim, captive, out CaptiveRecord c);
        return Scouting.WhyNotFollow(sim, c.Source);
    }

    /// <summary>True when captive <paramref name="c"/> notices the scout behind it (see the class remarks).</summary>
    public static bool Notices(Simulation sim, CaptiveRecord c)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CaptivesBalanceDef rules = sim.Content.Captives;
        int chance = Interrogation.IsCunning(sim, c.Source) ? rules.CunningNoticePermille : rules.NoticePermille;
        return Roll(sim, c, 0, Permille) < chance;
    }

    /// <summary>Executes <see cref="CaptiveOrder.ReleaseFollow"/> (see the class remarks), or refuses it with an event.</summary>
    internal static void Release(Simulation sim, int captive)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (WhyNot(sim, captive) is { } why)
        {
            CaptiveRules.Refuse(sim, captive, why);
            return;
        }

        GameWorld world = sim.World!;
        CaptiveRules.TryGet(sim, captive, out CaptiveRecord c);
        StrategicSettlements.TryGet(world, c.Source, out SettlementRecord camp);
        bool noticed = Notices(sim, c);
        CaptiveRules.SetFree(sim, captive, withGoodwill: !noticed);
        (int cx, int cy) = SearchRules.CenterOf(sim, world);
        int from = (cy * world.Size) + cx;
        int campTile = (camp.Y * world.Size) + camp.X;
        int to = noticed ? AstrayTile(sim, world, c, camp, cx, cy) : campTile;
        RaidTrail trail = TrailRules.LayReleased(sim, world, camp.Id, c.Origin, from, to)!;
        Scouting.SetOut(sim, world, camp, trail, Scouting.TrackFollow);
        sim.Log.Write(sim.Tick, LogLevel.Info, Scouting.LogCategory, "Captive {id} of camp {camp} is set free with a scout behind it{noticed}",
            LogField.Of("id", c.Id), LogField.Of("camp", camp.Id), LogField.Of("noticed", noticed ? ": it noticed him" : string.Empty));
    }

    /// <summary>
    /// Where a captive that noticed the scout leads him (see the class remarks): an abandoned site chosen by a roll, else the place as far from the
    /// town's center (<paramref name="cx"/>, <paramref name="cy"/>) as the camp on the other side, kept on the map; never the camp's own tile.
    /// </summary>
    internal static int AstrayTile(Simulation sim, GameWorld world, CaptiveRecord c, SettlementRecord camp, int cx, int cy)
    {
        IReadOnlyList<int> abandoned = SearchRules.AbandonedSites(world);
        if (abandoned.Count > 0)
        {
            WorldGen.SettlementSite site = world.Map.SettlementSites[abandoned[Roll(sim, c, 1, abandoned.Count)]];
            return (site.Y * world.Size) + site.X;
        }

        int last = world.Size - 1;
        int x = Math.Clamp(cx - (camp.X - cx), 0, last);
        int y = Math.Clamp(cy - (camp.Y - cy), 0, last);
        if (x == camp.X && y == camp.Y)
        {
            x = Math.Clamp(camp.X + 1, 0, last) == camp.X ? camp.X - 1 : camp.X + 1;
        }

        return (y * world.Size) + x;
    }

    // 0…range−1 from the seed, the salt, the captive's number, the tick it was taken and `k`.
    private static int Roll(Simulation sim, CaptiveRecord c, int k, int range) =>
        (int)(SplitMix64.Mix(sim.Seed ^ SplitMix64.Mix(NoticeSalt ^ ((ulong)(uint)c.Id * SplitMix64.Gamma) ^ (ulong)c.TakenTick ^ SplitMix64.Mix((ulong)k)))
            % (ulong)Math.Max(1, range));
}
