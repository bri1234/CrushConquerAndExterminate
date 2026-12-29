using GameCoreLib.Multiplayer;
using GameCoreLib.Actions;
using GameAi.AiBotNeon.Combat;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Enums;
using GameCoreLib.Numerics;

namespace GameAi.AiBotNeon.Exploration;

/// <summary>Shares detached, permitted sightings between scouting, strategy and military control.</summary>
public sealed partial class EnemyKnowledge
{
    private readonly Dictionary<Guid, EnemySighting> _contacts = [];
    private int _currentTick;

    /// <summary>Gets current threat estimates; unconfirmed mobile sightings expire after 2,400 ticks.</summary>
    public IEnumerable<EnemySighting> Contacts => _contacts.Values
        .Where(contact => contact.Building || _currentTick - contact.SeenTick < 2400).OrderBy(contact => contact.Id);

    /// <summary>Gets last observed positions worth revisiting until contradicted, without asserting a unit is still there.</summary>
    public IEnumerable<EnemySighting> SearchContacts => _contacts.Values.OrderBy(contact => contact.Id);

    /// <summary>Refreshes visible sightings and removes witnessed deaths or now-empty last positions.</summary>
    public void Observe(AiWorldView world)
    {
        _currentTick = world.CurrentTick;
        var visible = world.VisibleEnemyUnitObservations.Cast<IAiObservation>()
            .Concat(world.VisibleEnemyStructureObservations).ToArray();
        var ids = visible.Select(enemy => enemy.Id).ToHashSet();
        foreach (var enemy in visible)
            _contacts[enemy.Id] = new(enemy.Id, enemy.Position, world.CurrentTick,
                enemy is AiStructureObservation, CombatStrength.Power(enemy));
        foreach (var contact in _contacts.Values.ToArray())
        {
            var tile = AiGeometry.GetTile(contact.Position);
            bool disproven = !ids.Contains(contact.Id) && world.MapView.IsInside(tile.X, tile.Y) &&
                world.MapView.GetVisibility(tile.X, tile.Y) == FogOfWarTileState.Visible;
            if (world.ObservedDestroyedEntityIds.Contains(contact.Id) || disproven)
                _contacts.Remove(contact.Id);
        }
    }
}

/// <summary>Retains no hidden entity reference; uncertainty grows with the age of the last sighting.</summary>
public sealed record EnemySighting(Guid Id, FixedVector2 Position, int SeenTick, bool Building, double Power);
