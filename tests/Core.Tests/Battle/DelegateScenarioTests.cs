using Core.Sim;
using Core.Tests.Sim.Strategies;

namespace Core.Tests.Battle;

/// <summary>
/// Scenario 17 of 03_combat_design §17.11 (iteration 2, Б23, §17.10 «режим — не обязанность»): the delegate against the manual player.
/// <c>defend_delegate</c> against <c>design</c> and <c>assault_delegate</c> against <c>campaign_ladders</c>, four seeds, 60 days, 512², normal.
/// Ready when the delegate repels at least 850 ‰ of the raids <c>design</c> repels, and the manual bots lose at least 750 ‰ of what the
/// delegates lose (the manual fight is better, but not by more than a quarter): the residents killed for the defence, the campaign's
/// fallen for the assault.
/// </summary>
public sealed class DelegateScenarioTests(ITestOutputHelper output)
{
    private static readonly ulong[] _seeds = [1001, 2002, 3003, 4004];

    private static readonly string[] _bots = ["design", "defend_delegate", "campaign_ladders", "assault_delegate"];

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Category", "Simulation")]
    public void TheDelegateHoldsAsTheManualPlayerDoesAndTheManualFightIsNotMuchCheaper()
    {
        var runs = new AuditRun[_bots.Length * _seeds.Length];
        Parallel.For(0, runs.Length, i =>
        {
            StrategyEntry entry = StrategyCatalog.All.Single(e => e.Name == _bots[i / _seeds.Length]);
            runs[i] = StrategyRunner.Run(entry, _seeds[i % _seeds.Length], 512, Difficulty.Normal, 60);
        });

        long Sum(string bot, string metric) => runs.Where((_, i) => _bots[i / _seeds.Length] == bot).Sum(r => r.Last.Long(metric));
        foreach (string bot in _bots)
        {
            output.WriteLine($"{bot}: repelled {Sum(bot, "raids_repelled")} of {Sum(bot, "raids_ended")}, residents killed {Sum(bot, "killed")}, "
                + $"campaigns {Sum(bot, "campaigns")}, storms {Sum(bot, "campaign_storms")}, taken {Sum(bot, "campaign_taken")}, campaign fallen {Sum(bot, "campaign_lost")}");
        }

        long designRepelled = Sum("design", "raids_repelled");
        long delegateRepelled = Sum("defend_delegate", "raids_repelled");
        Assert.True(Sum("design", "raids_ended") >= _seeds.Length, "raids come at all");
        Assert.True(delegateRepelled * 1000 >= designRepelled * 850, $"the delegate repels {delegateRepelled}, design {designRepelled}: at least 850 ‰");
        Assert.True(Sum("design", "killed") * 1000 >= Sum("defend_delegate", "killed") * 750,
            $"the manual defence loses {Sum("design", "killed")} residents, the delegate {Sum("defend_delegate", "killed")}: at least 750 ‰ of it");
        Assert.True(Sum("assault_delegate", "campaign_storms") > 0, "the commander sounds the storm by himself");
        Assert.True(Sum("campaign_ladders", "campaign_lost") * 1000 >= Sum("assault_delegate", "campaign_lost") * 750,
            $"the manual assault loses {Sum("campaign_ladders", "campaign_lost")}, the delegate {Sum("assault_delegate", "campaign_lost")}: at least 750 ‰ of it");
        Assert.Empty(runs.SelectMany(r => r.Bugs));
    }
}
