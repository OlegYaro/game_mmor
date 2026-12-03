using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.Gameplay;

/// <summary>
/// UI v2 wave 6: the build ring (the other «Меню стройки» of the settings, applied at once), the ring of orders at the cursor and the
/// resident's mini-card — made here and wired to the build shelf, the army control, the group panel and the selections.
/// </summary>
public partial class GameRoot
{
    private BuildRing? _buildRing;
    private OrderRing? _orderRing;
    private ResidentCard? _residentCard;

    /// <summary>The build ring (UI v2 wave 6).</summary>
    public BuildRing? BuildRing => _buildRing;

    /// <summary>The ring of orders (UI v2 wave 6).</summary>
    public OrderRing? OrderRing => _orderRing;

    /// <summary>The resident's mini-card (UI v2 wave 6).</summary>
    public ResidentCard? ResidentCard => _residentCard;

    /// <summary>True while the build shelf or the build ring is open.</summary>
    public bool BuildMenuOpen => GetNode<BuildMenu>("Ui/Root/BuildMenu").IsOpen || _buildRing?.IsOpen == true;

    /// <summary>Opens or closes the build menu of the settings: the shelf, or the ring around <paramref name="pointer"/> (null: the canvas's middle).</summary>
    public void ToggleBuildMenu(Vector2? pointer = null)
    {
        var menu = GetNode<BuildMenu>("Ui/Root/BuildMenu");
        if (UserSettings.BuildMenu == BuildMenuMode.Ring && _buildRing is { } ring)
        {
            if (menu.IsOpen)
            {
                menu.ToggleVisible();
            }

            ring.Toggle(pointer ?? GetViewport().GetVisibleRect().Size / 2);
            return;
        }

        _buildRing?.Close();
        menu.ToggleVisible();
    }

    // The rings and the card under the interface root, over the panels and under the pause menu.
    private void AddRings(UiRoot ui)
    {
        Node pause = GetNode("Ui/Root/PauseMenu");
        _residentCard = new ResidentCard { Name = "ResidentCard" };
        ui.AddChild(_residentCard);
        _buildRing = new BuildRing { Name = "BuildRing" };
        ui.AddChild(_buildRing);
        _orderRing = new OrderRing { Name = "OrderRing" };
        ui.AddChild(_orderRing);
        foreach (Node node in new Node[] { _residentCard, _buildRing, _orderRing })
        {
            ui.MoveChild(node, pause.GetIndex());
        }
    }

    // Wires the rings and the card once the host runs (called from Bind).
    private void WireRings(SimulationHost host, BuildMenu menu)
    {
        _buildRing?.Bind(menu);
        if (_buildRing is not null)
        {
            _buildRing.OpenChanged += open =>
            {
                if (open)
                {
                    Hubs.Opened("build");
                }
            };
        }

        UserSettings.BuildMenuChanged += OnBuildMenuChanged;
        if (_commandMode is not null && _orderRing is { } ring)
        {
            ring.Bind(_commandMode);
            ring.HintAnchor = _selectionBar;
            if (_selectionBar is not null)
            {
                _selectionBar.Pointed = () => ring.IsOpen ? ring.Pointed : null;
            }
        }

        if (_residentCard is { } card)
        {
            card.Bind(host);
            ResidentSelection.ResidentSelected += card.ShowResident;
            card.CloseRequested += ResidentSelection.Clear;
            card.BuildingRequested += Selection.Select;
            card.AssignmentsRequested += place => _assignments?.Focus(place);
        }
    }

    // «Меню стройки» changed in the settings: whatever is open closes and the other one opens in its place.
    private void OnBuildMenuChanged()
    {
        if (!IsInsideTree())
        {
            return;
        }

        var menu = GetNode<BuildMenu>("Ui/Root/BuildMenu");
        bool open = menu.IsOpen || _buildRing?.IsOpen == true;
        if (menu.IsOpen)
        {
            menu.ToggleVisible();
        }

        _buildRing?.Close();
        if (open)
        {
            ToggleBuildMenu();
        }
    }

    // Called from _ExitTree: the static settings event must not hold a freed game root.
    private void UnwireRings() => UserSettings.BuildMenuChanged -= OnBuildMenuChanged;
}
