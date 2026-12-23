"""Deterministic GUIDs for every generated ID.

Each ID is a version 4 (random) GUID whose bits come from the master seed, the entity name, the country
code, and the record's position, so identical configuration gives identical IDs. Different countries get
different IDs, so the data of several regions can share one database. The code keeps working with array
positions and converts to GUID text only when it writes a file.
"""

from __future__ import annotations

import numpy as np
import pyarrow as pa

from .randomness import Randomness, hash64

GUID_LENGTH = 36
_HYPHENS = (8, 13, 18, 23)
_DIGIT_POSITIONS = np.array([i for i in range(GUID_LENGTH) if i not in _HYPHENS])
_HEX = np.frombuffer(b"0123456789abcdef", dtype=np.uint8)
_NIBBLE = np.full(256, 255, dtype=np.uint8)
for _value, _char in enumerate(b"0123456789abcdef"):
    _NIBBLE[_char] = _value
for _value, _char in enumerate(b"ABCDEF"):
    _NIBBLE[_char] = _value + 10

_VERSION_CLEAR = np.uint64(0xFFFFFFFFFFFF0FFF)
_VERSION_4 = np.uint64(0x0000000000004000)
_VARIANT_CLEAR = np.uint64(0x3FFFFFFFFFFFFFFF)
_VARIANT_RFC = np.uint64(0x8000000000000000)


class Guids:
    """A column of GUIDs, held as the high and low 64 bits of each value."""

    def __init__(self, hi: np.ndarray, lo: np.ndarray):
        self.hi = np.asarray(hi, dtype=np.uint64)
        self.lo = np.asarray(lo, dtype=np.uint64)
        self._text: pa.Array | None = None

    def __len__(self) -> int:
        return len(self.hi)

    def take(self, indices: np.ndarray) -> "Guids":
        return Guids(self.hi[indices], self.lo[indices])

    def set(self, index: int, text: str) -> None:
        """Replaces one value with a fixed GUID, for example a featured child's ID."""
        hi, lo = parse_one(text)
        self.hi[index], self.lo[index] = hi, lo
        self._text = None

    def text(self) -> pa.Array:
        """The GUIDs as lowercase, hyphenated text, for example ``3f2c9a1e-7b4d-4c8a-9e21-5d6f0a1b2c3d``."""
        if self._text is None:
            self._text = to_text(self.hi, self.lo)
        return self._text

    def text_at(self, index: int) -> str:
        return self.text()[index].as_py()

    def is_unique(self) -> bool:
        order = np.lexsort((self.lo, self.hi))
        hi, lo = self.hi[order], self.lo[order]
        return not np.any((hi[1:] == hi[:-1]) & (lo[1:] == lo[:-1]))


def generate(randomness: Randomness, country_code: str, entity: str, count: int) -> Guids:
    """``count`` GUIDs for one entity type. Each GUID depends only on the seed, country, entity, and position."""
    index = np.arange(count, dtype=np.uint64)
    hi = hash64(randomness.key(f"ids/{country_code}/{entity}/hi"), index)
    lo = hash64(randomness.key(f"ids/{country_code}/{entity}/lo"), index)
    hi = (hi & _VERSION_CLEAR) | _VERSION_4
    lo = (lo & _VARIANT_CLEAR) | _VARIANT_RFC
    return Guids(hi, lo)


def to_text(hi: np.ndarray, lo: np.ndarray) -> pa.Array:
    """Formats GUIDs as an Arrow string array, without per-row Python work."""
    n = len(hi)
    if n * GUID_LENGTH > np.iinfo(np.int32).max:
        raise ValueError(f"Too many GUIDs ({n:,}) for one Arrow string array")
    words = np.empty((n, 2), dtype=">u8")
    words[:, 0] = hi
    words[:, 1] = lo
    raw = words.view(np.uint8).reshape(n, 16)
    nibbles = np.empty((n, 32), dtype=np.uint8)
    nibbles[:, 0::2] = raw >> 4
    nibbles[:, 1::2] = raw & 0x0F
    chars = np.full((n, GUID_LENGTH), ord("-"), dtype=np.uint8)
    chars[:, _DIGIT_POSITIONS] = _HEX[nibbles]
    offsets = np.arange(0, GUID_LENGTH * (n + 1), GUID_LENGTH, dtype=np.int32)
    return pa.Array.from_buffers(pa.string(), n, [None, pa.py_buffer(offsets), pa.py_buffer(chars)])


def parse(column: pa.Array | pa.ChunkedArray) -> tuple[np.ndarray, np.ndarray]:
    """Parses a string column of hyphenated GUIDs into (high, low) 64-bit halves."""
    if isinstance(column, pa.ChunkedArray):
        column = column.combine_chunks()
    if column.null_count:
        raise ValueError("A GUID column contains empty values")
    if pa.types.is_large_string(column.type):
        column = column.cast(pa.string())
    n = len(column)
    offsets = np.frombuffer(column.buffers()[1], dtype=np.int32, count=column.offset + n + 1)[column.offset:]
    if np.any(np.diff(offsets) != GUID_LENGTH):
        raise ValueError("A GUID column contains a value that is not 36 characters")
    data = np.frombuffer(column.buffers()[2], dtype=np.uint8)[offsets[0]:offsets[-1]].reshape(n, GUID_LENGTH)
    if np.any(data[:, list(_HYPHENS)] != ord("-")):
        raise ValueError("A GUID column contains a value without hyphens in the expected places")
    nibbles = _NIBBLE[data[:, _DIGIT_POSITIONS]]
    if np.any(nibbles == 255):
        raise ValueError("A GUID column contains a character that is not hexadecimal")
    raw = np.ascontiguousarray((nibbles[:, 0::2] << 4) | nibbles[:, 1::2])
    words = raw.view(">u8").reshape(n, 2)
    return words[:, 0].astype(np.uint64), words[:, 1].astype(np.uint64)


def parse_one(text: str) -> tuple[np.uint64, np.uint64]:
    hi, lo = parse(pa.array([text], type=pa.string()))
    return hi[0], lo[0]


class GuidIndex:
    """Finds the position of GUIDs in a ``Guids`` column. Built once, used for many lookups."""

    def __init__(self, guids: Guids):
        self.order = np.lexsort((guids.lo, guids.hi))
        self.hi = guids.hi[self.order]
        self.lo = guids.lo[self.order]

    def lookup(self, hi: np.ndarray, lo: np.ndarray) -> np.ndarray:
        """Positions in the original column, or -1 for a GUID that isn't there."""
        result = np.full(len(hi), -1, dtype=np.int64)
        position = np.searchsorted(self.hi, hi)
        pending = np.arange(len(hi))
        # The high halves are almost always distinct; step past the rare equal ones.
        while len(pending):
            p = position[pending]
            inside = p < len(self.hi)
            pending, p = pending[inside], p[inside]
            same_hi = self.hi[p] == hi[pending]
            pending, p = pending[same_hi], p[same_hi]
            found = self.lo[p] == lo[pending]
            result[pending[found]] = self.order[p[found]]
            pending = pending[~found]
            position[pending] += 1
        return result
