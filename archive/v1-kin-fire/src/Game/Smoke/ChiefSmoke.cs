using Core.Content;
using Core.Heroes;
using Core.Sim;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// The chief of wave 5a in the game scene (ADR 0026): the hero window opens with C and the button, words its header, numbers and
/// slots (no raw key); fame for a level makes the chief's button glow and the window offer two talents of different branches; a
/// click on a card takes the talent and the glow goes; a piece of gear given to the chief shows in its slot with its icon, a click
/// on the slot takes it off into the armory; the letter «Вождь возвысился» has its words; the castle and the gear have their art.
/// Returns null when everything passed, otherwise the reason.
/// </summary>
public static class ChiefSmoke
{
    private const int MapSize = 128;

    /// <summary>Runs the checks with nodes parented under <paramref name="owner"/> (freed before returning).</summary>
    public static string? Check(Node owner, ulong seed)
    {
        var host = new SimulationHost();
        owner.AddChild(host);
        host.SetProcess(false);
        host.SetProcessUnhandledInput(false);
        GameRoot? root = null;
        try
        {
            if (!host.Initialize(ProjectSettings.GlobalizePath("user://smoke_chief")))
            {
                return "chief: host did not initialize";
            }

            if (host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal)) is { } error)
            {
                return "chief: new game did not start " + error;
            }

            root = GD.Load<PackedScene>("res://Gameplay/GameRoot.tscn").Instantiate<GameRoot>();
            owner.AddChild(root);
            root.Bind(host);
            return Run(host, root);
        }
        finally
        {
            root?.QueueFree();
            host.QueueFree();
        }
    }

    private static string? Run(SimulationHost host, GameRoot root)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        var window = root.GetNode<HeroWindow>("Ui/Root/HeroWindow");
        HubDock buttons = root.Hud.Dock;
        buttons.Press(Hub.Chronicle);
        if (!window.IsOpen || window.CurrentTab != HeroWindow.ChiefTab)
        {
            return $"chief: the button «Летопись» did not open the window on «Вождь» (open {window.IsOpen}, tab {window.CurrentTab})";
        }

        window.Refresh();
        foreach (string text in new[] { window.HeaderText, window.StatsText, window.SlotButton(0).Text })
        {
            if (text.Length < 4 || text.Contains("ui.hero.", StringComparison.Ordinal) || text.Contains("title.ruler", StringComparison.Ordinal))
            {
                return $"chief: a raw key or no words in the hero window: '{text}'";
            }
        }

        if (window.TalentPending || window.OfferedTalents.Count != 0)
        {
            return "chief: a new game offers a talent before the first level";
        }

        // Fame for level 2: the button glows, the window offers two talents of two branches.
        host.Send(new DevFameCommand(sim.Content.Chief.LevelFame[1]));
        sim.Step(2);
        root._Process(0);
        window.Refresh();
        if (!buttons.TalentPending || window.OfferedTalents.Count != 2
            || sim.Content.Talents.Single(t => t.Id == window.OfferedTalents[0]).Branch == sim.Content.Talents.Single(t => t.Id == window.OfferedTalents[1]).Branch)
        {
            return $"chief: level 2 does not offer two talents of two branches ({string.Join(", ", window.OfferedTalents)})";
        }

        string card = window.OfferButton(0).Text;
        if (card.Contains("talent.", StringComparison.Ordinal) || card.Length < 12)
        {
            return $"chief: the talent's card has no words: '{card}'";
        }

        string chosen = window.OfferedTalents[0];
        window.OfferButton(0).EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step(2);
        root._Process(0);
        window.Refresh();
        if (!ChiefRules.Has(sim, world.Chief, chosen) || buttons.TalentPending)
        {
            return "chief: a click on the card did not take the talent";
        }

        // A piece of gear: worn in its slot with its icon; a click on the slot takes it off into the armory.
        host.Send(new DevGearCommand("gear_iron_helm"));
        sim.Step(2);
        window.Refresh();
        int head = sim.Content.Hero.EquipmentSlots.ToList().IndexOf("head");
        Button slot = window.SlotButton(head);
        if (slot.Icon is null || slot.Text.Contains("gear.", StringComparison.Ordinal))
        {
            return $"chief: the helm shows no icon or words in its slot ('{slot.Text}')";
        }

        slot.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step(2);
        if (GearRules.WornIn(sim, head) is not null || world.Chief.Armory.Count != 1)
        {
            return "chief: a click on the slot did not take the helm off into the armory";
        }

        // The letter of the rise has its words.
        var moment = new Game.Cinema.Moment(Game.Cinema.MomentKind.ChiefRose, sim.Tick) { Amount = 2 };
        Game.Cinema.MomentCard letter = Game.Cinema.MomentText.For(moment, Core.Buildings.Construction.CurrentEra(sim).Id, sim.Calendar.TicksPerDay / Calendar.HoursPerDay, sim.Content);
        string title = letter.LetterTitle?.Key is { } key ? root.Tr(key) : string.Empty;
        if (title.Length == 0 || title.Contains("letter.", StringComparison.Ordinal))
        {
            return $"chief: the letter «Вождь возвысился» has no words ('{title}')";
        }

        // The castle and every piece of gear have their art.
        if (BuildingArt.Frame("town_hall", 3) is null)
        {
            return "chief: the castle has no art";
        }

        foreach (GearDef gear in sim.Content.Gear)
        {
            if (UiTheme.Piece(UiAtlasLayout.GearIconId(gear.Id)) is null)
            {
                return $"chief: {gear.Id} has no icon";
            }
        }

        window.Close();
        return null;
    }
}
