using Core.Combat;
using Game.World;

namespace Core.Tests.Battle;

/// <summary>
/// VIS-04: a blow on a building shakes the camera by what struck — a catapult's stone most, a ram and a bolt a little, nothing else and no
/// harmless blow at all — and one read shakes by its strongest blow, not by their sum (<see cref="HitShake"/>).
/// </summary>
public sealed class HitShakeTests
{
    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void AStoneShakesMostAndOnlyHeavyBlowsShake()
    {
        Assert.True(HitShake.Of(HitKind.Stone, 10) > HitShake.Of(HitKind.Ram, 10));
        Assert.True(HitShake.Of(HitKind.Ram, 10) > 0f);
        Assert.True(HitShake.Of(HitKind.Bolt, 10) > 0f);
        foreach (HitKind kind in new[] { HitKind.Melee, HitKind.Arrow, HitKind.Oil, HitKind.Fall, HitKind.Covered })
        {
            Assert.Equal(0f, HitShake.Of(kind, 10));
        }

        Assert.Equal(0f, HitShake.Of(HitKind.Stone, 0));
        Assert.All(Enum.GetValues<HitKind>(), kind => Assert.InRange(HitShake.Of(kind, 100), 0f, 1f));
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void ManyBlowsInOneReadShakeLikeTheStrongest()
    {
        float shake = 0f;
        for (int i = 0; i < 20; i++)
        {
            shake = HitShake.Strongest(shake, HitKind.Ram, 5);
        }

        Assert.Equal(HitShake.Ram, shake);
        Assert.Equal(HitShake.Stone, HitShake.Strongest(shake, HitKind.Stone, 5));
        Assert.Equal(HitShake.Stone, HitShake.Strongest(HitShake.Stone, HitKind.Bolt, 5));
    }
}
