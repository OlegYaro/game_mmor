using Core.Determinism;

namespace Core.Sim;

/// <summary>
/// «Доверить командиру» (iteration 2, Б23, 03_combat_design §17.9, owner's Q5 (а); <see cref="Battle.BattleDelegation"/>): with
/// <paramref name="On"/> the player's side of the open battle <paramref name="Theatre"/> — or only the player's squad
/// <paramref name="Squad"/> in it (the key R) — goes to its commander: the player's own orders of those fighters and their squads' orders
/// are dropped, and the assault commander or the city's defence leads them. Off takes the whole battle back. Refused for no open battle,
/// no squad of the player, or a squad not in the battle.
/// </summary>
/// <param name="Theatre">The battle's id (<see cref="Battle.BattleTheatre.Id"/>).</param>
/// <param name="Squad">0 for the whole battle, else the id of the player's squad (<see cref="Combat.SquadRecord.Id"/>).</param>
/// <param name="On">True to give it to the commander, false to take the battle back.</param>
public sealed record BattleDelegateCommand(int Theatre, int Squad = 0, bool On = true) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = Battle.BattleDelegation.Kind;

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Battle.BattleDelegation.Order(sim, Theatre, Squad, On);
    }

    /// <summary>Writes the battle, the squad and the flag.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Theatre);
        writer.WriteInt32(Squad);
        writer.WriteBool(On);
    }
}
