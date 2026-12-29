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

using GameAi.AiBotArgon.Managers.Units;
using GameAi.AiBotArgon.Perception;
using GameCoreLib.Ai;

namespace GameAi.AiBotArgon.Managers;

/// <summary>
/// Lends every manager the same world access and knowledge for exactly one decision.
/// </summary>
/// <remarks>
/// Passing one object instead of a growing argument list keeps the manager contract stable as
/// more is needed, and it guarantees that every manager of one decision sees the same facts.
/// Neither this context nor anything reached through <see cref="World"/> may be retained after
/// the decision returns; the <see cref="WorldModel"/> is the one part that outlives it, and it
/// belongs to the commander rather than to any single manager. Other managers are reached through
/// <see cref="Manager{T}"/> to read what they publish.
/// </remarks>
/// <param name="world">The game-provided view for this decision.</param>
/// <param name="commands">The command issuer for this decision, with its own budget.</param>
/// <param name="worldModel">The knowledge the commander maintains for the whole match.</param>
/// <param name="managers">The commander's managers in their fixed order.</param>
public sealed class DecisionContext(AiWorldView world, AiCommandIssuer commands, WorldModel worldModel,
    IReadOnlyList<GameManager> managers)
{
    /// <summary>Gets the game-provided view for this decision.</summary>
    public AiWorldView World { get; } = world;

    /// <summary>Gets the command issuer for this decision, with its own budget.</summary>
    public AiCommandIssuer Commands { get; } = commands;

    /// <summary>Gets the knowledge the commander maintains for the whole match.</summary>
    public WorldModel WorldModel { get; } = worldModel;

    /// <summary>Gets the observation captured for this decision.</summary>
    /// <exception cref="InvalidOperationException">The world model has not been updated yet.</exception>
    public WorldObservation Observation => WorldModel.Current ??
        throw new InvalidOperationException("The world model must be updated before the managers run.");

    /// <summary>Gets the changes the world model detected since the previous decision.</summary>
    public IReadOnlyList<WorldEvent> Events => WorldModel.Events;

    /// <summary>Gets the most recently completed simulation tick.</summary>
    public int CurrentTick => World.CurrentTick;

    /// <summary>Gets another manager of this commander to read the data it publishes.</summary>
    /// <remarks>
    /// Managers run in the commander's fixed order, so a manager that runs later still holds the state of
    /// the previous decision. Read only published data; running another manager is the commander's task.
    /// </remarks>
    /// <typeparam name="T">The type of the manager.</typeparam>
    /// <returns>The commander's only manager of this type.</returns>
    /// <exception cref="InvalidOperationException">The commander has no manager of this type.</exception>
    public T Manager<T>()
        where T : GameManager =>
        managers.OfType<T>().SingleOrDefault() ??
        throw new InvalidOperationException($"The commander has no {typeof(T).Name}.");

    /// <summary>Checks whether a manager other than the asking one owns a unit.</summary>
    /// <param name="manager">The manager that wants to claim the unit.</param>
    /// <param name="unitId">The unit.</param>
    /// <returns>True when another manager owns the unit.</returns>
    internal bool IsOwnedByAnother(GameManager manager, Guid unitId) =>
        managers.Any(other => other != manager && other is IUnitOwner owner && owner.AssignedUnitIds.Contains(unitId));
}
