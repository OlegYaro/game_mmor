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
            if (e.Sequence > _lastCombat && e.Kind == CombatEventKind.CommandRejected && e.Name == SetRaidModeCommand.KindName)
            {
                host.ShowToast(Tr("ui.player_raid.refused." + e.Reason));
            }
        }

        _lastCombat = world.LastCombatEventSequence;
        foreach (CampaignEvent e in world.CampaignEvents)
        {
            if (e.Sequence > _lastCampaign && e.Kind == CampaignEventKind.Refused)
            {
                host.ShowToast(Tr("ui.campaign.refused." + e.Reason));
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
}
