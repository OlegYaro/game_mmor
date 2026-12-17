using Core.Factions;
using Core.Sim;

namespace Game.Sound;

/// <summary>
/// Which <see cref="MusicMood"/> the game is in (ADR 0017), read from the simulation's state rather than from single events, so
/// a loaded game in the middle of a raid sounds right at once. Without Godot: the tests check it on real simulations.
/// </summary>
public static class MusicMoods
{
    /// <summary>
    /// The mood from what is going on: a fight on the map is a battle; an announced raid or the rung alarm is a threat; a
    /// fresh triumph holds until it runs out; otherwise peace.
    /// </summary>
    public static MusicMood Decide(bool battle, bool threat, double triumphLeft) =>
        battle ? MusicMood.Battle : threat ? MusicMood.Threat : triumphLeft > 0 ? MusicMood.Triumph : MusicMood.Peace;

    /// <summary>The mood of <paramref name="sim"/> with <paramref name="triumphLeft"/> seconds of triumph left.</summary>
    public static MusicMood Of(Simulation sim, double triumphLeft)
    {
        (bool battle, bool threat) = Read(sim);
        return Decide(battle, threat, triumphLeft);
    }

    /// <summary>
    /// Battle: a party against the player is engaged on the map, or the player's own raid fights. Threat: a party against the
    /// player is announced (its warning tick passed), or the alarm is on.
    /// </summary>
    public static (bool Battle, bool Threat) Read(Simulation sim)
    {
        if (sim.World is not { } world)
        {
            return (false, false);
        }

        bool battle = false;
        bool threat = world.Combat.Alarm.On;
        foreach (PartyRecord party in world.Factions.Parties)
        {
            bool atPlayer = party.Target == Core.Buildings.Building.PlayerSettlement && party.Kind != PartyKind.Player;
            if (party.State == PartyState.Engaged && (atPlayer || party.Kind == PartyKind.Player))
            {
                battle = true;
            }
            else if (atPlayer && party.State is PartyState.Gathering or PartyState.Marching && sim.Tick >= party.WarnTick)
            {
                threat = true;
            }
        }

        return (battle, threat);
    }
}
