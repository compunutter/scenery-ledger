#!/usr/bin/env python3
"""Rebuild data/airports.tsv.gz from the OurAirports airports.csv snapshot.

Keeps four-letter idents only, and shortens names the same way NameCleaner does.
The committed gzip is what the app embeds. Run this when the catalogue should move on.
"""

from __future__ import annotations

import csv
import gzip
import io
import sys
import urllib.request
from pathlib import Path

SOURCE = "https://davidmegginson.github.io/ourairports-data/airports.csv"
ROOT = Path(__file__).resolve().parents[1]
OUTPUT = ROOT / "data" / "airports.tsv.gz"

SUFFIXES = (
    " International Airport",
    " Intl Airport",
    " International",
    " Airport",
    " Airfield",
    " Aerodrome",
    " Airstrip",
    " Air Base",
    " Airbase",
    " Heliport",
    " Helipad",
)


def clean_name(name: str) -> str:
    original = name.strip()
    cleaned = original
    changed = True
    while changed and cleaned:
        changed = False
        for suffix in SUFFIXES:
            if len(cleaned) > len(suffix) + 1 and cleaned.lower().endswith(suffix.lower()):
                cleaned = cleaned[: -len(suffix)].strip(" -,")
                changed = True
    return cleaned or original


def cell(value: str) -> str:
    return value.replace("\t", " ").replace("\r", " ").replace("\n", " ").strip()


def main() -> int:
    print(f"Downloading {SOURCE}", file=sys.stderr)
    with urllib.request.urlopen(SOURCE, timeout=120) as response:
        raw = response.read()
    text = raw.decode("utf-8-sig")
    rows: list[tuple[str, str, str, str, str, str]] = []
    for record in csv.DictReader(io.StringIO(text)):
        ident = (record.get("ident") or "").strip().upper()
        if len(ident) != 4 or not ident.isalpha():
            continue
        lat = (record.get("latitude_deg") or "").strip()
        lon = (record.get("longitude_deg") or "").strip()
        if not lat or not lon:
            continue
        try:
            lat_n = f"{float(lat):.5f}"
            lon_n = f"{float(lon):.5f}"
        except ValueError:
            continue
        rows.append(
            (
                ident,
                cell(clean_name(record.get("name") or "")),
                lat_n,
                lon_n,
                cell(record.get("iso_country") or ""),
                cell(record.get("municipality") or ""),
            )
        )

    rows.sort(key=lambda row: row[0])
    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    with gzip.open(OUTPUT, "wt", encoding="utf-8", newline="\n") as handle:
        handle.write("# icao\tname\tlat\tlon\tcountry\tmunicipality\n")
        for row in rows:
            handle.write("\t".join(row) + "\n")
    print(f"Wrote {len(rows)} airports to {OUTPUT}", file=sys.stderr)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
