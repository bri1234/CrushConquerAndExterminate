using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Production;

namespace GameAi.AiBotArgon.Managers.Strategy;

/// <summary>Tracks confirmed losses of recent camp attackers separately for each opponent.</summary>
internal sealed class CounterAttackWindow
{
    private readonly Dictionary<Guid, (int Owner, int Tick)> _attackers = [];
    private readonly Dictionary<int, int> _lastLoss = [];
    private readonly Dictionary<int, int> _expires = [];

    /// <summary>Opens a short opportunity after two observed kills. Losing sight alone never counts.</summary>
    internal void Observe(int tick, IEnumerable<(Guid Id, int Owner)> attackers, IReadOnlySet<Guid> destroyed)
    {
        foreach (var attacker in attackers)
        {
            _attackers[attacker.Id] = (attacker.Owner, tick);
        }

        if (_attackers.Count == 0) return;

        int window = AttackDecision.CounterAttackWindowTicks;
        foreach (var (id, sighting) in _attackers.ToArray())
        {
            if (tick - sighting.Tick > window)
            {
                _attackers.Remove(id);
                continue;
            }

            if (!destroyed.Contains(id)) continue;

            _attackers.Remove(id);
            if (_lastLoss.TryGetValue(sighting.Owner, out int last) && tick - last <= window)
            {
                _expires[sighting.Owner] = tick + window;
            }

            _lastLoss[sighting.Owner] = tick;
        }
    }

    /// <summary>Returns the time left against the owner of the repelled attack.</summary>
    internal int Remaining(int owner, int tick) => Math.Max(0, _expires.GetValueOrDefault(owner) - tick);

    /// <summary>Requires a unit at the army's median speed to arrive before the advantage expires.</summary>
    internal bool CanReach(int owner, int tick, int distance, IReadOnlyList<AiMobileObservation> army)
    {
        int remaining = Remaining(owner, tick);
        if (remaining == 0 || army.Count == 0) return false;

        int speed = army.Select(unit => UnitDefinitionCatalog.Get(unit.DefinitionId).MovementSpeed)
            .Order().ElementAt((army.Count - 1) / 2);
        return CanArrive(distance, speed, remaining);
    }

    /// <summary>Converts movement speed to pixels per second and reserves five seconds to assemble.</summary>
    internal static bool CanArrive(int tiles, int speed, int remainingTicks) =>
        (long)tiles * CombatDefinition.PixelsPerTile * 32 * GameRules.TicksPerSecond <=
        (long)speed * 30 * (remainingTicks - 5 * GameRules.TicksPerSecond);
}
