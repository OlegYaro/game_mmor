using Core.Battle;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Logging;
using Core.Sim;

namespace Core.Combat;

/// <summary>
/// The regiment grows in battles (concept rework step 4, wave 4.6, A3-28, CUT-16): a squad of the player counts the battles it fought
/// and the enemies its members killed; at each threshold of <see cref="VeteransDef"/> (battles and kills together) it gains a star, up to
/// <see cref="VeteransDef.MaxStars"/>, and never loses one. Every star adds <see cref="VeteransDef.AttackPermille"/> to the damage its
/// members deal and <see cref="VeteransDef.MoralePermille"/> to its start morale. The chief's talent "regiment_stars" gives new regiments
/// stars from the start. There is no training any more: a soldier grows only with its regiment.
/// </summary>
public static class Veterans
{
    /// <summary>The rules (combat.json squads.veterans), or null when the content has none (then nobody earns a star).</summary>
    public static VeteransDef? Rules(Simulation sim) => sim.Content.Combat.SquadRules.Veterans;

    /// <summary>The stars of the squad of <paramref name="entity"/>, or 0 when it is in none.</summary>
    public static int StarsOf(GameWorld world, EntityId entity)
    {
        int index = world.Combat.SquadIndexOf(entity);
        return index < 0 ? 0 : world.Combat.SquadsList[index].Stars;
    }

    /// <summary>The damage of a blow by a member of a squad with <paramref name="stars"/>, in thousandths (1000 without a star).</summary>
    public static int AttackPermille(Simulation sim, int stars) =>
        stars <= 0 || Rules(sim) is not { } rules ? 1000 : 1000 + (stars * rules.AttackPermille);

    /// <summary>A counter or multiplier <paramref name="permille"/> raised by the stars of <paramref name="attacker"/>'s squad.</summary>
    public static int Scale(Simulation sim, GameWorld world, EntityId attacker, int permille)
    {
        int stars = StarsOf(world, attacker);
        return stars <= 0 ? permille : (int)((long)permille * AttackPermille(sim, stars) / 1000);
    }

    /// <summary>The start morale <paramref name="start"/> of a squad with <paramref name="stars"/>, at most <see cref="MoraleDef.Max"/>.</summary>
    public static int Morale(Simulation sim, int stars, int start) =>
        stars <= 0 || Rules(sim) is not { } rules ? start : Math.Min(MoraleDef.Max, (int)((long)start * (1000 + (stars * rules.MoralePermille)) / 1000));

    /// <summary>
    /// The start morale <paramref name="start"/> of a squad of <paramref name="faction"/> with <paramref name="stars"/> (<see cref="Morale(Simulation, int, int)"/>),
    /// step 4, wave 4.18: a squad of the player gains the camps' banners (<see cref="Heroes.WarTrophyRules.MoralePermille"/>) and, without its
    /// own banner, loses <see cref="RegimentTitlesDef.LostBannerMoralePermille"/>; 0 to <see cref="MoraleDef.Max"/>.
    /// </summary>
    public static int Morale(Simulation sim, int stars, int start, byte faction, bool bannerLost)
    {
        int own = Morale(sim, stars, start);
        if (faction != FactionIds.Player)
        {
            return own;
        }

        int permille = Heroes.WarTrophyRules.MoralePermille(sim) - (bannerLost && sim.Content.RegimentTitles is { } titles ? titles.LostBannerMoralePermille : 0);
        return permille == 0 ? own : Math.Clamp((int)((long)own * (1000 + permille) / 1000), 0, MoraleDef.Max);
    }

    /// <summary>The stars a new regiment of the player starts with: the chief's "regiment_stars", at most the most stars (0 without rules).</summary>
    public static int StartStars(Simulation sim) =>
        Rules(sim) is not { } rules ? 0 : Math.Clamp(ChiefRules.Effect(sim, TalentEffects.RegimentStars), 0, rules.MaxStars);

    /// <summary>
    /// <paramref name="killer"/> killed an enemy (<see cref="CombatRules"/>): its squad, when the player's, counts a kill and may gain a
    /// star.
    /// </summary>
    internal static void OnKill(Simulation sim, GameWorld world, EntityId killer, DefId victim)
    {
        if (killer == EntityId.None || Rules(sim) is null)
        {
            return;
        }

        int index = world.Combat.SquadIndexOf(killer);
        if (index < 0 || world.Combat.SquadsList[index].Faction != FactionIds.Player)
        {
            return;
        }

        SquadRecord squad = world.Combat.SquadsList[index];
        world.Combat.SquadsList[index] = Promote(sim, squad with { Kills = squad.Kills + 1 });
        Regiments.OnKill(sim, world, index, victim); // step 4 wave 4.18 (A3-28): the hunt of the title of kills
    }

    /// <summary>
    /// A battle ends after a fight (<see cref="BattleRules"/>): every squad of the player with a member that joined it (in
    /// <paramref name="ledger"/>) counts a battle and may gain a star.
    /// </summary>
    internal static void OnBattleFought(Simulation sim, GameWorld world, BattleLedger ledger)
    {
        if (Rules(sim) is null)
        {
            return;
        }

        List<SquadRecord> squads = world.Combat.SquadsList;
        for (int i = 0; i < squads.Count; i++)
        {
            SquadRecord squad = squads[i];
            if (squad.Faction != FactionIds.Player || !squad.Members.Any(ledger.HasJoined))
            {
                continue;
            }

            squads[i] = Promote(sim, squad with { Battles = squad.Battles + 1 });
            if (squads[i].Stars != squad.Stars)
            {
                sim.Log.Write(sim.Tick, LogLevel.Info, CombatRules.LogCategory, "Regiment {id} earns star {stars}", LogField.Of("id", squad.Id),
                    LogField.Of("stars", squads[i].Stars));
            }
        }

        world.Combat.TouchSquads();
    }

    // The squad with the stars its counts reach (it never loses one).
    private static SquadRecord Promote(Simulation sim, SquadRecord squad)
    {
        int stars = Rules(sim)!.StarsFor(squad.Battles, squad.Kills);
        return stars > squad.Stars ? squad with { Stars = stars } : squad;
    }
}
