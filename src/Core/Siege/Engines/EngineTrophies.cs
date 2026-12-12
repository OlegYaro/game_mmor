using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Logging;
using Core.Sim;

namespace Core.Siege.Engines;

/// <summary>
/// Trophies of a taken camp for the player's development (wave 4a, Б20 «Трофеи для развития», 03_combat_design §16 п. 10): when the
/// player's raid plunders a camp (<see cref="Raids.PlunderRules"/>) the player learns the blueprint of every engine of
/// <see cref="LootBalanceDef.EngineBlueprints"/> with <see cref="EngineBlueprintDef.TrophyFromCamps"/> that the camp's race knows at its level
/// (<see cref="RaceDef.Knows"/>), and the camp's surviving rams and mantlets (engines that need no set-up, <see cref="UnitDef.PackTicks"/> 0)
/// of its garrison go over to the player where they stand, without an order. A burnt camp leaves nothing: its engines burn with it.
/// </summary>
public static class EngineTrophies
{
    /// <summary>The source a camp's blueprint is learnt at (the chief's event).</summary>
    public const string CampSource = "camp";

    /// <summary>Takes the trophies of the plundered camp <paramref name="camp"/> (see the class remarks); returns the engines taken over.</summary>
    internal static int TakeFrom(Simulation sim, GameWorld world, SettlementRecord camp)
    {
        RaceDef race = FactionIds.RaceOf(sim.Content, camp.Faction);
        foreach (EngineBlueprintDef blueprint in sim.Content.Loot.EngineBlueprintList)
        {
            if (blueprint.TrophyFromCamps && race.Knows(camp.Level, blueprint.Unit))
            {
                Heroes.GearRules.LearnEngineBlueprint(sim, blueprint.Unit, CampSource);
            }
        }

        int taken = 0;
        foreach (EntityId engine in SettlementMaterializer.GarrisonOf(sim, world, camp))
        {
            ref Combatant c = ref world.Combatants.Get(engine);
            if (sim.Content.Get<UnitDef>(c.Unit) is not { Engine: not null, PackTicks: 0 } unit)
            {
                continue;
            }

            c = c with { Faction = FactionIds.Player, Target = EntityId.None };
            world.CombatOrders.Remove(engine);
            if (world.Movers.TryGet(engine, out Mover mover) && mover.IsMoving)
            {
                world.Movers.Get(engine) = mover.Halt();
            }

            Position at = sim.Positions.Get(engine);
            world.AddCombatEvent(sim.Tick, CombatEventKind.EngineBuilt, engine, EntityId.None, unit.Id, CampSource, at.TileX, at.TileY);
            WarTrophyRules.OnEngineTaken(sim, world, c.Unit); // step 4, wave 4.18 (A3-30): it waits in the arsenal for a free build too
            sim.Log.Write(sim.Tick, LogLevel.Info, Fortifications.LogCategory, "The player takes the {unit} ({engine}) of settlement {id}", LogField.Of("unit", unit.Id),
                LogField.Of("engine", engine.ToString()), LogField.Of("id", camp.Id));
            taken++;
        }

        return taken;
    }
}
