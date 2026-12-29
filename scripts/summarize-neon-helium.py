"""Extract score and diagnostic statistics from a recorded Neon/Helium matrix."""

import argparse
from collections import Counter
import csv
import json
import math
from pathlib import Path
import statistics


def lines(path):
    """Stream complete JSON records without loading a whole recording into memory."""
    with path.open(encoding="utf-8") as stream:
        for line in stream:
            yield json.loads(line)


def inspect(row):
    """Extract observations, keeping completed air missions distinct from successes."""
    directory = Path(row["recording"])
    result = row["result"]
    stats = {"id": row["id"], "map": row["map"], "faction": row["faction"],
             "seed": row["seed"], "reverse": row["reverse"], "valid": row["valid"],
             "winner": result["winningPlayerIds"][0] if result["winningPlayerIds"] else 0,
             "ticks": result["completedTicks"], "wallSeconds": row["wallSeconds"],
             "finalStateHash": str(result["stateHash"]), "mapHash": str(result["metadata"]["mapHash"])}
    for player in result["players"]:
        prefix = "neon" if player["playerId"] == 1 else "helium"
        for key in ("kills", "losses", "resources", "unitCount", "buildingCount"):
            stats[f"{prefix}_{key}"] = player[key]
        for key in ("income", "damage", "peakResources", "stockpileTicks", "firstIncomeTick"):
            stats[f"{prefix}_{key}"] = 0
    stats.update(raidStarts=0, transportStarts=0, completedRaids=0, completedTransports=0,
                 delivered=0, learnedMissions=0, rejectedCommands=0, scoutLosses=0,
                 finalEnemyContacts=0)
    stats.update(successfulRaids=0, abortedRaids=0, successfulTransports=0, abortedTransports=0)
    for prefix in ("neon", "helium"):
        for key in ("bunkerRewards", "lossesToBunkerUnits", "aircraftCreated", "aircraftLost", "transportsCreated"):
            stats[f"{prefix}_{key}"] = 0
    previous = None
    for sample in lines(directory / "timeseries.jsonl"):
        for player in sample["players"]:
            prefix = "neon" if player["playerId"] == 1 else "helium"
            stats[f"{prefix}_income"] = player["earnedResources"]
            stats[f"{prefix}_peakResources"] = max(stats[f"{prefix}_peakResources"], player["resources"])
            if player["earnedResources"] and not stats[f"{prefix}_firstIncomeTick"]:
                stats[f"{prefix}_firstIncomeTick"] = sample["tick"]
            if previous:
                old = next(p for p in previous["players"] if p["playerId"] == player["playerId"])
                if old["resources"] > 2000 and player["resources"] > 2000:
                    stats[f"{prefix}_stockpileTicks"] += sample["tick"] - previous["tick"]
        for ai in sample["ai"]:
            if ai["playerId"] != 1:
                continue
            for entry in ai["entries"]:
                if entry["name"] == "AirMissions":
                    for key in ("completedRaids", "completedTransports", "delivered", "learnedMissions"):
                        stats[key] = max(stats[key], entry["values"][key])
                if entry["name"] == "Exploration":
                    stats["scoutLosses"] = max(stats["scoutLosses"], entry["values"]["losses"])
                    stats["finalEnemyContacts"] = entry["values"]["contacts"]
        previous = sample
    for event in lines(directory / "events.jsonl"):
        if event.get("owner") in (1, 2):
            prefix = "neon" if event["owner"] == 1 else "helium"
            if event["type"] == "entityCreated":
                if event["definitionId"] in (147, 148, 149, 150, 154, 155):
                    stats[f"{prefix}_bunkerRewards"] += 1
                if event["kind"] == "Aircraft":
                    stats[f"{prefix}_aircraftCreated"] += 1
                if event["definitionId"] in (130, 131, 132, 155):
                    stats[f"{prefix}_transportsCreated"] += 1
            if event["type"] == "destroyed":
                if event.get("killerDefinitionId") in (147, 148, 149, 150, 154, 155):
                    stats[f"{prefix}_lossesToBunkerUnits"] += 1
                if event["kind"] == "Aircraft":
                    stats[f"{prefix}_aircraftLost"] += 1
        if event["type"] == "damage" and event.get("attackerOwner") in (1, 2) \
                and event["attackerOwner"] != event["targetOwner"]:
            prefix = "neon" if event["attackerOwner"] == 1 else "helium"
            stats[f"{prefix}_damage"] += event["amount"]
        if event["type"] == "command" and not event["accepted"]:
            stats["rejectedCommands"] += 1
    for event in lines(directory / "ai.jsonl"):
        if event["type"] == "decision" and event["playerId"] == 1:
            if event.get("decision") == "AirRaid":
                stats["raidStarts"] += 1
            if event.get("decision") == "AirTransport":
                stats["transportStarts"] += 1
            if event.get("decision") == "AirRaidOutcome":
                stats["successfulRaids"] += int(event["values"]["successful"])
                stats["abortedRaids"] += int(event["values"]["aborted"])
            if event.get("decision") == "AirTransportOutcome":
                stats["successfulTransports"] += int(event["values"]["successful"])
                stats["abortedTransports"] += int(event["values"]["aborted"])
    return stats


def aggregate(rows):
    """Summarize valid runs without counting execution errors as losses."""
    valid = [r for r in rows if r["valid"]]
    counts = Counter(r["winner"] for r in valid)
    n = len(valid)
    return {"runs": n, "invalid": len(rows) - n, "neonWins": counts[1],
            "heliumWins": counts[2], "draws": counts[0],
            "neonScore": (counts[1] + counts[0] / 2) / n if n else None,
            "medianGameMinutes": statistics.median(r["ticks"] / 1200 for r in valid) if n else None,
            "medianWallSeconds": statistics.median(r["wallSeconds"] for r in valid) if n else None}


def score_interval(rows):
    """Compute an approximate paired t interval over the 45 seed/start pairs.

    Pairs, not individual games, are the sampling units. This is descriptive for
    the selected fixed maps/factions and not an estimate for unseen maps.
    """
    groups = {}
    for row in rows:
        if row["valid"]:
            key = (row["map"], row["faction"], row["seed"])
            groups.setdefault(key, []).append(1 if row["winner"] == 1 else 0.5 if row["winner"] == 0 else 0)
    scores = [statistics.mean(values) for values in groups.values() if len(values) == 2]
    if len(scores) != 45 or len(set(scores)) == 1:
        return {"pairs": len(scores), "interval": None,
                "note": "The complete 45-pair suite with nonzero variation is required."}
    mean = statistics.mean(scores)
    margin = 2.0167 * statistics.stdev(scores) / math.sqrt(len(scores))
    return {"pairs": len(scores), "interval": [max(0, mean - margin), min(1, mean + margin)],
            "note": "Approximate 95% paired t interval; fixed suite, not unseen-map generalization."}


def summarize_ablation(root, output, main_rows):
    """Compare the six matched learning-disabled games, without overstating their power."""
    path = root / "learning-off-results.json"
    if not path.exists():
        return
    raw = json.loads(path.read_text(encoding="utf-8"))
    if len(raw) != 6 or not all(row["valid"] for row in raw):
        raise ValueError("The learning ablation must contain six valid finished games.")
    off = [inspect(row) for row in raw]
    by_id = {row["id"]: row for row in main_rows}
    on = [by_id[row["id"]] for row in off]
    for row in raw:
        for sample in lines(Path(row["recording"]) / "timeseries.jsonl"):
            for ai in sample["ai"]:
                if ai["playerId"] != 1:
                    continue
                for entry in ai["entries"]:
                    values = entry["values"]
                    if entry["name"] == "RallyExperience":
                        assert not values["enabled"] and values["outcomes"] == 0
                    for key in ("learnedMissions", "learnedEngagements", "learnedInvestments"):
                        assert values.get(key, 0) == 0
    result = {"learningOn": aggregate(on), "learningOff": aggregate(off),
              "changedOutcomes": [r["id"] for r in off if r["winner"] != by_id[r["id"]]["winner"]],
              "cases": [{"id": r["id"], "learningOn": by_id[r["id"]], "learningOff": r} for r in off],
              "note": "Six Remnant games, one seed and swapped starts per map; exploratory, not a powered learning benchmark."}
    (output / "learning-ablation.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")


def main():
    """Write compact shareable JSON/CSV summaries; retain raw recordings locally."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--input", default="artifacts/neon-helium")
    parser.add_argument("--output", default="artifacts/neon-helium/reports")
    args = parser.parse_args()
    root, output = Path(args.input), Path(args.output)
    output.mkdir(parents=True, exist_ok=True)
    measured = json.loads((root / "main-results.json").read_text(encoding="utf-8"))
    rows = [inspect(row) for row in measured]
    summary = {"overall": aggregate(rows), "scoreUncertainty": score_interval(rows)}
    for field in ("map", "faction", "reverse"):
        summary[field] = {str(value): aggregate([r for r in rows if r[field] == value])
                          for value in sorted({r[field] for r in rows})}
    summary["totals"] = {key: sum(r[key] for r in rows) for key in rows[0]
                         if isinstance(rows[0][key], (int, float)) and
                         key not in ("seed", "reverse", "valid", "winner")}
    for name, data in (("summary.json", summary), ("matches.json", rows)):
        (output / name).write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")
    with (output / "matches.csv").open("w", newline="", encoding="utf-8") as stream:
        writer = csv.DictWriter(stream, fieldnames=list(rows[0]))
        writer.writeheader()
        writer.writerows(rows)
    summarize_ablation(root, output, rows)
    print(json.dumps(summary, indent=2))


if __name__ == "__main__":
    main()
