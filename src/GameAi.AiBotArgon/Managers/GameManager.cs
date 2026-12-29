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

using GameCoreLib.Ai;

namespace GameAi.AiBotArgon.Managers;

/// <summary>
/// The contract every Argon manager shares: read the decision context, act once per decision.
/// </summary>
/// <remarks>
/// Each manager owns a disjoint part of the player: a set of units, a set of structures, or a
/// decision nobody else makes. That separation is what keeps two managers from competing for the
/// same unit or the same money, and it is the reason Argon needs far less reservation machinery
/// than a design in which several policies bid for one budget. During the opening, no other manager
/// commands a unit assigned to the opening's deployment work.
/// <para>
/// A manager holds no reference to the world or to the knowledge shared with its peers. Both
/// arrive in the <see cref="DecisionContext"/> and are gone when the decision returns, so a
/// manager can only retain state it owns itself. Validating the context here means no manager
/// can forget to.
/// </para>
/// </remarks>
public abstract class GameManager
{
    /// <summary>Gets the manager's name for diagnostics and logging.</summary>
    public string Name => GetType().Name;

    /// <summary>Prepares this manager once before the first decision, after the world model has been updated.</summary>
    /// <param name="context">The borrowed world access and knowledge of the preparation.</param>
    public void Prepare(PreparationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        OnPrepare(context);
    }

    /// <summary>Runs this manager for one decision after the world model has been updated.</summary>
    /// <param name="context">The borrowed world access and knowledge of this decision.</param>
    public void Decide(DecisionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        OnDecide(context);
    }

    /// <summary>Performs the manager's own preparation, with the context already validated; the default does nothing.</summary>
    /// <param name="context">The borrowed world access and knowledge of the preparation.</param>
    protected virtual void OnPrepare(PreparationContext context)
    {
    }

    /// <summary>Performs the manager's own work for one decision, with the context already validated.</summary>
    /// <param name="context">The borrowed world access and knowledge of this decision.</param>
    protected abstract void OnDecide(DecisionContext context);

    /// <summary>
    /// Describes the published state of this manager for diagnostics; the default describes nothing.
    /// </summary>
    /// <remarks>An override only reads its own fields and must not change the manager.</remarks>
    /// <param name="entries">The list receiving the facts.</param>
    internal virtual void DescribeState(ICollection<AiStateEntry> entries)
    {
    }

    /// <summary>
    /// Explains one decision of this manager to the diagnostics sink, when the match is recorded.
    /// </summary>
    /// <remarks>
    /// Logging must never change a decision, so a caller passes only values it computed anyway.
    /// </remarks>
    /// <param name="world">The world view of the current decision, which carries the log.</param>
    /// <param name="decision">A short stable name of the decision.</param>
    /// <param name="reason">Why the manager decided this way.</param>
    /// <param name="subjectId">The entity or request the decision is about.</param>
    /// <param name="targetId">The entity the decision points to.</param>
    /// <param name="values">Named inputs and results of the decision.</param>
    protected void Record(AiWorldView world, string decision, string reason, Guid? subjectId = null,
        Guid? targetId = null, IReadOnlyDictionary<string, object?>? values = null) =>
        world.Decisions.Record(Name, decision, reason, subjectId, targetId, values);

    /// <summary>Creates one state fact of this manager.</summary>
    /// <param name="name">The kind of fact.</param>
    /// <param name="values">The named values of the fact.</param>
    /// <returns>The state entry.</returns>
    protected AiStateEntry State(string name, IReadOnlyDictionary<string, object?> values) => new(Name, name, values);
}
