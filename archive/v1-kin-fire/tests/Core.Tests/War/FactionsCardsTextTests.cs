using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Raids;
using Core.Sim;
using Core.Tests.Content;
using Game.Ui;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The words of the factions cards of wave 5-B (iteration 2, B12), Godot-free: the relation bar, what is known of a faction's strength
/// (the garrison range of the player's scouts), what the stance gives and the Great Horde on the chief's card.
/// </summary>
public sealed class FactionsCardsTextTests
{
    private static readonly Lazy<Dictionary<string, string[]>> _strings = new(() => LocalizationTests.ReadCsv(out _));

    private static string Ru(string key) => Translate(key, 1);

    private static string En(string key) => Translate(key, 2);

    private static string Translate(string key, int column)
    {
        Assert.True(_strings.Value.TryGetValue(key, out string[]? cells), $"'{key}' is not in locale/strings.csv");
        return cells![column];
    }

    // A town, an orc camp the player has seen and a human village.
    private static (Simulation Sim, SettlementRecord Camp) NewWorld()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 1);
        AddCamp(sim, Human);
        GameWorld world = sim.World!;
        SettlementRecord camp = world.Factions.Settlements.First(s => s.Faction == Orc);
        Assert.True(world.Fog.Update([new RevealSource(camp.X, camp.Y, 3)]));
        return (sim, camp);
    }

    // Step 4, wave 4.4 (A3-01): the camp's card says how ready for war the player is, of what, and the camps' next step; nothing without the data.
    [Fact]
    [Trait("Req", "FR-UI-09")]
    public void TheCampsCardSaysTheReadinessForWarAndTheNextStep()
    {
        (Simulation sim, _) = NewWorld();
        ReadinessParts parts = WarReadiness.PartsOf(sim);
        string line = FactionsText.ReadinessLine(sim, Ru);
        string expected = Ru("ui.readiness.line").Replace("{0}", $"{parts.Total}", StringComparison.Ordinal).Replace("{1}", "1000", StringComparison.Ordinal)
            .Replace("{2}", $"{parts.Era}", StringComparison.Ordinal).Replace("{3}", $"{parts.Residents}", StringComparison.Ordinal)
            .Replace("{4}", $"{parts.Soldiers}", StringComparison.Ordinal).Replace("{5}", "0", StringComparison.Ordinal);
        Assert.StartsWith(expected, line, StringComparison.Ordinal);
        Assert.EndsWith(Ru("ui.readiness.next").Replace("{0}", Ru("ui.readiness.step.warcamp"), StringComparison.Ordinal).Replace("{1}", "350", StringComparison.Ordinal),
            line, StringComparison.Ordinal);
        sim.World!.ReachedEra = sim.Content.TryGetId("fortress", out Core.Content.DefId fortress) ? fortress : throw new InvalidOperationException();
        Assert.Contains(En("ui.readiness.step.envoy"), FactionsText.ReadinessLine(sim, En), StringComparison.Ordinal);
        Assert.Equal(string.Empty, FactionsText.ReadinessLine(Factions.FactionTestWorld.NewSmallGame(content: Sim.SimTestData.WarReady), Ru));
    }

    [Fact]
    [Trait("Req", "FR-UI-09")]
    public void TheRelationBarRunsFromHostileToAllied()
    {
        Assert.Equal(0, FactionsText.RelationPermille(-100));
        Assert.Equal(500, FactionsText.RelationPermille(0));
        Assert.Equal(1000, FactionsText.RelationPermille(100));
        Assert.Equal(0, FactionsText.RelationPermille(-500));
        Assert.Equal(1000, FactionsText.RelationPermille(500));
        Assert.Equal("8", FactionsText.Range(8, 8));
        Assert.Equal("6–10", FactionsText.Range(6, 10));
    }

    [Fact]
    [Trait("Req", "FR-UI-09")]
    public void StrengthIsUnknownUntilAScoutCountedTheGarrisonThenItIsARange()
    {
        (Simulation sim, SettlementRecord camp) = NewWorld();
        FactionView orcs = FactionsView.Build(sim).Single(f => f.RaceId == "orc");
        FactionsText.FactionKnowledge before = FactionsText.Knowledge(sim, orcs);
        Assert.False(before.StrengthKnown);
        Assert.True(before.Explored >= 1);
        Assert.Null(FactionsText.GarrisonOf(sim, orcs.Settlements.First(s => s.Id == camp.Id)));
        Assert.Equal(En("ui.factions.strength.unknown"), FactionsText.StrengthLine(before, En));

        GameWorld world = sim.World!;
        IReadOnlyList<IntelRecordDto> known = world.Factions.Intel.Write(sim.Content) ?? [];
        Assert.Null(IntelState.Read(sim, [.. known.Append(new IntelRecordDto(FactionIds.Player, camp.Id, sim.Tick, 6, 10, 2, 0, 0, 0, false, [], 0, sim.Tick))
            .OrderBy(r => r.Observer).ThenBy(r => r.Settlement)]));
        FactionsText.FactionKnowledge after = FactionsText.Knowledge(sim, FactionsView.Build(sim).Single(f => f.RaceId == "orc"));
        Assert.True(after.StrengthKnown);
        Assert.Equal((6, 10), (after.Low, after.High));
        Assert.Contains("6–10", FactionsText.StrengthLine(after, En), StringComparison.Ordinal);
        Assert.Contains(after.Explored.ToString(System.Globalization.CultureInfo.InvariantCulture), FactionsText.KnownLine(after, En), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "FR-UI-09")]
    public void EveryStanceSaysWhatItGivesWithoutRawKeys()
    {
        (Simulation sim, _) = NewWorld();
        FactionView humans = FactionsView.Build(sim).Single(f => f.RaceId == "human");
        FactionView orcs = FactionsView.Build(sim).Single(f => f.RaceId == "orc");
        foreach (Func<string, string> tr in new Func<string, string>[] { Ru, En })
        {
            foreach (string stance in new[] { FactionsView.Hostile, FactionsView.Unfriendly, FactionsView.Neutral, FactionsView.Friendly, FactionsView.Alliance })
            {
                string line = FactionsText.Gives(sim, humans with { Stance = stance }, tr);
                Assert.NotEmpty(line);
                Assert.DoesNotContain("ui.", line, StringComparison.Ordinal);
                Assert.DoesNotContain("{", line, StringComparison.Ordinal);
            }

            Assert.Equal(tr("ui.factions.gives.evil"), FactionsText.Gives(sim, orcs, tr));
        }

        // Step 2, wave 2.4a (CUT-14): the alliance gives what a friend gives; the ally's guards are gone.
        Assert.Equal(FactionsText.Tiers(sim, En), FactionsText.Gives(sim, humans with { Stance = FactionsView.Alliance }, En));
        Assert.Equal(FactionsText.Tiers(sim, En), FactionsText.Gives(sim, humans with { Stance = FactionsView.Friendly }, En));
    }

    [Fact]
    [Trait("Req", "FR-UI-09")]
    public void TheHordeIsOnTheCardOfItsChiefOnlyAndFollowsItsStage()
    {
        (Simulation sim, SettlementRecord camp) = NewWorld();
        FactionView orcs = FactionsView.Build(sim).Single(f => f.RaceId == "orc");
        FactionView humans = FactionsView.Build(sim).Single(f => f.RaceId == "human");
        Assert.Equal(FactionsText.HordeCardKind.None, FactionsText.HordeOf(sim, orcs, En).Kind);

        long day = sim.Calendar.TicksPerDay;
        Assert.Null(HordeState.Read(sim, new HordeDto("declared", camp.Faction, camp.Id, sim.Tick, sim.Tick + (3 * day), 0, 0, FactionTable.Never, FactionTable.Never, 0, 0)));
        sim.Step((int)(day / 2));
        foreach (Func<string, string> tr in new Func<string, string>[] { Ru, En })
        {
            FactionsText.HordeCardInfo gathering = FactionsText.HordeOf(sim, orcs, tr);
            Assert.Equal(FactionsText.HordeCardKind.Gathering, gathering.Kind);
            Assert.InRange(gathering.ReadinessPermille, 1, 999);
            Assert.DoesNotContain("ui.", gathering.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("{", gathering.Text, StringComparison.Ordinal);
        }

        Assert.Equal(FactionsText.HordeCardKind.None, FactionsText.HordeOf(sim, humans, En).Kind);

        Assert.Null(HordeState.Read(sim, new HordeDto("marching", camp.Faction, camp.Id, 0, sim.Tick, 1, 12, FactionTable.Never, FactionTable.Never, 0, 0)));
        FactionsText.HordeCardInfo marching = FactionsText.HordeOf(sim, orcs, En);
        Assert.Equal(FactionsText.HordeCardKind.Marching, marching.Kind);
        Assert.Equal(1000, marching.ReadinessPermille);
        Assert.Contains("12", marching.Text, StringComparison.Ordinal);

        Assert.Null(HordeState.Read(sim, new HordeDto("beaten", camp.Faction, camp.Id, 0, 0, 0, 12, sim.Tick, sim.Tick + day, 4, 0)));
        FactionsText.HordeCardInfo beaten = FactionsText.HordeOf(sim, orcs, En);
        Assert.Equal(FactionsText.HordeCardKind.Beaten, beaten.Kind);
        Assert.Equal(En("ui.factions.horde.beaten"), beaten.Text);
    }
}
