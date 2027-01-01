using GameApp.Audio;
using GameAssetFormatsLib.SounFormat;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameApp.Tests;

/// <summary>Checks the sound set shipped with the game, without opening a playback device.</summary>
public sealed class GameSoundArchiveTests
{
    /// <summary>Every event has either a shared base effect or two distinct language recordings.</summary>
    [Fact]
    public void CompleteLocalSoundSetIsAvailableOffline()
    {
        GameSoundArchive archive = GameSoundArchive.Load();
        for (int id = 0; id <= 181; id++)
        {
            GameSpriteFaction faction = id switch
            {
                < 41 => GameSpriteFaction.Remnants,
                < 82 => GameSpriteFaction.Ashborn,
                < 123 => GameSpriteFaction.Mechanoids,
                _ => GameSpriteFaction.Ashborn,
            };
            Assert.True(archive.TryGetSound(faction, id, GameLanguage.German, out SounFile? german));
            Assert.True(archive.TryGetSound(faction, id, GameLanguage.English, out SounFile? english));
            CheckRecording(german);
            CheckRecording(english);

            if (id < 123 || id is >= 138 and <= 145)
            {
                Assert.False(german.AudioData.Span.SequenceEqual(english.AudioData.Span));
            }
            else
            {
                Assert.Same(german, english);
            }
        }
    }

    /// <summary>Selection of a foreign unit still leaves its faction-specific response silent.</summary>
    [Fact]
    public void KeepsTheFactionBoundariesAndSharedSlots()
    {
        GameSoundArchive archive = GameSoundArchive.Load();
        foreach (GameSpriteFaction faction in new[]
                 { GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids })
        {
            int count = 0;
            for (int id = 0; id <= 181; id++)
            {
                if (archive.TryGetSound(faction, id, GameLanguage.English, out _))
                {
                    count++;
                }
            }

            Assert.Equal(faction == GameSpriteFaction.Ashborn ? 100 : 90, count);
            Assert.True(archive.TryGetSound(faction, 140, GameLanguage.German, out _));
            Assert.True(archive.TryGetSound(faction, 165, GameLanguage.English, out _));
            Assert.False(archive.TryGetSound(faction, -1, GameLanguage.German, out _));
            Assert.False(archive.TryGetSound(faction, 182, GameLanguage.English, out _));
        }
    }

    /// <summary>Each shuffled set contains three distinct recordings with no immediate repeat.</summary>
    [Fact]
    public void RepeatedCombatSoundsCycleThroughAllTakes()
    {
        GameSoundArchive archive = GameSoundArchive.Load();
        foreach (int id in new[] { 146, 147, 148, 149, 150, 153, 157, 158, 178, 181 })
        {
            Assert.True(archive.TryGetSound(
                GameSpriteFaction.Remnants, id, GameLanguage.English, out SounFile? original));
            SounFile first = archive.NextTake(original);
            SounFile second = archive.NextTake(original);
            SounFile third = archive.NextTake(original);
            CheckRecording(first);
            CheckRecording(second);
            CheckRecording(third);
            Assert.Contains(original, new[] { first, second, third });
            Assert.False(first.AudioData.Span.SequenceEqual(second.AudioData.Span));
            Assert.False(first.AudioData.Span.SequenceEqual(third.AudioData.Span));
            Assert.False(second.AudioData.Span.SequenceEqual(third.AudioData.Span));
            Assert.NotSame(third, archive.NextTake(original));
        }
    }

    /// <summary>Local combat variation preserves the pitch and recording of other event types.</summary>
    [Fact]
    public void OnlyCombatPlaybackVariesWithinThreePercent()
    {
        GameSoundArchive archive = GameSoundArchive.Load();
        for (int id = 0; id <= 181; id++)
        {
            if (id is >= 146 and <= 155 or >= 157 and <= 162 or >= 168 and <= 170 or 173 or 174 or >= 178 and <= 181)
            {
                var pitches = new HashSet<float>();
                for (int i = 0; i < 32; i++)
                {
                    float pitch = SoundEffectPlayer.GetPlaybackPitch(id);
                    pitches.Add(pitch);
                    float rate = MathF.Pow(2, pitch);
                    Assert.InRange(rate, 0.97f, 1.03f);
                }

                Assert.True(pitches.Count > 1);
                continue;
            }

            Assert.Equal(0f, SoundEffectPlayer.GetPlaybackPitch(id));
            if (archive.TryGetSound(GameSpriteFaction.Remnants, id, GameLanguage.German, out SounFile? sound))
            {
                Assert.Same(sound, archive.NextTake(sound));
            }
        }
    }

    /// <summary>Checks the uncompressed format used by the MonoGame mixer.</summary>
    private static void CheckRecording(SounFile recording)
    {
        Assert.True(recording.IsPcm);
        Assert.Equal(1, recording.ChannelCount);
        Assert.Equal(16, recording.BitsPerSample);
        Assert.Equal(24000u, recording.SampleRate);
        Assert.InRange(recording.Duration.TotalSeconds, .05, 6);
        Assert.True(recording.AudioData.Span.ContainsAnyExcept((byte)0));
    }
}
