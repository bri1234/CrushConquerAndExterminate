using System.Text.Json;
using GameAi.AiBotNeon.Composition;
using GameAi.EconomyModel.Game;
using GameCoreLib;
using GameCoreLib.Ai;

namespace GameAi.AiBotNeon.Combat;

/// <summary>Remembers permitted recent damage and losses and detects events requiring an early neural evaluation.</summary>
public sealed class CombatSituation
{
    private Dictionary<Guid, int> _health = [];
    private HashSet<Guid> _threats = [];
    private int _tick = -1;

    /// <summary>Gets a decaying fraction of recently lost army health.</summary>
    public double RecentDamage { get; private set; }

    /// <summary>Gets decaying recent casualties, normalized to eight units.</summary>
    public double RecentLosses { get; private set; }

    /// <summary>Observes own health and newly visible threats; unavailable enemy information is never consulted.</summary>
    public bool Observe(AiWorldView world)
    {
        var current = world.OwnUnitObservations.Where(unit => ArmyCapabilities.IsCombatUnit(unit.DefinitionId))
            .Select(unit => (unit.Id, unit.HitPoints)).Concat(world.OwnStructureObservations.Select(building => (building.Id, building.HitPoints)))
            .ToDictionary(item => item.Id, item => item.HitPoints);
        var threats = world.VisibleEnemyUnitObservations.Where(enemy => world.OwnStructureObservations
            .Any(building => CombatCandidates.Distance(enemy.Position, building.Position) <= 20)).Select(enemy => enemy.Id).ToHashSet();
        double damage = 0;
        int losses = 0;
        if (_tick >= 0)
        {
            double previous = Math.Max(1, _health.Values.Sum(value => (double)value));
            foreach (var pair in _health)
            {
                if (current.TryGetValue(pair.Key, out int health)) damage += Math.Max(0, pair.Value - health) / previous;
                else { damage += pair.Value / previous; losses++; }
            }
        }
        double decay = Math.Pow(0.5, Math.Max(0, world.CurrentTick - _tick) / (10.0 * GameRules.TicksPerSecond));
        RecentDamage = Math.Clamp(RecentDamage * decay + damage, 0, 1);
        RecentLosses = Math.Clamp(RecentLosses * decay + losses / 8.0, 0, 1);
        bool changed = damage >= 0.02 || losses > 0 || threats.Except(_threats).Any();
        _health = current;
        _threats = threats;
        _tick = world.CurrentTick;
        return changed;
    }

    /// <summary>Captures the temporal inputs needed for exact resumed decisions.</summary>
    public JsonElement SaveState() => AiStateJson.Write(new State(_tick, RecentDamage, RecentLosses,
        _health.OrderBy(pair => pair.Key).ToDictionary(), _threats.Order().ToArray()));

    /// <summary>Restores permitted memory before a new observation can trigger an event.</summary>
    public void RestoreState(JsonElement state)
    {
        var saved = AiStateJson.Read<State>(state);
        if (!double.IsFinite(saved.Damage) || saved.Damage is < 0 or > 1 || !double.IsFinite(saved.Losses) || saved.Losses is < 0 or > 1 ||
            saved.Health is null || saved.Threats is null) throw new InvalidDataException("Invalid combat situation.");
        _tick = saved.Tick;
        RecentDamage = saved.Damage;
        RecentLosses = saved.Losses;
        _health = saved.Health;
        _threats = saved.Threats.ToHashSet();
    }

    /// <summary>Contains only detached own health and permitted threat identities.</summary>
    private sealed record State(int Tick, double Damage, double Losses, Dictionary<Guid, int> Health, Guid[] Threats);
}
