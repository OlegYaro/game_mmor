using Game.World;

namespace Core.Tests.World;

// Q25 (UX-30): «Тряска и вспышки» — everything at «полностью», all of it weaker at «мягко», nothing at «нет»; an unknown value in
// the settings file reads as «полностью».
public sealed class ShakeRulesTests
{
    [Fact]
    public void FullKeepsEverythingSoftWeakensItAndOffTakesItAway()
    {
        Assert.Equal(1f, ShakeRules.Trauma(ShakeLevel.Full));
        Assert.Equal(1f, ShakeRules.HitStop(ShakeLevel.Full));
        Assert.Equal(1f, ShakeRules.Lightning(ShakeLevel.Full));
        Assert.True(ShakeRules.WhiteFlash(ShakeLevel.Full));

        Assert.InRange(ShakeRules.Trauma(ShakeLevel.Soft), 0.1f, 0.9f);
        Assert.InRange(ShakeRules.HitStop(ShakeLevel.Soft), 0.1f, 0.9f);
        Assert.InRange(ShakeRules.Lightning(ShakeLevel.Soft), 0.1f, 0.9f);
        Assert.True(ShakeRules.WhiteFlash(ShakeLevel.Soft));

        Assert.Equal(0f, ShakeRules.Trauma(ShakeLevel.Off));
        Assert.Equal(0f, ShakeRules.HitStop(ShakeLevel.Off));
        Assert.Equal(0f, ShakeRules.Lightning(ShakeLevel.Off));
        Assert.False(ShakeRules.WhiteFlash(ShakeLevel.Off));
    }

    [Fact]
    public void TheStoredValueReadsBackAndAnUnknownOneIsFull()
    {
        Assert.All(Enum.GetValues<ShakeLevel>(), level => Assert.Equal(level, ShakeRules.FromInt((int)level)));
        Assert.Equal(ShakeLevel.Full, ShakeRules.FromInt(-1));
        Assert.Equal(ShakeLevel.Full, ShakeRules.FromInt(7));
    }
}
