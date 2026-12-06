using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.Gameplay;

/// <summary>
/// UI v2 wave 6: the ring of orders at the cursor and the resident's mini-card — made here and wired to the army control, the group
/// panel and the selections. Step 2 wave 2.7 (P-256, ADR 0041): the build ring is gone, the build shelf is the one build menu.
/// </summary>
public partial class GameRoot
{
    private OrderRing? _orderRing;
    private ResidentCard? _residentCard;

    /// <summary>The ring of orders (UI v2 wave 6).</summary>
    public OrderRing? OrderRing => _orderRing;

    /// <summary>The resident's mini-card (UI v2 wave 6).</summary>
    public ResidentCard? ResidentCard => _residentCard;

    /// <summary>True while the build shelf is open.</summary>
    public bool BuildMenuOpen => GetNode<BuildMenu>("Ui/Root/BuildMenu").IsOpen;

    /// <summary>Opens or closes the build shelf.</summary>
    public void ToggleBuildMenu() => GetNode<BuildMenu>("Ui/Root/BuildMenu").ToggleVisible();

    // The ring and the card under the interface root, over the panels and under the pause menu.
    private void AddRings(UiRoot ui)
    {
        Node pause = GetNode("Ui/Root/PauseMenu");
        _residentCard = new ResidentCard { Name = "ResidentCard" };
        ui.AddChild(_residentCard);
        _orderRing = new OrderRing { Name = "OrderRing" };
        ui.AddChild(_orderRing);
        foreach (Node node in new Node[] { _residentCard, _orderRing })
        {
            ui.MoveChild(node, pause.GetIndex());
        }
    }

    // Wires the ring and the card once the host runs (called from Bind).
    private void WireRings(Sim.SimulationHost host)
    {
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
}
