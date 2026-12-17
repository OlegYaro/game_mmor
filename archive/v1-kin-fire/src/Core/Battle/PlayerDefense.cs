using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Pathfinding;
using Core.Raids;
using Core.Sim;

namespace Core.Battle;

/// <summary>
/// The commander of the player's city defence under «Доверить командиру» (iteration 2, Б23, 06_plan Б23 «оборона игрока — посты тревоги и
/// командир обороны», 03_combat_design §17.10: a raid is held without the player's orders). The alarm keeps doing what it does without the
/// player — the soldiers at their posts, the archers on the towers, the posts moved to a standing ladder, the guards after the thieves —, and
/// the commander adds what a player would, once in <c>combat.json thinkIntervalTicks</c> while the battle fights (<c>battle.json delegate</c>;
/// without the section it adds nothing):
/// <list type="bullet">
/// <item><b>Militia.</b> While the defenders' power (03 §11.1, <see cref="CampaignEstimate.FighterPower"/>, on the walls as on the walls) is
/// below <see cref="BattleDelegateDef.MilitiaBelowPermille"/> of the attackers' inside the bounds, the militia is called — once a battle, and
/// only when its price allows (<see cref="AlarmRules.QuoteMilitia"/>).</item>
/// <item><b>The town.</b> A raider inside the town — in the territory, on the ground — draws up to
/// <see cref="BattleDelegateDef.HuntersPerRaider"/> melee defenders from their alarm posts on the ground within
/// <see cref="BattleDelegateDef.InterceptTiles"/>, the nearest first, that no wall parts from it (the raider could walk to the post by the
/// attackers' ways: it climbed a ladder or broke the gate, or there are no walls), so nobody sallies out through the gate. Each attacks it and goes back to its post once it is gone (an attack
/// that remembers its post, like a sortie). Archers, the posts on the walls and the player's own orders are never touched.</item>
/// </list>
/// Raiders in entity order, defenders by distance then entity; nothing rolls.
/// </summary>
internal static class PlayerDefense
{
    private const int Permille = 1000;

    /// <summary>One look of the commander of the delegated defence <paramref name="theatre"/> (see the class remarks).</summary>
    internal static void Command(Simulation sim, GameWorld world, BattleTheatre theatre)
    {
        if (sim.Content.Battle.Delegate is not { } rules || theatre.Phase != BattlePhase.Fight
            || (sim.Tick + theatre.Id) % sim.Content.Combat.ThinkIntervalTicks != 0)
        {
            return;
        }

        CallMilitia(sim, world, theatre, rules);
        Intercept(sim, world, theatre, rules);
    }

    /// <summary>The power of each side of <paramref name="theatre"/> now: its living fighters inside the bounds that do not flee (03 §11.1).</summary>
    internal static (long Defenders, long Attackers) Powers(Simulation sim, GameWorld world, BattleTheatre theatre)
    {
        long defenders = 0;
        long attackers = 0;
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            bool defender = c.Faction == theatre.Setup.DefenderFaction;
            if ((!defender && c.Faction != theatre.Setup.AttackerFaction) || c.Hp <= 0
                || (c.Flags & (CombatantConditions.Sheltered | CombatantConditions.Downed | CombatantConditions.Fleeing)) != 0
                || !BattleRules.InBounds(sim, theatre, owners[i]))
            {
                continue;
            }

            int power = CampaignEstimate.FighterPower(sim, owners[i], onWalls: true);
            if (defender)
            {
                defenders += power;
            }
            else
            {
                attackers += power;
            }
        }

        return (defenders, attackers);
    }

    private static void CallMilitia(Simulation sim, GameWorld world, BattleTheatre theatre, BattleDelegateDef rules)
    {
        if (rules.MilitiaBelowPermille <= 0 || world.Combat.Militia is not null || theatre.Ledger.CountOf(BattleLedgerKind.Drafted) > 0)
        {
            return;
        }

        (long defenders, long attackers) = Powers(sim, world, theatre);
        if (attackers <= 0 || defenders * Permille >= attackers * rules.MilitiaBelowPermille || AlarmRules.QuoteMilitia(sim).Refusal is not null)
        {
            return;
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, BattleRules.LogCategory, "Battle {id}: the commander calls the militia (power {d} against {a})",
            LogField.Of("id", theatre.Id), LogField.Of("d", defenders), LogField.Of("a", attackers));
        AlarmRules.CallMilitia(sim, true);
    }

    private static void Intercept(Simulation sim, GameWorld world, BattleTheatre theatre, BattleDelegateDef rules)
    {
        if (rules.InterceptTiles <= 0 || Construction.GetTerritory(sim) is not { } territory)
        {
            return;
        }

        int size = world.Size;
        Pathfinder ways = world.PathfinderFor(PathSide.Ai);
        var raiders = new List<(EntityId Raider, int X, int Y)>();
        foreach (EntityId raider in RaidTactics.MembersOf(world, theatre.Setup.Party))
        {
            if (!world.Combatants.TryGet(raider, out Combatant c) || c.Hp <= 0 || (c.Flags & CombatantConditions.Fleeing) != 0
                || !sim.Positions.TryGet(raider, out Position p) || !territory.Contains(p.TileX, p.TileY)
                || world.SiegeHooks.RaiseAt((p.TileY * size) + p.TileX) != 0)
            {
                continue;
            }

            raiders.Add((raider, p.TileX, p.TileY));
        }

        if (raiders.Count == 0)
        {
            return;
        }

        // Who is after whom already, and who stands at an alarm post on the ground with a melee weapon.
        var hunted = new Dictionary<EntityId, int>();
        var free = new List<(EntityId Defender, int X, int Y, int Post)>();
        EntityId hero = world.HeroEntity;
        ReadOnlySpan<EntityId> owners = world.CombatOrders.Entities;
        Span<CombatOrder> orders = world.CombatOrders.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            CombatOrder order = orders[i];
            EntityId e = owners[i];
            if (order.ByPlayer || e == hero || !world.Combatants.TryGet(e, out Combatant c) || c.Faction != FactionIds.Player || c.Hp <= 0
                || (c.Flags & (CombatantConditions.Fleeing | CombatantConditions.Sheltered | CombatantConditions.Downed)) != 0)
            {
                continue;
            }

            if (order.Kind == CombatOrderKind.Attack)
            {
                hunted[order.Target] = hunted.GetValueOrDefault(order.Target) + 1;
                continue;
            }

            if (order.Kind != CombatOrderKind.Hold || order.Tile < 0 || sim.Content.Get<UnitDef>(c.Unit) is not { IsRanged: false, Engine: null }
                || !sim.Positions.TryGet(e, out Position p) || world.SiegeHooks.RaiseAt((p.TileY * size) + p.TileX) != 0)
            {
                continue;
            }

            free.Add((e, p.TileX, p.TileY, order.Tile));
        }

        Pathfinder own = world.Pathfinder;
        foreach ((EntityId raider, int rx, int ry) in raiders)
        {
            int need = rules.HuntersPerRaider - hunted.GetValueOrDefault(raider);
            while (need > 0 && free.Count > 0)
            {
                int best = -1;
                for (int k = 0; k < free.Count; k++)
                {
                    (EntityId d, int x, int y, _) = free[k];
                    int distance = AgentMovement.Distance(x, y, rx, ry);
                    if (distance > rules.InterceptTiles || !ways.IsReachable(rx, ry, x, y) || !own.IsReachable(x, y, rx, ry))
                    {
                        continue;
                    }

                    if (best < 0 || distance < AgentMovement.Distance(free[best].X, free[best].Y, rx, ry)
                        || (distance == AgentMovement.Distance(free[best].X, free[best].Y, rx, ry) && d.Index < free[best].Defender.Index))
                    {
                        best = k;
                    }
                }

                if (best < 0)
                {
                    break;
                }

                (EntityId hunter, _, _, int post) = free[best];
                free.RemoveAt(best);
                CombatRules.SetOrder(sim, hunter, new CombatOrder(CombatOrderKind.Attack, post, raider, CombatStance.Aggressive, sim.Tick));
                need--;
            }
        }
    }
}
