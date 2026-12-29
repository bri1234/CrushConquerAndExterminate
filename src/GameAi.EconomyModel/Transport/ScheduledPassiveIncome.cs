namespace GameAi.EconomyModel;

/// <summary>Keeps one independent recurring payment event per operational resource building.</summary>
internal sealed class ScheduledPassiveIncome
{
    private readonly PriorityQueue<EconomyIncome, long> _payments = new();

    /// <summary>Gets the next payment boundary, including income that can restart starved production.</summary>
    public long NextEventTick => _payments.TryPeek(out _, out long tick) ? tick : long.MaxValue;

    /// <summary>Registers a building's first operational payment without sharing another building's phase.</summary>
    public void Add(EconomyIncome? income, int firstTick)
    {
        if (income is not null)
        {
            _payments.Enqueue(income, firstTick);
        }
    }

    /// <summary>Credits all due lump payments and schedules their successors.</summary>
    public long AdvanceTo(int tick)
    {
        long resources = 0;
        while (_payments.TryPeek(out var income, out long due) && due <= tick)
        {
            _payments.Dequeue();
            resources = checked(resources + income.Amount);
            _payments.Enqueue(income, checked(due + income.IntervalTicks));
        }
        return resources;
    }
}
