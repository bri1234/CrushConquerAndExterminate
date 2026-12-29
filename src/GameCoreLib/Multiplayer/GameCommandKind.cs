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

namespace GameCoreLib.Multiplayer;

/// <summary>
/// Identifies the deterministic simulation action carried by a game command.
/// </summary>
public enum GameCommandKind : byte
{
    /// <summary>Changes one owned mobile unit's destination.</summary>
    Move,

    /// <summary>Starts unit production or direct building construction.</summary>
    StartProduct,

    /// <summary>Cancels one owned production order.</summary>
    CancelProduction,

    /// <summary>Starts one building upgrade through a research building.</summary>
    StartBuildingUpgrade,

    /// <summary>Moves a mobile oil extractor to an oil patch and deploys it.</summary>
    DeployOilExtractor,

    /// <summary>Transforms an owned mobile headquarters at its current position.</summary>
    DeployHeadquarters,

    /// <summary>Starts reverse construction for an owned operational building.</summary>
    RecycleBuilding,

    /// <summary>Stops a mobile unit at its current position or cancels a tower's manual attack.</summary>
    StopMovement,

    /// <summary>Pauses one active building upgrade while retaining its progress.</summary>
    PauseBuildingUpgrade,

    /// <summary>Directs an owned tanker to one compatible owned structure.</summary>
    AssignTankerTarget,

    /// <summary>Removes one queued copy from an owned unit production order.</summary>
    DecreaseProductQuantity,

    /// <summary>Saves one prototype design on a numbered slot of an owned vehicle factory.</summary>
    SavePrototypeDesign,

    /// <summary>Starts production of the prototype design saved on one slot.</summary>
    StartPrototypeProduct,

    /// <summary>Removes one queued copy from the order of a saved prototype design.</summary>
    DecreasePrototypeQuantity,

    /// <summary>Deploys one completed mobile unit in a debug-enabled match.</summary>
    DebugSpawnUnit,

    /// <summary>Orders one owned armed unit to attack an enemy unit or structure.</summary>
    Attack,

    /// <summary>Immediately upgrades all owned buildings in a debug-enabled match.</summary>
    DebugUpgradeAllBuildings,

    /// <summary>Sets or clears where the finished units of one owned building gather.</summary>
    SetProducerRallyPoint,

    /// <summary>Sends one owned repair unit into an owned damaged building.</summary>
    RepairBuilding,

    /// <summary>Sends one owned damaged vehicle to an owned repair bay.</summary>
    RepairVehicle,

    /// <summary>Orders one owned repair prototype to repair an owned neighbour.</summary>
    RepairUnit,

    /// <summary>Sends one owned unit into an owned transport prototype.</summary>
    EnterTransport,

    /// <summary>Puts every passenger of one owned transport prototype back on the map.</summary>
    UnloadTransport,

    /// <summary>Adds one stop to the end of the route one owned unit drives.</summary>
    AppendRouteWaypoint,

    /// <summary>Reconstructs a missing headquarters through paid production without a producer.</summary>
    RebuildHeadquarters,

    /// <summary>Releases one owned dormant level unit for normal play.</summary>
    ActivateUnit,

    /// <summary>Declares an alliance with another player, which holds once that player agrees.</summary>
    DeclareAlliance,

    /// <summary>Ends the alliance with another player, or takes back an unanswered declaration.</summary>
    EndAlliance,
}
