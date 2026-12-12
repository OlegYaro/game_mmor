using System.Globalization;
using Core.Combat;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The toasts of the player's campaign (wave 5b-2, C6; iteration 2, wave 3b: they lived in the panel «Свой набег», which the «Войско» window and
/// the target card replaced): a refused campaign command says why, a refused raid aim too, and the faction events of the player's own march
/// (set out, plunder begun, settlement plundered or burnt, the march over) are told unless the cinema's director tells them already.
/// </summary>
public partial class CampaignNews : Node
{
    /// <summary>Node name under the game root.</summary>
    public const string NodeName = "CampaignNews";

    private SimulationHost? _host;
    private Simulation? _seen;
    private long _lastFaction;
    private long _lastCombat;
    private long _lastCampaign;

    /// <summary>Connects the toasts to the host.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        _seen = null;
    }

    public override void _Process(double delta) => Collect();

    /// <summary>Toasts what happened since the last call (smoke tests call it after stepping); a new simulation is only remembered.</summary>
    public void Collect()
    {
        if (_host is not { IsRunning: true } host || host.Simulation.World is not { } world)
        {
            return;
        }

        Simulation sim = host.Simulation;
        if (!ReferenceEquals(sim, _seen))
        {
            _seen = sim;
            _lastFaction = world.LastFactionEventSequence;
            _lastCombat = world.LastCombatEventSequence;
            _lastCampaign = world.LastCampaignEventSequence;
            return;
        }

        foreach (CombatEvent e in world.CombatEvents)
        {
            if (e.Sequence > _lastCombat && e.Kind == CombatEventKind.CommandRejected && e.Name == CampaignSetCommand.KindName)
            {
                host.ShowToast(Tr("ui.player_raid.refused." + e.Reason));
            }
        }

        _lastCombat = world.LastCombatEventSequence;
        foreach (CampaignEvent e in world.CampaignEvents)
        {
            if (e.Sequence <= _lastCampaign)
            {
                continue;
            }

            if (e.Kind == CampaignEventKind.Refused)
            {
                host.ShowToast(Tr("ui.campaign.refused." + e.Reason));
            }
            else if (SiegeText(e) is { } siege)
            {
                host.ShowToast(siege); // step 4, wave 4.11 (A3-05): the news of the siege days
            }
        }

        _lastCampaign = world.LastCampaignEventSequence;
        foreach (FactionEvent e in world.FactionEvents)
        {
            if (e.Sequence <= _lastFaction)
            {
                continue;
            }

            // Wave 1a: the director heralds the march and writes its outcome; no second toast then.
            if ((e.Kind == FactionEventKind.PlayerRaidStarted && Cinema.MomentDirector.Covers(Cinema.MomentKind.PlayerRaidStarted))
                || (e.Kind == FactionEventKind.PlayerRaidEnded && Cinema.MomentDirector.Covers(Cinema.MomentKind.PlayerRaidEnded)))
            {
                continue;
            }

            string faction = Tr("faction." + FactionIds.NameOf(sim.Content, e.Faction) + ".name");
            string? text = e.Kind switch
            {
                FactionEventKind.PlayerRaidStarted => string.Format(CultureInfo.InvariantCulture, Tr("event.faction.player_raid_started"), faction,
                    Tr("ui.player_raid.mode." + e.Reason), e.Total),
                FactionEventKind.PlunderStarted => string.Format(CultureInfo.InvariantCulture, Tr("event.faction.plunder_started"), faction),
                FactionEventKind.PlayerRaidEnded => Tr("event.faction.player_raid_ended." + e.Reason),
                FactionEventKind.SettlementPlundered => string.Format(CultureInfo.InvariantCulture, Tr("event.faction.settlement_plundered"), faction),
                FactionEventKind.SettlementDestroyed => string.Format(CultureInfo.InvariantCulture, Tr("event.faction.settlement_destroyed"), faction),
                _ => null,
            };
            if (text is not null)
            {
                host.ShowToast(text);
            }
        }

        _lastFaction = world.LastFactionEventSequence;
    }

    // Step 4, wave 4.11 (A3-05): a siege day ended, the mine found or fallen, the envoys heard or sent away; null for other campaign events.
    private string? SiegeText(CampaignEvent e) => e.Kind switch
    {
        CampaignEventKind.SiegeDay => string.Format(CultureInfo.InvariantCulture, Tr("ui.siege.event.day"), Tr("ui.siege.order." + e.Reason), e.Tile, e.Ticks),
        CampaignEventKind.MineSpotted => Tr("ui.siege.event.mine_spotted"),
        CampaignEventKind.MineCollapsed => string.Format(CultureInfo.InvariantCulture, Tr("ui.siege.event.mine_collapsed"), e.Ticks),
        CampaignEventKind.Surrendered => Tr("ui.siege.event.surrendered"),
        CampaignEventKind.ParleyRefused => Tr("ui.siege.event.parley_refused." + e.Reason),
        // Step 4, wave 4.12 (A3-09): the siege platform.
        CampaignEventKind.PlatformOrdered => string.Format(CultureInfo.InvariantCulture, Tr("ui.platform.event.ordered"), Tr("unit." + e.Reason + ".name")),
        CampaignEventKind.PlatformBuilt => string.Format(CultureInfo.InvariantCulture, Tr("ui.platform.event.built"), Tr("unit." + e.Reason + ".name")),
        CampaignEventKind.PlatformRuined => string.Format(CultureInfo.InvariantCulture, Tr("ui.platform.event.ruined"), Tr("unit." + e.Reason + ".name")),
        CampaignEventKind.TowerBridge => string.Format(CultureInfo.InvariantCulture, Tr("ui.platform.event.bridge"), e.Ticks),
        // Step 4, wave 4.14 (A3-33): the chief's hall.
        CampaignEventKind.ChiefRallied => string.Format(CultureInfo.InvariantCulture, Tr("ui.chief_hall.event.rallied"), e.Ticks),
        CampaignEventKind.ChiefFleeing => Tr("ui.chief_hall.event.fleeing"),
        CampaignEventKind.ChiefEscaped => Tr("ui.chief_hall.event.escaped"),
        CampaignEventKind.ChiefFell => Tr("ui.chief_hall.event.fell"),
        CampaignEventKind.ChiefYielded => Tr("ui.chief_hall.event.yielded"),
        CampaignEventKind.ChiefDuel => string.Format(CultureInfo.InvariantCulture, Tr("ui.chief_hall.event.duel_" + e.Reason), e.Ticks / 10),
        // Step 4, wave 4.15 (A3-04): a stage of the campaign met.
        CampaignEventKind.StageMet => string.Format(CultureInfo.InvariantCulture, Tr("ui.stage.event.met"), Tr("ui.stage." + e.Reason), e.Ticks),
        _ => null,
    };
}
