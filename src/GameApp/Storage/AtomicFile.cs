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

namespace GameApp.Storage;

/// <summary>
/// Writes a file through a temporary sibling so that an interrupted write keeps the old one.
/// </summary>
/// <remarks>
/// Both files this application owns are written over one the player still needs: the save
/// rotation overwrites the oldest save, and the settings file is rewritten on every Apply. A
/// crash in the middle of either would destroy something usable and leave nothing in its place,
/// which is precisely the moment it is needed.
/// </remarks>
internal static class AtomicFile
{
    private const int BufferSize = 64 * 1024;

    /// <summary>
    /// Creates the destination directory and replaces the file in one step.
    /// </summary>
    /// <param name="path">The destination path.</param>
    /// <param name="writeContent">Writes the complete content to the temporary file.</param>
    /// <remarks>
    /// The content is produced through a callback rather than handed over as an array, so a
    /// caller that already holds its bytes passes them straight through while one that
    /// serializes writes directly into the stream.
    /// </remarks>
    internal static void Write(string path, Action<Stream> writeContent)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(writeContent);
        string directory = Path.GetDirectoryName(path)
            ?? throw new InvalidOperationException($"The path '{path}' has no parent directory.");
        Directory.CreateDirectory(directory);
        string temporaryPath = Path.Combine(
            directory,
            $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");

        try
        {
            using (var stream = new FileStream(
                       temporaryPath,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None,
                       BufferSize,
                       FileOptions.SequentialScan))
            {
                writeContent(stream);

                // The rename is only worth something once the bytes are on the device. Without
                // this, a power loss can leave the new name pointing at an empty file.
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            // Deleting a file that is not there is not an error, so the successful path costs
            // one failed system call instead of an existence check on every write.
            File.Delete(temporaryPath);
        }
    }
}
