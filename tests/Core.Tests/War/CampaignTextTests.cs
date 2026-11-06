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
