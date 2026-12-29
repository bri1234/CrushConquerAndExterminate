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

namespace GameApp.Networking;

/// <summary>
/// Reports a simulation failure that survived every automatic recovery attempt.
/// </summary>
/// <remarks>
/// This exception separates a broken simulation from a broken connection. Both used to arrive
/// as <see cref="InvalidOperationException"/> or <see cref="InvalidDataException"/> and were
/// answered by ending the session, which told a player whose game had a rules bug that their
/// network was at fault.
/// </remarks>
internal sealed class MatchSimulationException : Exception
{
    /// <summary>
    /// Creates a simulation failure with a message and its original cause.
    /// </summary>
    /// <param name="message">The description of the unrecovered failure.</param>
    /// <param name="innerException">The failure that interrupted the simulation.</param>
    internal MatchSimulationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// Creates a simulation failure with a message.
    /// </summary>
    /// <param name="message">The description of the unrecovered failure.</param>
    internal MatchSimulationException(string message)
        : base(message)
    {
    }
}
