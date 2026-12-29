using GameApp.BuildingInteraction;
using GameCoreLib.Actions;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.GameScreen;

/// <summary>Shows one wrench per visible building receiving repairs, even without a selection.</summary>
internal sealed class BuildingRepairOverlay
{
    private readonly HashSet<Rectangle> _targets = [];

    /// <summary>Collects technician work and adjacent, aligned repair assemblies into a shared set.</summary>
    internal IReadOnlySet<Rectangle> Collect(GameMap map, IReadOnlySet<Guid>? visibleIds)
    {
        _targets.Clear();
        foreach (GameEntity entity in map.Entities)
        {
            if (entity is StructureEntity { RepairOperations.Count: > 0 } building)
            {
                AddTarget(building);
            }
            else if (entity is MobileEntity { PendingActionKind: UnitActionKind.RepairUnit } unit &&
                     unit.TargetEntityId is Guid id && map.TryGetEntity(id, out GameEntity? target) &&
                     target is StructureEntity structure && IsWorkingOn(unit, structure))
            {
                AddTarget(structure);
            }
        }

        return _targets;

        // A technician can have work left after the building has reached full health.
        void AddTarget(StructureEntity target)
        {
            if ((visibleIds is null || visibleIds.Contains(target.Id)) &&
                BuildingRepairPolicy.CanRepair(target, target.OwnerId))
            {
                _targets.Add(EntitySelectionHitTester.GetWorldBounds(target));
            }
        }
    }

    /// <summary>Excludes cancelled orders and vehicles still driving or turning towards their target.</summary>
    private static bool IsWorkingOn(MobileEntity unit, StructureEntity target) =>
        !unit.IsDestroyed && unit.OwnerId == target.OwnerId &&
        PrototypeRepairSystem.IsRepairer(unit) && EntityFootprint.AreAdjacent(unit, target) &&
        TurretController.IsOnTarget(unit, target.Position);

    /// <summary>Draws the collected markers above any selection labels and upgrade progress.</summary>
    internal void Draw(SpriteBatch batch, GameCursorRenderer icons, Rectangle area, float userZoom,
        TimeSpan time, IReadOnlyList<EntitySelectionStatus> selected, IReadOnlySet<Rectangle> upgrades)
    {
        // Keep the icon legible at distant zooms without covering the roof at close range.
        float width = Math.Clamp(32 * userZoom, 22, 44) / userZoom;
        foreach (Rectangle bounds in _targets)
        {
            if (!area.Intersects(bounds)) continue;

            int reserved = upgrades.Contains(bounds) ? BuildingUpgradeProgressBarLayout.Height + 1 : 0;
            int top = bounds.Top - area.Top - reserved - 3;
            foreach (EntitySelectionStatus status in selected)
            {
                if (status.WorldBounds != bounds) continue;

                Rectangle bar = EntitySelectionOverlayLayout.GetHealthBarBounds(status, area, reserved);
                top = status.ProducerNumber.HasValue
                    ? EntitySelectionOverlayLayout.GetProducerNumberBounds(bar).Top
                    : bar.Top;
                break;
            }

            var center = new Vector2(bounds.Center.X - area.X, top - width * .5f - 2);
            icons.DrawRepairMarker(batch, center, width, time);
        }
    }
}
