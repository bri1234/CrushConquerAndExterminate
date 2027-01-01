# Game audio

The game plays 24 kHz mono 16-bit PCM WAV files directly through MonoGame. The build
copies only the finished recordings under `assets/sounds/`. Generation is an
offline development step. Players need no speech models, Python or network access
for audio.

## Source files

- [lines.tsv](lines.tsv) maps simulation sound IDs to a character and parallel
  German and English lines. Each line describes the corresponding in-game event.
- [voices.json](voices.json) contains character descriptions and German prompt
  sentences. Qwen3-TTS VoiceDesign created the synthetic voices in `references/`.
  Qwen3-TTS Base uses the same reference for both languages. Short radio echoes,
  saturation, pitch changes and modulation distinguish factions.
- [render-voices.py](../../scripts/audio/render-voices.py) renders speech and
  wordless reactions. [synthesize-effects.py](../../scripts/audio/synthesize-effects.py)
  builds the effects from oscillators, filtered noise and the synthetic reactions.
- The interface uses English labels as keys in [de.json](../../assets/localization/de.json).
  Keep format placeholders intact. Language is a local presentation setting and
  does not affect simulation commands, saved games or other players.

| Event IDs | Recordings |
| --- | --- |
| 000–040, 041–081, 082–122 | Remnants, Ashborn and Mechanoids. Each faction has a dispatcher and two unit voices. |
| 123–132 | Ashborn creature responses |
| 133–137, 175–177 | Wordless hit and death reactions |
| 138–145 | Bunker unit voice |
| 146–164, 168–174, 178–181 | Combat, vehicle and environmental effects |
| 165–167 | Interface and construction cues |

## Editing the audio

Rebuild just the weapons and impacts with `python scripts/audio/synthesize-effects.py --combat`.
This requires NumPy, SciPy and SoundFile. The first take keeps its numeric filename
under `weapons/` or `effects/`. Frequently repeated sounds have two additional
seeded takes under `variants/2/` and `variants/3/` with the same event ID.
The player shuffles each set and avoids consecutive repeats. Playback speed for
weapon launch and impact IDs varies locally by up to 3%. Voice and interface
recordings keep their original pitch.

Run these commands from the repository root in an isolated Python environment.
The development machine uses Python 3.13 and CUDA 12.8 wheels for an NVIDIA GPU.
Choose a matching PyTorch and torchaudio build for other hardware.

```sh
python -m pip install torch==2.8.0 torchaudio==2.8.0 --index-url https://download.pytorch.org/whl/cu128
python -m pip install qwen-tts==0.1.1 numpy scipy soundfile
```

For a script change, edit the relevant row, then replace only those lines.
Without `--replace`, the renderer skips existing files. Use `--seed` to try
another take. Use a smaller `--batch` if GPU memory is limited.

```sh
python scripts/audio/render-voices.py render --languages de --ids 0 3 --replace
```

The renderer downloads the requested model on first use by default. To work
offline, add `--models artifacts/voice-work` to each voice command. That folder
must have the model directories below, including their speech tokenizers.

- [Qwen3-TTS-12Hz-1.7B-VoiceDesign](https://huggingface.co/Qwen/Qwen3-TTS-12Hz-1.7B-VoiceDesign) at `5ecdb67327fd37bb2e042aab12ff7391903235d3`
- [Qwen3-TTS-12Hz-1.7B-Base](https://huggingface.co/Qwen/Qwen3-TTS-12Hz-1.7B-Base) at `fd4b254389122332181a7c3db7f27e918eec64e3`

To redesign one character, edit its description and prompt, then run the
following steps separately so only one model occupies GPU memory at a time.
Listen to the reference and check that it matches the prompt before rendering.

```sh
python scripts/audio/render-voices.py design --voices remnants-rookie
python scripts/audio/render-voices.py render --voices remnants-rookie --replace
```

To regenerate the wordless reactions and rebuild the effects, run the following
commands. The second command alone only needs NumPy, SciPy and SoundFile.

```sh
python scripts/audio/render-voices.py cries
python scripts/audio/synthesize-effects.py
```

Listen for clipped words, unexpected speech, pauses and changes in character
in both languages. A seed helps repeat a batch, but generation can vary with
batch order, hardware and library versions. Keep approved takes in version control.
Run `dotnet test tests/GameApp.Tests --filter FullyQualifiedName~GameSoundArchiveTests`
to check format, event coverage and faction visibility.
