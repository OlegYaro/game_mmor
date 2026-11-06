using Core.Battle;
using Core.Content;
using Core.Factions;
using Core.Fog;
using Core.Raids;
using Core.Sim;
using static Core.Tests.Battle.BattleTestWorld;

namespace Core.Tests.Battle;

/// <summary>
/// <see cref="BattleOutcomeRules"/> (iteration 2, Б21, 03_combat_design §17.4): what a result brings is computed by the rules the raid used
/// before the theatres (the fame of a broken raid, the camp's might for what its survivors carried off, the adaptation), and applying it
/// writes the fame, the relations, the might, the adaptation, the last raid and the explored circle around its camp — each once.
/// </summary>
public sealed class BattleOutcomeTests
{
    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Req", "FR-WAR-06")]
    public void TheResultOfABrokenRaidIsComputedAndAppliedOnce()
    {
        (Simulation sim, _, PartyRecord party, BattleTheatre theatre) = DefenceAtWarning(villagers: 2, guards: 1);
        GameWorld world = sim.World!;
        ContentCatalog content = sim.Content;

        // The raid as the theatre saw it last: 10 entered, 6 fell (past the retreat line), 4 walk home with 3 stacks and 2 residents killed.
        theatre.Party = new BattlePartyView(party.Source, 10, 6, 1, 2, 3, 4, 0);
        Assert.True(BattleOutcomeRules.Repelled(content, theatre.Party));
        (int fame, IReadOnlyList<RelationDelta> relations, int might, int adapt) = BattleOutcomeRules.Compute(sim, theatre, BattleOutcome.Held);
        CampGrowthDef growth = content.Raids.CampGrowth;
        Assert.Equal(content.Chief.Fame.RaidRepelled, fame);
        Assert.Empty(relations);
        Assert.Equal((3 * growth.PerStolenStack) + (2 * growth.PerKilledResident), might);
        int adaptBefore = world.Factions.States.Single(s => s.Faction == party.Faction).AdaptPermille;
        Assert.Equal(Math.Min(content.Raids.Adaptation.MaxPermille, adaptBefore + content.Raids.Adaptation.StepUpPermille) - adaptBefore, adapt);

        // Beaten to the last: no survivors, no might; not broken: no fame.
        theatre.Party = theatre.Party with { Survivors = 0 };
        Assert.Equal(0, BattleOutcomeRules.Compute(sim, theatre, BattleOutcome.Held).Might);
        theatre.Party = theatre.Party with { Fallen = 2, Survivors = 8 };
        Assert.False(BattleOutcomeRules.Repelled(content, theatre.Party));
        Assert.Equal(0, BattleOutcomeRules.Compute(sim, theatre, BattleOutcome.AttackersWithdrew).Fame);
        theatre.Party = new BattlePartyView(party.Source, 10, 6, 1, 2, 3, 4, 0);

        Assert.True(content.TryGetId(content.Factions.PlunderReason, out DefId reason));
        var result = new BattleResult(theatre.Id, BattleOutcome.Held, sim.Tick, [], [], [], [], [], [], [], fame,
            [new RelationDelta(party.Faction, -5, content.Factions.PlunderReason)], might, adapt, []);
        SettlementRecord source = world.Factions.Settlements.Single(s => s.Id == party.Source);
        int fameBefore = world.Chief.Fame;
        int relationsBefore = RelationCount(world, party.Faction, reason);

        BattleOutcomeRules.Apply(sim, theatre, result);

        Assert.Equal(fameBefore + fame, world.Chief.Fame);
        Assert.Equal(relationsBefore + 1, RelationCount(world, party.Faction, reason));
        Assert.Equal(source.Might + might, world.Factions.Settlements.Single(s => s.Id == party.Source).Might);
        Assert.Equal(adaptBefore + adapt, world.Factions.States.Single(s => s.Faction == party.Faction).AdaptPermille);
        Assert.Equal(new LastRaidRecord(party.Source, party.Faction, party.EntryTile, sim.Tick, RaidOutcome.Repelled, 6), world.Factions.LastRaid);
        Assert.NotEqual(FogState.Unknown, world.Fog.GetState(source.X, source.Y)); // the scouts followed the track
    }

    private static int RelationCount(GameWorld world, byte faction, DefId reason) =>
        world.Factions.Relations.Where(p => p.A == FactionIds.Player && p.B == faction).SelectMany(p => p.Modifiers).Count(m => m.Reason == reason);
}
