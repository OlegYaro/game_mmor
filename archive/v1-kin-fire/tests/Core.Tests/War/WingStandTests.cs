using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The wings' stand of step 4 wave 4.6 (A3-25; STEP4-PLAN: «3 полка, обойти против в лоб, число в отчёт»): three regiments of eight guards
/// against eighteen orc warriors holding a line (about an even match; nine broke at once), on flat ground, four layouts. «В лоб»: all three attack the orcs' squad; «обойти»: the center
/// attacks, the left and right wings go round (<see cref="SquadOrderKind.Flank"/>). Each is run with today's data (no attack bonus from
/// the side or the back, the morale penalty only) and with a trial bonus of 2 and 4 Attack: <c>flankAttackBonus</c> and
/// <c>rearAttackBonus</c> are switched on only if going round pays (P-334). The output gives the guards and orcs fallen and the ticks the
/// fight took; the test only checks that every fight was decided. Wave 4.6 measured: with the data «в лоб» won 1 of 4 (29 guards fell),
/// «обойти» 4 of 4 (17 fell); with the bonus 2/4 «в лоб» 1 of 4, «обойти» 0 of 4 — the bonus stays 0 (zero-knobs, until step 5).
/// </summary>
public sealed class WingStandTests(ITestOutputHelper output)
{
    private const int Guards = 8;
    private const int Regiments = 3;
    private const int OrcWarriors = 18;
    private const int Gap = 12;
    private const int Limit = 3000;
    private const int Layouts = 4;

    private static readonly Lazy<ContentCatalog> _bonus = new(() => SimTestData.WithFiles(("balance/combat.json", json => json
        .Replace("\"flankAttackBonus\": 0", "\"flankAttackBonus\": 2", StringComparison.Ordinal)
        .Replace("\"rearAttackBonus\": 0", "\"rearAttackBonus\": 4", StringComparison.Ordinal))));

    [Fact]
    [Trait("Req", "A3-25")]
    [Trait("Category", "Simulation")]
    public void GoingRoundAgainstStrikingInFrontIsMeasured()
    {
        foreach ((string name, ContentCatalog? content) in new (string, ContentCatalog?)[] { ("data", null), ("bonus 2/4", _bonus.Value) })
        {
            foreach (bool flank in new[] { false, true })
            {
                int guards = 0;
                int orcs = 0;
                long ticks = 0;
                int won = 0;
                var runs = new List<string>();
                for (int layout = 0; layout < Layouts; layout++)
                {
                    (int g, int o, int t) = Fight(content, flank, layout);
                    guards += g;
                    orcs += o;
                    ticks += Math.Abs(t);
                    won += t > 0 ? 1 : 0; // the orcs' squad broke or died (a negative count: the guards broke)
                    runs.Add($"{g}/{o}@{t}");
                }

                output.WriteLine($"{name}, {(flank ? "обойти" : "в лоб")}: guards fell {guards} of {Layouts * Guards * Regiments}, orcs fell {orcs} of "
                    + $"{Layouts * OrcWarriors}, won {won} of {Layouts}, {ticks / Layouts} ticks on average; {string.Join(" ", runs)}");
            }
        }
    }

    // One fight: the guards fallen, the orcs fallen, the ticks it took (negative when the guards broke first).
    private static (int Guards, int Orcs, int Ticks) Fight(ContentCatalog? content, bool flank, int layout)
    {
        Simulation sim = NewSiege(content);
        GameWorld world = sim.World!;
        int width = (Guards / 2 * Regiments) + 6;
        (int x0, int y0) = FlatArea(sim, width + (2 * layout), Gap + 8, level: false);
        x0 += layout;

        // Three regiments side by side, two rows of four each, three tiles between them; the orcs in one row facing them.
        var player = new List<EntityId>();
        var regiments = new int[Regiments];
        for (int r = 0; r < Regiments; r++)
        {
            var members = new List<EntityId>();
            for (int i = 0; i < Guards; i++)
            {
                members.Add(Spawn(sim, "unit_guard", FactionIds.Player, x0 + (r * ((Guards / 2) + 2)) + (i % (Guards / 2)), y0 + (i / (Guards / 2))));
            }

            sim.Enqueue(new SetSquadCommand(r + 1, new UnitSelection([.. members])));
            sim.Step();
            Assert.True(Squads.TryGet(world, members[0], out SquadRecord squad));
            regiments[r] = squad.Id;
            player.AddRange(members);
        }

        var orcs = new List<EntityId>();
        int ox = x0 + (width / 2) - (OrcWarriors / 2) - 3;
        for (int i = 0; i < OrcWarriors; i++)
        {
            int tile = Tile(sim, ox + i, y0 + Gap);
            EntityId orc = Spawn(sim, "orc_warrior", Orc, ox + i, y0 + Gap);
            Assert.True(CombatRules.SetOrder(sim, orc, new CombatOrder(CombatOrderKind.Hold, tile, EntityId.None, CombatStance.Defend, sim.Tick)));
            orcs.Add(orc);
        }

        StepUntil(sim, () => Squads.TryGet(world, orcs[0], out _), 50);
        Assert.True(Squads.TryGet(world, orcs[0], out SquadRecord enemy), "the orcs stand in a squad");
        for (int r = 0; r < Regiments; r++)
        {
            SquadOrderKind kind = flank && r != 1 ? SquadOrderKind.Flank : SquadOrderKind.Attack;
            sim.Enqueue(new SquadOrderCommand(regiments[r], kind, -1, enemy.Id, EntityId.None, false));
        }

        // Decided when one side is dead or fleeing to the last squad.
        int ticks = 0;
        while (ticks < Limit && regiments.Any(id => Standing(world, id)) && Standing(world, enemy.Id))
        {
            sim.Step();
            ticks++;
        }

        Assert.True(ticks < Limit, $"the fight was decided within {Limit} ticks");
        return (player.Count(p => !CombatRules.IsAlive(sim, p)), orcs.Count(o => !CombatRules.IsAlive(sim, o)), Standing(world, enemy.Id) ? -ticks : ticks);
    }

    private static bool Standing(GameWorld world, int squad) => Squads.TryGetById(world, squad, out SquadRecord s) && !s.IsRouting;
}
