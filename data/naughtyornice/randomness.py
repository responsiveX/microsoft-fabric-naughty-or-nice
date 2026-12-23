"""Deterministic random streams derived from the master seed."""

from __future__ import annotations

import hashlib

import numpy as np

_MASK64 = np.uint64(0xFFFFFFFFFFFFFFFF)


def _name_words(name: str) -> list[int]:
    digest = hashlib.sha256(name.encode("utf-8")).digest()
    return [int.from_bytes(digest[i:i + 4], "little") for i in range(0, 32, 4)]


class Randomness:
    """Hands out one independent random stream per named component.

    Each stream is seeded from the master seed plus a SHA-256 hash of the component name, so adding a
    component never shifts the numbers another component receives.
    """

    def __init__(self, seed: int):
        self.seed = int(seed)

    def stream(self, name: str) -> np.random.Generator:
        sequence = np.random.SeedSequence([self.seed & 0xFFFFFFFF, self.seed >> 32, *_name_words(name)])
        return np.random.Generator(np.random.PCG64(sequence))

    def key(self, name: str) -> np.uint64:
        """A 64-bit key for stateless hashing (see ``hash64``)."""
        sequence = np.random.SeedSequence([self.seed & 0xFFFFFFFF, self.seed >> 32, *_name_words(name)])
        return np.uint64(int(sequence.generate_state(2, dtype=np.uint64)[0]))


def _mix(x: np.ndarray) -> np.ndarray:
    """SplitMix64 finalizer. Arithmetic wraps modulo 2**64."""
    x = x ^ (x >> np.uint64(30))
    x = x * np.uint64(0xBF58476D1CE4E5B9)
    x = x ^ (x >> np.uint64(27))
    x = x * np.uint64(0x94D049BB133111EB)
    return x ^ (x >> np.uint64(31))


def hash64(key: np.uint64, *values: np.ndarray) -> np.ndarray:
    """Stateless per-record hash, so a record's random values don't depend on processing order."""
    with np.errstate(over="ignore"):
        result = np.full(np.shape(values[0]), key, dtype=np.uint64)
        for value in values:
            result = _mix(result ^ (np.asarray(value).astype(np.uint64) * np.uint64(0x9E3779B97F4A7C15)))
            result = _mix(result + np.uint64(0x632BE59BD9B4E019))
    return result


def unit_float(hashes: np.ndarray) -> np.ndarray:
    """Maps 64-bit hashes to floats in [0, 1)."""
    return (hashes >> np.uint64(11)).astype(np.float64) / float(1 << 53)
