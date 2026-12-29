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

using GameApp.Application;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies which failures the running application is allowed to absorb.
/// </summary>
public sealed class RuntimeFailurePolicyTests
{
    /// <summary>
    /// Verifies that the failures a game can meet during play are all recoverable.
    /// </summary>
    /// <remarks>
    /// The list is deliberately not a list of expected exception types. Everything a decoder,
    /// a renderer, or a simulation rule can raise has to be recoverable, because the player
    /// otherwise pays for an unforeseen case with the running match.
    /// </remarks>
    [Theory]
    [MemberData(nameof(RecoverableExceptions))]
    public void OrdinaryFailuresAreRecoverable(Exception exception)
    {
        Assert.True(RuntimeFailurePolicy.IsRecoverable(exception));
        Assert.False(RuntimeFailurePolicy.IsFatal(exception));
    }

    /// <summary>
    /// Verifies that failures leaving undefined process state are never absorbed.
    /// </summary>
    [Theory]
    [MemberData(nameof(FatalExceptions))]
    public void UndefinedProcessStateStaysFatal(Exception exception)
    {
        Assert.True(RuntimeFailurePolicy.IsFatal(exception));
        Assert.False(RuntimeFailurePolicy.IsRecoverable(exception));
    }

    /// <summary>
    /// Verifies that a failure is described by its type and message.
    /// </summary>
    [Fact]
    public void DescribeNamesTheTypeAndTheMessage()
    {
        Assert.Equal(
            "InvalidDataException: broken tile",
            RuntimeFailurePolicy.Describe(new InvalidDataException("broken tile")));
    }

    /// <summary>Gets the failures the application has to survive.</summary>
    /// <returns>One recoverable exception per case.</returns>
    public static TheoryData<Exception> RecoverableExceptions() =>
    [
        new InvalidOperationException("state"),
        new InvalidDataException("asset"),
        new IndexOutOfRangeException("frame"),
        new KeyNotFoundException("definition"),
        new NullReferenceException("entity"),
        new OverflowException("tick"),
        new ArgumentOutOfRangeException("index"),
        new IOException("file"),
        new NotSupportedException("format"),
        new TimeoutException("peer"),
    ];

    /// <summary>Gets the failures that must still end the process.</summary>
    /// <returns>One fatal exception per case.</returns>
    public static TheoryData<Exception> FatalExceptions() =>
    [
        new OutOfMemoryException(),
        new AccessViolationException(),
        new BadImageFormatException(),
        new AppDomainUnloadedException(),
        new CannotUnloadAppDomainException(),
    ];
}
