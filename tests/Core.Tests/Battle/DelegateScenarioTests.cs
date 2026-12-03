using Core.Sim;
using Core.Tests.Sim.Strategies;

namespace Core.Tests.Battle;

/// <summary>
/// Scenario 17 of 03_combat_design §17.11 (iteration 2, Б23, §17.10 «режим — не обязанность»): the delegate against the manual player.
/// <c>defend_delegate</c> against <c>design</c> and <c>assault_delegate</c> against <c>campaign_ladders</c>, four seeds, 60 days, 512², normal.
/// Ready when the delegate repels at least 850 ‰ of the raids <c>design</c> repels, and the manual bots lose at least 750 ‰ of what the
/// delegates lose (the manual fight is better, but not by more than a quarter): the residents killed for the defence, the fallen of the
/// first campaign for the assault.
/// </summary>
/// <remarks>
/// Concept rework step 1 (AX22): the two campaign bots differ only in how they storm, so up to the first storm they play the same game on
/// a seed. What comes after depends on how that storm went (the garrison left, the next raid, the soldiers at home): on seed 4004 after
/// the forest of step 1, wave 3, the delegate's first campaign left the camp weak enough for three more, the manual one's did not. The sums
/// of all campaigns then compare different wars; the first campaign of each bot on the same seed compares the same fight.
/// </remarks>
public sealed class DelegateScenarioTests(ITestOutputHelper output)
{
    private static readonly ulong[] _seeds = [1001, 2002, 3003, 4004];

    // How many seeds hold a campaign of both bots today: only 4004 (checked on 8 seeds, 1001…8008: no other seed has a campaign within 60 days
    // on the 512² map). A sample this small guards only against both bots failing to come home from a campaign at all; it does not
    // measure the 750 ‰ closely. Raise this constant when campaigns start to happen on more seeds; a lower count must fail the test.
    private const int MinCampaignPairs = 1;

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

        // The fallen of the first campaign, on the seeds where both bots came home from one.
        long manualFirst = 0, delegateFirst = 0;
        int pairs = 0;
        for (int s = 0; s < _seeds.Length; s++)
        {
            long? manual = FirstCampaignLost(runs[(2 * _seeds.Length) + s]);
            long? commander = FirstCampaignLost(runs[(3 * _seeds.Length) + s]);
            if (manual is { } m && commander is { } d)
            {
                manualFirst += m;
                delegateFirst += d;
                pairs++;
                output.WriteLine($"seed {_seeds[s]}: the first campaign lost {m} by hand, {d} with the commander");
            }
        }

        Assert.True(pairs >= MinCampaignPairs, $"both campaign bots come home from a campaign on at least {MinCampaignPairs} seed(s); this run had {pairs}");
        Assert.True(manualFirst * 1000 >= delegateFirst * 750,
            $"the manual assault loses {manualFirst} in its first campaigns, the delegate {delegateFirst}: at least 750 ‰ of it");
        Assert.Empty(runs.SelectMany(r => r.Bugs));
    }

    // The campaign's fallen on the first day a campaign is home. Another campaign sets out a day after the last came home at the earliest
    // (SettlerStrategy: RaidAgain), so that day holds the first report alone.
    private static long? FirstCampaignLost(AuditRun run)
    {
        AuditDay? home = run.Rows.FirstOrDefault(r => r.Long("campaigns_home") >= 1);
        if (home is null)
        {
            return null;
        }

        Assert.Equal(1, home.Long("campaigns_home"));
        return home.Long("campaign_lost");
    }
}
