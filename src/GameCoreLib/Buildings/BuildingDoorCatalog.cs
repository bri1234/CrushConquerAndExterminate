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

using GameCoreLib.Numerics;

namespace GameCoreLib.Buildings;

/// <summary>
/// Provides the door every building releases something through.
/// </summary>
/// <remarks>
/// A building marks its door with an attachment point of type one, low down and inside its
/// own footprint. That is the same channel numbering the weapon muzzles use: for a building
/// the second channel is where things come out. All six unit-producing buildings carry one,
/// while walls, towers and barriers carry none.
/// </remarks>
public static class BuildingDoorCatalog
{
    private static readonly IReadOnlyDictionary<int, FixedVector2> DoorsByDefinition = Load();

    /// <summary>
    /// Tries to get the door of one building definition.
    /// </summary>
    /// <param name="definitionId">The building definition identifier.</param>
    /// <param name="door">Receives the door offset in world pixels relative to the building.</param>
    /// <returns>Whether the definition has a recovered door.</returns>
    public static bool TryGetDoor(int definitionId, out FixedVector2 door) =>
        DoorsByDefinition.TryGetValue(definitionId, out door);

    /// <summary>
    /// Gets the world position of one building's door.
    /// </summary>
    /// <param name="definitionId">The building definition identifier.</param>
    /// <param name="buildingPosition">The world position of the building.</param>
    /// <returns>The door position, or the building position when there is no door.</returns>
    public static FixedVector2 GetDoorPosition(int definitionId, FixedVector2 buildingPosition) =>
        TryGetDoor(definitionId, out FixedVector2 door)
            ? new FixedVector2(buildingPosition.X + door.X, buildingPosition.Y + door.Y)
            : buildingPosition;

    /// <summary>
    /// Loads and validates the compiled door rows.
    /// </summary>
    /// <returns>The door offsets keyed by building definition identifier.</returns>
    private static IReadOnlyDictionary<int, FixedVector2> Load()
    {
        var doorsByDefinition = new Dictionary<int, FixedVector2>();
        foreach ((int definitionId, int x, int y) in BuildingDoorData.Create())
        {
            if (!BuildingDefinitionCatalog.TryGet(definitionId, out _))
            {
                throw new InvalidDataException($"Door row {definitionId} names no known building.");
            }

            if (!doorsByDefinition.TryAdd(
                    definitionId,
                    FixedVector2.FromPixels(x, y)))
            {
                throw new InvalidDataException($"Door row {definitionId} is declared twice.");
            }
        }

        return doorsByDefinition;
    }
}
