"""Writes the Great Scroll Archive (history) and the CurrentNiceScore snapshot."""

from __future__ import annotations

from typing import Any

import numpy as np
import pyarrow as pa

from .output import OutputWriter, decimal_strings, take_strings
from .people import Registry
from .randomness import Randomness, hash64, unit_float
from .scores import OUTCOME_LUMPS, OUTCOMES, ScoreHistory, outcome_index

NOTES = {
    "nice": [
        "Shared the lollies without being asked.",
        "Ate the vegetables without negotiating.",
        "Helped with the dishes. Twice.",
        "Fed the dog before being reminded.",
        "Wrote a thank-you card for Nan.",
        "Packed the school bag the night before.",
        "Let a sibling have the window seat on the road trip.",
        "Put the sunscreen on without a fight.",
        "Made the bed every day in November.",
        "Gave the last Tim Tam to someone else.",
    ],
    "bubble": [
        "Close call. Good finish to the year.",
        "Hid the remote, then gave it back.",
        "Ate dessert first, then ate the dinner too.",
        "Muddy shoes on the carpet. Cleaned it up, mostly.",
        "Forgot the chores, remembered to apologise.",
        "Started a water fight. Also finished it.",
    ],
    "naughty": [
        "Drew on the wall. Artistic, though.",
        "Borrowed a sibling's lollies. Did not return them.",
        "Hid the vegetables in the pot plant.",
        "Put a frog in the letterbox.",
        "Told the teacher the dog ate the homework. There is no dog.",
        "Unplugged the Wi-Fi during the grand final.",
        "Fed the broccoli to the cat.",
    ],
    "baby": [
        "Excellent napping.",
        "Very loud at 3am, but that's allowed.",
        "Smiled at the elf.",
        "Chewed the remote. Babies get a pass.",
        "First word was 'lolly'.",
    ],
}
CATEGORIES = ["nice", "bubble", "naughty", "baby"]
TYPO_VARIANTS = 6

SCORE_MIN = -10000  # lookup offset for decimal strings (deltas can be negative)


def _typo(text: str, rng: np.random.Generator) -> str:
    """Adds one transcription error: a swapped, dropped, or doubled letter inside a word."""
    letters = [i for i, ch in enumerate(text) if ch.isalpha()]
    for _ in range(50):
        kind = int(rng.integers(3))
        i = int(rng.choice(letters))
        if kind == 0 and i + 1 < len(text) and text[i + 1].isalpha() and text[i] != text[i + 1]:
            return text[:i] + text[i + 1] + text[i] + text[i + 2:]
        if kind == 1 and (i > 0 and text[i - 1].isalpha()):
            return text[:i] + text[i + 1:]
        if kind == 2:
            return text[:i] + text[i] + text[i:]
    return text[:-1]


class NoteBook:
    """All note texts (templates and their misspelled variants) and a lookup by category."""

    def __init__(self, randomness: Randomness):
        rng = randomness.stream("notes/typos")
        self.texts: list[str] = []
        self.template_start: dict[str, int] = {}
        self.template_count: dict[str, int] = {}
        self.variant_start: dict[str, int] = {}
        for category in CATEGORIES:
            templates = NOTES[category]
            self.template_start[category] = len(self.texts)
            self.template_count[category] = len(templates)
            self.texts.extend(templates)
        for category in CATEGORIES:
            self.variant_start[category] = len(self.texts)
            for template in NOTES[category]:
                self.texts.extend(_typo(template, rng) for _ in range(TYPO_VARIANTS))
        self.lookup = pa.array(self.texts, type=pa.string())

    def pick(self, key: np.uint64, child: np.ndarray, year: np.ndarray, category: np.ndarray,
             note_rate: float, error_rate: float) -> tuple[np.ndarray, np.ndarray]:
        """Returns (text index, null mask). Uses a per-child, per-year hash so write order doesn't matter."""
        h = hash64(key, child, year)
        has_note = unit_float(hash64(key, h, 1)) < note_rate
        has_error = unit_float(hash64(key, h, 2)) < error_rate
        choice = hash64(key, h, 3)
        variant = (hash64(key, h, 4) % np.uint64(TYPO_VARIANTS)).astype(np.int64)
        index = np.zeros(len(child), dtype=np.int64)
        for c, name in enumerate(CATEGORIES):
            rows = category == c
            if not rows.any():
                continue
            template = (choice[rows] % np.uint64(self.template_count[name])).astype(np.int64)
            plain = self.template_start[name] + template
            typo = self.variant_start[name] + template * TYPO_VARIANTS + variant[rows]
            index[rows] = np.where(has_error[rows], typo, plain)
        return index, ~has_note


def _flags(scores: np.ndarray, bubble_min: int, bubble_max: int):
    outcome = outcome_index(scores)
    naughty = outcome >= 4
    bubble = (scores >= bubble_min) & (scores <= bubble_max)
    return outcome, naughty, bubble


def write_archive(config: dict[str, Any], registry: Registry, history: ScoreHistory, randomness: Randomness,
                  writer: OutputWriter, log=print) -> dict[str, Any]:
    generation = config["generation"]
    scores_cfg = config["scores"]
    scoring_year = int(generation["scoringYear"])
    christmas = generation["christmasEve"]
    christmas_md = christmas.month * 100 + christmas.day
    limit = int(generation["csvPartRowLimit"])
    bubble_min = int(round(scores_cfg["bubbleMin"] * 100))
    bubble_max = int(round(scores_cfg["bubbleMax"] * 100))
    newborn = int(round(float(scores_cfg["newbornStartingScore"]) * 100))
    baby_max_age = int(scores_cfg["babyNoteMaxAge"])
    max_years = scores_cfg["maxHistoryYears"]

    decimals = decimal_strings(SCORE_MIN, 10000)
    outcomes = pa.array(OUTCOMES, type=pa.string())
    placements = pa.array(["Nice", "Naughty"], type=pa.string())
    notebook = NoteBook(randomness)
    note_key = randomness.key("notes/selection")
    child_ids = registry.child_id.text()

    full_years = scoring_year - history.first_year_scored          # every history year
    rows_per_child = full_years if max_years is None else np.minimum(full_years, int(max_years))
    rows_per_child = rows_per_child.astype(np.int64)
    cumulative = np.cumsum(rows_per_child)
    n = len(rows_per_child)

    # Group children into parts without splitting any child's rows.
    boundaries = [0]
    while boundaries[-1] < n:
        start = boundaries[-1]
        before = cumulative[start - 1] if start else 0
        end = int(np.searchsorted(cumulative, before + limit, side="right"))
        boundaries.append(max(end, start + 1))

    part_number = 1
    total_rows = 0
    for start, end in zip(boundaries[:-1], boundaries[1:]):
        counts = rows_per_child[start:end]
        rows = int(counts.sum())
        if rows == 0:
            continue
        child = np.repeat(np.arange(start, end), counts)
        offsets = np.arange(rows) - np.repeat(np.cumsum(counts) - counts, counts)
        year = scoring_year - rows_per_child[child] + offsets
        y = year - history.years[0]
        final = history.finals[y, child].astype(np.int64)
        is_first = year == history.first_year_scored[child]
        previous = history.finals[np.maximum(y - 1, 0), child].astype(np.int64)
        starting = np.where(is_first, newborn, previous)
        delta = final - starting
        age = year - history.birth_year[child] - (christmas_md < history.birth_monthday[child])
        outcome, naughty, bubble = _flags(final, bubble_min, bubble_max)
        category = np.where(age <= baby_max_age, 3, np.where(bubble, 1, np.where(naughty, 2, 0)))
        note_index, note_null = notebook.pick(note_key, child, year, category,
                                              float(scores_cfg["santaNoteRate"]),
                                              float(scores_cfg["noteTranscriptionErrorRate"]))
        table = pa.table({
            "ChildId": take_strings(child_ids, child),
            "Year": pa.array(year.astype(np.int32)),
            "AgeAtChristmas": pa.array(age.astype(np.int32)),
            "StartingScore": take_strings(decimals, starting - SCORE_MIN),
            "FinalScore": take_strings(decimals, final - SCORE_MIN),
            "ScoreDelta": take_strings(decimals, delta - SCORE_MIN),
            "ListPlacement": take_strings(placements, naughty.astype(np.int64)),
            "Outcome": take_strings(outcomes, outcome.astype(np.int64)),
            "CoalLumps": pa.array(OUTCOME_LUMPS[outcome].astype(np.int32)),
            "WasOnTheBubble": pa.array(bubble),
            "SantasNotes": take_strings(notebook.lookup, note_index, note_null),
        })
        writer.write_table(f"cosmos/GreatScrollArchive/part-{part_number:05d}.csv", table, "cosmos",
                           "GreatScrollArchive")
        part_number += 1
        total_rows += rows
    log(f"  Great Scroll Archive: {total_rows:,} rows in {part_number - 1} parts, "
        f"{int((rows_per_child > 0).sum()):,} documents")
    return {"rows": total_rows, "documents": int((rows_per_child > 0).sum()), "boundaries": boundaries}


def current_snapshot(config: dict[str, Any], registry: Registry, history: ScoreHistory) -> dict[str, np.ndarray]:
    generation = config["generation"]
    scores_cfg = config["scores"]
    scoring_year = int(generation["scoringYear"])
    christmas = generation["christmasEve"]
    christmas_md = christmas.month * 100 + christmas.day
    newborn = int(round(float(scores_cfg["newbornStartingScore"]) * 100))
    y = history.year_index(scoring_year)
    current = history.finals[y].astype(np.int64)
    is_first = history.first_year_scored == scoring_year
    starting = np.where(is_first, newborn, history.finals[y - 1].astype(np.int64) if y > 0 else newborn)
    outcome, naughty, bubble = _flags(current, int(round(scores_cfg["bubbleMin"] * 100)),
                                      int(round(scores_cfg["bubbleMax"] * 100)))
    age = scoring_year - history.birth_year - (christmas_md < history.birth_monthday)
    return {"starting": starting, "current": current, "outcome": outcome, "naughty": naughty,
            "bubble": bubble, "lumps": OUTCOME_LUMPS[outcome].astype(np.int64), "age": age}


def write_current(config: dict[str, Any], registry: Registry, snapshot: dict[str, np.ndarray],
                  writer: OutputWriter, log=print) -> None:
    generation = config["generation"]
    decimals = decimal_strings(SCORE_MIN, 10000)
    n = len(registry.child_id)
    score_as_of = generation["snapshotDate"].isoformat() + "T00:00:00Z"
    table = pa.table({
        "ChildId": registry.child_id.text(),
        "ScoringYear": pa.array(np.full(n, int(generation["scoringYear"]), dtype=np.int32)),
        "StartingScore": take_strings(decimals, snapshot["starting"] - SCORE_MIN),
        "CurrentScore": take_strings(decimals, snapshot["current"] - SCORE_MIN),
        "ScoreDeltaYearToDate": take_strings(decimals, snapshot["current"] - snapshot["starting"] - SCORE_MIN),
        "ListPlacement": take_strings(pa.array(["Nice", "Naughty"]), snapshot["naughty"].astype(np.int64)),
        "ProjectedOutcome": take_strings(pa.array(OUTCOMES), snapshot["outcome"].astype(np.int64)),
        "CoalLumps": pa.array(snapshot["lumps"].astype(np.int32)),
        "IsOnTheBubble": pa.array(snapshot["bubble"]),
        "AgeAtChristmasEve": pa.array(snapshot["age"].astype(np.int32)),
        "ScoreAsOf": take_strings(pa.array([score_as_of]), np.zeros(n, dtype=np.int64)),
    })
    writer.write_parts("lakehouse/CurrentNiceScore", table, "lakehouse", "CurrentNiceScore",
                       int(generation["csvPartRowLimit"]))
    log(f"  CurrentNiceScore: {n:,} rows")
