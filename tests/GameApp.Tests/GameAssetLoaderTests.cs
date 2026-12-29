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

using System.Runtime.CompilerServices;
using GameApp.Assets;
using GameApp.Audio;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies exception-safe ownership changes of runtime game assets.
/// </summary>
public sealed class GameAssetLoaderTests
{
    /// <summary>
    /// Converts completed and total load units into a normalized menu progress value.
    /// </summary>
    [Theory]
    [InlineData(0, 10, 0f)]
    [InlineData(3, 4, 0.75f)]
    [InlineData(10, 10, 1f)]
    public void LoadProgressCalculatesFraction(
        int completedUnits,
        int totalUnits,
        float expectedFraction)
    {
        var progress = new GameAssetLoadProgress(completedUnits, totalUnits);

        Assert.Equal(expectedFraction, progress.Fraction);
    }

    /// <summary>
    /// Keeps a committed replacement and releases its predecessor when a subscriber throws.
    /// </summary>
    [Fact]
    public void SubscriberFailureKeepsReplacementAndDisposesPreviousSet()
    {
        using ILoggerFactory loggerFactory = LoggerFactory.Create(_ => { });
        using var loader = new GameAssetLoader(loggerFactory);
        GameAssetSet previous = CreateAssetSet("previous");
        GameAssetSet replacement = CreateAssetSet("replacement");
        loader.Replace(previous);
        loader.Replaced += _ => throw new InvalidOperationException("subscriber failed");

        Assert.Throws<InvalidOperationException>(() => loader.Replace(replacement));

        Assert.Same(replacement, loader.Current);
        AssertSetDisposed(previous, expected: true);
        AssertSetDisposed(replacement, expected: false);
    }

    /// <summary>
    /// Creates a GPU-independent empty asset set for ownership tests.
    /// </summary>
    /// <param name="sourceDescription">The source label assigned to the set.</param>
    /// <returns>The disposable test asset set.</returns>
    private static GameAssetSet CreateAssetSet(string sourceDescription)
    {
        var sounds = (GameSoundArchive)RuntimeHelpers.GetUninitializedObject(
            typeof(GameSoundArchive));
        return new GameAssetSet(
            sourceDescription,
            sounds,
            []);
    }

    /// <summary>
    /// Verifies the disposal state through a map operation that checks ownership first.
    /// </summary>
    /// <param name="assets">The asset set being inspected.</param>
    /// <param name="expected">Whether the set is expected to be disposed.</param>
    private static void AssertSetDisposed(GameAssetSet assets, bool expected)
    {
        Exception? exception = Record.Exception(() =>
            assets.CreateMultiplayerMaps(null!));
        if (expected)
        {
            Assert.IsType<ObjectDisposedException>(exception);
        }
        else
        {
            Assert.IsType<ArgumentNullException>(exception);
        }
    }
}
