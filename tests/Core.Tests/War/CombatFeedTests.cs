using Core.Combat;
using Core.Entities;

namespace Core.Tests.War;

/// <summary>
/// The feed of hits for the battle's view (iteration 2, Б2, contract of step 3a-0): a ring of 2048 that numbers every hit, reads
/// everything after a number oldest first, drops the oldest, never renumbers after a clear; the new event kinds come after the old ones.
/// </summary>
public sealed class CombatFeedTests
{
    private static CombatHit Hit(long tick, short damage) =>
        new(0, tick, HitKind.Melee, new EntityId(1, 0), new EntityId(2, 0), EntityId.None, damage, 1, 3, false, 10, 11, 0);

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void TheFeedNumbersEveryHitAndReadsWhatCameAfter()
    {
        CombatFeed feed = new();
        Assert.Equal((0, 1), (feed.LastSeq, feed.FirstSeq));

        CombatHit first = feed.Write(Hit(5, 2) with { Seq = 99 });
        feed.Write(Hit(5, 3));
        feed.Write(Hit(6, 4));

        Assert.Equal(1, first.Seq); // the feed numbers the hits, not the writer
        Assert.Equal(3, feed.LastSeq);
        CombatHit[] read = new CombatHit[8];
        Assert.Equal(2, feed.ReadSince(1, read));
        Assert.Equal([(2L, (short)3), (3L, (short)4)], read.Take(2).Select(h => (h.Seq, h.Damage)));
        Assert.Equal(0, feed.ReadSince(3, read));

        // A small buffer takes what fits, oldest first.
        CombatHit[] one = new CombatHit[1];
        Assert.Equal(1, feed.ReadSince(0, one));
        Assert.Equal(1, one[0].Seq);
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void TheRingDropsTheOldestAndAClearKeepsTheNumbers()
    {
        CombatFeed feed = new();
        for (int i = 0; i < CombatFeed.Capacity + 10; i++)
        {
            feed.Write(Hit(i, 1));
        }

        Assert.Equal(CombatFeed.Capacity + 10, feed.LastSeq);
        Assert.Equal(11, feed.FirstSeq);
        CombatHit[] all = new CombatHit[CombatFeed.Capacity + 10];
        Assert.Equal(CombatFeed.Capacity, feed.ReadSince(0, all));
        Assert.Equal(11, all[0].Seq);
        Assert.Equal(CombatFeed.Capacity + 10, all[CombatFeed.Capacity - 1].Seq);

        feed.Clear();
        Assert.Equal(feed.LastSeq + 1, feed.FirstSeq);
        Assert.Equal(0, feed.ReadSince(0, all));
        CombatHit next = feed.Write(Hit(9999, 7));
        Assert.Equal(CombatFeed.Capacity + 11, next.Seq);
        Assert.Equal(1, feed.ReadSince(0, all));
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void AHitIsAValue()
    {
        CombatHit a = Hit(3, 5);
        CombatHit b = Hit(3, 5);

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, a with { Killed = true });
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7], Enum.GetValues<HitKind>().Select(k => (int)k));
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void TheNewEventKindsComeAfterTheOldOnes()
    {
        // Append only: the kinds of before keep their numbers, the battle's new ones follow Sortie (22) in the order of 06_plan Б2 and §17.9.
        Assert.Equal(22, (int)CombatEventKind.Sortie);
        Assert.Equal(
            [CombatEventKind.SquadCharged, CombatEventKind.SquadWavering, CombatEventKind.SquadRouted, CombatEventKind.SquadRallied,
                CombatEventKind.EngineFired, CombatEventKind.WallBreached, CombatEventKind.EnginePacked, CombatEventKind.EngineAssembled,
                CombatEventKind.BattleOpened, CombatEventKind.BattlePhaseChanged, CombatEventKind.BattleClosed,
                CombatEventKind.ResidentWounded, // step 4, wave 4.17 (A3-29)
                CombatEventKind.RegimentTitled, CombatEventKind.RegimentBannerLost, CombatEventKind.RegimentFallen], // step 4, wave 4.18 (A3-28)
            Enum.GetValues<CombatEventKind>().Where(k => k > CombatEventKind.Sortie));
        // 12 (everyone to the defence) and 15 (out of arrows) were cut on 03.12.2026 and their numbers stay free.
        Assert.Equal(Enumerable.Range(0, 38).Where(k => k is not (12 or 15)), Enum.GetValues<CombatEventKind>().Select(k => (int)k));
    }
}
