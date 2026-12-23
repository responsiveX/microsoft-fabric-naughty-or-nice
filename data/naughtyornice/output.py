"""Writes CSV files with the required format and records them for the manifest."""

from __future__ import annotations

import csv
import hashlib
import io
import shutil
from dataclasses import dataclass, field
from pathlib import Path
from typing import Iterable, Sequence

import numpy as np
import pyarrow as pa
import pyarrow.compute as pc

# Folders the generator owns. They are emptied at the start of every run so stale part files never linger.
OWNED_ENTRIES = ("sql", "cosmos", "blob", "workshop-api", "lakehouse", "validation", "manifest.json")


@dataclass
class FileRecord:
    destination: str
    table: str
    path: str
    rows: int
    sha256: str
    bytes: int


@dataclass
class OutputWriter:
    root: Path
    files: list[FileRecord] = field(default_factory=list)

    def prepare(self) -> None:
        self.root.mkdir(parents=True, exist_ok=True)
        for entry in OWNED_ENTRIES:
            target = self.root / entry
            if target.is_dir():
                shutil.rmtree(target)
            elif target.exists():
                target.unlink()

    def _store(self, relative_path: str, content: bytes, destination: str, table: str, rows: int) -> None:
        target = self.root / relative_path
        target.parent.mkdir(parents=True, exist_ok=True)
        with open(target, "wb") as handle:
            handle.write(content)
        self.files.append(FileRecord(destination, table, relative_path, rows,
                                     hashlib.sha256(content).hexdigest(), len(content)))

    def write_rows(self, relative_path: str, header: Sequence[str], rows: Iterable[Sequence[object]],
                   destination: str, table: str) -> int:
        """Writes a small CSV from Python values. Values must already be formatted strings or ints."""
        buffer = io.StringIO()
        writer = csv.writer(buffer, lineterminator="\n", quoting=csv.QUOTE_MINIMAL)
        writer.writerow(header)
        count = 0
        for row in rows:
            writer.writerow(["" if value is None else value for value in row])
            count += 1
        self._store(relative_path, buffer.getvalue().encode("utf-8"), destination, table, count)
        return count

    def write_text(self, relative_path: str, text: str, destination: str, table: str) -> None:
        self._store(relative_path, text.encode("utf-8"), destination, table, 0)

    def write_table(self, relative_path: str, table: pa.Table, destination: str, table_name: str) -> None:
        """Writes a pyarrow table. Values are quoted only when needed; nulls are empty fields."""
        header = (",".join(_quote_field(name) for name in table.column_names) + "\n").encode("utf-8")
        self._store(relative_path, header + _serialize(table), destination, table_name, table.num_rows)

    def write_parts(self, folder: str, table: pa.Table, destination: str, table_name: str, part_limit: int,
                    part_number: int = 1) -> int:
        """Splits a table into part files of at most ``part_limit`` rows. Returns the next part number."""
        for start in range(0, max(table.num_rows, 1), part_limit):
            part = table.slice(start, part_limit)
            self.write_table(f"{folder}/part-{part_number:05d}.csv", part, destination, table_name)
            part_number += 1
        return part_number


def _quote_field(name: str) -> str:
    if any(ch in name for ch in ',"\n\r'):
        return '"' + name.replace('"', '""') + '"'
    return name


def _column_text(column: pa.ChunkedArray) -> pa.ChunkedArray:
    """Renders a column as CSV text: ints and dates via Arrow casts, booleans as true/false, strings quoted
    only when they contain a comma, quote, or line break."""
    if not pa.types.is_string(column.type):
        return pc.cast(column, pa.string())
    needs_quotes = pc.match_substring_regex(column, '[,"\\r\\n]')
    quoted = pc.binary_join_element_wise('"', pc.replace_substring(column, '"', '""'), '"', "")
    return pc.if_else(needs_quotes, quoted, column)


def _serialize(table: pa.Table) -> bytes:
    """Renders the rows (no header) as UTF-8 CSV with LF line endings, without per-row Python work."""
    if table.num_rows == 0:
        return b""
    columns = [_column_text(table.column(i)) for i in range(table.num_columns)]
    lines = pc.binary_join_element_wise(*columns, ",", null_handling="replace", null_replacement="")
    lines = pc.binary_join_element_wise(lines, "", "\n")  # line + "\n"
    if isinstance(lines, pa.ChunkedArray):
        return b"".join(_concat_strings(chunk) for chunk in lines.chunks)
    return _concat_strings(lines)


def _concat_strings(array: pa.Array) -> bytes:
    """Concatenates every value of a string array by slicing its data buffer (no per-row Python work)."""
    width = np.int64 if pa.types.is_large_string(array.type) else np.int32
    offsets = np.frombuffer(array.buffers()[1], dtype=width, count=array.offset + len(array) + 1)
    data = array.buffers()[2]
    start, end = int(offsets[array.offset]), int(offsets[-1])
    return data.slice(start, end - start).to_pybytes()


def decimal_strings(minimum: int, maximum: int) -> pa.Array:
    """Lookup table of fixed two-decimal strings for hundredths values minimum..maximum."""
    values = range(minimum, maximum + 1)
    return pa.array([format_hundredths(v) for v in values], type=pa.string())


def format_hundredths(value: int) -> str:
    sign = "-" if value < 0 else ""
    value = abs(int(value))
    return f"{sign}{value // 100}.{value % 100:02d}"


def take_strings(lookup: pa.Array, indices: np.ndarray, mask: np.ndarray | None = None) -> pa.Array:
    """Builds a string column from a lookup table. ``mask`` marks rows that should be null."""
    index_array = pa.array(indices.astype(np.int32), mask=mask)
    return pc.take(lookup, index_array)
