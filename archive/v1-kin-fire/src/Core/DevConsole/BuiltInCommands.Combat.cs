using System.Globalization;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Residents;
using Core.Sim;

namespace Core.DevConsole;

/// <summary>Console commands of the fight (M4, slice C2, NFR-07): spawn a fighter, kill, list the fighters.</summary>
internal static partial class BuiltInCommands
{
    // Tiles east of the hero where 'spawn <unit>' puts a fighter without coordinates.
    private const int SpawnOffsetTiles = 8;

    // How many fighters 'fighters' lists.
    private const int MaxListedFighters = 30;

    private static void RegisterCombat(DevConsole console)
    {
        console.Register("kill", "kill <entity|enemies|x y>",
            "Take all health from a fighter, from every fighter of another faction, or from every fighter on a tile: a resident dies, an enemy is removed, the hero goes down (runs next tick).",
            Kill);
        console.Register("fighters", "fighters", "List the fighters on the map (the hero, soldiers, enemies): unit, faction, health, target and order.", Fighters);
    }

    // 'spawn <unit> [x y] [faction]': a fighter of the unit (see data/combat/units.json) on a tile, by default 8 tiles east of the hero.
    private static ConsoleResult SpawnUnit(DevConsoleContext context, IReadOnlyList<string> args)
    {
        const string UsageText = "Usage: spawn <unit> [x y] [faction] (e.g. spawn orc_warrior; 'spawn marker <x> <y>' puts a marker)";
        if (args.Count is not (1 or 2 or 3 or 4))
        {
            return ConsoleResult.Fail(UsageText);
        }

        if (!TryGetWorld(context, out GameWorld? world))
        {
            return NoWorld();
        }

        Simulation sim = context.Simulation.Current;
        if (!sim.Content.TryGet(args[0], out UnitDef unit) || unit.Hp <= 0)
        {
            return ConsoleResult.Fail($"'{args[0]}' is not a unit that can be spawned: {string.Join(", ", sim.Content.Units.Where(u => u.Hp > 0).Select(u => u.Id))}.");
        }

        int x;
        int y;
        int next = 1;
        if (args.Count >= 3)
        {
            if (!TryParseInt(args[1], out x) || !TryParseInt(args[2], out y))
            {
                return ConsoleResult.Fail($"Coordinates must be whole numbers. {UsageText}");
            }

            next = 3;
        }
        else if (sim.Positions.TryGet(world.HeroEntity, out Position hero))
        {
            (x, y) = (hero.TileX + SpawnOffsetTiles, hero.TileY);
        }
        else
        {
            return ConsoleResult.Fail($"There is no hero to spawn next to; give the coordinates. {UsageText}");
        }

        string faction = next < args.Count ? args[next] : string.Empty;
        if (faction.Length > 0 && !FactionIds.TryParse(sim.Content, faction, out _))
        {
            return ConsoleResult.Fail($"'{faction}' is not a faction (player or a race id).");
        }

        if (next + 1 < args.Count)
        {
            return ConsoleResult.Fail(UsageText);
        }

        PendingCommand pending = sim.Enqueue(new DevSpawnUnitCommand(unit.Id, faction, x, y));
        string side = FactionIds.NameOf(sim.Content, faction.Length > 0 && FactionIds.TryParse(sim.Content, faction, out byte f) ? f : CombatRules.DefaultFaction(sim.Content, unit.Id));
        return ConsoleResult.Ok(string.Create(CultureInfo.InvariantCulture,
            $"{unit.Id} of {side} queued at {x},{y} for tick {pending.ExecuteTick} (see 'fighters')"));
    }

    private static ConsoleResult Kill(DevConsoleContext context, IReadOnlyList<string> args)
    {
        const string UsageText = "Usage: kill <entity|enemies|x y>";
        if (args.Count is not (1 or 2))
        {
            return ConsoleResult.Fail(UsageText);
        }

        if (!TryGetWorld(context, out GameWorld? world))
        {
            return NoWorld();
        }

        Simulation sim = context.Simulation.Current;
        List<EntityId> victims = [];
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        if (args.Count == 2)
        {
            if (!TryParseInt(args[0], out int x) || !TryParseInt(args[1], out int y))
            {
                return ConsoleResult.Fail($"Coordinates must be whole numbers. {UsageText}");
            }

            for (int i = 0; i < owners.Length; i++)
            {
                if (CombatRules.IsAlive(sim, owners[i]) && sim.Positions.TryGet(owners[i], out Position p) && p.TileX == x && p.TileY == y)
                {
                    victims.Add(owners[i]);
                }
            }
        }
        else if (string.Equals(args[0], "enemies", StringComparison.OrdinalIgnoreCase))
        {
            for (int i = 0; i < owners.Length; i++)
            {
                if (values[i].Faction != FactionIds.Player && CombatRules.IsAlive(sim, owners[i]))
                {
                    victims.Add(owners[i]);
                }
            }
        }
        else if (TryParseFighter(world, args[0], out EntityId entity))
        {
            victims.Add(entity);
        }
        else
        {
            return ConsoleResult.Fail($"'{args[0]}' is no fighter. Type 'fighters' for a list. {UsageText}");
        }

        if (victims.Count == 0)
        {
            return ConsoleResult.Fail("Nobody there can be killed.");
        }

        long tick = 0;
        foreach (EntityId victim in victims)
        {
            tick = sim.Enqueue(new DevKillCommand(victim)).ExecuteTick;
        }

        return ConsoleResult.Ok(string.Create(CultureInfo.InvariantCulture, $"kill of {victims.Count} fighters queued for tick {tick}"));
    }

    private static ConsoleResult Fighters(DevConsoleContext context, IReadOnlyList<string> args)
    {
        if (args.Count != 0)
        {
            return ConsoleResult.Fail("Usage: fighters");
        }

        if (!TryGetWorld(context, out GameWorld? world))
        {
            return NoWorld();
        }

        Simulation sim = context.Simulation.Current;
        CultureInfo inv = CultureInfo.InvariantCulture;
        int forge = WeaponTiers.ForgeLevel(sim, Buildings.Building.PlayerSettlement);
        List<string> lines = [string.Create(inv, $"fighters: weapon tier {forge} (best forge), {world.Combat.Projectiles.Count} projectiles in flight")];
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        int listed = 0;
        for (int i = 0; i < owners.Length && listed < MaxListedFighters; i++)
        {
            Combatant c = values[i];
            UnitDef unit = sim.Content.Get<UnitDef>(c.Unit);
            bool villager = Combatants.IsVillager(sim, owners[i]) || (world.Residents.Has(owners[i]) && unit.Flees);
            if (villager || !sim.Positions.TryGet(owners[i], out Position p))
            {
                continue; // villagers are in 'residents'
            }

            string who = world.Heroes.TryGet(owners[i], out Hero hero) ? $"hero ({hero.Activity})"
                : world.Residents.TryGet(owners[i], out Resident resident) ? ResidentRules.NameOf(sim.Content, resident)
                : "enemy";
            string order = world.CombatOrders.TryGet(owners[i], out CombatOrder o) ? $", order {CombatNames.OrderKinds[(int)o.Kind]}" : string.Empty;
            FighterStats stats = WeaponTiers.StatsOf(sim, owners[i], c, forge);
            lines.Add(string.Create(inv,
                $"  {owners[i]} {who}: {unit.Id} of {FactionIds.NameOf(sim.Content, c.Faction)} at {p.TileX},{p.TileY}, hp {c.Hp}/{Combat.Combatants.MaxHp(sim, owners[i])}, attack {stats.Attack}, defense {stats.Defense}, damage {stats.DamageMin}-{stats.DamageMax}, target {c.Target}{order}"));
            listed++;
        }

        return ConsoleResult.Ok(lines);
    }

    // '#12v3', '12v3' or '12' (the living fighter with that slot index).
    private static bool TryParseFighter(GameWorld world, string text, out EntityId entity)
    {
        entity = EntityId.None;
        string trimmed = text.TrimStart('#');
        int v = trimmed.IndexOf('v', StringComparison.OrdinalIgnoreCase);
        if (v >= 0)
        {
            if (TryParseInt(trimmed[..v], out int index) && TryParseInt(trimmed[(v + 1)..], out int generation))
            {
                entity = new EntityId(index, generation);
            }
        }
        else if (TryParseInt(trimmed, out int index))
        {
            foreach (EntityId owner in world.Combatants.Entities)
            {
                entity = owner.Index == index ? owner : entity;
            }
        }

        return entity != EntityId.None && world.Combatants.Has(entity);
    }
}
