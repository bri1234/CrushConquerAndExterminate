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

using GameAssetFormatsLib.SounFormat;
using GameCoreLib.Combat;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;

namespace GameApp.Audio;

/// <summary>
/// Lazily creates and plays MonoGame sound effects from the project recordings.
/// </summary>
internal sealed class SoundEffectPlayer : IDisposable
{
    private static readonly HashSet<int> WeaponSoundIds = WeaponCatalog.All
        .SelectMany(weapon => new[] { weapon.LaunchSoundId, weapon.ImpactSoundId })
        .Where(id => id >= 0)
        .ToHashSet();

    private readonly ILogger<SoundEffectPlayer> _logger;
    private readonly Dictionary<SounFile, SoundEffect> _effects = [];
    private GameSoundArchive? _archive;
    private GameSpriteFaction _faction = GameSpriteFaction.Remnants;
    private float _volume = 1f;
    private bool _isPlaybackUnavailable;
    private bool _isDisposed;

    /// <summary>
    /// Creates an empty player that can receive a runtime sound archive later.
    /// </summary>
    /// <param name="logger">The logger used for optional-audio diagnostics.</param>
    internal SoundEffectPlayer(ILogger<SoundEffectPlayer> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
    }

    /// <summary>
    /// Replaces the source archive and releases effects created from the previous archive.
    /// </summary>
    /// <param name="archive">The newly loaded archive, or null when no game assets are loaded.</param>
    internal void SetArchive(GameSoundArchive? archive)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        DisposeEffects();
        _archive = archive;
        _isPlaybackUnavailable = false;
    }

    /// <summary>
    /// Selects the local faction for subsequent playback.
    /// </summary>
    /// <param name="faction">The local player's playable faction.</param>
    internal void SetFaction(GameSpriteFaction faction)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        if (faction is not GameSpriteFaction.Remnants and
            not GameSpriteFaction.Ashborn and
            not GameSpriteFaction.Mechanoids)
        {
            throw new ArgumentOutOfRangeException(nameof(faction));
        }

        if (_faction == faction)
        {
            return;
        }

        DisposeEffects();
        _faction = faction;
    }

    /// <summary>
    /// Sets the effect volume in percent for future playback.
    /// </summary>
    /// <param name="volumePercent">The volume between zero and one hundred percent.</param>
    internal void SetVolume(int volumePercent)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        _volume = Math.Clamp(
            volumePercent,
            Application.GameSettings.MinimumSoundEffectsVolumePercent,
            Application.GameSettings.MaximumSoundEffectsVolumePercent) / 100f;
    }

    /// <summary>
    /// Plays one non-positional sound from its direct SOUN slot.
    /// </summary>
    /// <param name="soundId">The direct SOUN slot identifier.</param>
    internal void PlayGlobal(int soundId) => Play(soundId, new GameSoundMix(1f, 0f));

    /// <summary>
    /// Plays one sound with camera-relative attenuation and stereo pan.
    /// </summary>
    /// <param name="soundId">The direct SOUN slot identifier.</param>
    /// <param name="worldPosition">The sound position in world pixels.</param>
    /// <param name="visibleWorldArea">The world area currently visible to the local player.</param>
    internal void PlayAt(
        int soundId,
        FixedVector2 worldPosition,
        Rectangle visibleWorldArea) =>
        Play(soundId, GameSoundSpatializer.Calculate(worldPosition, visibleWorldArea));

    /// <summary>
    /// Releases every lazily created platform audio buffer.
    /// </summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        DisposeEffects();
        _archive = null;
        _isDisposed = true;
    }

    /// <summary>
    /// Plays one loaded effect with the requested local mix.
    /// </summary>
    /// <param name="soundId">The direct SOUN slot identifier.</param>
    /// <param name="mix">The normalized local mix.</param>
    private void Play(int soundId, GameSoundMix mix)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        if (_archive is null || _isPlaybackUnavailable || _volume <= 0f || mix.Volume <= 0f)
        {
            return;
        }

        if (!_archive.TryGetSound(_faction, soundId, GameText.Language, out SounFile? sound))
        {
            _logger.LogDebug(
                "No recording available for {Faction} sound {SoundId}",
                _faction,
                soundId);
            return;
        }

        try
        {
            SoundEffect effect = GetOrCreateEffect(soundId, _archive.NextTake(sound));
            if (!effect.Play(_volume * mix.Volume, GetPlaybackPitch(soundId), mix.Pan))
            {
                _logger.LogDebug(
                    "Sound effect {SoundId} could not acquire a playback instance",
                    soundId);
            }
        }
        catch (InstancePlayLimitException exception)
        {
            // The platform ran out of voices for this moment. A busy battle reaches that limit
            // and leaves it again within a frame, so the correct price is this one sound.
            // Disabling playback here would turn a momentary shortage into a silent match.
            _logger.LogDebug(
                exception,
                "No playback instance was free for SOUN ID {SoundId}",
                soundId);
        }
        catch (Exception exception) when (IsRecoverableAudioException(exception))
        {
            _isPlaybackUnavailable = true;
            _logger.LogWarning(
                exception,
                "Sound-effect playback was disabled while playing SOUN ID {SoundId}",
                soundId);
        }
    }

    /// <summary>Varies combat playback speed by up to three percent in MonoGame octave units.</summary>
    internal static float GetPlaybackPitch(int soundId)
    {
        if (WeaponSoundIds.Contains(soundId))
        {
            return MathF.Log2(0.97f + 0.06f * Random.Shared.NextSingle());
        }

        return 0f;
    }

    /// <summary>
    /// Caches by recording so each language and take keeps its own audio buffer.
    /// </summary>
    /// <param name="soundId">The direct SOUN slot identifier.</param>
    /// <param name="sound">The selected recording.</param>
    /// <returns>The platform sound effect.</returns>
    private SoundEffect GetOrCreateEffect(int soundId, SounFile sound)
    {
        if (_effects.TryGetValue(sound, out SoundEffect? effect))
        {
            return effect;
        }

        using var stream = new MemoryStream(sound.WaveData.ToArray(), writable: false);
        effect = SoundEffect.FromStream(stream);
        effect.Name = $"{_faction} SOUN {soundId}";
        _effects.Add(sound, effect);
        return effect;
    }

    /// <summary>
    /// Releases all effects created for the current faction.
    /// </summary>
    private void DisposeEffects()
    {
        foreach (SoundEffect effect in _effects.Values)
        {
            effect.Dispose();
        }

        _effects.Clear();
    }

    /// <summary>
    /// Determines whether an audio failure can be handled by disabling optional effects.
    /// </summary>
    /// <param name="exception">The raised audio exception.</param>
    /// <returns>Whether playback can safely remain disabled.</returns>
    /// <remarks>
    /// These describe an environment that will not play sound at all: no device, an unusable
    /// buffer, a package the platform rejects. Switching effects off is the right answer to
    /// each of them, and the wrong answer to a temporary shortage of playback instances, which
    /// is why <see cref="InstancePlayLimitException"/> is caught before this filter is reached.
    /// </remarks>
    private static bool IsRecoverableAudioException(Exception exception) =>
        exception is ArgumentException or IOException or InvalidOperationException or
            NotSupportedException or NoAudioHardwareException;
}
