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
using System.Text.Json;

namespace GameRecordingLib;

/// <summary>
/// Writes one JSON object per line, the format of the time-series, event, and AI files.
/// </summary>
internal sealed class JsonLinesWriter : IDisposable
{
    private readonly StreamWriter _writer;

    /// <summary>Creates or replaces a JSON Lines file.</summary>
    /// <param name="path">The file to write.</param>
    internal JsonLinesWriter(string path)
    {
        _writer = new StreamWriter(path, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    /// <summary>Appends one record as a single line.</summary>
    /// <typeparam name="T">
    /// The declared record type; a polymorphic base type such as <see cref="Records.RecordedEvent"/> writes
    /// its <c>type</c> discriminator.
    /// </typeparam>
    /// <param name="record">The record to serialize.</param>
    internal void Write<T>(T record)
        where T : notnull =>
        _writer.WriteLine(JsonSerializer.Serialize(record, RecordingJson.Options));

    /// <summary>Writes buffered lines to the file.</summary>
    internal void Flush() => _writer.Flush();

    /// <summary>Flushes and closes the file.</summary>
    public void Dispose() => _writer.Dispose();
}
