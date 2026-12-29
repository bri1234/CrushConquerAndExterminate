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

namespace GameApp.Application;

/// <summary>
/// Decides which failures the running application may absorb.
/// </summary>
/// <remarks>
/// The rule is deliberately inverted against the usual habit of listing recoverable exception
/// types: a player loses the running match for every failure the application does not absorb,
/// so everything is recoverable except the few conditions under which continuing would be
/// dishonest. The process state after those is undefined, and pretending otherwise would
/// produce a game that keeps drawing frames over broken memory.
/// </remarks>
internal static class RuntimeFailurePolicy
{
    /// <summary>
    /// Gets whether process termination remains the only correct answer to a failure.
    /// </summary>
    /// <param name="exception">The exception to classify.</param>
    /// <returns>Whether the application must not attempt in-process recovery.</returns>
    internal static bool IsFatal(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception is AccessViolationException or AppDomainUnloadedException or
            BadImageFormatException or CannotUnloadAppDomainException or OutOfMemoryException or
            StackOverflowException;
    }

    /// <summary>
    /// Gets whether a failure may be absorbed by the running application.
    /// </summary>
    /// <param name="exception">The exception to classify.</param>
    /// <returns>Whether recovery may be attempted.</returns>
    internal static bool IsRecoverable(Exception exception) => !IsFatal(exception);

    /// <summary>
    /// Builds the concise single-line failure description shown to the player.
    /// </summary>
    /// <param name="exception">The exception that interrupted an operation.</param>
    /// <returns>The exception type and message.</returns>
    internal static string Describe(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return $"{exception.GetType().Name}: {exception.Message}";
    }
}
