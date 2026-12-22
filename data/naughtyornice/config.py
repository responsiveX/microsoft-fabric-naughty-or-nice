"""Loads the generator configuration and applies command-line overrides."""

from __future__ import annotations

import copy
import datetime as dt
import hashlib
import json
from pathlib import Path
from typing import Any

import yaml

DATA_DIR = Path(__file__).resolve().parents[1]
REPO_ROOT = DATA_DIR.parent
DEFAULT_CONFIG_PATH = DATA_DIR / "config" / "generate-config.yaml"
REFERENCE_DIR = DATA_DIR / "reference"

DATE_KEYS = ("snapshotDate", "christmasEve")


def load_config(path: Path, overrides: list[str]) -> dict[str, Any]:
    """Reads the YAML config and applies ``section.key=value`` overrides (values parsed as YAML)."""
    with open(path, encoding="utf-8") as handle:
        config = yaml.safe_load(handle)
    for override in overrides:
        if "=" not in override:
            raise ValueError(f"Override '{override}' must use the form section.key=value")
        key_path, raw_value = override.split("=", 1)
        _set_path(config, key_path.strip(), yaml.safe_load(raw_value))
    _normalize(config)
    _check(config)
    return config


def _set_path(config: dict[str, Any], key_path: str, value: Any) -> None:
    keys = key_path.split(".")
    node = config
    for key in keys[:-1]:
        if key not in node or not isinstance(node[key], dict):
            raise KeyError(f"Unknown config section '{key}' in override '{key_path}'")
        node = node[key]
    if keys[-1] not in node:
        raise KeyError(f"Unknown config setting '{key_path}'")
    node[keys[-1]] = value


def _normalize(config: dict[str, Any]) -> None:
    generation = config["generation"]
    for key in DATE_KEYS:
        value = generation[key]
        if isinstance(value, str):
            value = dt.date.fromisoformat(value)
        generation[key] = value
    generation.setdefault("weekEndingDay", "Friday")
    children = config["children"]
    children["familySizeWeights"] = {int(k): float(v) for k, v in children["familySizeWeights"].items()}
    children["ageWeights"] = {int(k): float(v) for k, v in children["ageWeights"].items()}
    children["siblingAgeGapWeights"] = {str(k): float(v) for k, v in children["siblingAgeGapWeights"].items()}
    scores = config["scores"]
    scores["ageBehaviour"] = {int(k): [float(v[0]), float(v[1])] for k, v in scores["ageBehaviour"].items()}


def _check(config: dict[str, Any]) -> None:
    generation = config["generation"]
    children = config["children"]
    scores = config["scores"]
    if generation["snapshotDate"] >= generation["christmasEve"]:
        raise ValueError("snapshotDate must be before christmasEve")
    if generation["snapshotDate"].year != generation["scoringYear"]:
        raise ValueError("snapshotDate must be in scoringYear")
    for age in range(children["minAge"], children["maxAge"] + 1):
        if age not in children["ageWeights"]:
            raise ValueError(f"children.ageWeights has no weight for age {age}")
        if age not in scores["ageBehaviour"]:
            raise ValueError(f"scores.ageBehaviour has no entry for age {age}")
    if children["minAge"] != 0:
        raise ValueError("children.minAge must be 0 (newborns start the score chain)")
    if not 0 < scores["coalRate"] < 0.5 or not 0 < scores["bubbleRate"] < 0.5:
        raise ValueError("coalRate and bubbleRate must be between 0 and 0.5")
    messiness = config["workshop"]["messiness"]
    expected = {"quantityAsTextRate", "heapsRate", "negativeValueRate", "duplicateReportRate"}
    if set(messiness) != expected:
        raise ValueError(f"workshop.messiness must have exactly these settings: {', '.join(sorted(expected))}. "
                         f"Found: {', '.join(sorted(messiness))}")
    if any(not 0 <= float(rate) < 1 for rate in messiness.values()):
        raise ValueError("workshop.messiness rates must be from 0 to less than 1")
    if float(messiness["quantityAsTextRate"]) + float(messiness["heapsRate"]) + float(
            messiness["negativeValueRate"]) >= 1:
        raise ValueError("workshop.messiness quantity rates must add up to less than 1")


def to_jsonable(config: dict[str, Any]) -> dict[str, Any]:
    """Returns a copy of the config that ``json.dumps`` can serialize deterministically."""

    def convert(value: Any) -> Any:
        if isinstance(value, dict):
            return {str(k): convert(v) for k, v in value.items()}
        if isinstance(value, (list, tuple)):
            return [convert(v) for v in value]
        if isinstance(value, dt.date):
            return value.isoformat()
        return value

    return convert(copy.deepcopy(config))


def config_hash(config: dict[str, Any]) -> str:
    """SHA-256 of the resolved config. The output directory is left out because it doesn't change the data."""
    hashed = to_jsonable(config)
    hashed["generation"].pop("outputDirectory", None)
    canonical = json.dumps(hashed, sort_keys=True, separators=(",", ":"))
    return hashlib.sha256(canonical.encode("utf-8")).hexdigest()
