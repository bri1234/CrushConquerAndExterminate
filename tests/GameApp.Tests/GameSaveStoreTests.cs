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

using GameApp.Saves;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies the rotation, the listing, and the durability of the save directory.
/// </summary>
public sealed class GameSaveStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "cce-save-tests-" + Guid.NewGuid().ToString("N"));

    /// <summary>Removes the temporary save directory.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    /// <summary>
    /// Verifies that automatic saves fill every free slot before overwriting one.
    /// </summary>
    [Fact]
    public void AutosavesFillEverySlotBeforeOverwriting()
    {
        var store = new GameSaveStore(_directory);

        for (int index = 0; index < GameSaveStore.AutosaveSlotCount; index++)
        {
            store.Write(CreateAutosave(index));
        }

        Assert.Equal(GameSaveStore.AutosaveSlotCount, CountSaves());
        Assert.Equal(GameSaveStore.AutosaveSlotCount, store.List().Count);
    }

    /// <summary>
    /// Verifies that the eleventh automatic save replaces the oldest one.
    /// </summary>
    [Fact]
    public void AutosaveOverwritesTheOldestSlot()
    {
        var store = new GameSaveStore(_directory);
        for (int index = 0; index < GameSaveStore.AutosaveSlotCount; index++)
        {
            store.Write(CreateAutosave(index));
        }

        store.Write(CreateAutosave(GameSaveStore.AutosaveSlotCount));

        Assert.Equal(GameSaveStore.AutosaveSlotCount, CountSaves());
        IReadOnlyList<GameSaveEntry> entries = store.List();
        Assert.DoesNotContain(entries, entry => entry.Header.Label == "Autosave 0");
        Assert.Contains(entries, entry => entry.Header.Label == "Autosave 1");
        Assert.Contains(
            entries,
            entry => entry.Header.Label == $"Autosave {GameSaveStore.AutosaveSlotCount}");
    }

    /// <summary>
    /// Verifies that the rotation never touches a save the player made.
    /// </summary>
    /// <remarks>
    /// This is the property the whole split into two naming schemes exists for. An automatic
    /// save eating the stand a player deliberately kept would be the worst possible outcome of
    /// a feature meant to protect their progress.
    /// </remarks>
    [Fact]
    public void ManualSaveSurvivesEveryRotation()
    {
        var store = new GameSaveStore(_directory);
        string manualPath = store.Write(new GameSaveDocument(
            GameSaveCodecTests.CreateHeader() with
            {
                Kind = GameSaveKind.Manual,
                Label = "Before the assault",
            },
            new byte[] { 7, 7, 7 }));

        for (int index = 0; index < GameSaveStore.AutosaveSlotCount * 2; index++)
        {
            store.Write(CreateAutosave(index));
        }

        Assert.True(File.Exists(manualPath));
        Assert.Equal(GameSaveStore.AutosaveSlotCount + 1, CountSaves());
        Assert.Contains(store.List(), entry => entry.Header.Label == "Before the assault");
    }

    /// <summary>
    /// Verifies that two manual saves in the same second do not overwrite each other.
    /// </summary>
    [Fact]
    public void ManualSavesNeverReplaceEachOther()
    {
        var store = new GameSaveStore(_directory);
        GameSaveHeader header = GameSaveCodecTests.CreateHeader() with
        {
            Kind = GameSaveKind.Manual
        };

        string first = store.Write(new GameSaveDocument(header, new byte[] { 1 }));
        string second = store.Write(new GameSaveDocument(header, new byte[] { 2 }));

        Assert.NotEqual(first, second);
        Assert.Equal(2, CountSaves());
    }

    /// <summary>
    /// Verifies that a damaged file is skipped when listing and taken first when rotating.
    /// </summary>
    [Fact]
    public void DamagedSaveIsSkippedAndReused()
    {
        var store = new GameSaveStore(_directory);
        for (int index = 0; index < GameSaveStore.AutosaveSlotCount; index++)
        {
            store.Write(CreateAutosave(index));
        }

        string damaged = Path.Combine(_directory, "autosave-05.ccsg");
        File.WriteAllBytes(damaged, [9, 9, 9, 9]);

        Assert.Equal(GameSaveStore.AutosaveSlotCount - 1, store.List().Count);

        store.Write(CreateAutosave(99));

        Assert.Equal(GameSaveStore.AutosaveSlotCount, store.List().Count);
        Assert.Contains(store.List(), entry => entry.Header.Label == "Autosave 99");
    }

    /// <summary>
    /// Verifies that a written save can be read back completely.
    /// </summary>
    [Fact]
    public void WrittenSaveIsReadBack()
    {
        var store = new GameSaveStore(_directory);
        GameSaveDocument document = GameSaveCodecTests.CreateDocument();

        GameSaveDocument restored = GameSaveStore.Read(store.Write(document));

        Assert.Equal(document.Snapshot.ToArray(), restored.Snapshot.ToArray());
        Assert.Equal(document.Header.Label, restored.Header.Label);
    }

    /// <summary>
    /// Verifies that writing leaves no temporary files behind.
    /// </summary>
    [Fact]
    public void WritingLeavesNoTemporaryFiles()
    {
        var store = new GameSaveStore(_directory);

        store.Write(CreateAutosave(0));

        Assert.Empty(Directory.EnumerateFiles(_directory, "*.tmp"));
        Assert.Empty(Directory.EnumerateFiles(_directory, ".*"));
    }

    /// <summary>
    /// Verifies that listing an absent directory reports nothing instead of failing.
    /// </summary>
    [Fact]
    public void ListingAnAbsentDirectoryIsEmpty()
    {
        Assert.Empty(new GameSaveStore(Path.Combine(_directory, "missing")).List());
    }

    /// <summary>Counts the save files in the temporary directory.</summary>
    /// <returns>The number of save files.</returns>
    private int CountSaves() => Directory.EnumerateFiles(_directory, "*.ccsg").Count();

    /// <summary>Creates one automatic save whose timestamp grows with its index.</summary>
    /// <param name="index">The position in the write order.</param>
    /// <returns>The created save.</returns>
    private static GameSaveDocument CreateAutosave(int index) => new(
        GameSaveCodecTests.CreateHeader() with
        {
            Kind = GameSaveKind.Autosave,
            Label = $"Autosave {index}",
            SavedAtUtc = new DateTimeOffset(2026, 8, 29, 0, 0, 0, TimeSpan.Zero)
                .AddMinutes(index),
        },
        new byte[] { (byte)index, 1, 2 });
}
