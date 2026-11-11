using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.Battle;

/// <summary>One side of a <see cref="BattleArena"/> fight: a name for the report and its fighters' units, in the order they are placed.</summary>
/// <param name="Name">How the composition is called in the report.</param>
/// <param name="Units">Unit ids, one per fighter.</param>
internal sealed record ArenaSide(string Name, IReadOnlyList<string> Units)
{
    /// <summary>A side of <paramref name="name"/> with the units and their counts.</summary>
    public static ArenaSide Of(string name, params (string Unit, int Count)[] units) =>
        new(name, [.. units.SelectMany(u => Enumerable.Repeat(u.Unit, u.Count))]);
}

/// <summary>What a <see cref="BattleArena"/> fight came to.</summary>
/// <param name="Winner">1 the player's side, -1 the orcs, 0 a draw.</param>
/// <param name="PlayerLost">The player's fighters killed.</param>
/// <param name="Player">The player's fighters at the start.</param>
/// <param name="OrcsLost">The orcs killed.</param>
/// <param name="Orcs">The orcs at the start.</param>
/// <param name="Ticks">Ticks the fight took.</param>
internal sealed record ArenaOutcome(int Winner, int PlayerLost, int Player, int OrcsLost, int Orcs, long Ticks);

/// <summary>
/// The battle arena (iteration 2, Б23, 03_combat_design §17.9 «без графики», §17.11: scenario 5 moves to the arena): a fight of two
/// compositions on open level ground with the same combat code as the game, without a town to defend or plunder and without the economy —
/// the hero is sent out of sight, the storages are empty but for the arrows of the player's archers (a board per twenty shots, part of the
/// archers' price), so the city's port has nothing to give. Both sides fight as a war party's squads (each its own party, which has no
/// record: the squads are judged by morale on both sides alike and a broken one stops fighting where it stands, without a field camp to
/// run to), and both march at the other's line with the stance «aggressive». The combat stream is shifted by the seed. The fight is over
/// when one side has nobody standing (alive and not fleeing); at the limit the side with more standing power (03 §11.1) wins.
/// </summary>
internal sealed class BattleArena
{
    /// <summary>The party of the player's side (no record: the squads are a party's, judged, without a rally point).</summary>
    public const int PlayerParty = 9001;

    /// <summary>The party of the orcs.</summary>
    public const int OrcParty = 9002;

    /// <summary>Tiles between the two lines at the start.</summary>
    public const int Gap = 16;

    /// <summary>Fighters a row of a line.</summary>
    private const int Row = 8;

    /// <summary>Combat draws skipped per seed before the fight.</summary>
    private const int DrawsPerSeed = 13;

    private readonly List<EntityId> _player = [];
    private readonly List<EntityId> _orcs = [];

    public BattleArena(ArenaSide player, ArenaSide orcs, int seed, ContentCatalog? content = null)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(orcs);
        Sim = NewSiege(content);
        GameWorld world = Sim.World!;
        Xoshiro256StarStar combat = Sim.Rng[RngStreamId.Combat];
        for (int i = 0; i < seed * DrawsPerSeed; i++)
        {
            combat.NextUInt64();
        }

        int rows = (Math.Max(player.Units.Count, orcs.Units.Count) + Row - 1) / Row;
        (int x0, int y0) = FlatArea(Sim, Row + 4, Gap + (2 * rows) + 4, level: false);
        int left = x0 + 2;
        int playerLine = y0 + 2;
        int orcLine = playerLine + rows + Gap;
        Place(player.Units, FactionIds.Player, PlayerParty, left, playerLine, +1, _player);
        Place(orcs.Units, Orc, OrcParty, left, orcLine, -1, _orcs);
        if (player.Units.Any(u => Sim.Content.Get<UnitDef>(Id(Sim, u)).IsRanged))
        {
            StockArrows(Sim, 200);
        }

        int middle = left + (Row / 2);
        March(_player, Tile(Sim, middle, orcLine));
        March(_orcs, Tile(Sim, middle, playerLine));
    }

    public Simulation Sim { get; }

    /// <summary>Runs until one side has nobody standing, or <paramref name="limit"/> ticks.</summary>
    public ArenaOutcome Run(int limit = 4000)
    {
        long start = Sim.Tick;
        for (int i = 0; i < limit; i++)
        {
            Sim.Step();
            if (!_player.Any(Standing) || !_orcs.Any(Standing))
            {
                break;
            }
        }

        long ours = StandingPower(_player);
        long theirs = StandingPower(_orcs);
        int winner = ours > theirs ? 1 : theirs > ours ? -1 : 0;
        return new ArenaOutcome(winner, _player.Count(f => !CombatRules.IsAlive(Sim, f)), _player.Count, _orcs.Count(f => !CombatRules.IsAlive(Sim, f)), _orcs.Count,
            Sim.Tick - start);
    }

    private bool Standing(EntityId fighter) => CombatRules.IsAlive(Sim, fighter) && !Squads.IsFleeing(Sim.World!, fighter);

    private long StandingPower(List<EntityId> side) => side.Where(Standing).Sum(f => (long)CampaignEstimate.FighterPower(Sim, f, onWalls: false));

    // A line of `units` from (left, line) on, Row a row, the next rows away from the enemy (`toward` is the direction to it).
    private void Place(IReadOnlyList<string> units, byte faction, int party, int left, int line, int toward, List<EntityId> placed)
    {
        GameWorld world = Sim.World!;
        for (int i = 0; i < units.Count; i++)
        {
            (int x, int y) = PassableNear(Sim, left + (i % Row), line - (toward * (i / Row)));
            EntityId fighter = Spawn(Sim, units[i], faction, x, y);
            world.PartyMembers.Add(fighter, new PartyMember(party, PartyRole.Fighter));
            placed.Add(fighter);
        }
    }

    // The side marches at the other's line and fights all the way.
    private void March(List<EntityId> side, int tile)
    {
        foreach (EntityId fighter in side)
        {
            Assert.True(CombatRules.SetOrder(Sim, fighter, new CombatOrder(CombatOrderKind.Objective, tile, EntityId.None, CombatStance.Aggressive, Sim.Tick)));
        }
    }
}
