"""Converts a coal supplier CSV file to the .xlsx file the supplier sends.

Follows "Spreadsheet Formats" in GenerateDemoData.md: one sheet with the supplier's sheet name, the header in
row 1, dates as text cells exactly as in the CSV file, and quantities as number cells with the supplier's
decimal places. The coal loader and tools/coal_csv_to_xlsx.py both use this module, so they build the same files.
"""

from __future__ import annotations

import csv
import datetime as dt
import io
from pathlib import PurePosixPath

from .common import LoaderError

# Sheet name and number format of each supplier's quantity columns, by file name prefix.
SUPPLIERS = {
    "LumpsAndSons": ("Stock", "0"),
    "SootHappens": ("Weekly Report", "0.00"),
    "Scuttlebutt": ("Sheet1", "0.0"),
}
FIRST_QUANTITY_COLUMN = 6         # Columns 1-5: code, name, city, state, week (all text). Columns 6+: quantities.
SURCHARGE_FORMAT = "0.00"
DOCUMENT_TIMESTAMP = dt.datetime(2026, 12, 1)  # Document created and modified properties.
XLSX_CONTENT_TYPE = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"


def supplier_of(file_name: str) -> str:
    """The supplier is the text before the first "_" in the file name, for example LumpsAndSons."""
    supplier = PurePosixPath(file_name).stem.split("_")[0]
    if supplier not in SUPPLIERS:
        raise LoaderError(f"{file_name} isn't a coal supplier file. Known suppliers: {', '.join(SUPPLIERS)}.")
    return supplier


def xlsx_name(file_name: str) -> str:
    """The .xlsx file has the same base name as the CSV file."""
    return PurePosixPath(file_name).with_suffix(".xlsx").name


def convert(csv_bytes: bytes, file_name: str) -> bytes:
    """Returns the .xlsx file for one supplier CSV file."""
    # Imported here, so the other loaders work without openpyxl.
    from openpyxl import Workbook

    supplier = supplier_of(file_name)
    sheet_name, quantity_format = SUPPLIERS[supplier]
    header, *rows = list(csv.reader(io.StringIO(csv_bytes.decode("utf-8"), newline="")))

    workbook = Workbook()
    sheet = workbook.active
    sheet.title = sheet_name
    sheet.append(header)
    for row in rows:
        # Text columns stay text, including the dates. Quantities become numbers.
        sheet.append(row[:FIRST_QUANTITY_COLUMN - 1] + [_number(v) for v in row[FIRST_QUANTITY_COLUMN - 1:]])
    for col, name in enumerate(header, start=1):
        number_format = SURCHARGE_FORMAT if "Surcharge" in name else quantity_format
        if col >= FIRST_QUANTITY_COLUMN:
            for (cell,) in sheet.iter_rows(min_row=2, min_col=col, max_col=col):
                cell.number_format = number_format
        width = max(len(name), *(len(r[col - 1]) for r in rows)) if rows else len(name)
        sheet.column_dimensions[sheet.cell(row=1, column=col).column_letter].width = width + 2

    workbook.properties.creator = supplier
    workbook.properties.created = DOCUMENT_TIMESTAMP
    workbook.properties.modified = DOCUMENT_TIMESTAMP
    buffer = io.BytesIO()
    workbook.save(buffer)
    return buffer.getvalue()


def _number(text: str) -> int | float:
    return int(text) if text.lstrip("-").isdigit() else float(text)
