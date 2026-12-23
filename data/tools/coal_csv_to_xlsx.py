"""Convert the coal supplier CSV files to Excel, following "Spreadsheet Formats" in GenerateDemoData.md.

The generator writes CSV only. This script builds the .xlsx files that the suppliers send, for the samples in
data/samples/. The conversion is in northpoleloader/spreadsheets.py, so the coal loader builds the same files.
It keeps the folder structure below the input folder, so blob/coal-chute/AU/LumpsAndSons_2026-11-27.csv becomes
<output>/coal-chute/AU/LumpsAndSons_2026-11-27.xlsx.

Usage (from the data folder):
    .venv/Scripts/python tools/coal_csv_to_xlsx.py <generator output>/blob <output folder>
"""

from __future__ import annotations

import argparse
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from northpoleloader.spreadsheets import SUPPLIERS, convert  # noqa: E402


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("input", type=Path, help="Folder that contains coal-chute/ (the generator's blob folder)")
    parser.add_argument("output", type=Path, help="Folder to write the .xlsx files to")
    args = parser.parse_args()
    files = sorted(p for p in args.input.rglob("*.csv") if p.stem.split("_")[0] in SUPPLIERS)
    for csv_path in files:
        xlsx_path = args.output / csv_path.relative_to(args.input).with_suffix(".xlsx")
        xlsx_path.parent.mkdir(parents=True, exist_ok=True)
        xlsx_path.write_bytes(convert(csv_path.read_bytes(), csv_path.name))
        print(xlsx_path)
    print(f"{len(files)} files converted")


if __name__ == "__main__":
    main()
