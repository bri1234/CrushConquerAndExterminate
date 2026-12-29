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
using GameApp.Multiplayer;
using GameApp.Networking;
using GameApp.UI;
using GameAssetFormatsLib.SounFormat;
using GameCoreLib.Multiplayer;
using GameCoreLib.SpriteFiles;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;

namespace GameApp.Audio;

/// <summary>Coordinates music, interface feedback, gameplay effects, and presentation-only unit voices.</summary>
internal sealed class GameAudioController : IDisposable
{
    private readonly ILogger<BackgroundMusicPlayer> _backgroundMusicLogger;
    private readonly ILogger<SoundEffectPlayer> _soundEffectLogger;
    private BackgroundMusicPlayer? _backgroundMusic;
    private SoundEffectPlayer? _soundEffects;
    private readonly Random _unitVoiceRandom = new();

    /// <summary>Creates audio coordination without loading content or opening an audio device.</summary>
    internal GameAudioController(ILoggerFactory loggerFactory)
    {
        _backgroundMusicLogger = loggerFactory.CreateLogger<BackgroundMusicPlayer>();
        _soundEffectLogger = loggerFactory.CreateLogger<SoundEffectPlayer>();
    }

    /// <summary>Loads music independently so an optional audio failure does not prevent other content from loading.</summary>
    internal void LoadMusic(ContentManager content, int volumePercent)
    {
        _backgroundMusic = BackgroundMusicPlayer.CreateDefault(_backgroundMusicLogger, content);
        _backgroundMusic.SetVolume(volumePercent);
    }

    /// <summary>Prepares the effects player with the configured volume.</summary>
    internal void LoadSoundEffects(int volumePercent)
    {
        _soundEffects = new SoundEffectPlayer(_soundEffectLogger);
        _soundEffects.SetVolume(volumePercent);
    }

    /// <summary>Replaces the runtime sound archive after game assets have loaded.</summary>
    internal void SetArchive(GameSoundArchive? archive) => _soundEffects?.SetArchive(archive);

    /// <summary>Selects the local faction for voice playback when entering a match.</summary>
    internal void SetFaction(GameSpriteFaction faction) => _soundEffects?.SetFaction(faction);

    /// <summary>Previews or applies the music volume.</summary>
    internal void SetMusicVolume(int volumePercent) => _backgroundMusic?.SetVolume(volumePercent);

    /// <summary>Previews or applies the effects volume.</summary>
    internal void SetSoundEffectsVolume(int volumePercent) => _soundEffects?.SetVolume(volumePercent);

    /// <summary>Plays feedback for an accepted interface selection.</summary>
    internal void PlayUiSelectionSound() => _soundEffects?.PlayGlobal(GameplaySoundIdResolver.ValidUiSelection);

    /// <summary>Plays feedback for a rejected interface action.</summary>
    internal void PlayUiRejectionSound() => _soundEffects?.PlayGlobal(GameplaySoundIdResolver.InvalidUiAction);

    /// <summary>Advances music according to the current screen and the settings screen's return target.</summary>
    internal void UpdateMusic(ApplicationScreen screen, ApplicationScreen settingsReturnScreen) =>
        _backgroundMusic?.Update(ShouldPlayBackgroundMusic(screen, settingsReturnScreen));

    /// <summary>
    /// Determines whether the current screen belongs to an active game session.
    /// </summary>
    /// <returns>Whether background music may be played.</returns>
    private static bool ShouldPlayBackgroundMusic(ApplicationScreen screen, ApplicationScreen settingsReturnScreen) =>
        screen is ApplicationScreen.MultiplayerGame or ApplicationScreen.TestArena ||
        (screen == ApplicationScreen.Settings &&
            settingsReturnScreen == ApplicationScreen.MultiplayerGame);

    /// <summary>
    /// Detects local gameplay transitions after simulation updates and plays their confirmed sounds.
    /// </summary>
    internal void UpdateGameplaySoundEffects(MultiplayerSession? session, MatchScreenController match, UiMetrics metrics)
    {
        if (session?.State is not LockstepGameState state ||
            !state.Production.Players.TryGetValue(
                session.LocalPlayerId,
                out GameCoreLib.Production.PlayerProductionState? player))
        {
            return;
        }

        bool hasViewport = match.TryGetVisibleWorldArea(
            metrics,
            out Rectangle visibleWorldArea);

        foreach (GameplaySoundEvent soundEvent in match.SoundObserver.Observe(
                     state,
                     session.LocalPlayerId))
        {
            int soundId = soundEvent.SoundId >= 0
                ? soundEvent.SoundId
                : GameplaySoundIdResolver.Resolve(
                    soundEvent.Kind,
                    player.Faction,
                    soundEvent.IsOilExtractor);
            if (hasViewport && soundEvent.WorldPosition is GameCoreLib.Numerics.FixedVector2 worldPosition)
            {
                _soundEffects?.PlayAt(soundId, worldPosition, visibleWorldArea);
                continue;
            }

            _soundEffects?.PlayGlobal(soundId);
        }

        PlayPendingUnitVoice(match);
    }

    /// <summary>
    /// Plays the spoken answer a selection or an order owes the player.
    /// </summary>
    private void PlayPendingUnitVoice(MatchScreenController match)
    {
        if (match.TakePendingUnitVoice() is not UnitVoiceRequest voice ||
            !GameCoreLib.Audio.UnitVoiceCatalog.TryGet(
                voice.DefinitionId,
                out GameCoreLib.Audio.UnitVoiceProfile? profile))
        {
            return;
        }

        IReadOnlyList<int> pool = profile.GetSounds(voice.Kind, voice.VeteranRank);
        if (pool.Count == 0)
        {
            return;
        }

        _soundEffects?.PlayGlobal(pool[_unitVoiceRandom.Next(pool.Count)]);
    }

    /// <summary>Releases the players before the application disposes its content and sound archive.</summary>
    public void Dispose()
    {
        _backgroundMusic?.Dispose();
        _soundEffects?.Dispose();
    }
}
