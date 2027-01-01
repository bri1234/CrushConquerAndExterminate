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

using System.Diagnostics.CodeAnalysis;
using GameAssetFormatsLib.SounFormat;
using GameCoreLib.SpriteFiles;

namespace GameApp.Audio;

/// <summary>Holds the shared effects and localized voice recordings for one game session.</summary>
internal sealed class GameSoundArchive
{
    private readonly Dictionary<int, SounFile> _effects = [];
    private readonly Dictionary<int, SounFile> _english = [];
    private readonly Dictionary<int, SounFile> _german = [];
    private readonly Dictionary<SounFile, ShuffledPlaylist<SounFile>> _takes = [];

    /// <summary>Loads the project recordings on the background asset thread.</summary>
    internal static GameSoundArchive Load()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "sounds");
        var archive = new GameSoundArchive();
        foreach (string folder in new[] { "effects", "interface", "weapons" })
        {
            LoadFolder(Path.Combine(root, folder), archive._effects);
        }

        archive.LoadVariants(Path.Combine(root, "variants"));
        LoadFolder(Path.Combine(root, "voices", "en"), archive._english);
        LoadFolder(Path.Combine(root, "voices", "de"), archive._german);
        return archive;
    }

    /// <summary>Groups alternate combat recordings with the matching base effect.</summary>
    private void LoadVariants(string root)
    {
        var groups = new Dictionary<SounFile, List<SounFile>>();
        foreach (string folder in Directory.EnumerateDirectories(root))
        {
            var recordings = new Dictionary<int, SounFile>();
            LoadFolder(folder, recordings);
            foreach ((int id, SounFile recording) in recordings)
            {
                if (!_effects.TryGetValue(id, out SounFile? original))
                {
                    throw new InvalidDataException($"Missing base effect for variant {id} in {folder}.");
                }

                if (!groups.TryGetValue(original, out List<SounFile>? takes))
                {
                    takes = [original];
                    groups.Add(original, takes);
                }

                takes.Add(recording);
            }
        }

        foreach ((SounFile original, List<SounFile> takes) in groups)
        {
            _takes.Add(original, new ShuffledPlaylist<SounFile>(takes));
        }
    }

    /// <summary>Cycles through shuffled takes, leaving single recordings unchanged.</summary>
    internal SounFile NextTake(SounFile original) =>
        _takes.TryGetValue(original, out ShuffledPlaylist<SounFile>? takes) ? takes.Next() : original;

    /// <summary>Reads the numeric event ID from each filename and validates its PCM data.</summary>
    private static void LoadFolder(string folder, Dictionary<int, SounFile> sounds)
    {
        foreach (string path in Directory.EnumerateFiles(folder, "*.wav"))
        {
            var sound = new SounFile();
            sound.Read(File.ReadAllBytes(path));
            if (!sound.IsPcm || sound.BitsPerSample != 16 || sound.SampleFrameCount == 0 ||
                !int.TryParse(Path.GetFileNameWithoutExtension(path), out int id) ||
                !sounds.TryAdd(id, sound))
            {
                throw new InvalidDataException($"Invalid or duplicate sound asset: {path}");
            }
        }
    }

    /// <summary>Looks up an event for the local faction and filters out foreign units.</summary>
    internal bool TryGetSound(
        GameSpriteFaction faction,
        int soundId,
        GameLanguage language,
        [NotNullWhen(true)] out SounFile? sound)
    {
        // The three blocks of 41 reports are followed by ten Ashborn beast calls.
        // Death sounds, bunker responses and combat effects are shared by all factions.
        sound = null;
        if (!IsAvailable(faction, soundId))
        {
            return false;
        }

        Dictionary<int, SounFile> voices = language == GameLanguage.German ? _german : _english;
        return _effects.TryGetValue(soundId, out sound) || voices.TryGetValue(soundId, out sound);
    }

    /// <summary>Maps the simulation's sound slots to the factions that can hear them.</summary>
    private static bool IsAvailable(GameSpriteFaction faction, int id) => id switch
    {
        < 0 => false,
        < 41 => faction == GameSpriteFaction.Remnants,
        < 82 => faction == GameSpriteFaction.Ashborn,
        < 123 => faction == GameSpriteFaction.Mechanoids,
        < 133 => faction == GameSpriteFaction.Ashborn,
        _ => true,
    };
}
