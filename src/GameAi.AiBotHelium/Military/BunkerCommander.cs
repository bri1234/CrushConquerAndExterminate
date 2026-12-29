/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotHelium.Military;

/// <summary>Coordinates bunker visits by technicians and their escorts.</summary>
internal sealed class BunkerCommander
{
    /// <summary>The permitted distance outside the retained base rectangle.</summary>
    public const int MaximumDistanceInTiles = 30;

    /// <summary>The local enemy profile used to form an escort in balance mode.</summary>
    public const int EscortThreatRadiusInTiles = 15;

    /// <summary>Sends one free technician if repairs do not take priority and more than four reserve members exist.</summary>
    public void Dispatch(AiCommandIssuer commands, Situation situation, HeliumRoles roles, RegionGraph regions,
        HomeDefense home, SquadRoster roster, bool hasRepairTarget)
    {
        if (hasRepairTarget || commands.RemainingBudget == 0 || roster.Reserve.Count <= 4 ||
            home.Base is not BaseRectangle rectangle)
        {
            return;
        }

        int technicianMask = UnitDefinitionCatalog.Get(roles.Camp.TechnicianDefinitionId).MovementMask;
        AiTechBunkerObservation? bunker = situation.Snapshot.TechBunkers.FirstOrDefault(bunker =>
            !bunker.IsOpened && IsNearBase(bunker.Position, rectangle) &&
            (home.GetReachMask(regions.GetRegionId(bunker.Position)) & technicianMask) != 0 &&
            (home.GetReachMask(regions.GetRegionId(bunker.Position)) & roster.Reserve.AnyMovementMask) != 0);
        if (bunker is null)
        {
            return;
        }

        AiMobileObservation[] technicians = situation.OwnUnits.Where(unit =>
            unit.DefinitionId == roles.Camp.TechnicianDefinitionId && unit.ContainerEntityId is null && unit.HitPoints > 0).ToArray();
        if (technicians.Any(unit => unit.TargetEntityId == bunker.Id))
        {
            return;
        }

        AiMobileObservation? technician = technicians.FirstOrDefault(unit => unit.PendingActionKind is null);
        if (technician is null || commands.EnterTechBunker(technician.Id, bunker.Id).Status != AiCommandStatus.Accepted)
        {
            return;
        }

        CombatProfile threat = situation.GetProfileNear(bunker.Position, EscortThreatRadiusInTiles, hostile: true);
        int reachMask = home.GetReachMask(regions.GetRegionId(bunker.Position));
        Squad? escort = roster.FormEscort(threat, reachMask, situation.EnemyWeightPercent, technician.Id);
        if (escort is not null)
        {
            escort.ThreatValue = threat.DamageSum;
            FollowTechnician(escort, commands, technician);
        }
    }

    /// <summary>Updates moving escort goals and dissolves escorts when the technician or nearby enemies disappear.</summary>
    public void Lead(AiCommandIssuer commands, Situation situation, SquadRoster roster)
    {
        foreach (Squad escort in roster.EscortSquads.ToArray())
        {
            AiMobileObservation? technician = situation.OwnUnits.FirstOrDefault(unit => unit.Id == escort.ProtectedTargetId);
            if (technician is null ||
                situation.GetProfileNear(technician.Position, Math.Max(1, escort.RadiusInTiles), hostile: true).DamageSum == 0)
            {
                roster.ReturnToReserve(escort);
                continue;
            }

            Guid? enemy = FindEnemy(situation, technician.Position, Math.Max(1, escort.RadiusInTiles));
            if (enemy is Guid enemyId && IsNearTechnician(escort, technician))
            {
                escort.TargetId = enemyId;
                SquadOrders.Attack(escort, commands, escort.ThreatValue, situation.CurrentTick);
            }
            else
            {
                FollowTechnician(escort, commands, technician);
            }
        }
    }

    /// <summary>Keeps a fighting escort within its engagement radius of the moving technician.</summary>
    private static bool IsNearTechnician(Squad escort, AiMobileObservation technician)
    {
        Point tile = AiGeometry.GetTile(technician.Position);
        long dx = escort.Center.X - tile.X;
        long dy = escort.Center.Y - tile.Y;
        long radius = Math.Max(1, escort.RadiusInTiles);
        return dx * dx + dy * dy <= radius * radius;
    }

    /// <summary>Follows the technician's current position through CCE formation movement.</summary>
    private static void FollowTechnician(Squad escort, AiCommandIssuer commands, AiMobileObservation technician)
    {
        if (SquadOrders.FollowUnit(escort, commands, technician.Id, AiGeometry.GetTile(technician.Position)))
        {
            escort.State = SquadState.Escorting;
        }
    }

    /// <summary>Checks the limits for extending the base along each axis.</summary>
    private static bool IsNearBase(FixedVector2 position, BaseRectangle rectangle)
    {
        Point tile = AiGeometry.GetTile(position);
        return tile.X >= rectangle.Left - MaximumDistanceInTiles && tile.X <= rectangle.Right + MaximumDistanceInTiles &&
            tile.Y >= rectangle.Top - MaximumDistanceInTiles && tile.Y <= rectangle.Bottom + MaximumDistanceInTiles;
    }

    /// <summary>Finds the nearest armed enemy to the protected technician with a stable tie break.</summary>
    private static Guid? FindEnemy(Situation situation, FixedVector2 position, int radius)
    {
        Point center = AiGeometry.GetTile(position);
        var candidates = situation.Snapshot.MobileUnits
            .Where(unit => unit.Relationship == AiPlayerRelationship.Enemy && DefinitionTraits.IsArmed(unit))
            .Select(unit => (unit.Id, unit.Position))
            .Concat(situation.Snapshot.Structures
                .Where(structure => structure.Relationship == AiPlayerRelationship.Enemy && DefinitionTraits.IsArmed(structure.DefinitionId))
                .Select(structure => (structure.Id, structure.Position)));
        return candidates.Select(candidate => (candidate.Id, Tile: AiGeometry.GetTile(candidate.Position)))
            .Select(candidate => (candidate.Id, Distance: (long)(candidate.Tile.X - center.X) * (candidate.Tile.X - center.X) +
                (long)(candidate.Tile.Y - center.Y) * (candidate.Tile.Y - center.Y)))
            .Where(candidate => candidate.Distance <= (long)radius * radius)
            .OrderBy(candidate => candidate.Distance).ThenBy(candidate => candidate.Id)
            .Select(candidate => (Guid?)candidate.Id).FirstOrDefault();
    }
}
