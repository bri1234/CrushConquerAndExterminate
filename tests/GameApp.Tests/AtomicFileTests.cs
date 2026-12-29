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

using System.Text;
using GameApp.Storage;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies the write that either replaces a file completely or leaves it untouched.
/// </summary>
public sealed class AtomicFileTests
{
    /// <summary>
    /// Creates missing directories, writes the content, and leaves no temporary file behind.
    /// </summary>
    [Fact]
    public void WriteCreatesTheFileAndLeavesNothingBesideIt()
    {
        string directory = CreateTemporaryDirectory();
        try
        {
            string path = Path.Combine(directory, "nested", "content.bin");

            AtomicFile.Write(path, stream => stream.Write("written"u8));

            Assert.Equal("written", File.ReadAllText(path));
            Assert.Equal(
                [path],
                Directory.GetFiles(Path.GetDirectoryName(path)!, "*", SearchOption.AllDirectories));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Keeps the previous file when the content cannot be produced.
    /// </summary>
    /// <remarks>
    /// This is the guarantee the whole detour over a temporary file exists for. The save
    /// rotation overwrites the oldest save and the settings file is rewritten on every Apply,
    /// so a write that fails halfway must not be able to destroy what is already there.
    /// </remarks>
    [Fact]
    public void FailedWriteKeepsThePreviousFileAndLeavesNothingBesideIt()
    {
        string directory = CreateTemporaryDirectory();
        try
        {
            string path = Path.Combine(directory, "content.bin");
            File.WriteAllText(path, "previous");

            Assert.Throws<InvalidDataException>(() => AtomicFile.Write(path, stream =>
            {
                stream.Write("half"u8);
                throw new InvalidDataException("The content could not be produced.");
            }));

            Assert.Equal("previous", File.ReadAllText(path));
            Assert.Equal([path], Directory.GetFiles(directory, "*", SearchOption.AllDirectories));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Replaces the complete previous content instead of overwriting its beginning.
    /// </summary>
    [Fact]
    public void WriteReplacesTheWholePreviousContent()
    {
        string directory = CreateTemporaryDirectory();
        try
        {
            string path = Path.Combine(directory, "content.bin");
            File.WriteAllText(path, new string('x', 4096));

            AtomicFile.Write(path, stream => stream.Write(Encoding.UTF8.GetBytes("short")));

            Assert.Equal("short", File.ReadAllText(path));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Creates a unique temporary directory for one file-system test.
    /// </summary>
    /// <returns>The created absolute directory path.</returns>
    private static string CreateTemporaryDirectory()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "cce-atomic-file-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
