"""Join recorded gameplay results to the installed game's catalog by stable ID."""

import argparse
import csv
import re
from collections import Counter, defaultdict
from pathlib import Path


def read_rows(path):
    if not path.is_file():
        return []
    with path.open(encoding="utf-8-sig", newline="") as source:
        return list(csv.DictReader(source, delimiter="\t"))


def link(row, path, status, notes):
    row.update(Status=status, Evidence=str(path.resolve()), Notes=notes)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("catalog", type=Path, help="Run folder containing gameplay-checklist.tsv")
    parser.add_argument("runs", type=Path, nargs="+", help="Evidence folders in chronological order")
    parser.add_argument("--output", required=True, type=Path, help="Directory for the combined report")
    args = parser.parse_args()
    rows = read_rows(args.catalog / "gameplay-checklist.tsv")
    if not rows:
        parser.error("The catalog folder has no gameplay checklist.")
    by_id = {(row["Category"], row["Id"], row["Context"]): row for row in rows}
    by_category_id = defaultdict(list)
    for row in rows:
        by_category_id[row["Category"], row["Id"]].append(row)

    for run in args.runs:
        for name in ("equipment-native-equip.tsv", "equipment-native-full-belt.tsv"):
            path = run / name
            actors = defaultdict(dict)
            for result in read_rows(path):
                actors[result["Id"]][result["Role"]] = result.get("Status") == "Pass" or result.get("Pass") == "True"
            for item_id, roles in actors.items():
                if len(roles) != 2:
                    continue
                passed = all(roles.values())
                for row in by_category_id["Equipment", item_id]:
                    link(row, path, "Partial" if passed else "Investigate",
                         "Native equip passed on both roles. Use and remote appearance have separate checks."
                         if passed else "Native equip requires a retest.")

        path = run / "armor-rendered-results.tsv"
        actors = defaultdict(dict)
        for result in read_rows(path):
            actors[result["Id"]][result["Actor"]] = result["Pass"] == "True"
        for item_id, roles in actors.items():
            if len(roles) == 2 and all(roles.values()):
                for row in by_category_id["Equipment", item_id]:
                    link(row, path, "Partial", "Native armor equip and matching rendered armor layers passed on both roles.")

        path = run / "equipment-work-results.tsv"
        actors = defaultdict(dict)
        for result in read_rows(path):
            actors[result["Id"]][result["Actor"]] = result
        for item_id, roles in actors.items():
            if set(roles) == {"Host", "Client"} and all(result["Pass"] == "True" for result in roles.values()):
                for row in by_category_id["Equipment", item_id]:
                    if row["Status"] not in ("Partial", "Pass"):
                        continue
                    trace = run / (roles["Host"].get("Trace") or path.name)
                    link(row, trace, "Pass", "Both roles equipped and used the tool. Both views showed the native work clip and returned to idle. Shared progress advanced.")

        path = run / "equipment-audit-results.tsv"
        for result in read_rows(path):
            for row in by_category_id["Equipment", result["Id"]]:
                link(row, run / (result.get("Trace") or path.name), result["Status"], result["Notes"])

        for name in ("ordinary-drop-results.tsv", "quest-drop-results.tsv"):
            path = run / name
            for result in read_rows(path):
                for row in by_category_id["Item pickup", result["Id"]]:
                    passed = result["Status"] == "Pass"
                    link(row, path, "Pass" if passed else "Investigate",
                         "Both copies saw the same stack and removed it. One inventory received the full count."
                         if passed else "The inventory credit check did not account for the result.")

        path = run / "audit-tech-pickups.txt"
        if path.is_file() and "Pass True" in path.read_text(encoding="utf-8-sig").splitlines():
            for color in ("red", "green", "blue"):
                for row in by_category_id["Item pickup", f"game_res_tech_{color}"]:
                    link(row, path, "Pass", "Both copies credited the exact native technology-point award.")

        path = run / "carry-results.tsv"
        for result in read_rows(path):
            for row in by_category_id["Item pickup", result["Id"]]:
                passed = result["Pass"] == "True"
                link(row, path, "Pass" if passed else "Investigate",
                     "Both saw one carryable item move to the carrier and return under its original ID."
                     if passed else "Carry or put-down snapshots require a retest.")

        path = run / "pickup-effect-results.tsv"
        for result in read_rows(path):
            if result["Pass"] == "True":
                for row in by_category_id["Item pickup", result["Id"]]:
                    link(row, path, "Pass", "Both copies saw one stack clear and gained the native inspiration progress.")

        path = run / "066114-physical-registered-zombie-handoff.txt"
        if path.is_file() and "PASS: Putting the worker back preserves its original actor ID on both computers" in path.read_text(encoding="utf-8-sig"):
            for row in by_category_id["Item pickup", "body_zombie"]:
                link(row, path, "Pass", "Separate PCs shared the registered zombie through pickup, transfer and placement.")

        path = run / "harvest-progress-results.tsv"
        for result in read_rows(path):
            for row in by_category_id["Harvest object", result["Id"]]:
                passed = result["Status"] == "Pass"
                link(row, path, "Partial" if passed else "Investigate",
                     "Placed fixture. Both copies agreed on progress, completion and the batch's changed stacks."
                     if passed else "Fixture completion or synchronized drop state requires review.")

        for result in read_rows(run / "harvest-fixture-notes.tsv"):
            for row in by_category_id["Harvest object", result["Id"]]:
                if row["Status"] == "Investigate":
                    link(row, Path(result["Evidence"]), result.get("Status") or "Investigate", result["Notes"])

        path = run / "harvest-yield-results.tsv"
        for result in read_rows(path):
            for row in by_category_id["Harvest object", result["Id"]]:
                first_hit = result.get("FirstHitApplied")
                if first_hit is None:
                    first_hit = "True" if result["InitialHp"] != result["FirstHp"] else "False"
                if result["Status"] != "Pass" or first_hit != "True":
                    if row["Status"] != "Pass":
                        link(row, path, "Investigate", "The exact harvest audit needs a retest. The evidence records progress, source removal, replacement and item counts.")
                    continue
                starter = "Host" if result["Starter"] == "0" else "Guest"
                yield_text = result["PerObjectYield"] or "no item or technology-point drops"
                end_state = result["ResultType"] or "object removed"
                if result["ResultType"] and result["ResultViews"] == "False/False":
                    end_state += " (neither copy loaded its native visual)"
                link(row, path, "Pass",
                     f"{starter} started work. Both copies agreed on shared progress and completion. "
                     f"One native harvest produced {yield_text}. Both copies accounted for the output. Result: {end_state}.")

        path = run / "station-storage-results.tsv"
        for result in read_rows(path):
            for row in by_category_id["Station or interaction", result["Id"]]:
                if result["Pass"] == "True":
                    if result["Stage"] == "Native complete":
                        link(row, path, "Pass", "Both players opened the native inventory window, saw the guest deposit and withdrew one item each. Both copies showed the original stock count afterwards.")
                    elif row["Status"] != "Pass":
                        link(row, path, "Partial", "Both copies shared two stocked items. Each player withdrew one through the inventory UI transaction. Native opening and special storage controls are separate checks.")
                elif row["Status"] not in ("Pass", "Partial"):
                    link(row, path, "Investigate", result["Stage"] + ". " + result["Notes"])

        path = run / "recipe-accounting-results.tsv"
        for result in read_rows(path):
            row = by_id.get(("Recipe", result["Id"], result["Station"]))
            if not row or row["Status"] == "Pass":
                continue
            if result["Status"] == "Pass":
                link(row, path, "Pass", "Both copies shared the job and completion. Native receipts recorded a single start and finish, the selected ingredient cost and payout, with matching shared stock and inventories.")
            elif result["Status"] == "Partial":
                link(row, path, "Partial", "Shared start and finish passed. Accounting needs an isolated check." +
                     (" Balance: " + result["Delta"] if result["Delta"] else ""))
            elif row["Status"] == "Partial":
                link(row, path, "Partial", "Earlier evidence remains. The accounting fixture needs a repeat check. " + result["Start"])
            else:
                link(row, path, "Investigate", "Accounting fixture did not complete. " + result["Start"])

        path = run / "recipe-lifecycle-results.tsv"
        for result in read_rows(path):
            row = by_id.get(("Recipe", result["Id"], result["Station"]))
            if row:
                passed = result["Status"] == "Lifecycle matched"
                notes = "Both copies saw the job and its removal. Exact ingredient and payout coverage is separate."
                if passed and result.get("Mode") == "World refill":
                    notes = "Both copies changed from depleted to the same native replenished object."
                if not passed:
                    if result["Start"] == "Refused NoExtension":
                        notes = "The native station requires an extension absent from this fixture."
                    elif result["BothSawJob"] == "True":
                        end = result.get("FinalState", "")
                        notes = "Both copies saw the job. A complete payout and cleared queue are still unverified."
                        if end:
                            notes += f" Final host/guest states were {end}."
                    else:
                        notes = "No shared start was recorded. Native start result was " + result["Start"] + "."
                link(row, path, "Partial" if passed else "Investigate",
                     notes)
                if passed:
                    for station in by_category_id["Station or interaction", result["Station"]]:
                        link(station, path, "Partial", "At least one native recipe showed shared start and finish on this station.")

        for name in ("fishing-results.tsv", "fishing-fixture-results.tsv"):
            path = run / name
            for result in read_rows(path):
                row = by_id.get(("Fishing", result["Id"], result["Reservoir"]))
                if row:
                    passed = result["Pass"] == "True"
                    notes = "Native catch completion paid one fish and reduced the shared stock. Cast and refill are separate."
                    if name == "fishing-fixture-results.tsv":
                        notes = "A placed fixture paid one native catch and shared its stock. Map availability is unverified."
                    link(row, path, "Partial" if passed else "Investigate",
                         notes if passed else "Stock synchronization or catch payout requires a retest.")

        path = run / "fishing-cycle-results.tsv"
        for result in read_rows(path):
            if result["Refill"] != "True":
                continue
            for row in rows:
                if (row["Category"] == "Fishing" and row["Context"] == result["Reservoir"] and
                        row["Status"] == "Partial" and row["NativePath"] == result["Fish"]):
                    notes = "Previous fixture checked catch payout. Both copies agreed on the timed refill from zero to two fish."
                    landed = result["Land"] == "True" and result["Recipe"] == row["Id"]
                    if landed:
                        notes = "Native bait selection, cast and catch passed. Both copies agreed on the one-fish debit and timed refill."
                    link(row, path, "Pass" if landed else "Partial", notes)

        for result in read_rows(run / "fishing-reference-results.tsv"):
            row = by_id.get(("Fishing", result["Id"], result["Reservoir"]))
            if row and row["Status"] != "Pass":
                link(row, run / result["Trace"], "Reference", result["Notes"])

        path = run / "garden-results.tsv"
        for result in read_rows(path):
            passed = result["Pass"] == "True"
            for row in by_category_id["Garden item", result["Id"]]:
                link(row, path, "Partial" if passed else "Investigate",
                     "The native plot fixture shared the application and any harvested output. Other plot tiers are separate."
                     if passed else "Plot compatibility or harvest output requires a retest.")
            native_id = re.search(r"\brecipe=(\S+)", result.get("NativeResult", ""))
            if passed and native_id:
                row = by_id.get(("Recipe", native_id[1], result["Plot"]))
                if row:
                    link(row, path, "Pass", "Both players agreed on the native application, its inventory payment and its effect.")
            if passed and result.get("SharedGrowth") == "True":
                row = by_id.get(("Recipe", result["GrowthRecipe"], result["GrowthObject"]))
                if row:
                    link(row, path, "Pass", "Both players saw the same native growth recipe, ripe contents and harvest.")

        path = run / "garden-combination-results.tsv"
        fertilized_plots = defaultdict(set)
        for result in read_rows(path):
            if result["Pass"] != "True" or result["SharedGrowth"] != "True" or result["FertilizerApplied"] != "True":
                continue
            for row in by_category_id["Garden item", result["Id"]]:
                link(row, path, "Pass", "Both copies shared planting, native growth and a single harvest on a fertilized playable plot.")
            fertilized_plots[result["Fertilizer"]].add(result["Plot"])
        for fertilizer, plots in fertilized_plots.items():
            if {"garden_empty", "vineyard_empty"} <= plots:
                for row in by_category_id["Garden item", fertilizer]:
                    link(row, path, "Pass", "Both playable plot types shared one fertilizer payment, crop growth and one harvest.")

        path = run / "embalm-recipe-results.tsv"
        for result in read_rows(path):
            row = by_id.get(("Recipe", result["Id"], result["Station"]))
            if row:
                passed = result["Pass"] == "True"
                missing = [step for step in ("SharedPlacement", "SharedStart", "ExactPayment", "SharedTreatment", "OtherPlayerTookBody")
                           if result[step] != "True"]
                link(row, path, "Pass" if passed else "Investigate",
                     "Both copies kept the original body, shared the treatment and charged one reagent. The other player took the body."
                     if passed else "Unverified checks: " + ", ".join(missing) + ".")

        path = run / "autopsy-recipe-results.tsv"
        for result in read_rows(path):
            row = by_id.get(("Recipe", result["Id"], result["Station"]))
            if row:
                passed = result["Pass"] == "True"
                if passed:
                    notes = "Both games kept the body ID and agreed on the organ after work changed hands."
                    notes += " The starter paid for one organ." if result["Id"].startswith(("insert_", "change_")) else " Extraction payout is covered separately."
                else:
                    notes = "The native autopsy check did not complete. " + result["Submitted"]
                link(row, path, "Partial" if passed and result["Id"].startswith("extract_") else "Pass" if passed else "Investigate", notes)

        path = run / "autopsy-extraction-results.tsv"
        for result in read_rows(path):
            row = by_id.get(("Recipe", result["Id"], result["Station"]))
            if row and result["Pass"] == "True" and result["Extracted"] == "1":
                link(row, path, "Pass", "Both players saw the same body and organ state. The other player finished the work and exactly one organ left the body for a bag or world drop.")
            elif row and row["Status"] == "Partial":
                link(row, path, "Partial", "The extraction payout or fixture needs a repeat check. " + result["Submitted"])

        path = run / "town-recipe-results.tsv"
        for result in read_rows(path):
            row = by_id.get(("Recipe", result["Id"], result["Station"]))
            if row:
                passed = result["Pass"] == "True"
                link(row, path, "Pass" if passed else "Investigate",
                     "Both copies agreed on the purchase result and the starter paid the offered item cost."
                     if passed else "The native town purchase or its payment still requires review.")
        path = run / "town-alternative-results.tsv"
        for result in read_rows(path):
            row = by_id.get(("Recipe", result["Id"], result["Station"]))
            if row:
                if result["Pass"] == "True":
                    fixture = result["Fixture"]
                    notes = "The native offer charged the buyer once. Both copies agreed on the lot and its linked objects."
                    if fixture in ("prototype", "district"):
                        notes += " The installed world has no authored instance. This test used a disposable lot with native scene configuration."
                    link(row, path, "Pass", notes)
                elif row["Status"] != "Pass" and not result["Preparation"].startswith("Missing authored"):
                    link(row, path, "Investigate", "Town lot or payment needs a retest. " + result["Submitted"])
        path = run / "special-recipe-results.tsv"
        for result in read_rows(path):
            row = by_id.get(("Recipe", result["Id"], result["Station"]))
            if row:
                link(row, run / (result.get("Trace") or path.name), result["Status"], result["Notes"])
        path = run / "station-interaction-results.tsv"
        for result in read_rows(path):
            for row in by_category_id["Station or interaction", result["Id"]]:
                link(row, run / (result.get("Trace") or path.name), result["Status"], result["Notes"])
        path = run / "grave-recipe-results.tsv"
        for result in read_rows(path):
            row = by_id.get(("Recipe", result["Id"], result["Station"]))
            if row:
                passed = result["Pass"] == "True"
                link(row, path, "Pass" if passed else "Investigate",
                     "Both games agreed on the grave, body, decoration and rating. The job moved one item."
                     if passed else "The shared grave job or its inventory movement requires a retest. " + result["NativeStart"])

    station_kinds = {row["Id"]: row["NativePath"] for row in rows if row["Category"] == "Station or interaction"}
    station_setup = {
        "Builder": "Needs the native builder, an unlocked zone and a valid building offer.",
        "Barricade": "Needs a camp in preparation mode and an available defense position.",
        "FightBuilder": "Needs an active battle preparation area and a valid defense offer.",
        "PorterStation": "Needs a worker and an available destination that accepts its load.",
        "TakeAll": "Needs a stocked authored pickup and a check of the exact inventory credit and shared removal.",
        "Garden": "Needs a playable plot with a compatible native seed or fertilizer.",
        "PrayerStand": "Needs an unlocked church, a valid sermon and its attendance prerequisites.",
        "PowerSource": "Needs a connected consumer and the station's native power prerequisites.",
    }
    for row in rows:
        if row["Category"] == "Station or interaction" and row["Status"] == "Pending" and not row["Notes"]:
            row["Notes"] = station_setup.get(row["NativePath"], "Needs an authored interaction and evidence from both player roles.")
    for recipe in rows:
        if recipe["Category"] != "Recipe" or recipe["Status"] != "Pass":
            continue
        for station in by_category_id["Station or interaction", recipe["Context"]]:
            if station["Status"] == "Pending":
                link(station, Path(recipe["Evidence"]), "Partial", "At least one native station recipe passed. Other interaction paths have separate checks.")
    for row in rows:
        if row["Category"] != "Recipe" or row["Status"] != "Pending":
            continue
        station_kind = station_kinds.get(row["Context"])
        if station_kind == "TownBuildingPlace":
            row["Notes"] = "Needs the configured town lot, available building tier and a fresh lot per alternative."
        elif station_kind == "Autopsy" and row["Id"].startswith("fake_"):
            row["Notes"] = "This catalog entry needs a verified native player interaction before a two-player recipe case can be set up."
        elif station_kind == "Autopsy" and row["Id"] == "pocket_extract_item_craft":
            row["Notes"] = "The exact catalog ID still needs to be tied to the native pocket extraction interaction."
        elif station_kind == "Autopsy":
            row["Notes"] = "Needs the correct corpse or registered zombie, its organ state and the native autopsy selection."
        elif station_kind == "Embalm":
            row["Notes"] = "Needs the correct corpse or registered zombie, reagent and available treatment slots."
        elif station_kind == "Grave":
            row["Notes"] = "Needs the native grave stage, contents and matching marker, decoration or certificate."
        elif row["Context"].startswith("conveyor_"):
            row["Notes"] = "Needs its native upstream and downstream connections, worker, power and recipe extension."
        elif not row["Notes"]:
            row["Notes"] = "Needs the native interaction and its progression, world object or inventory prerequisites."

    args.output.mkdir(parents=True, exist_ok=True)
    output = args.output / "gameplay-checklist.tsv"
    with output.open("w", encoding="utf-8-sig", newline="") as target:
        writer = csv.DictWriter(target, fieldnames=list(rows[0]), delimiter="\t")
        writer.writeheader()
        writer.writerows(rows)
    categories = sorted({row["Category"] for row in rows})
    report = ["# Gameplay audit", "", "| Area | Passed | Partial | Investigate | Pending | Reference |",
              "| --- | ---: | ---: | ---: | ---: | ---: |"]
    for category in categories:
        counts = Counter(row["Status"] for row in rows if row["Category"] == category)
        report.append(f"| {category} | {counts['Pass']} | {counts['Partial']} | "
                      f"{counts['Investigate']} | {counts['Pending']} | {counts['Reference']} |")
    report.extend(["", "The checklist records the checks performed for each catalog entry.",
                   "Partial rows have recorded results and additional checks outstanding.",
                   "Reference rows include catalog entries used for display or lookup and inactive definitions without a playable path in the tested build.", ""])
    unresolved = defaultdict(Counter)
    for row in rows:
        if row["Category"] == "Recipe" and row["Status"] in ("Investigate", "Pending"):
            unresolved[station_kinds.get(row["Context"]) or "Other native interaction"][row["Status"]] += 1
    if unresolved:
        report.extend(["## Open recipe cases", "", "| Native interaction | Investigate | Pending |",
                       "| --- | ---: | ---: |"])
        for interaction, counts in sorted(unresolved.items(), key=lambda pair: (-sum(pair[1].values()), pair[0])):
            report.append(f"| {interaction} | {counts['Investigate']} | {counts['Pending']} |")
        report.append("")
    summary = "\n".join(report)
    (args.output / "summary.md").write_text(summary, encoding="utf-8")
    print(summary)


if __name__ == "__main__":
    main()
