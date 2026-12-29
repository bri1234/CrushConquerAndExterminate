namespace GameAi.EconomyModel;

/// <summary>
/// Event-driven tankers that shuttle automatically between oil extractors and the camp's power stations.
/// </summary>
/// <remarks>
/// As in the game, an idle tanker chooses the extractor and the station with the fewest assigned
/// tankers and keeps this pair until its source is exhausted. Ties prefer the shorter trip, then the
/// lower identifier. All stations are in the camp, so a trip's travel time depends only on the source.
/// Every extractor and every station has one service dock. A tanker holds it for the rules' dock ticks,
/// which cover the final approach, backing in and leaving, followed by the transfer; only then does the
/// next tanker get in. The source's travel time is the remaining free drive. Buildings and tankers are never lost.
/// </remarks>
public sealed class ScheduledTransport
{
    private readonly EconomyDefinitions _definitions;
    private readonly EconomyOilSource[] _sources;
    private readonly long[] _oil;
    private readonly List<Tanker> _tankers = [];
    private readonly Dictionary<int, int> _loadingFree = [], _unloadingFree = [];
    private readonly PriorityQueue<Tanker, (int Tick, long Sequence)> _events = new();
    private IReadOnlyList<EconomyBuilding> _buildings = [];
    private int _tick;
    private long _sequence;

    /// <summary>Creates isolated source stock and dock state for one evaluation.</summary>
    public ScheduledTransport(EconomyDefinitions definitions, IReadOnlyList<EconomyOilSource> sources)
    {
        _definitions = definitions;
        _sources = sources.ToArray();
        _oil = _sources.Select(s => s.Oil).ToArray();
    }

    /// <summary>Next tanker event, or the largest integer when no tanker is under way.</summary>
    public int NextEventTick => _events.TryPeek(out _, out var priority) ? priority.Tick : int.MaxValue;

    /// <summary>Whether a delivery can still occur without a change of buildings or tankers.</summary>
    public bool HasPendingIncome => _events.Count > 0;

    /// <summary>Total oil left in all sources.</summary>
    public long RemainingOil => _oil.Sum();

    /// <summary>Gets the oil left in one source.</summary>
    public long Oil(int sourceId) => _oil[sourceId - 1];

    /// <summary>Counts the tankers currently assigned to one source.</summary>
    public int Tankers(int sourceId) => _tankers.Count(t => t.Source == sourceId);

    /// <summary>
    /// Takes the current operational buildings and tanker count, registers new tankers and sends idle
    /// tankers to work. The building list is read later again, so station upgrades take effect.
    /// </summary>
    public void Synchronize(int tick, IReadOnlyList<EconomyBuilding> buildings, int tankers)
    {
        _tick = tick;
        _buildings = buildings;
        while (_tankers.Count < tankers)
        {
            _tankers.Add(new());
        }

        foreach (var tanker in _tankers)
        {
            if (tanker.Source == 0)
            {
                Start(tanker, tick);
            }
        }
    }

    /// <summary>Processes all tanker events of one tick and returns the resources paid in it.</summary>
    public long AdvanceTo(int tick)
    {
        if (tick < _tick || tick > NextEventTick)
        {
            throw new InvalidOperationException("Transport events may not be skipped.");
        }

        _tick = tick;
        long income = 0;
        while (_events.TryPeek(out var t, out var priority) && priority.Tick == tick)
        {
            _events.Dequeue();
            switch (t.Phase)
            {
                case Phase.ToSource:
                    if (_oil[t.Source - 1] == 0)
                    {
                        t.Source = 0;
                        Start(t, tick);
                        break;
                    }
                    int loadingFree = _loadingFree.GetValueOrDefault(t.Source);
                    if (loadingFree > tick)
                    {
                        Schedule(t, loadingFree);
                        break;
                    }
                    t.Load = (int)Math.Min(_oil[t.Source - 1], _definitions.TankCapacity);
                    _oil[t.Source - 1] -= t.Load;
                    int loaded = _definitions.Rules.LoadingCompletionTick(checked(tick + _definitions.Rules.ExtractorDockTicks), t.Load);
                    _loadingFree[t.Source] = loaded;
                    t.Phase = Phase.ToCamp;
                    Schedule(t, checked(loaded + _sources[t.Source - 1].TravelTicks));
                    break;
                case Phase.ToCamp:
                    int unloadingFree = _unloadingFree.GetValueOrDefault(t.Station);
                    if (unloadingFree > tick)
                    {
                        Schedule(t, unloadingFree);
                        break;
                    }
                    // The station level is captured when the tanker takes the dock, not while waiting for it.
                    int level = _buildings.First(b => b.Id == t.Station).Level;
                    t.Credit = _definitions.Rules.ConvertOil(t.Load, _definitions.Upgrades[level].OilConversionFactor, 0).Resources;
                    t.Load = 0;
                    if (t.Credit == 0)
                    {
                        Start(t, tick);
                        break;
                    }
                    int unloading = checked(tick + _definitions.Rules.StationDockTicks);
                    _unloadingFree[t.Station] = _definitions.Rules.UnloadingCompletionTick(unloading, t.Credit);
                    t.Phase = Phase.Paying;
                    Schedule(t, _definitions.Rules.NextPaymentTick(unloading));
                    break;
                case Phase.Paying:
                    int paid = Math.Min(t.Credit, _definitions.Rules.ResourcesPerPayment);
                    income += paid;
                    t.Credit -= paid;
                    if (t.Credit > 0)
                    {
                        Schedule(t, _definitions.Rules.NextPaymentTick(tick));
                    }
                    else
                    {
                        Start(t, tick);
                    }

                    break;
            }
        }
        return income;
    }

    /// <summary>Sends a tanker from the camp to its source, choosing a new pair when needed, or parks it.</summary>
    private void Start(Tanker t, int tick)
    {
        if (t.Source == 0 || _oil[t.Source - 1] == 0)
        {
            t.Source = ChooseSource();
        }

        if (t.Station == 0)
        {
            t.Station = ChooseStation();
        }

        if (t.Source == 0 || t.Station == 0)
        {
            t.Source = t.Station = 0;
            return;
        }
        t.Phase = Phase.ToSource;
        Schedule(t, checked(tick + _sources[t.Source - 1].TravelTicks));
    }

    /// <summary>Picks the source with an extractor and oil that has the fewest tankers, then the shorter trip; zero if none.</summary>
    private int ChooseSource()
    {
        var counts = new int[_sources.Length];
        foreach (Tanker tanker in _tankers)
        {
            if (tanker.Source != 0)
            {
                counts[tanker.Source - 1]++;
            }
        }

        int selected = 0;
        (int Tankers, int TravelTicks, int Id) bestRank = default;
        foreach (EconomyBuilding building in _buildings)
        {
            int source = building.SourceId;
            if (source == 0 || _oil[source - 1] <= 0)
            {
                continue;
            }

            var rank = (counts[source - 1], _sources[source - 1].TravelTicks, source);
            if (selected == 0 || rank.CompareTo(bestRank) < 0)
            {
                selected = source;
                bestRank = rank;
            }
        }
        return selected;
    }

    /// <summary>Picks the station, recognized by its free tanker, that has the fewest tankers; zero if none.</summary>
    private int ChooseStation()
    {
        var counts = new Dictionary<int, int>();
        foreach (Tanker tanker in _tankers)
        {
            counts[tanker.Station] = counts.GetValueOrDefault(tanker.Station) + 1;
        }

        int selected = 0;
        (int Tankers, int Id) bestRank = default;
        foreach (EconomyBuilding building in _buildings)
        {
            if (_definitions.Products[building.DefinitionId].GrantedUnitId is null)
            {
                continue;
            }

            var rank = (counts.GetValueOrDefault(building.Id), building.Id);
            if (selected == 0 || rank.CompareTo(bestRank) < 0)
            {
                selected = building.Id;
                bestRank = rank;
            }
        }
        return selected;
    }

    /// <summary>Schedules one future phase transition in stable order.</summary>
    private void Schedule(Tanker tanker, int tick) => _events.Enqueue(tanker, (Math.Max(_tick + 1, tick), _sequence++));

    /// <summary>Trip phases of one tanker.</summary>
    private enum Phase
    {
        ToSource, ToCamp, Paying
    }

    /// <summary>Private assignment and shipment state of one tanker.</summary>
    private sealed class Tanker
    {
        public int Source, Station, Load, Credit;
        public Phase Phase;
    }
}
