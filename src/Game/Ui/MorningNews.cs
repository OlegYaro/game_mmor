using System.Globalization;
using Core.Buildings;
using Core.Economy;
using Core.Sim;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The morning summary (step 2 wave 2.6c, UX-18): once a day, at the hour of the wanderers' morning roll (<c>economy.arrivalHour</c> of
/// the balance, 06:00), one card in the news column — the day, the residents and how many more or fewer than the morning before, the days
/// the food lasts — and in its tooltip the next wanderers or what keeps them away with the three reasons (<see cref="SettlementText.Arrival"/>).
/// It only reads Core; the one thing it keeps is the residents of the last morning. A new game or a load starts counting anew.
/// </summary>
public partial class MorningNews : Node
{
    /// <summary>Node name under the game root.</summary>
    public const string NodeName = "MorningNews";

    /// <summary>The key of the summary in <c>data/ui/news.json</c> (its level and icon) and of its words.</summary>
    public const string Key = "ui.news.morning";

    private SimulationHost? _host;
    private Simulation? _seen;
    private long _lastDay;
    private int _residents;

    /// <summary>Shows a summary: the key, the text and the tooltip (the game root sends it to the news column).</summary>
    public Action<string, string, string>? Say { get; set; }

    /// <summary>The last summary given, or empty (smoke tests).</summary>
    public string LastText { get; private set; } = string.Empty;

    /// <summary>Connects the summary to the host.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        _seen = null;
    }

    public override void _Process(double delta) => Collect();

    /// <summary>Gives the summary once the morning's hour of a new day has come (every frame; smoke tests call it after stepping).</summary>
    public void Collect()
    {
        if (_host is not { IsRunning: true } host || host.Simulation.World is not { } world)
        {
            return;
        }

        Simulation sim = host.Simulation;
        CalendarDate now = sim.Now;
        int hour = sim.Content.Economy.ArrivalHour;
        if (!ReferenceEquals(sim, _seen))
        {
            // A new game or a load: today's morning is past already, or still to come.
            _seen = sim;
            _lastDay = now.Hour >= hour ? now.Day : now.Day - 1;
            _residents = Construction.SettlementPopulation(sim);
            return;
        }

        if (now.Day <= _lastDay || now.Hour < hour)
        {
            return;
        }

        _lastDay = now.Day;
        int residents = Construction.SettlementPopulation(sim); // step 4, wave 4.5: the levy's servicemen are no residents
        string change = (residents - _residents).ToString("+0;−0;±0", CultureInfo.InvariantCulture);
        _residents = residents;
        long food = FoodSupply.DaysLeft(sim);
        LastText = food >= 0
            ? BuildingText.Format(this, Key, now.Day + 1, residents, change, food)
            : BuildingText.Format(this, Key + ".short", now.Day + 1, residents, change);
        StateLine arrival = SettlementText.Arrival(this, sim);
        Say?.Invoke(Key, LastText, arrival.Text + "\n" + arrival.Tooltip);
    }
}
