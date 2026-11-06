using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.Gameplay;

/// <summary>
/// Iteration 2 screenshots of the build menu (<c>UI_SHOTS_SCENE=build</c>, В4): a small settlement stands, then every tab of the menu
/// is shown with its first card in the details, the cards that are not open yet dimmed under «Откроется позже»; the height of every
/// card is printed (it must stay within <see cref="BuildMenu.CardHeightMax"/>). Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunBuildAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            Setup();
            await Frames(10);
            var menu = _root.GetNode<BuildMenu>("Ui/Root/BuildMenu");
            menu.ToggleVisible();
            int index = 1;
            foreach (string tab in menu.Categories)
            {
                menu.SelectCategory(tab);
                menu.PreviewFirst();
                await Frames(4);
                float tallest = 0;
                foreach (BuildingCard card in menu.OpenRow.GetChildren().Concat(menu.LaterRow.GetChildren()).OfType<BuildingCard>().Where(c => c.Visible))
                {
                    tallest = Math.Max(tallest, card.Size.Y);
                }

                GD.Print($"UI_SHOTS build: tab {tab} tallest card {tallest} (limit {BuildMenu.CardHeightMax}), panel {menu.Size}");
                await Shot($"build_{index++}_{tab}");
            }

            menu.ToggleVisible();
        }
        catch (Exception e)
        {
            GD.PrintErr($"UI_SHOTS: failed: {e}");
            GetTree().Quit(1);
        }
    }
}
