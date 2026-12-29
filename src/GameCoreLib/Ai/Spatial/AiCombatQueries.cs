/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Navigation;
using GameCoreLib.Production;

namespace GameCoreLib.Ai;

/// <summary>Evaluates attacks and threats using legally observable entities.</summary>
internal sealed class AiCombatQueries(AiSpatialKnowledge knowledge)
{
    private PlayerThreatMap? _threat;
    private LineOfSight? _planningLineOfSight;

    /// <summary>
    /// Evaluates every usable weapon channel of an owned attacker against a currently visible
    /// entity without exposing either live entity.
    /// </summary>
    /// <param name="attackerId">The owned mobile unit or defensive structure.</param>
    /// <param name="targetId">The currently visible prospective target.</param>
    /// <returns>The channel readiness and current cooldowns.</returns>
    public AiAttackEvaluation EvaluateAttack(Guid attackerId, Guid targetId)
    {
        knowledge.DecisionScope.EnsureActive();
        DamageableEntity? attacker = FindOwnAttacker(attackerId);
        if (attacker is null)
        {
            return new AiAttackEvaluation(
                AiAttackEvaluationStatus.AttackerUnavailable,
                [],
                canIssueOrder: false);
        }

        GameEntity? target = knowledge.State.Map.TryGetEntity(targetId, out GameEntity? entity) ? entity : null;
        if (target is null ||
            !AttackEvaluator.IsAttackable(target, out _) ||
            (!knowledge.IgnoreFogOfWar && !knowledge.State.FogOfWar.IsEntityVisible(knowledge.PlayerId, target, knowledge.State.Match)))
        {
            return new AiAttackEvaluation(
                AiAttackEvaluationStatus.TargetUnavailable,
                [],
                canIssueOrder: false);
        }

        bool isAllied = knowledge.State.Match.AreAllied(knowledge.PlayerId, target.OwnerId);
        bool canIssueOrder = attacker is MobileEntity &&
            (!isAllied || target.OwnerId == knowledge.PlayerId || target is MobileEntity);
        return EvaluateAttack(attacker, AttackTarget.FromEntity(target), canIssueOrder);
    }

    /// <summary>
    /// Evaluates every usable weapon channel of an owned attacker against a ground position.
    /// </summary>
    /// <param name="attackerId">The owned mobile unit or defensive structure.</param>
    /// <param name="position">The prospective ground target in world pixels.</param>
    /// <returns>The channel readiness and current cooldowns.</returns>
    public AiAttackEvaluation EvaluateGroundAttack(Guid attackerId, FixedVector2 position)
    {
        knowledge.DecisionScope.EnsureActive();
        if (position.X < Fixed64.Zero ||
            position.Y < Fixed64.Zero ||
            position.X >= Fixed64.FromInt32(knowledge.State.Map.WidthInPixels) ||
            position.Y >= Fixed64.FromInt32(knowledge.State.Map.HeightInPixels))
        {
            return new AiAttackEvaluation(
                AiAttackEvaluationStatus.PositionOutsideMap,
                [],
                canIssueOrder: false);
        }

        DamageableEntity? attacker = FindOwnAttacker(attackerId);
        if (attacker is null)
        {
            return new AiAttackEvaluation(
                AiAttackEvaluationStatus.AttackerUnavailable,
                [],
                canIssueOrder: false);
        }

        return EvaluateAttack(
            attacker,
            AttackTarget.OnGround(position),
            canIssueOrder: attacker is MobileEntity);
    }

    /// <summary>Checks range and line of fire from a prospective tower position to a ground access route.</summary>
    /// <remarks>Unknown firing lines are rejected unless this query explicitly permits full-map placement analysis.</remarks>
    /// <param name="definitionId">The catalog tower definition to place.</param>
    /// <param name="position">The proposed tower anchor in world pixels.</param>
    /// <param name="target">The ground position the tower must cover.</param>
    /// <returns>Whether a ground-capable weapon can reach the position under the actual combat rules.</returns>
    public bool CanTowerCoverGround(int definitionId, FixedVector2 position, FixedVector2 target)
    {
        knowledge.DecisionScope.EnsureActive();
        if (!BuildingDefinitionCatalog.TryGet(definitionId, out var building) || building.Family != BuildingFamily.Tower ||
            !CombatDefinitionCatalog.TryGet(definitionId, out var combat))
        {
            return false;
        }

        return CanCoverGround(combat, position, target);
    }

    /// <summary>Checks whether a unit loadout can fire from a prospective position to ground.</summary>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="prototypeConfigurationWord">The mounted prototype configuration, or zero.</param>
    /// <param name="position">The proposed unit anchor in world pixels.</param>
    /// <param name="target">The ground position to cover.</param>
    /// <returns>Whether range and line of fire allow a ground attack.</returns>
    public bool CanUnitCoverGround(int definitionId, int prototypeConfigurationWord,
        FixedVector2 position, FixedVector2 target)
    {
        knowledge.DecisionScope.EnsureActive();
        return UnitDefinitionCatalog.TryGet(definitionId, out _) &&
            CombatLoadoutResolver.TryResolve(definitionId, prototypeConfigurationWord, out CombatDefinition? combat) &&
            CanCoverGround(combat, position, target);
    }

    /// <summary>Applies the common prospective range and line-of-fire rules.</summary>
    private bool CanCoverGround(CombatDefinition combat, FixedVector2 position, FixedVector2 target)
    {
        // The range is the cheapest test and rejects most pairs, so it comes before the firing line.
        int distance = CombatGeometry.DistanceInPixels(position, target);
        if (!combat.HasUsableRange || distance < combat.MinimumRangeInPixels ||
            distance > combat.MaximumRangeInPixels || !IsFiringLineKnown(position, target, isObservedEntity: false))
        {
            return false;
        }

        _planningLineOfSight ??= new LineOfSight(knowledge.State.Map);
        return combat.WeaponIds.Select(WeaponCatalog.Get).Any(weapon => !weapon.Flags.HasFlag(WeaponFlags.AirTargetsOnly) &&
            (knowledge.State.CombatBalance.GetBaseDamage(weapon.WeaponId, DamageClass.Infantry) > 0 ||
                knowledge.State.CombatBalance.GetBaseDamage(weapon.WeaponId, DamageClass.Vehicle) > 0) &&
            _planningLineOfSight.IsClear(position, target, weapon.Flags));
    }

    /// <summary>Evaluates the attack channels shared by entity and ground queries.</summary>
    /// <param name="attacker">The owned live attacker used only inside the query boundary.</param>
    /// <param name="target">The resolved target.</param>
    /// <param name="canIssueOrder">Whether an explicit command is legal for this pair.</param>
    /// <returns>The immutable channel evaluation.</returns>
    private AiAttackEvaluation EvaluateAttack(
        DamageableEntity attacker,
        AttackTarget target,
        bool canIssueOrder)
    {
        if (!CombatArmamentResolver.TryGetArmaments(
                attacker,
                out CombatDefinition? definition,
                out IReadOnlyList<WeaponDefinition>? weapons))
        {
            return new AiAttackEvaluation(
                AiAttackEvaluationStatus.AttackerUnarmed,
                [],
                canIssueOrder: false);
        }

        if (!IsFiringLineKnown(attacker.Position, target.Position, target.HasEntity))
        {
            return new AiAttackEvaluation(
                AiAttackEvaluationStatus.LineOfSightUnknown,
                [],
                canIssueOrder);
        }

        var evaluator = new AttackEvaluator(new LineOfSight(knowledge.State.Map), knowledge.State.Match);
        AiAttackChannelEvaluation[] channels = weapons
            .Select((weapon, channelIndex) => new AiAttackChannelEvaluation(
                channelIndex,
                weapon.WeaponId,
                canIssueOrder
                    ? evaluator.EvaluateOrderedAttack(attacker, definition, weapon, target)
                    : evaluator.Evaluate(attacker, definition, weapon, target),
                channelIndex == 0
                    ? attacker.AttackCooldownTicks
                    : attacker.SecondaryAttackCooldownTicks))
            .ToArray();
        return new AiAttackEvaluation(
            AiAttackEvaluationStatus.Available,
            channels,
            canIssueOrder);
    }

    /// <summary>
    /// Determines whether the line-of-sight rule can be evaluated without reading unseen tiles.
    /// </summary>
    /// <param name="from">The owned attacker's position.</param>
    /// <param name="to">The target position.</param>
    /// <param name="isObservedEntity">
    /// Whether current entity visibility already establishes that the target itself is known.
    /// </param>
    /// <returns>Whether every otherwise relevant tile is currently visible.</returns>
    private bool IsFiringLineKnown(
        FixedVector2 from,
        FixedVector2 to,
        bool isObservedEntity)
    {
        Point start = CombatGeometry.ToTile(from);
        Point end = CombatGeometry.ToTile(to);
        if (!knowledge.MapView.IsInside(start.X, start.Y) || !knowledge.MapView.IsInside(end.X, end.Y))
        {
            return false;
        }

        if (!isObservedEntity &&
            !knowledge.IsTileObservable(end.X, end.Y))
        {
            return false;
        }

        return LineOfSight.TraceTiles(start, end).All(tile =>
            knowledge.IsTileObservable(tile.X, tile.Y));
    }

    /// <summary>
    /// Gets how many legally known enemy weapons currently cover one tile.
    /// </summary>
    /// <remarks>
    /// The map is built on first use from the enemies the observing player currently sees, so a
    /// hidden attacker raises no threat and a bot never pays for a map it does not read.
    /// </remarks>
    /// <param name="tile">The tile to inspect.</param>
    /// <returns>The number of visible enemy attackers whose range covers the tile.</returns>
    public int GetKnownThreat(Point tile)
    {
        knowledge.DecisionScope.EnsureActive();
        if (!knowledge.MapView.IsInside(tile.X, tile.Y))
        {
            throw new ArgumentOutOfRangeException(
                nameof(tile),
                $"Tile ({tile.X}, {tile.Y}) lies outside the map.");
        }

        _threat ??= new PlayerThreatMap(
            knowledge.State.Map,
            knowledge.PlayerId,
            knowledge.State.Match,
            knowledge.CreateVisibleEnemyIds());
        return _threat.GetThreat(tile);
    }

    /// <summary>Finds an own, living attacker that is not loaded into a transport.</summary>
    /// <param name="attackerId">The identifier of the unit or defensive structure.</param>
    /// <returns>The attacker, or null when no such entity exists.</returns>
    private DamageableEntity? FindOwnAttacker(Guid attackerId) =>
        knowledge.State.Map.TryGetEntity(attackerId, out GameEntity? entity) &&
        entity is DamageableEntity attacker &&
        attacker.OwnerId == knowledge.PlayerId &&
        !attacker.IsDestroyed &&
        attacker is not MobileEntity { IsLoaded: true }
            ? attacker
            : null;
}
