"""Compare extended Neon/Helium games with their original first hour and inspect stagnation."""

import argparse
from collections import Counter
import csv
import importlib.util
import json
from pathlib import Path


def load_summary_module():
    """Reuse the existing score and recording metrics without copying their definitions."""
    spec = importlib.util.spec_from_file_location("comparison_summary", Path(__file__).with_name("summarize-neon-helium.py"))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def write_json(path, data):
    """Write detached, readable analysis data."""
    path.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")


def diagnose(row, helper):
    """Measure per-hour activity and final inactivity, without equating activity with good play."""
    directory = Path(row["recording"])
    cache = directory / "diagnosis.json"
    if cache.exists():
        return json.loads(cache.read_text(encoding="utf-8"))
    result = row["result"]
    final_tick = result["completedTicks"]
    hours = [{"hour": h + 1, "throughTick": min((h + 1) * 72000, final_tick),
              "damage": {"1": 0, "2": 0}, "productsCompleted": {"1": 0, "2": 0},
              "neonComposition": Counter(), "neonCombat": Counter(), "neonAirStarts": Counter()}
             for h in range((final_tick + 71999) // 72000)]
    checkpoints = []
    last_damage = {1: 0, 2: 0}
    last_delivery = {1: 0, 2: 0}
    last_product = {1: 0, 2: 0}
    last_contact = 0
    lost_types, killers, produced = Counter(), Counter(), {1: Counter(), 2: Counter()}
    for sample in helper.lines(directory / "timeseries.jsonl"):
        if sample["tick"] in (0, 72000, 144000, final_tick):
            checkpoints.append(sample)
        for ai in sample["ai"]:
            if ai["playerId"] == 1:
                for entry in ai["entries"]:
                    if entry["name"] == "Exploration" and entry["values"]["contacts"] > 0:
                        last_contact = sample["tick"]
    for event in helper.lines(directory / "events.jsonl"):
        hour = hours[min(len(hours) - 1, max(0, (event["tick"] - 1) // 72000))]
        owner = event.get("owner")
        if event["type"] == "damage" and event.get("attackerOwner") in (1, 2) \
                and event["attackerOwner"] != event["targetOwner"]:
            attacker = event["attackerOwner"]
            hour["damage"][str(attacker)] += event["amount"]
            last_damage[attacker] = max(last_damage[attacker], event["tick"])
        if owner not in (1, 2):
            continue
        if event["type"] == "oilDelivered":
            last_delivery[owner] = event["tick"]
        if event["type"] == "productCompleted":
            last_product[owner] = event["tick"]
            hour["productsCompleted"][str(owner)] += event["count"]
            produced[owner][str(event["definitionId"])] += event["count"]
        if event["type"] == "destroyed" and owner == 1:
            lost_types[str(event["definitionId"])] += 1
            killers[str(event.get("killerDefinitionId"))] += 1
    for event in helper.lines(directory / "ai.jsonl"):
        if event["type"] != "decision" or event["playerId"] != 1:
            continue
        hour = hours[min(len(hours) - 1, event["tick"] // 72000)]
        if event["source"] == "StrategyManager" and event["decision"] == "Composition":
            hour["neonComposition"][event["values"]["action"]] += 1
        if event["source"] == "CombatManager":
            hour["neonCombat"][event["decision"]] += 1
        if event["source"] == "AirMissionManager" and event["decision"] in ("AirRaid", "AirTransport"):
            hour["neonAirStarts"][event["decision"]] += 1
    for index, hour in enumerate(hours):
        start = next(sample for sample in checkpoints if sample["tick"] == index * 72000)
        end = next(sample for sample in checkpoints if sample["tick"] == hour["throughTick"])
        hour["income"] = {str(p["playerId"]): p["earnedResources"] - next(
            old["earnedResources"] for old in start["players"] if old["playerId"] == p["playerId"])
            for p in end["players"]}
        hour["finalResources"] = {str(p["playerId"]): p["resources"] for p in end["players"]}
        hour["remainingExtractorOil"] = {str(p["playerId"]): sum(e["oilContent"] for e in p["extractors"])
                                         for p in end["players"]}
        hour["queuedOrders"] = {str(p["playerId"]): len(p["orders"]) for p in end["players"]}
        hour["losses"] = {str(p["playerId"]): p["losses"] - next(
            old["losses"] for old in start["players"] if old["playerId"] == p["playerId"])
            for p in end["players"]}
    data = {"id": row["id"], "map": row["map"], "hours": hours,
            "minutesWithoutEnemyDamage": {str(p): (final_tick - tick) / 1200 for p, tick in last_damage.items()},
            "minutesWithoutDelivery": {str(p): (final_tick - tick) / 1200 for p, tick in last_delivery.items()},
            "minutesWithoutCompletedProduct": {str(p): (final_tick - tick) / 1200 for p, tick in last_product.items()},
            "minutesWithoutNeonContacts": (final_tick - last_contact) / 1200,
            "neonLostDefinitions": dict(lost_types), "neonKillerDefinitions": dict(killers),
            "completedProductDefinitions": {str(p): dict(types) for p, types in produced.items()},
            "checkpoints": checkpoints}
    write_json(cache, data)
    return data


def main():
    """Merge unchanged decided games with extended draws and retain the separate cohort."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--input", default="artifacts/neon-helium")
    parser.add_argument("--output", default="artifacts/neon-helium/reports/extended-180")
    parser.add_argument("--partial", action="store_true", help="Permit an explicitly incomplete progress analysis.")
    args = parser.parse_args()
    root, output = Path(args.input), Path(args.output)
    output.mkdir(parents=True, exist_ok=True)
    baseline = json.loads((root / "main-results.json").read_text(encoding="utf-8"))
    extensions = json.loads((root / "extended-results.json").read_text(encoding="utf-8"))
    plan = json.loads((root / "extended-plan.json").read_text(encoding="utf-8"))
    expected = {r["id"] for r in baseline if r["result"]["outcome"] == "undecided"}
    actual = {r["id"] for r in extensions}
    if len(baseline) != 90 or len({r["id"] for r in baseline}) != 90 or not all(r["valid"] for r in baseline):
        raise SystemExit("The complete valid 90-game baseline is required.")
    if len(actual) != len(extensions) or not actual <= expected:
        raise SystemExit("Duplicate or unexpected extension cases cannot be scored.")
    complete = actual == expected
    if (not complete and not args.partial) or not all(
            r["valid"] and r["firstHourMatchesBaseline"] and r["maximumTicks"] == plan["maximumTicks"]
            for r in extensions):
        raise SystemExit("A complete valid extension with matching first-hour hashes is required.")
    helper = load_summary_module()
    replacements = {r["id"]: r for r in extensions}
    combined = [replacements.get(r["id"], r) for r in baseline]
    metrics = []
    for row in combined:
        cache = Path(row["recording"]) / "metrics.json"
        if cache.exists():
            stats = json.loads(cache.read_text(encoding="utf-8"))
        else:
            stats = helper.inspect(row)
            write_json(cache, stats)
        stats["extended"] = row["id"] in replacements
        metrics.append(stats)
    extended_metrics = [r for r in metrics if r["extended"]]
    summary = {"complete": complete, "extendedRuns": len(extensions), "expectedExtendedRuns": len(expected),
               "overall": helper.aggregate(metrics), "extendedCohort": helper.aggregate(extended_metrics),
               "scoreUncertainty": helper.score_interval(metrics),
               "maps": {m: helper.aggregate([r for r in metrics if r["map"] == m]) for m in sorted({r["map"] for r in metrics})}}
    diagnostics = [diagnose(row, helper) for row in extensions]
    summary["validation"] = {
        "maximumTicks": plan["maximumTicks"],
        "unchangedDecidedGames": len(baseline) - len(expected),
        "matchingFirstHourSamples": sum(r["comparedFirstHourHashes"] for r in extensions),
        "rejectedRecordedCommands": sum(r["rejectedCommands"] for r in metrics),
    }
    summary["totals"] = {key: sum(r[key] for r in metrics) for key in metrics[0]
                         if key.startswith(("neon_", "helium_")) or key in
                         ("raidStarts", "completedRaids", "transportStarts", "completedTransports", "delivered")}
    unresolved = {r["id"] for r in extended_metrics if r["winner"] == 0}
    final_hours = [r["hours"][-1] for r in diagnostics if r["id"] in unresolved]
    summary["unresolvedFinalHour"] = {
        "games": len(final_hours),
        "neonNoDamage": sum(h["damage"]["1"] == 0 for h in final_hours),
        "bothNoDamage": sum(h["damage"]["1"] == h["damage"]["2"] == 0 for h in final_hours),
        "neonNoIncome": sum(h["income"]["1"] == 0 for h in final_hours),
        "neonNoCompletedProduction": sum(h["productsCompleted"]["1"] == 0 for h in final_hours),
        "neonNoRemainingExtractorOil": sum(h["remainingExtractorOil"]["1"] == 0 for h in final_hours),
    }
    write_json(output / "summary.json", summary)
    write_json(output / "matches.json", metrics)
    # Full checkpoint state stays local; the shareable diagnosis contains compact per-hour evidence.
    write_json(output / "diagnosis.json", [{k: v for k, v in row.items() if k != "checkpoints"} for row in diagnostics])
    with (output / "matches.csv").open("w", newline="", encoding="utf-8") as stream:
        writer = csv.DictWriter(stream, fieldnames=list(metrics[0]))
        writer.writeheader()
        writer.writerows(metrics)
    print(json.dumps(summary, indent=2))


if __name__ == "__main__":
    main()
