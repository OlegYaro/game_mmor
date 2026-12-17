using Core.Sim;

namespace Core.Battle;

/// <summary>
/// The <c>battle</c> system (iteration 2, Б21, 03_combat_design §17.9, ADR 0038): it runs after the fight and before the places of power,
/// so a theatre sees this tick's dead and closes in the tick its last raider left or fell. The theatres in their result leave, the open
/// ones follow their raid or campaign through their phases and close with their result (<see cref="BattleRules.Update"/>). Returns at
/// once while no theatre lives, so a game that never opens one runs as before. Simulations without a world skip it. Iteration 2 (Б23): then
/// the commanders of the delegated battles have their say (<see cref="BattleDelegation.Update"/>).
/// </summary>
internal sealed class BattleSystem : ISimSystem
{
    /// <summary>Value of <see cref="Name"/>.</summary>
    public const string SystemName = "battle";

    /// <inheritdoc />
    public string Name => SystemName;

    /// <inheritdoc />
    public void Update(Simulation sim)
    {
        BattleRules.Update(sim);
        BattleDelegation.Update(sim);
    }
}
