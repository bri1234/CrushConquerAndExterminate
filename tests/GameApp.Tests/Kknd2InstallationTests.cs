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

using GameAssetConversionLib;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies discovery and validation of original KKND2 installation files.
/// </summary>
public sealed class Kknd2InstallationTests
{
    /// <summary>
    /// Resolves levels in a maps-only installation without depending on path casing.
    /// </summary>
    [Fact]
    public void MapsOnlyInstallationIsResolvedCaseInsensitively()
    {
        string directory = CreateInstallation();
        try
        {
            Kknd2Installation installation = Kknd2Installation.Resolve(directory);

            Assert.Equal(Path.GetFullPath(directory), installation.BaseDirectory);
            Assert.Equal(2, installation.MultiplayerLevelPaths.Count);
            Assert.EndsWith("MLTI_01.LPM", installation.MultiplayerLevelPaths[0]);
            Assert.EndsWith("mlti_02.lpm", installation.MultiplayerLevelPaths[1]);
            Assert.Equal(2, installation.SingleplayerLevelPaths.Count);
            Assert.EndsWith("MUTE_01.LPS", installation.SingleplayerLevelPaths[0]);
            Assert.EndsWith("surv_02.lps", installation.SingleplayerLevelPaths[1]);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Only the offline export path requires sprite files.
    /// </summary>
    [Fact]
    public void MissingSpritesAffectOnlyOfflineExports()
    {
        string directory = CreateInstallation();
        try
        {
            var installation = Kknd2Installation.Resolve(directory);

            FileNotFoundException exception = Assert.Throws<FileNotFoundException>(() =>
                Kknd2SpriteLoader.LoadIndexed(installation));

            Assert.Contains("gamesprt.lpk", exception.Message);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Rejects ambiguous source files instead of selecting one silently.
    /// </summary>
    [Fact]
    public void DuplicateRequiredFileIsRejected()
    {
        string directory = CreateInstallation();
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "gamesprt.lpk"), [1]);
            var installation = Kknd2Installation.Resolve(directory);
            string duplicateDirectory = Path.Combine(directory, "duplicate");
            Directory.CreateDirectory(duplicateDirectory);
            File.WriteAllBytes(Path.Combine(duplicateDirectory, "gamesprt.lpk"), [1]);

            InvalidDataException exception = Assert.Throws<InvalidDataException>(() =>
                Kknd2SpriteLoader.LoadIndexed(installation));

            Assert.Contains("Multiple files named 'gamesprt.lpk'", exception.Message);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Accepts an installation without optional singleplayer levels.
    /// </summary>
    [Fact]
    public void SingleplayerLevelsAreOptional()
    {
        string directory = CreateInstallation();
        try
        {
            string levelsDirectory = Path.Combine(directory, "levels");
            File.Delete(Path.Combine(levelsDirectory, "MUTE_01.LPS"));
            File.Delete(Path.Combine(levelsDirectory, "surv_02.lps"));

            Kknd2Installation installation = Kknd2Installation.Resolve(directory);

            Assert.Empty(installation.SingleplayerLevelPaths);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Creates a minimal directory tree accepted by installation discovery.
    /// </summary>
    /// <returns>The created installation root.</returns>
    private static string CreateInstallation()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "cce-kknd2-tests",
            Guid.NewGuid().ToString("N"));
        string multiplayerDirectory = Path.Combine(directory, "levels", "multi");
        Directory.CreateDirectory(multiplayerDirectory);
        File.WriteAllBytes(Path.Combine(multiplayerDirectory, "MLTI_01.LPM"), [1]);
        File.WriteAllBytes(Path.Combine(multiplayerDirectory, "mlti_02.lpm"), [1]);
        File.WriteAllBytes(Path.Combine(multiplayerDirectory, "ignored.lps"), [1]);
        File.WriteAllBytes(Path.Combine(multiplayerDirectory, "ignored.txt"), [1]);
        string levelsDirectory = Path.GetDirectoryName(multiplayerDirectory)!;
        File.WriteAllBytes(Path.Combine(levelsDirectory, "MUTE_01.LPS"), [1]);
        File.WriteAllBytes(Path.Combine(levelsDirectory, "surv_02.lps"), [1]);
        return directory;
    }
}
