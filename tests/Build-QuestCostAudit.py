"""Summarize the installed game's quest turn-ins from Export-QuestCosts.ps1."""

import argparse
import collections
import csv
from pathlib import Path
import re


# These have ordinary, repeatable good types and the native quest-price path.
# Progression availability and scaled multiplayer deductions still need live tests.
CANDIDATES = set("""
9_village_brothers_pottery 10_village_food_samples 12_village_boat_wood
36_port_trademaster_lenses 39_village_frill_bring 40_village_fishing_bring
41_forest_bonfire_food 42_crossroad_nun_writing 65_doctor_lacquer_give
67_port_incense_give 73_crossroad_better_upgraded 73_crossroad_better_upgraded_t2
87_doctor_linda_notebook 99_workshop_repair_material_1 99_workshop_repair_material_2
102_town_captain_beer 103_workshop_steel_give 128_foundry_wine_bring
134_history_keeper_beer 135_town_fisher_fish_good 135_town_fisher_fish_sea
135_town_fisher_fish_myst 136_guards_discount_wine 139_town_homobonus_bottle
144_crossroad_home_improve 146_stilt_master_materials
160_linda_palace_bottles 160_linda_palace_chocolate
162_village_pardon_ink 163_village_fish_bring
""".split())

REVIEW = {
    "12_village_boat_tools": "Starter equipment gate. Verify when duplicate tools become obtainable.",
    "14_guard_faith_bell": "The bell has recipes and a quest-item flag. Verify the intended early supply before increasing it.",
    "44_port_violine_paint": "The quest unlocks paint technology. Confirm a repeatable source before this hand-in.",
    "57_forest_mine_candle": "Early mine gate. Verify another candle is obtainable before the mine opens.",
    "105_guards_armor_give": "Crafted equipment in separate slots. Check gear progression and the eight-player inventory burden.",
    "142_foundry_zombie_power": "Factory-produced power. Verify production is unlocked before this specific objective.",
    "149_sluice_tools_tools": "Crafted equipment in separate slots. Check gear progression and the eight-player inventory burden.",
}

SPECIAL = {
    "14_guard_faith_bring": "Faith is a progression resource even though it is stored as an item.",
    "34_port_looters_book": "Progression keys. Extra key drops before this gate are unverified.",
    "76_astrologer_press_hypno": "The charge recipe unlocks here. The supply of extra base devices is unverified.",
    "93_linda_potato_give": "The preceding Sluice dialogue supplies exactly three potatoes.",
    "100_village_swamp_faith": "Faith is a progression resource even though it is stored as an item.",
}

INVENTORY_EXPRESSION = re.compile(r"\b(?:HasPlayerItemInInv|HasPlayerItemEquip|HasPlayerOvrhdItem|RemoveItem)\(")
OTHER_ITEM_TRIGGERS = {
    "AddOverhead", "BuildBuilding", "ConveyorChestItemAdded", "CraftFinish",
    "PlayerInsertBodyToAutopsy", "PlayerInsertBodyWithSkulls", "PlayerUseItem", "RepairTownCluster",
}


def read_table(path):
    with path.open(encoding="utf-8", newline="") as source:
        return list(csv.DictReader(source, delimiter="\t"))


def describe_requirement(row):
    amount = row["count"]
    return f'{row["requirement"]} {row["entity"]} {row["id"]}' + (f" ×{amount}" if amount else "")


def classify(quest, prices, requirements, sources, overrides):
    quest_id = quest["quest"]
    trigger = quest["finish"].split(":", 1)[0]
    if quest_id in CANDIDATES:
        assert prices and sources and not overrides and quest["nativePhraseOwner"] == "True"
        assert all(item["questItem"] == "False" and item["size"] == "Small" and item["itemType"] == "None"
                   and 0 < int(item["count"]) <= int(item["stack"]) for item in prices)
        return "Candidate", "Ordinary goods on the native quest dialogue price path. Check supply at the active quest stage."
    if quest_id in REVIEW:
        assert prices
        return "Review supply or capacity", REVIEW[quest_id]
    if quest_id in SPECIAL:
        assert prices
        return "Keep original price", SPECIAL[quest_id]
    if prices:
        assert any(item["questItem"] == "True" for item in prices), quest_id
        return "Keep original price", "At least one consumed item is marked as a quest item."
    if overrides:
        return "Scripted answer", "The graph supplies answer data. Review this route independently of the quest price table."
    if any(row["entity"] == "Item" for row in requirements):
        return "Other item requirement", "The native answer checks possession. It has no item charge."
    if (trigger in OTHER_ITEM_TRIGGERS or any(
            INVENTORY_EXPRESSION.search(quest[key]) for key in ("startConditions", "finishConditions", "finishEffects"))):
        return "Other item requirement", "A work, inventory, or world trigger handles the item outside the native dialogue price."
    return "No native item price", "No consumed item is declared on this objective's native quest dialogue."


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("export", type=Path, help="The world folder written by the private audit")
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    quests = read_table(args.export / "quest-definitions.tsv")
    requirements = collections.defaultdict(list)
    for row in read_table(args.export / "quest-phrase-requirements.tsv"):
        requirements[row["quest"]].append(row)
    graphs = collections.defaultdict(list)
    for row in read_table(args.export / "quest-answer-graphs.tsv"):
        if row["phrase"]:
            graphs[row["phrase"]].append(row)
    if (args.export / "quest-graph-errors.tsv").read_text(encoding="utf-8").strip():
        raise ValueError("The native graph export reported an error.")
    ids = {quest["quest"] for quest in quests}
    assert len(ids) == len(quests) and CANDIDATES.union(REVIEW, SPECIAL) <= ids

    totals = collections.Counter()
    with args.output.open("w", encoding="utf-8", newline="") as dest:
        writer = csv.writer(dest, delimiter="\t", lineterminator="\n")
        writer.writerow(("Quest ID", "Native finish", "Dialogue item price", "Other dialogue requirements",
                         "Dialogue sources", "Status", "Reason"))
        for quest in quests:
            reqs = requirements[quest["quest"]]
            prices = [row for row in reqs if row["entity"] == "Item" and row["requirement"] == "Price"]
            other = [describe_requirement(row) for row in reqs if row not in prices]
            phrases = {quest["phrase"]}
            if quest["finish"].startswith("MultiAnswerSay:"):
                phrases.add(quest["finish"].split(":", 1)[1])
            sources = [row for phrase in sorted(phrases) for row in graphs[phrase]]
            overrides = [row for row in sources if row["customAnswerSource"]]
            status, reason = classify(quest, prices, reqs, sources, overrides)
            totals[status] += 1
            writer.writerow((quest["quest"], quest["finish"],
                             ", ".join(f'{row["id"]} ×{row["count"]}' for row in prices), ", ".join(other),
                             ", ".join(sorted({row["asset"] + (f' ({row["customAnswerSource"]})'
                                                               if row["customAnswerSource"] else "") for row in sources})),
                             status, reason))
    print(f"{len(quests)} objectives, {sum(len(rows) for rows in requirements.values())} native phrase requirements")
    print("\n".join(f"{status}: {count}" for status, count in totals.most_common()))


if __name__ == "__main__":
    main()
