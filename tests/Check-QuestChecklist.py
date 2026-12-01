"""Compare the quest checklist with a catalog and two runtime snapshots from the game."""

import argparse
from collections import Counter
from pathlib import Path
import re


def runtime_quests(path):
    text = path.read_text(encoding="utf-8-sig")
    rows = re.findall(r"^QUESTS (.+)$", text, re.MULTILINE)
    if len(rows) != 1:
        raise ValueError(f"{path} must contain one full quest snapshot")
    entries = [field.split("=", 1) for field in rows[0].split(", ")]
    result = dict(entries)
    if len(result) != len(entries):
        raise ValueError(f"{path} contains duplicate quest IDs")
    return result


def report_difference(label, expected, actual):
    missing = sorted(expected - actual)
    extra = sorted(actual - expected)
    if missing:
        print(f"{label} is missing {', '.join(missing)}")
    if extra:
        print(f"{label} has extra IDs {', '.join(extra)}")
    return not (missing or extra)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("capture", type=Path, help="Folder containing quest-definitions.txt and quest-runtime-{0,1}.txt")
    args = parser.parse_args()
    repo = Path(__file__).resolve().parents[1]
    catalog = (args.capture / "quest-definitions.txt").read_text(encoding="utf-8-sig")
    checklist = (repo / "docs" / "quest-checklist.md").read_text(encoding="utf-8-sig")
    records = re.findall(r"^QUESTDEF (\S+) parents=(\S*) pos=", catalog, re.MULTILINE)
    if not records:
        raise ValueError("No game quest definitions found")
    definition_ids = {quest for quest, _ in records}
    action_references = re.findall(r'\b(?:StartQuest|AwaitQuest|CompleteQuest|CancelQuest|IsQuestCompleted)\("([^"]+)"',
                                   catalog)
    rows = re.findall(r"^- \[([ x])\] .*? \(\x60([^\x60]+)\x60\)\.(.*)$", checklist, re.MULTILINE)
    row_counts = Counter(quest for _, quest, _ in rows)
    duplicates = sorted(quest for quest, count in row_counts.items() if count > 1)
    unknown_parents = sorted({parent for _, parents in records for parent in parents.split(",")
                              if parent and parent not in definition_ids})
    unknown_references = sorted(set(action_references) - definition_ids)
    host = runtime_quests(args.capture / "quest-runtime-0.txt")
    guest = runtime_quests(args.capture / "quest-runtime-1.txt")
    disagreements = sorted(quest for quest in host.keys() & guest.keys() if host[quest] != guest[quest])
    checked = [quest for mark, quest, note in rows if mark == "x"]
    unsupported = sorted(quest for mark, quest, note in rows if mark == "x" and not note.strip())

    success = report_difference("Checklist", definition_ids, row_counts.keys())
    success &= report_difference("Host", definition_ids, host.keys())
    success &= report_difference("Guest", definition_ids, guest.keys())
    if len(records) != len(definition_ids):
        print("The game catalog contains duplicate quest IDs")
        success = False
    for label, ids in [
        ("Duplicate checklist rows", duplicates),
        ("Unknown parent quests", unknown_parents),
        ("Unknown quests referenced by quest actions", unknown_references),
        ("Mismatched host and guest states", disagreements),
        ("Checked rows without test notes", unsupported),
    ]:
        if ids:
            print(f"{label} for {', '.join(ids)}")
            success = False
    if f"**{len(checked)} of {len(definition_ids)} objectives have two-player completion evidence.**" not in checklist:
        print("The checklist summary count is out of date")
        success = False
    if success:
        print(f"{len(definition_ids)} quest definitions match the checklist and both games")
        print(f"{len(action_references)} quest action references resolve to game definitions")
        print(f"{len(checked)} objectives have two-player completion evidence")
    return 0 if success else 1


if __name__ == "__main__":
    raise SystemExit(main())
