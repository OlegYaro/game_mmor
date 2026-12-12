using Core.Content;
using Core.Determinism;
using Core.Sim;

namespace Core.Factions;

/// <summary>The name of a raiding camp: its clan and its chief, as ids of its race's lists (the game translates them).</summary>
/// <param name="Clan">Clan id from <see cref="RaceDef.Clans"/>.</param>
/// <param name="Chief">Chief id from <see cref="RaceDef.Chiefs"/>.</param>
public readonly record struct CampName(string Clan, string Chief);

/// <summary>
/// Concept rework step 1 (A2-15): the camps of a race with clans (<see cref="RaceDef.Clans"/>, <see cref="RaceDef.Chiefs"/>) have a clan name
/// and a chief, so the letters, the target card and the result of a battle say which camp it was. Nothing is stored: like the camp's character
/// (<see cref="Siege.Assault.AssaultCommander.PersonalityOf"/>), the name is a hash of the seed and the settlement's number, here offset by the
/// number so two camps of a game never share a clan while the list is longer than the table. The words are the locale's
/// (<c>clan.&lt;id&gt;.name</c>, <c>clan.chief.&lt;id&gt;</c>).
/// </summary>
public static class CampNames
{
    // Salts of the two hashes (any odd constants, fixed so the names stay the same for a seed).
    private const ulong ClanSalt = 0x3C6E_F372_FE94_F82BUL;
    private const ulong ChiefSalt = 0xA54F_F53A_5F1D_36F1UL;

    // Step between the chiefs of neighbouring settlement numbers: odd, so in a list of even length every number in a row differs.
    private const ulong ChiefStep = 7;

    /// <summary>
    /// The name of settlement <paramref name="settlement"/>: a settlement of an AI faction whose race has clans; null for any other (the
    /// player's, a town of the people) or without a world.
    /// </summary>
    public static CampName? Of(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !StrategicSettlements.TryGet(world, settlement, out SettlementRecord camp) || !FactionIds.IsAi(sim.Content, camp.Faction))
        {
            return null;
        }

        // Step 3b, wave 3б.8: a raid's stand is of its camp's clan, under its camp's chief.
        return Of(FactionIds.RaceOf(sim.Content, camp.Faction), sim.Seed, camp.IsStand ? camp.Owner : settlement);
    }

    /// <summary>The name a settlement numbered <paramref name="settlement"/> of <paramref name="race"/> gets in a game of <paramref name="seed"/>; null without clans.</summary>
    public static CampName? Of(RaceDef race, ulong seed, int settlement)
    {
        ArgumentNullException.ThrowIfNull(race);
        IReadOnlyList<string> clans = race.ClanList;
        IReadOnlyList<string> chiefs = race.ChiefList;
        if (clans.Count == 0 || chiefs.Count == 0)
        {
            return null;
        }

        ulong number = (uint)settlement;
        int clan = (int)((SplitMix64.Mix(seed ^ ClanSalt) + number) % (ulong)clans.Count);
        int chief = (int)((SplitMix64.Mix(seed ^ ChiefSalt) + (number * ChiefStep)) % (ulong)chiefs.Count);
        return new CampName(clans[clan], chiefs[chief]);
    }
}
