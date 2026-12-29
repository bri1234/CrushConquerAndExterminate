"""Generate original characters with Qwen3 VoiceDesign and render localized lines with Base.

Use the two stages in separate processes to fit an 8 GiB GPU. Only our own
VoiceDesign output is accepted as a speaker reference. No SPK inputs are needed.
"""

import argparse
import csv
import json
import time
from pathlib import Path

import numpy as np
import soundfile as sf
from scipy import signal

ROOT = Path(__file__).resolve().parents[2]
DESIGN = ROOT / "design/audio"
REFERENCES = DESIGN / "references"
OUTPUT = ROOT / "assets/sounds/voices"
LANGUAGES = {"de": "German", "en": "English"}
RATE = 24000


def load_model(folder, stage, seed):
    """Load only the selected Qwen model and use PyTorch's built-in attention."""
    import torch
    from qwen_tts import Qwen3TTSModel

    torch.manual_seed(seed)
    torch.set_num_threads(6)
    name = "Qwen3-TTS-12Hz-1.7B-" + stage
    source = str(folder / name) if folder else "Qwen/" + name
    gpu = torch.cuda.is_available()
    print("Loading", source, "on", torch.cuda.get_device_name() if gpu else "CPU", flush=True)
    return Qwen3TTSModel.from_pretrained(
        source,
        device_map="cuda:0" if gpu else "cpu",
        dtype=torch.bfloat16 if gpu else torch.float32,
        attn_implementation="sdpa",
    )


def reference_path(voice):
    """Return a path in the project's generated character library."""
    if not voice.replace("-", "").isalnum():
        raise ValueError(voice)
    return REFERENCES / (voice + ".wav")


def create_references(model, profiles):
    """Generate one dry reference per character from text descriptions."""
    REFERENCES.mkdir(parents=True, exist_ok=True)
    for voice, profile in profiles.items():
        start = time.monotonic()
        waves, sr = model.generate_voice_design(
            text=profile["reference"],
            language="German",
            instruct=profile["description"],
            max_new_tokens=165,
            temperature=0.8,
        )
        wave = waves[0]
        if sr != RATE or len(wave) < sr or not np.isfinite(wave).all():
            raise ValueError("Invalid reference: " + voice)
        sf.write(reference_path(voice), wave, sr, subtype="PCM_16")
        print(
            voice,
            round(len(wave) / sr, 2),
            "seconds in",
            round(time.monotonic() - start, 1),
            flush=True,
        )


def create_cries(model, ids):
    """Design wordless hit reactions that can be shared across languages."""
    calls = {
        133: ("Aaaagh!", "Young man yelling out in sudden pain, hoarse and loud."),
        134: ("Ugh!", "Middle aged man grunting sharply, wind knocked out of him."),
        135: ("Argh!", "A rugged male growl of pain, rough low pitched voice, abrupt stop."),
        136: ("Aah!", "Young adult male in shock, a short high cry of alarm."),
        137: ("Oof!", "Baritone man, a short strained gasp, fading to breath."),
        175: ("Agh!", "Deep male voice. A short loud painful yell, breathless and hoarse."),
        176: ("Uuugh!", "Gravelly bass male, groaning in agony, trailing off."),
        177: ("Aaaaah!", "High tenor adult male, terrified, screams then fades away."),
    }
    folder = DESIGN / "cries"
    folder.mkdir(parents=True, exist_ok=True)
    for number, (text, description) in calls.items():
        if ids and number not in ids:
            continue
        waves, sr = model.generate_voice_design(
            text=text, language="English", instruct=description, max_new_tokens=36
        )
        print(number, round(len(waves[0]) / sr, 2), flush=True)
        sf.write(folder / f"{number}.wav", waves[0], sr, subtype="PCM_16")


def process(wave, voice):
    """Gate only exterior silence, compress peaks and apply a faction-specific mix."""
    wave = np.asarray(wave, dtype=np.float64)
    if not wave.size or not np.isfinite(wave).all() or np.max(np.abs(wave)) < 0.001:
        raise ValueError("Invalid waveform")
    active = np.flatnonzero(np.abs(wave) > np.max(np.abs(wave)) * 0.013)
    wave = wave[max(0, active[0] - 960) : active[-1] + 2160]
    if len(wave) < RATE * 0.16:
        raise ValueError("Voice is too short")
    faction = voice.split("-")[0]
    bands = {
        "remnants": (190, 5550),
        "ashborn": (65, 6900),
        "mechanoids": (125, 6300),
        "bunker": (165, 4900),
    }
    wave = signal.sosfilt(
        signal.butter(2, bands[faction], btype="bandpass", fs=RATE, output="sos"), wave
    )
    wave *= 0.19 / max(0.0001, np.std(wave))
    t = np.arange(len(wave)) / RATE
    if faction == "remnants":
        # Narrow field radio with gentle saturation.
        wave = np.tanh(1.7 * wave)
        wave[312:] += 0.105 * wave[:-312].copy()
    elif faction == "ashborn":
        # Low second voice and a growling edge.
        wave = signal.resample_poly(wave, 107, 100)
        wave = np.tanh(1.95 * wave)
        wave[526:] += 0.13 * wave[:-526].copy()
    else:
        # Parallel ring modulation keeps consonants intelligible.
        carrier = 41 if voice.endswith("veteran") else 56
        depth = 0.36 if faction == "mechanoids" else 0.18
        wave *= 1 + depth * np.sin(2 * np.pi * carrier * t)
        wave[149:] += 0.25 * wave[:-149].copy()
        wave[687:] += 0.105 * wave[:-687].copy()
    wave *= 0.18 / max(0.0001, np.std(wave))
    wave = 0.87 * np.tanh(wave / 0.87)
    wave[:120] *= np.linspace(0, 1, 120)
    wave[-480:] *= np.linspace(1, 0, 480)
    return wave


def render(model, profiles, args):
    """Batch similar lengths together, reusing the reference embedding for each voice."""
    import torch

    with (DESIGN / "lines.tsv").open(encoding="utf-8") as file:
        rows = list(csv.DictReader(file, delimiter="\t"))
    failures = []
    prompts = {}
    tasks = []
    for row in rows:
        number = int(row["id"])
        speaker = row["voice"]
        if speaker not in profiles or (args.ids and number not in args.ids):
            continue
        for lang in args.languages:
            output = OUTPUT / lang / f"{number:03}.wav"
            if args.replace or not output.exists():
                tasks.append((row[lang], lang, speaker, output))
    tasks.sort(key=lambda item: len(item[0]))
    for pos in range(0, len(tasks), args.batch):
        # Return decoder scratch space between batches on memory-limited GPUs.
        if torch.cuda.is_available():
            torch.cuda.empty_cache()
        group = tasks[pos : pos + args.batch]
        for _, _, voice, _ in group:
            if voice not in prompts:
                prompts[voice] = model.create_voice_clone_prompt(
                    ref_audio=str(reference_path(voice)),
                    ref_text=profiles[voice]["reference"],
                    x_vector_only_mode=args.speaker_only,
                )[0]
        start = time.monotonic()
        waves, sr = model.generate_voice_clone(
            text=[item[0] for item in group],
            language=[LANGUAGES[item[1]] for item in group],
            voice_clone_prompt=[prompts[item[2]] for item in group],
            non_streaming_mode=True,
            temperature=0.7,
            subtalker_temperature=0.7,
            max_new_tokens=68,
        )
        if sr != RATE:
            raise ValueError("Unexpected sample rate")
        for wave, (text, lang, voice, output) in zip(waves, group, strict=True):
            try:
                result = process(wave, voice)
            except ValueError as error:
                failures.append(f"{lang} {output.stem}: {error}")
                continue
            output.parent.mkdir(exist_ok=True, parents=True)
            sf.write(output, result, sr, subtype="PCM_16")
            print(lang, output.stem, round(len(result) / sr, 2), text, flush=True)
        print(
            f"{pos + len(group)}/{len(tasks)} in batch of {time.monotonic() - start:.1f}s",
            flush=True,
        )

    if failures:
        raise ValueError("\n".join(failures))


def main():
    """Run a local voice-design or speech-generation pass."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stage", choices=("design", "cries", "render"))
    parser.add_argument(
        "--models", type=Path, help="Local parent of the two Qwen model directories"
    )
    parser.add_argument("--voices", nargs="+")
    parser.add_argument("--languages", choices=LANGUAGES, nargs="+", default=list(LANGUAGES))
    parser.add_argument("--ids", nargs="+", type=int)
    parser.add_argument("--seed", type=int, default=4821)
    parser.add_argument("--batch", type=int, default=6)
    parser.add_argument("--replace", action="store_true")
    parser.add_argument("--speaker-only", action="store_true", help="Use speaker embedding alone")
    args = parser.parse_args()
    profiles = json.loads((DESIGN / "voices.json").read_text(encoding="utf-8"))
    if args.voices:
        profiles = {key: profiles[key] for key in args.voices}
    if args.stage == "cries":
        create_cries(load_model(args.models, "VoiceDesign", args.seed), args.ids)
    elif args.stage == "design":
        create_references(load_model(args.models, "VoiceDesign", args.seed), profiles)
    else:
        render(load_model(args.models, "Base", args.seed), profiles, args)


if __name__ == "__main__":
    main()
