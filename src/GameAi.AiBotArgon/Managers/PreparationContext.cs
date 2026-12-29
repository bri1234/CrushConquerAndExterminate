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

using GameAi.AiBotArgon.Perception;
using GameCoreLib.Ai;

namespace GameAi.AiBotArgon.Managers;

/// <summary>
/// Lends every manager the same world access and knowledge while the match is prepared.
/// </summary>
/// <remarks>
/// Preparation runs once before the first decision and may take longer than a decision, for example
/// to choose the camp site or to plan the build order. Unlike <see cref="DecisionContext"/> it carries
/// no command issuer, so no manager can try to act before the first decision. The same retention rules
/// apply: only the <see cref="WorldModel"/> outlives the call. Other managers are reached through
/// <see cref="Manager{T}"/> to read what they publish or register work for the match.
/// </remarks>
/// <param name="world">The game-provided view for the preparation.</param>
/// <param name="worldModel">The knowledge the commander maintains for the whole match.</param>
/// <param name="managers">The commander's managers in decision order.</param>
public sealed class PreparationContext(AiWorldView world, WorldModel worldModel, IReadOnlyList<GameManager> managers)
{
    /// <summary>Gets the game-provided view for the preparation.</summary>
    public AiWorldView World { get; } = world;

    /// <summary>Gets the knowledge the commander maintains for the whole match.</summary>
    public WorldModel WorldModel { get; } = worldModel;

    /// <summary>Gets the observation captured for the preparation.</summary>
    /// <exception cref="InvalidOperationException">The world model has not been updated yet.</exception>
    public WorldObservation Observation => WorldModel.Current ??
        throw new InvalidOperationException("The world model must be updated before the managers prepare.");

    /// <summary>Gets the most recently completed simulation tick, which is not zero in a resumed match.</summary>
    public int CurrentTick => World.CurrentTick;

    /// <summary>Gets another manager of this commander to read the data it publishes.</summary>
    /// <remarks>
    /// Opening prepares before strategy even though strategy runs first during decisions. Read only data
    /// that a manager has published; running another manager is the commander's task.
    /// </remarks>
    /// <typeparam name="T">The type of the manager.</typeparam>
    /// <returns>The commander's only manager of this type.</returns>
    /// <exception cref="InvalidOperationException">The commander has no manager of this type.</exception>
    public T Manager<T>()
        where T : GameManager =>
        managers.OfType<T>().SingleOrDefault() ??
        throw new InvalidOperationException($"The commander has no {typeof(T).Name}.");
}
