using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Content;
using Game.Ui;

namespace Core.Tests.War;

/// <summary>
/// The words of the campaign window (wave 5b-2, ADR 0029; <see cref="CampaignText"/>): before the march and in every phase out, every key
/// the window uses is in locale/strings.csv in both languages, takes its numbers and leaves no raw key or placeholder on the screen.
/// </summary>
public sealed class CampaignTextTests
{
    private static readonly Lazy<Dictionary<string, (string Ru, string En)>> _strings = new(Read);

    [Fact]
    [Trait("Req", "FR-UI-04")]
    [Trait("Req", "FR-WAR-09")]
    public void TheWindowTellsTheCampaignInWordsInEveryPhase()
    {
        (Simulation sim, _, SettlementRecord camp, List<Core.Entities.EntityId> soldiers) = CampaignTestWorld.NewGame(guards: 4, archers: 1);
        var lines = new List<string>();
        foreach (bool russian in new[] { true, false })
        {
            lines.Add(CampaignText.Before(sim, camp, soldiers, key => Translate(key, russian)));
        }

        CampaignTestWorld.Start(sim, camp.Id);
        GameWorld world = sim.World!;
        var phases = new HashSet<string>();
        for (int i = 0; i < 6000 && CampaignRules.TryGet(world, out PartyRecord party); i++)
        {
            if (phases.Add(CampaignText.PhaseKey(sim, party)))
            {
                SettlementRecord target = PlayerRaidTestWorld.Record(sim, party.Target);
                lines.Add(CampaignText.Out(sim, world, party, target, key => Translate(key, russian: true)));
                lines.Add(CampaignText.Out(sim, world, party, target, key => Translate(key, russian: false)));
            }

            if (party.Phase == CampaignPhase.Camp && !phases.Contains("ui.campaign.phase.assault"))
            {
                CampaignTestWorld.Order(sim, CampaignRules.AssaultOrder);
                continue;
            }

            if (party.Phase == CampaignPhase.Assault && sim.Tick - party.PhaseTick > 50)
            {
                CampaignTestWorld.Order(sim, CampaignRules.WithdrawOrder);
                continue;
            }

            sim.Step();
        }

        Assert.Superset(new HashSet<string> { "ui.campaign.phase.muster", "ui.campaign.phase.trip", "ui.campaign.phase.walk", "ui.campaign.phase.camp",
            "ui.campaign.phase.assault", "ui.campaign.phase.withdraw", "ui.campaign.phase.home" }, phases);
        foreach (string text in lines)
        {
            Assert.False(string.IsNullOrWhiteSpace(text));
            Assert.DoesNotContain("ui.", text, StringComparison.Ordinal);
            Assert.DoesNotContain("{", text, StringComparison.Ordinal);
        }

        foreach (StrengthBand band in Enum.GetValues<StrengthBand>())
        {
            Assert.True(_strings.Value.ContainsKey("ui.campaign.band." + CampaignText.BandName(band)));
        }

        foreach (string outcome in FactionNames.CampaignOutcomes.Skip(1))
        {
            Assert.True(_strings.Value.ContainsKey("ui.campaign.outcome." + outcome), outcome);
        }

        foreach (string refusal in new[]
        {
            CampaignRules.Disabled, CampaignRules.Unexplored, CampaignRules.HeroBusy, CampaignRules.Threat, CampaignRules.Unreachable, CampaignRules.NoCampaign,
            CampaignRules.NotNow, CampaignRules.UnknownOrder, CampaignRules.BadTile, CampaignRules.HeroDown, CampaignRules.NoAim, CampaignRules.Final,
            PlayerRaidRules.NoSettlement, PlayerRaidRules.NotAttackable, PlayerRaidRules.UnknownMode, PlayerRaidRules.NoHero, PlayerRaidRules.Busy,
            PlayerRaidRules.AlreadyPlundered, PlayerRaidRules.Unpaid, PlayerRaidRules.NoFighters, Core.Combat.CommandOrders.TooManyUnits,
            CampaignRules.NoArmy,
        })
        {
            Assert.True(_strings.Value.ContainsKey("ui.campaign.refused." + refusal), refusal);
        }

        foreach (string reason in new[] { Core.Combat.CommandOrders.NotAHut, Core.Combat.CommandOrders.NoRazer, Core.Combat.CommandOrders.NoWayToHut })
        {
            Assert.True(_strings.Value.ContainsKey("ui.command.reason." + reason), reason);
        }
    }

    // Iteration 2 (Б9, Б10, Б11): the target card and the window «Войско» — the intel, the hints, the food and the way, the muster's count and
    // the militia's price — in words in both languages, with their numbers.
    [Fact]
    [Trait("Req", "FR-UI-04")]
    [Trait("Req", "FR-WAR-09")]
    public void TheTargetCardAndTheArmyWindowTellTheGeneralInWords()
    {
        (Simulation sim, _, SettlementRecord camp, List<Core.Entities.EntityId> soldiers) = CampaignTestWorld.NewGame(guards: 4, archers: 1);
        CampaignEstimate e = Assert.IsType<CampaignEstimate>(CampaignEstimate.Of(sim, camp.Id, soldiers));
        CampaignMilitia militia = CampaignRules.MilitiaFor(sim, soldiers, 2);
        var lines = new List<string>();
        foreach (bool russian in new[] { true, false })
        {
            Func<string, string> tr = key => Translate(key, russian);
            lines.Add(CampaignText.Intel(sim, e, tr));
            lines.Add(CampaignText.Intel(sim, e with { Seen = false, IntelAgeTicks = -1 }, tr));
            lines.Add(CampaignText.Intel(sim, e with { Seen = false, IntelAgeTicks = 3 * sim.Calendar.TicksPerDay, GateLevel = 2 }, tr));
            lines.Add(CampaignText.Hints(e with { Hints = [CampaignEstimate.ScoutHint, CampaignEstimate.RamHint, CampaignEstimate.ShootersHint, CampaignEstimate.MoreFightersHint] }, tr));
            lines.Add(CampaignText.Food(e, tr));
            lines.Add(CampaignText.Travel(sim, 9 * (sim.Calendar.TicksPerDay / Calendar.HoursPerDay), tr));
            lines.Add(CampaignText.Militia(militia, tr));
            lines.Add(CampaignText.Militia(militia with { Villagers = [], Refusal = AlarmRules.MilitiaTooFew }, tr));
            lines.Add(CampaignText.Militia(militia with { Villagers = [], Refusal = AlarmRules.MilitiaAlreadyCalled }, tr));
            lines.Add(CampaignText.Muster(sim, new CampaignMuster(5, 6, [soldiers[0]], 120, 0), _ => "Hugo", tr));
            lines.Add(CampaignText.Muster(sim, new CampaignMuster(6, 6, [], 0, 400), _ => "Hugo", tr));
            lines.Add(CampaignText.Muster(sim, new CampaignMuster(6, 6, [], 0, -1), _ => "Hugo", tr));
        }

        Assert.Contains("3", lines[2], StringComparison.Ordinal);
        Assert.Contains(e.FoodNeed.ToString(System.Globalization.CultureInfo.InvariantCulture), lines[4], StringComparison.Ordinal);
        Assert.Contains("9", lines[5], StringComparison.Ordinal);
        Assert.Contains("Hugo", lines[9], StringComparison.Ordinal);
        Assert.Contains((120 / sim.Content.Time.TicksPerSecond).ToString(System.Globalization.CultureInfo.InvariantCulture), lines[9], StringComparison.Ordinal);
        foreach (string text in lines)
        {
            Assert.False(string.IsNullOrWhiteSpace(text));
            Assert.DoesNotContain("ui.", text, StringComparison.Ordinal);
            Assert.DoesNotContain("{", text, StringComparison.Ordinal);
        }
    }

    private static string Translate(string key, bool russian)
    {
        Assert.True(_strings.Value.TryGetValue(key, out (string Ru, string En) text), $"'{key}' is not in locale/strings.csv");
        return russian ? text.Ru : text.En;
    }

    // locale/strings.csv: keys,ru,en with quoted fields where needed.
    private static Dictionary<string, (string Ru, string En)> Read()
    {
        var result = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
        foreach (string line in File.ReadAllLines(Path.Combine(TestPaths.Root, "locale", "strings.csv")).Skip(1))
        {
            List<string> fields = SplitCsv(line);
            if (fields.Count >= 3)
            {
                result[fields[0]] = (fields[1], fields[2]);
            }
        }

        return result;
    }

    private static List<string> SplitCsv(string line)
    {
        var fields = new List<string>();
        var current = new System.Text.StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    current.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == ',')
            {
                fields.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        fields.Add(current.ToString());
        return fields;
    }
}
