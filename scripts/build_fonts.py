#!/usr/bin/env python3
"""
Build cross-platform embedded MiSans font bundle for DayNew (Windows WPF + Android Compose).

Font source:
  - MiSans (static TTFs extracted from local MiSans.zip)
    Designed by Xiaomi / Hanyi Fonts, free for commercial use.
    Single unified font family covering Latin, numerals (native OpenType `tnum`), and CJK.

Three bundled static weights (normalized usWeightClass for consistent WPF & Android matching):
  - Medium    (usWeightClass=500) <- MiSans-Demibold.ttf (original 450)
  - Bold      (usWeightClass=700) <- MiSans-Bold.ttf     (original 630)
  - ExtraBold (usWeightClass=800) <- MiSans-Heavy.ttf    (original 700)

Usage:
  python scripts/build_fonts.py [--source-zip <path>] [--cache-dir <dir>]
"""

from __future__ import annotations

import argparse
import io
import re
import shutil
import sys
import tempfile
import urllib.request
import zipfile
from pathlib import Path

from fontTools import subset
from fontTools.ttLib import TTFont

REPO_ROOT = Path(__file__).resolve().parent.parent
WIN_OUT = REPO_ROOT / "src" / "DayNew.App" / "Assets" / "Fonts"
ANDROID_OUT = REPO_ROOT / "android" / "app" / "src" / "main" / "res" / "font"

DEFAULT_SOURCE_ZIP = Path("MiSans.zip")
HANZI_8105_URL = (
    "https://raw.githubusercontent.com/mozillazg/pinyin-data/master/kMandarin_8105.txt"
)

FAMILY_NAME = "MiSans DayNew"
WEIGHT_SPECS = [
    ("medium", "Medium", 500, "MiSans/ttf/MiSans-Demibold.ttf"),
    ("bold", "Bold", 700, "MiSans/ttf/MiSans-Bold.ttf"),
    ("heavy", "ExtraBold", 800, "MiSans/ttf/MiSans-Heavy.ttf"),
]

# Keep essential horizontal UI layout features including `tnum` (tabular numerals)
# without pulling in vertical/fullwidth/ruby alternate glyph closures.
LAYOUT_FEATURES = ["tnum", "calt", "case", "ccmp", "liga", "kern", "mark", "mkmk"]


def download(url: str, dest: Path) -> Path:
    if dest.exists() and dest.stat().st_size > 0:
        print(f"[cache] {dest.name} ({dest.stat().st_size:,} bytes)")
        return dest
    print(f"[download] {url}")
    req = urllib.request.Request(url, headers={"User-Agent": "DayNew-FontBuilder/2.0"})
    tmp = dest.with_suffix(dest.suffix + ".part")
    with urllib.request.urlopen(req, timeout=180) as resp, open(tmp, "wb") as out:
        while True:
            chunk = resp.read(256 * 1024)
            if not chunk:
                break
            out.write(chunk)
    tmp.replace(dest)
    print(f"  -> saved {dest.stat().st_size:,} bytes")
    return dest


def collect_unicodes(hanzi_8105_path: Path) -> set[int]:
    chars: set[int] = set()

    # 1. Basic ASCII, Latin-1, typography, arrows, box drawing, symbols, CJK punctuation, fullwidth forms
    for start, end in [
        (0x0020, 0x007E),
        (0x00A0, 0x00FF),
        (0x2000, 0x206F),
        (0x2190, 0x21FF),
        (0x2500, 0x257F),
        (0x25A0, 0x25FF),
        (0x2600, 0x26FF),
        (0x2700, 0x27BF),
        (0x3000, 0x303F),
        (0xFF00, 0xFFEF),
    ]:
        chars.update(range(start, end + 1))

    # 2. Full GB2312 (0xA1-0xF7 x 0xA1-0xFE)
    for lead in range(0xA1, 0xF8):
        for trail in range(0xA1, 0xFF):
            try:
                ch = bytes([lead, trail]).decode("gb2312")
                if len(ch) == 1:
                    chars.add(ord(ch))
            except UnicodeDecodeError:
                pass

    # 3. General Standard Chinese Characters Table (8105 chars)
    text_8105 = hanzi_8105_path.read_text(encoding="utf-8", errors="ignore")
    count_8105 = 0
    for m in re.finditer(r"U\+([0-9A-Fa-f]{4,6})\s*:", text_8105):
        chars.add(int(m.group(1), 16))
        count_8105 += 1
    if count_8105 < 8105:
        raise RuntimeError(f"Expected >= 8105 entries in kMandarin_8105.txt, got {count_8105}")

    # 4. Scan all app source/XAML/XML files so zero UI characters are missing
    scan_roots = [
        REPO_ROOT / "src" / "DayNew.App",
        REPO_ROOT / "android" / "app" / "src" / "main",
    ]
    scan_exts = {".cs", ".xaml", ".kt", ".xml", ".json", ".md"}
    for root in scan_roots:
        if not root.exists():
            continue
        for p in root.rglob("*"):
            if not p.is_file() or p.suffix.lower() not in scan_exts:
                continue
            parts = set(p.parts)
            if "bin" in parts or "obj" in parts or "build" in parts:
                continue
            try:
                content = p.read_text(encoding="utf-8", errors="ignore")
            except OSError:
                continue
            for ch in content:
                cp = ord(ch)
                if cp >= 0x0020 and not (0xE000 <= cp <= 0xF8FF):
                    chars.add(cp)

    cjk_count = sum(
        1
        for cp in chars
        if (0x4E00 <= cp <= 0x9FFF)
        or (0x3400 <= cp <= 0x4DBF)
        or (0x20000 <= cp <= 0x323AF)
    )
    print(f"[charset] total={len(chars):,}, 8105_table={count_8105:,}, cjk_ideographs={cjk_count:,}")
    if cjk_count < 8105:
        raise RuntimeError(f"Expected >= 8105 CJK ideographs, got {cjk_count}")
    return chars


def set_name_records(
    font: TTFont,
    family: str,
    subfamily: str,
    ps_name: str,
    full_name: str,
    unique_id: str,
) -> None:
    name_tbl = font["name"]
    records = {
        1: family,
        2: subfamily,
        3: unique_id,
        4: full_name,
        6: ps_name,
        16: family,
        17: subfamily,
    }
    for name_id in records:
        name_tbl.removeNames(nameID=name_id)
    for name_id, value in records.items():
        name_tbl.setName(value, name_id, 3, 1, 0x0409)
        name_tbl.setName(value, name_id, 1, 0, 0)


def normalize_weight_flags(font: TTFont, weight_class: int) -> None:
    os2 = font["OS/2"]
    os2.usWeightClass = weight_class
    os2.usWidthClass = 5  # Normal width

    sel = os2.fsSelection
    sel &= ~(1 << 0)  # clear ITALIC
    sel &= ~(1 << 5)  # clear BOLD
    sel &= ~(1 << 6)  # clear REGULAR
    if weight_class == 700:
        sel |= 1 << 5
    elif weight_class == 400:
        sel |= 1 << 6
    os2.fsSelection = sel

    head = font["head"]
    mac = head.macStyle
    mac &= ~(1 << 0)
    mac &= ~(1 << 1)
    if weight_class == 700:
        mac |= 1 << 0
    head.macStyle = mac


def verify_font(label: str, path: Path) -> None:
    tt = TTFont(str(path))
    os2 = tt["OS/2"]
    hhea = tt["hhea"]
    upm = tt["head"].unitsPerEm
    nm = tt["name"]
    fam = nm.getDebugName(16) or nm.getDebugName(1)
    sub = nm.getDebugName(17) or nm.getDebugName(2)
    glyph_count = len(tt.getGlyphOrder())
    feats = set()
    if "GSUB" in tt and tt["GSUB"].table.FeatureList:
        for fr in tt["GSUB"].table.FeatureList.FeatureRecord:
            feats.add(fr.FeatureTag)
    has_tnum = "tnum" in feats
    print(
        f"  {label:20s} | {path.stat().st_size / 1024 / 1024:5.2f} MB | glyphs={glyph_count:5d} "
        f"| fam='{fam}' sub='{sub}' wt={os2.usWeightClass} "
        f"| typo={os2.sTypoAscender/upm:.3f}/{os2.sTypoDescender/upm:.3f} "
        f"| hhea={hhea.ascender/upm:.3f}/{hhea.descender/upm:.3f} "
        f"| tnum={has_tnum} | feats={sorted(feats)}"
    )
    tt.close()
    if not has_tnum:
        raise RuntimeError(f"Expected OpenType 'tnum' feature to be preserved in {path.name}")


def subset_misans(raw_bytes: bytes, dst_path: Path, unicodes: set[int], subfamily: str, weight_class: int) -> None:
    options = subset.Options()
    options.layout_features = list(LAYOUT_FEATURES)
    options.name_IDs = ["*"]
    options.notdef_outline = True
    options.recalc_bounds = True
    options.recalc_timestamp = False
    options.drop_tables = []

    font = TTFont(io.BytesIO(raw_bytes))
    subsetter = subset.Subsetter(options=options)
    subsetter.populate(unicodes=unicodes)
    subsetter.subset(font)

    ps_name = f"MiSansDayNew-{subfamily}"
    full_name = f"{FAMILY_NAME} {subfamily}"
    unique_id = f"DayNew:MiSans:{subfamily}"
    set_name_records(font, FAMILY_NAME, subfamily, ps_name, full_name, unique_id)
    normalize_weight_flags(font, weight_class)

    font.save(str(dst_path))
    font.close()


def write_notices(target_dir: Path) -> None:
    notice = """DayNew Bundled Font Notice
==========================

DayNew embeds MiSans (static TTF, subsetted) across both Windows (WPF) and
Android (Jetpack Compose).

- Family Name (normalized): MiSans DayNew
- Source: MiSans by Xiaomi / Hanyi Fonts (https://hyperos.mi.com/font/zh/)
- License: MiSans Font Intellectual Property License Agreement (free for
  personal and commercial use; redistribution/embedding allowed subject to
  original terms).
- Weights bundled:
  * misans_medium.ttf    (usWeightClass=500, from MiSans-Demibold.ttf / 450)
  * misans_bold.ttf      (usWeightClass=700, from MiSans-Bold.ttf     / 630)
  * misans_heavy.ttf     (usWeightClass=800, from MiSans-Heavy.ttf    / 700)
- Subsetting: GB2312 + General Standard Chinese Characters (8105) + common
  symbols/punctuation + all DayNew UI characters, preserving OpenType `tnum`
  (tabular numerals) and horizontal UI layout features.
"""
    (target_dir / "FONT-NOTICE.txt").write_text(notice, encoding="utf-8")
    ofl_notice = target_dir / "OFL-NOTICE.txt"
    if ofl_notice.exists():
        ofl_notice.write_text(
            "Superseded by MiSans — see FONT-NOTICE.txt for the active bundled font notice.\n",
            encoding="utf-8",
        )


def main() -> int:
    parser = argparse.ArgumentParser(description="Build DayNew bundled MiSans fonts")
    parser.add_argument(
        "--source-zip",
        type=Path,
        default=DEFAULT_SOURCE_ZIP,
        help="Path to local MiSans.zip archive",
    )
    parser.add_argument(
        "--cache-dir",
        type=Path,
        default=Path(tempfile.gettempdir()) / "daynew-font-build-cache",
        help="Directory for caching downloaded character table outside the repo",
    )
    args = parser.parse_args()

    if not args.source_zip.exists():
        raise FileNotFoundError(f"MiSans archive not found: {args.source_zip}")

    args.cache_dir.mkdir(parents=True, exist_ok=True)
    hanzi_path = download(HANZI_8105_URL, args.cache_dir / "kMandarin_8105.txt")
    unicodes = collect_unicodes(hanzi_path)

    WIN_OUT.mkdir(parents=True, exist_ok=True)
    ANDROID_OUT.mkdir(parents=True, exist_ok=True)

    print(f"\n[build] Reading {args.source_zip} ...")
    total_bytes = 0
    with zipfile.ZipFile(args.source_zip) as zf:
        for key, subfamily, weight_class, zip_member in WEIGHT_SPECS:
            raw_bytes = zf.read(zip_member)
            out_name = f"misans_{key}.ttf"
            win_path = WIN_OUT / out_name
            android_path = ANDROID_OUT / out_name
            print(f"[subset] {zip_member} ({len(raw_bytes) / 1024 / 1024:.2f} MB) -> {out_name}")
            subset_misans(raw_bytes, win_path, unicodes, subfamily, weight_class)
            shutil.copy2(win_path, android_path)
            total_bytes += win_path.stat().st_size

    write_notices(WIN_OUT)

    print("\n[verify] Output font metrics:")
    for key, _, _, _ in WEIGHT_SPECS:
        verify_font(f"misans_{key}.ttf", WIN_OUT / f"misans_{key}.ttf")

    print(f"\n[done] Total bundle size per platform: {total_bytes / (1024 * 1024):.2f} MB ({total_bytes:,} bytes)")
    print(f"  Windows: {WIN_OUT}")
    print(f"  Android: {ANDROID_OUT}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
