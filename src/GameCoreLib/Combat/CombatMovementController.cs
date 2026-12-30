/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using GameCoreLib.Actions;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Navigation;

namespace GameCoreLib.Combat;

/// <summary>
/// Converts attack readiness into deterministic movement before the movement tick runs.
/// </summary>
internal sealed class CombatMovementController
{
    private readonly GameMap _map;
    private readonly AttackEvaluator _evaluator;
    private readonly MultiplayerMatchState? _match;
    private readonly FogOfWarState? _fogOfWar;
    private CombatApproachDestinationResolver? _approachDestinations;

    /// <summary>
    /// Creates a combat movement controller for one map state.
    /// </summary>
    /// <param name="map">The map whose ordered attackers are prepared.</param>
    /// <param name="match">The optional current team relationships.</param>
    /// <param name="fogOfWar">The optional current visibility state.</param>
    internal CombatMovementController(
        GameMap map,
        MultiplayerMatchState? match = null,
        FogOfWarState? fogOfWar = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
        _match = match;
        _fogOfWar = fogOfWar;
        _evaluator = new AttackEvaluator(new LineOfSight(map), match);
    }

    /// <summary>
    /// Refreshes the destination of every explicit attack order.
    /// </summary>
    internal void PrepareTick()
    {
        var reservedApproachCells = new HashSet<Point>();
        foreach (MobileEntity attacker in _map.Entities
            .OfType<MobileEntity>()
            .Where(unit =>
                !unit.IsDestroyed &&
                !unit.IsLoaded &&
                unit.PendingActionKind == UnitActionKind.Attack)
            .OrderBy(unit => unit.Id)
            .ToArray())
        {
            PrepareAttacker(attacker, reservedApproachCells);
        }
    }

    /// <summary>
    /// Prepares one ordered attacker for movement or firing.
    /// </summary>
    /// <param name="attacker">The unit whose attack order is updated.</param>
    /// <param name="reservedApproachCells">Firing cells already assigned this tick.</param>
    private void PrepareAttacker(
        MobileEntity attacker,
        HashSet<Point> reservedApproachCells)
    {
        if (!TryResolveOrderedTarget(attacker, out AttackTarget target) ||
            !CombatArmamentResolver.TryGetArmaments(
                attacker,
                out CombatDefinition? definition,
                out IReadOnlyList<WeaponDefinition>? weapons))
        {
            attacker.EndAttack();
            return;
        }

        AttackReadiness[] readiness = weapons
            .Select(weapon => _evaluator.EvaluateOrderedAttack(
                attacker,
                definition,
                weapon,
                target))
            .ToArray();
        if (attacker is Aircraft aircraft &&
            readiness.Any(result => result is not (AttackReadiness.InvalidTarget or AttackReadiness.WrongDomain)))
        {
            PrepareFlyby(aircraft, target.Position);
            return;
        }

        // Like the firing in CombatSystem, a blocker only takes the shot of a weapon that has the
        // target in range; a building somewhere on the line to a distant target must not hold
        // the attacker in place.
        if (readiness.Contains(AttackReadiness.Ready) ||
            weapons.Where((_, index) => readiness[index] == AttackReadiness.BlockedLineOfSight).Any(weapon =>
                _evaluator.TryRedirectToBlocker(attacker, weapon, target, out _)))
        {
            attacker.HoldPositionForAction();
            if (target.Entity is StructureEntity)
            {
                CombatApproachDestinationResolver.Reserve(
                    attacker,
                    attacker.Position,
                    reservedApproachCells);
            }

            return;
        }

        if (readiness.Contains(AttackReadiness.TooFar) ||
            readiness.Contains(AttackReadiness.BlockedLineOfSight))
        {
            if (target.Entity is StructureEntity structure &&
                TryPrepareStructureApproach(
                    attacker,
                    definition,
                    weapons,
                    structure,
                    reservedApproachCells))
            {
                return;
            }

            attacker.UpdateActionDestination(target.Position);
            return;
        }

        if (readiness.Contains(AttackReadiness.TooClose))
        {
            attacker.UpdateActionDestination(CreateRetreatPosition(attacker, target, definition));
            return;
        }

        attacker.EndAttack();
    }

    /// <summary>Fly through the target, extend the run, then turn back for another pass.</summary>
    private void PrepareFlyby(Aircraft aircraft, FixedVector2 target)
    {
        const int runLength = 160;
        int range = CombatGeometry.DistanceInPixels(aircraft.Position, target);
        int remaining = CombatGeometry.DistanceInPixels(aircraft.Position, aircraft.Destination);
        if (aircraft.Sortie is { Released: > 0 } sortie && range >= 110)
        {
            sortie.FinishPass(aircraft);
            if (sortie.Returning)
            {
                return;
            }
        }

        // A waypoint beyond the target records an ongoing outbound leg across ticks and saves.
        if (range < runLength && remaining > 18 &&
            CombatGeometry.DistanceInPixels(aircraft.Destination, target) >= runLength - 16)
        {
            return;
        }

        if (range > 32)
        {
            aircraft.UpdateActionDestination(target);
            return;
        }

        int margin = _map.HasHiddenBorder ? GameMap.HiddenBorderTiles : 0;
        int tile = MapTile.WidthInPixels;
        for (int turn = 0; turn < 256; turn += 64)
        {
            byte angle = unchecked((byte)(aircraft.BodyAngle + turn));
            (long dx, long dy) = KkndDirectionAngle.ScaleToStep(angle, runLength * Fixed64.OneRaw);
            var waypoint = FixedVector2.FromRaw(
                target.X.RawValue + dx, target.Y.RawValue + dy);
            int x = CombatGeometry.ToPixels(waypoint.X);
            int y = CombatGeometry.ToPixels(waypoint.Y);
            if (x >= margin * tile && y >= margin * tile &&
                x <= _map.WidthInPixels - (margin + 1) * tile &&
                y <= _map.HeightInPixels - (margin + 1) * tile)
            {
                aircraft.UpdateActionDestination(waypoint);
                return;
            }
        }

        aircraft.UpdateActionDestination(target);
    }

    /// <summary>
    /// Resolves what one ordered attacker is aimed at.
    /// </summary>
    /// <param name="attacker">The unit carrying the attack order.</param>
    /// <param name="target">Receives the resolved target.</param>
    /// <returns>Whether the order still has something to aim at.</returns>
    /// <remarks>
    /// An order on a piece of ground never loses its target, so it survives anything that
    /// happens on the map until the player replaces it.
    /// </remarks>
    private bool TryResolveOrderedTarget(MobileEntity attacker, out AttackTarget target)
    {
        if (attacker.AttackGroundPosition is FixedVector2 groundPosition)
        {
            target = AttackTarget.OnGround(groundPosition);
            return true;
        }

        if (attacker.TargetEntityId is Guid targetId &&
            _map.TryGetEntity(targetId, out GameEntity? entity) &&
            IsVisibleTo(attacker, entity))
        {
            target = AttackTarget.FromEntity(entity);
            return true;
        }

        target = default;
        return false;
    }

    /// <summary>
    /// Determines whether one ordered attacker may still track an entity target.
    /// </summary>
    /// <param name="attacker">The observing attacker.</param>
    /// <param name="target">The prospective target.</param>
    /// <returns>Whether fog of war permits tracking the target.</returns>
    private bool IsVisibleTo(GameEntity attacker, GameEntity target) =>
        _fogOfWar is null ||
        _match is null ||
        _fogOfWar.IsEntityVisible(attacker.OwnerId, target, _match);

    /// <summary>
    /// Retains or selects a passable firing position around one stationary target.
    /// </summary>
    /// <param name="attacker">The unit approaching the structure.</param>
    /// <param name="definition">The attacker's combat definition.</param>
    /// <param name="weapons">The attacker's usable weapons.</param>
    /// <param name="target">The stationary target.</param>
    /// <param name="reservedCells">Firing cells already assigned this tick.</param>
    /// <returns>Whether a firing position was retained or selected.</returns>
    private bool TryPrepareStructureApproach(
        MobileEntity attacker,
        CombatDefinition definition,
        IReadOnlyList<WeaponDefinition> weapons,
        StructureEntity target,
        HashSet<Point> reservedCells)
    {
        _approachDestinations ??= new CombatApproachDestinationResolver(
            _map,
            _evaluator,
            _match);
        if (_approachDestinations.IsValid(
                attacker,
                definition,
                weapons,
                target,
                attacker.Destination,
                reservedCells))
        {
            CombatApproachDestinationResolver.Reserve(
                attacker,
                attacker.Destination,
                reservedCells);
            return true;
        }

        FixedVector2? destination = _approachDestinations.Resolve(
            attacker,
            definition,
            weapons,
            target,
            reservedCells);
        if (destination is not FixedVector2 approachPosition)
        {
            return false;
        }

        attacker.UpdateActionDestination(approachPosition);
        CombatApproachDestinationResolver.Reserve(attacker, approachPosition, reservedCells);
        return true;
    }

    /// <summary>
    /// Creates a bounded point that moves an attacker outside its weapon dead zone.
    /// </summary>
    /// <param name="attacker">The retreating attacker.</param>
    /// <param name="target">The target being too close.</param>
    /// <param name="definition">The attacker's combat definition.</param>
    /// <returns>A deterministic point away from the target.</returns>
    private FixedVector2 CreateRetreatPosition(
        MobileEntity attacker,
        AttackTarget target,
        CombatDefinition definition)
    {
        long awayX = CombatGeometry.ToWorldUnits(attacker.Position.X - target.Position.X);
        long awayY = CombatGeometry.ToWorldUnits(attacker.Position.Y - target.Position.Y);
        long length = IntegerMath.Sqrt((awayX * awayX) + (awayY * awayY));
        if (length == 0)
        {
            awayY = -CombatGeometry.WorldUnitsPerPixel;
            length = CombatGeometry.WorldUnitsPerPixel;
        }

        int currentDistance = CombatGeometry.DistanceInPixels(attacker.Position, target.Position);
        long retreatPixels = Math.Max(
            MapTile.WidthInPixels,
            definition.MinimumRangeInPixels - currentDistance + MapTile.WidthInPixels / 2);
        long retreatWorldUnits = retreatPixels * CombatGeometry.WorldUnitsPerPixel;
        int x = checked(CombatGeometry.ToPixels(attacker.Position.X) +
            (int)(awayX * retreatWorldUnits / length / CombatGeometry.WorldUnitsPerPixel));
        int y = checked(CombatGeometry.ToPixels(attacker.Position.Y) +
            (int)(awayY * retreatWorldUnits / length / CombatGeometry.WorldUnitsPerPixel));
        int marginX = Math.Min(MapTile.WidthInPixels / 2, (_map.WidthInPixels - 1) / 2);
        int marginY = Math.Min(MapTile.HeightInPixels / 2, (_map.HeightInPixels - 1) / 2);
        return FixedVector2.FromPixels(
            Math.Clamp(x, marginX, _map.WidthInPixels - 1 - marginX),
            Math.Clamp(y, marginY, _map.HeightInPixels - 1 - marginY));
    }
}
