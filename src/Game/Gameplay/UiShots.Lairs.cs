using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Loot;
using Core.Sim;
using Core.WorldGen;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Wave 4 screenshots (<c>UI_SHOTS_SCENE=lairs</c>, ADR 0025): the town of the atmosphere shots, then the place of power nearest to
/// it — its guard on the map with the card of the place (the toast of a click), the letter «Найдено…» when the guard falls, the
/// taken place with the player's banner, the map with the places named after scouting; then the forge without its smith, the
/// outpost's stock and cart (step 2 wave 2.4б), the healer in the residents window and the recruit picker of a post offering a resident through the
/// barracks. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunLairsAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            List<Rect2I> taken = [];
            if (!TryPutGroup(sim, _town, taken, out Rect2I area, out Dictionary<Piece, EntityId> town) || FindView(_root) is not { } view
                || _root.Director is not { } director || LairSites.All(sim).Count == 0)
            {
                GD.PushError("UI_SHOTS lairs: no place for the town, no view or director, or the map has no lair");
                return;
            }

            GameWorld world = sim.World!;
            Vector2I centre = area.Position + (area.Size / 2);
            int point = LairSites.All(sim).OrderBy(p => Math.Max(Math.Abs(world.Pois.Get(p).X - centre.X), Math.Abs(world.Pois.Get(p).Y - centre.Y))).First();
            PointOfInterest poi = world.Pois.Get(point);

            // The hero walks up to the place: its guard comes out and the card says what it is.
            (int hx, int hy) = PassableNear(world, poi.X, poi.Y, 6);
            sim.Positions.Get(world.HeroEntity) = Core.Sim.Simulation.TileCenter(hx, hy);
            for (int i = 0; i < 40 && LairSites.OccupantsOf(sim, point).Count == 0; i++)
            {
                sim.Step();
            }

            view.Camera.SetZoom(4f);
            view.Camera.CenterOnTile(poi.X, poi.Y);
            _host.ShowToast(LairText.Card(_root, sim, point));
            await Seconds(1.5);
            GD.Print($"UI_SHOTS lairs: {LairSites.KindOf(sim, point).Id} at {poi.X},{poi.Y}, guard {LairSites.OccupantsOf(sim, point).Count}: {LairText.Card(_root, sim, point)}");
            await Shot("w4_01_lair_guard");

            // The guard falls: the letter «Найдено…» (the cache; step 2 wave 2.4a: a one-time find), then the taken place. The
            // director looks at the game first (its first look is silent).
            director.Enabled = true;
            await Frames(5);
            foreach (EntityId guard in LairSites.OccupantsOf(sim, point))
            {
                _host.Send(new DevKillCommand(guard));
            }

            sim.Step(2);
            for (int i = 0; i < 300 && !director.Letter.Visible; i++)
            {
                await Frames(1);
            }

            await Seconds(7); // the letter types itself out
            await Shot("w4_02_letter_found");
            await Settle(director);
            view.Camera.CenterOnTile(poi.X, poi.Y);
            await Seconds(1);
            await Shot("w4_03_lair_taken");

            // The map: every place of power named after scouting (kind and guard, or «взято»).
            if (_root.Minimap is { Window: null } minimap)
            {
                minimap.ToggleExpanded();
                await Frames(2);
                if (minimap.Window is { } window)
                {
                    window.ZoomAt(window.MapRect.Size / 2, 2);
                }

                await Shot("w4_04_map_places");
                minimap.ToggleExpanded();
            }

            // The forge of the town at its second level without a smith: the status line says the weapons stay basic.
            // The dev shortcut puts buildings down without their stock: the storage gets its empty stock here (step 2 wave 2.3г: piles
            // bounded by its capacity in units).
            EntityId storage = town.First(p => p.Key.Id == "storage").Value;
            if (!world.Inventories.Has(storage))
            {
                world.Inventories.Add(storage, Core.Heroes.Inventory.Create(0, 0));
            }

            EntityId forge = town.First(p => p.Key.Id == "forge").Value;
            if (!world.Workshops.Has(forge) && sim.Content.TryGetId("recipe_sword", out Core.Content.DefId sword))
            {
                // The dev shortcut puts buildings down without their components: the forge gets its workshop here.
                world.Workshops.Add(forge, new Core.Economy.Workshop(sword, Core.Heroes.Inventory.Create(2, 0)));
            }

            var inspector = _root.GetNode<InspectorPanel>("Ui/Root/InspectorPanel");
            _host.Send(new SpawnResidentCommand("craftsman"));
            sim.Step(2);
            _host.Send(new AssignWorkerCommand(forge, 1));
            Give("ingot", 20);
            sim.Step(4);
            inspector.Show(forge);
            await Frames(3);
            await Shot("w4_05_forge_no_smith");

            // Step 2 wave 2.4б: an outpost without a garrison shows its stock «N из 500» and its cart («Повозка: в 06:00»); the recruit
            // picker offers a resident through a barracks.
            var made = new List<EntityId>();
            if (Smoke.BuildingRenderSmoke.TryFreeArea(sim, 6, 6, out int ox, out int oy))
            {
                EntityId outpost = Smoke.BuildingRenderSmoke.PutFinished(sim, "outpost", ox + 1, oy + 1, 0, made);
                if (!world.Inventories.Has(outpost))
                {
                    world.Inventories.Add(outpost, Core.Heroes.Inventory.Create(0, 0));
                }

                if (sim.Content.TryGetId("ore", out Core.Content.DefId ore))
                {
                    ref Core.Heroes.Inventory stock = ref world.Inventories.Get(outpost);
                    stock = stock.AddPile(ore, 320);
                }

                _host.Send(new SpawnResidentCommand("farmer"));
                sim.Step(2);
                inspector.Show(outpost);
                await Frames(3);
                GD.Print($"UI_SHOTS lairs: outpost '{inspector.Ribbon.Text}' / '{inspector.OutpostCartText}'");
                await Shot("w4_06_outpost_cart");
                _root.Assignments?.Focus(outpost);
                await Seconds(0.3);
                await Shot("w4_07_recruit_post");
                _root.Assignments?.Close();
            }

            // The healer walks to the wounded; the residents window says what it does.
            _host.Send(new SpawnResidentCommand("healer"));
            _host.Send(new SpawnResidentCommand("blacksmith"));
            sim.Step(2);
            foreach (EntityId resident in world.Residents.Entities.ToArray().Take(3))
            {
                ref Combatant c = ref world.Combatants.Get(resident);
                c = c with { Hp = Math.Max(1, c.Hp / 3), LastDamageTick = 0 };
            }

            sim.Step(sim.Content.Combat.HealDelayTicks + 20);
            var residents = _root.GetNode<ResidentsWindow>("Ui/Root/ResidentsWindow");
            residents.Open();
            await Frames(3);
            await Shot("w4_08_residents_specialists");
            residents.Close();
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS lairs: " + e);
        }
    }

    // A passable tile `distance` tiles from (x, y), ring order; (x, y) itself without one.
    private static (int X, int Y) PassableNear(GameWorld world, int x, int y, int distance)
    {
        for (int ty = y - distance; ty <= y + distance; ty++)
        {
            for (int tx = x - distance; tx <= x + distance; tx++)
            {
                if (Math.Max(Math.Abs(tx - x), Math.Abs(ty - y)) == distance && world.Pathfinder.Grid.Contains(tx, ty) && world.Pathfinder.Grid.IsPassable(tx, ty))
                {
                    return (tx, ty);
                }
            }
        }

        return (x, y);
    }
}
