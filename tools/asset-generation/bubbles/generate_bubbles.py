#!/usr/bin/env python3
"""
DesktopCar Original Pixel Art Emotion Bubbles Generator
=======================================================
Generates 32 original pixel-art emotion bubbles at both 16x16 and 32x32
resolutions using strict binary alpha (0 or 255), zero anti-aliasing,
zero magenta (#FF00FF), and a unified retro game palette.

Also generates 5 evaluation preview sheets and manifest.json.
"""

from __future__ import annotations

import json
import math
from pathlib import Path
from typing import Dict, List, Optional, Sequence, Tuple

from PIL import Image, ImageDraw, ImageFont

SCRIPT_DIR = Path(__file__).resolve().parent
ROOT_DIR = SCRIPT_DIR.parent
OUT_16 = ROOT_DIR / "16x16"
OUT_32 = ROOT_DIR / "32x32"
OUT_PREVIEWS = ROOT_DIR / "previews"
PALETTE_PATH = SCRIPT_DIR / "palette.json"
CAR_ASSETS_ROOT = SCRIPT_DIR.parents[2] / "src" / "DesktopCar.Spike" / "assets" / "cars"


# ---------------------------------------------------------------------------
# Metadata for all 32 emotion bubbles (8 categories x 4 icons)
# ---------------------------------------------------------------------------
BUBBLE_SPECS: List[Dict[str, str]] = [
    # A - HAPPY
    {"id": "01", "category": "HAPPY", "category_tr": "Mutluluk", "file": "happy_smile.png", "desc": "Warm smiling face"},
    {"id": "02", "category": "HAPPY", "category_tr": "Mutluluk", "file": "happy_laugh.png", "desc": "Laughing face with closed eyes"},
    {"id": "03", "category": "HAPPY", "category_tr": "Mutluluk", "file": "happy_star.png", "desc": "Bright golden 5-point star"},
    {"id": "04", "category": "HAPPY", "category_tr": "Mutluluk", "file": "happy_sparkle.png", "desc": "Multi-size golden sparkles"},
    # B - LOVE
    {"id": "05", "category": "LOVE", "category_tr": "Sevgi", "file": "love_heart.png", "desc": "Glossy red pixel heart"},
    {"id": "06", "category": "LOVE", "category_tr": "Sevgi", "file": "love_double_heart.png", "desc": "Large and small pink hearts"},
    {"id": "07", "category": "LOVE", "category_tr": "Sevgi", "file": "love_kiss.png", "desc": "Kissing face with tiny heart"},
    {"id": "08", "category": "LOVE", "category_tr": "Sevgi", "file": "love_blush.png", "desc": "Shy blushing face"},
    # C - ANGRY
    {"id": "09", "category": "ANGRY", "category_tr": "Öfke", "file": "angry_face.png", "desc": "Furrowed red angry face"},
    {"id": "10", "category": "ANGRY", "category_tr": "Öfke", "file": "angry_exclamation.png", "desc": "Bold red exclamation mark"},
    {"id": "11", "category": "ANGRY", "category_tr": "Öfke", "file": "angry_fire.png", "desc": "Yellow-orange-red pixel flame"},
    {"id": "12", "category": "ANGRY", "category_tr": "Öfke", "file": "angry_symbol.png", "desc": "Comic anger vein cross"},
    # D - SLEEPY
    {"id": "13", "category": "SLEEPY", "category_tr": "Uyku", "file": "sleepy_zzz.png", "desc": "Ascending pixel Z letters"},
    {"id": "14", "category": "SLEEPY", "category_tr": "Uyku", "file": "sleepy_moon.png", "desc": "Crescent moon and star"},
    {"id": "15", "category": "SLEEPY", "category_tr": "Uyku", "file": "sleepy_yawn.png", "desc": "Drowsy yawning face"},
    {"id": "16", "category": "SLEEPY", "category_tr": "Uyku", "file": "sleepy_dream.png", "desc": "Peaceful sleeping face"},
    # E - CURIOUS
    {"id": "17", "category": "CURIOUS", "category_tr": "Merak", "file": "curious_question.png", "desc": "Sky-blue question mark"},
    {"id": "18", "category": "CURIOUS", "category_tr": "Merak", "file": "curious_search.png", "desc": "Diagonal pixel magnifying glass"},
    {"id": "19", "category": "CURIOUS", "category_tr": "Merak", "file": "curious_bulb.png", "desc": "Glowing yellow lightbulb"},
    {"id": "20", "category": "CURIOUS", "category_tr": "Merak", "file": "curious_thinking.png", "desc": "Three thinking ellipsis dots"},
    # F - SCARED
    {"id": "21", "category": "SCARED", "category_tr": "Korku", "file": "scared_sweat.png", "desc": "Glossy blue sweat drop"},
    {"id": "22", "category": "SCARED", "category_tr": "Korku", "file": "scared_surprise.png", "desc": "Wide-eyed surprised face"},
    {"id": "23", "category": "SCARED", "category_tr": "Korku", "file": "scared_shiver.png", "desc": "Shivering face with motion lines"},
    {"id": "24", "category": "SCARED", "category_tr": "Korku", "file": "scared_panic.png", "desc": "Panicked screaming face"},
    # G - SAD
    {"id": "25", "category": "SAD", "category_tr": "Üzüntü", "file": "sad_tear.png", "desc": "Sad face with blue teardrop"},
    {"id": "26", "category": "SAD", "category_tr": "Üzüntü", "file": "sad_broken_heart.png", "desc": "Cracked broken red heart"},
    {"id": "27", "category": "SAD", "category_tr": "Üzüntü", "file": "sad_rain.png", "desc": "Rain cloud with blue drops"},
    {"id": "28", "category": "SAD", "category_tr": "Üzüntü", "file": "sad_lonely.png", "desc": "Downcast lonely face"},
    # H - PLAYFUL
    {"id": "29", "category": "PLAYFUL", "category_tr": "Eğlence", "file": "playful_music.png", "desc": "Colorful beamed music notes"},
    {"id": "30", "category": "PLAYFUL", "category_tr": "Eğlence", "file": "playful_confetti.png", "desc": "Festive confetti burst"},
    {"id": "31", "category": "PLAYFUL", "category_tr": "Eğlence", "file": "playful_trophy.png", "desc": "Gleaming golden trophy"},
    {"id": "32", "category": "PLAYFUL", "category_tr": "Eğlence", "file": "playful_race.png", "desc": "Checkered racing flag"},
]


def load_palette() -> Dict[str, Tuple[int, int, int, int]]:
    data = json.loads(PALETTE_PATH.read_text(encoding="utf-8"))
    return {k: tuple(v["rgba"]) for k, v in data["colors"].items()}


# ---------------------------------------------------------------------------
# Discrete Pixel Canvas Helper (zero anti-aliasing, strictly palette-based)
# ---------------------------------------------------------------------------
class PixelCanvas:
    def __init__(self, width: int, height: int, palette: Dict[str, Tuple[int, int, int, int]]):
        self.w = width
        self.h = height
        self.palette = palette
        self.grid: List[List[str]] = [["." for _ in range(width)] for _ in range(height)]

    def px(self, x: int, y: int, ch: str) -> None:
        if 0 <= x < self.w and 0 <= y < self.h:
            self.grid[y][x] = ch

    def get(self, x: int, y: int) -> str:
        if 0 <= x < self.w and 0 <= y < self.h:
            return self.grid[y][x]
        return "."

    def rect(self, x0: int, y0: int, x1: int, y1: int, ch: str) -> None:
        for y in range(y0, y1 + 1):
            for x in range(x0, x1 + 1):
                self.px(x, y, ch)

    def hline(self, x0: int, x1: int, y: int, ch: str) -> None:
        for x in range(min(x0, x1), max(x0, x1) + 1):
            self.px(x, y, ch)

    def vline(self, x: int, y0: int, y1: int, ch: str) -> None:
        for y in range(min(y0, y1), max(y0, y1) + 1):
            self.px(x, y, ch)

    def line(self, x0: int, y0: int, x1: int, y1: int, ch: str) -> None:
        dx = abs(x1 - x0)
        dy = -abs(y1 - y0)
        sx = 1 if x0 < x1 else -1
        sy = 1 if y0 < y1 else -1
        err = dx + dy
        x, y = x0, y0
        while True:
            self.px(x, y, ch)
            if x == x1 and y == y1:
                break
            e2 = 2 * err
            if e2 >= dy:
                err += dy
                x += sx
            if e2 <= dx:
                err += dx
                y += sy

    def stamp(self, ox: int, oy: int, rows: Sequence[str], skip: str = " ") -> None:
        for dy, row in enumerate(rows):
            for dx, ch in enumerate(row):
                if ch != skip and ch != ".":
                    self.px(ox + dx, oy + dy, ch)

    def ellipse(self, cx: float, cy: float, rx: float, ry: float, ch: str) -> None:
        for y in range(self.h):
            for x in range(self.w):
                nx = (x - cx) / rx
                ny = (y - cy) / ry
                if (nx * nx) + (ny * ny) <= 1.0:
                    self.px(x, y, ch)

    def to_image(self) -> Image.Image:
        img = Image.new("RGBA", (self.w, self.h), (0, 0, 0, 0))
        pixels = img.load()
        for y in range(self.h):
            for x in range(self.w):
                pixels[x, y] = self.palette[self.grid[y][x]]
        return img


def composite_symbol_with_outline(
    base: PixelCanvas,
    sym: PixelCanvas,
    outline_ch: str = "O",
    skip_outline_chars: Sequence[str] = (),
) -> None:
    """Draws sym onto base, adding a 4-connected outline around non-transparent sym pixels."""
    skip_set = set(skip_outline_chars)
    # 1) Outline pixels first
    for y in range(sym.h):
        for x in range(sym.w):
            ch = sym.grid[y][x]
            if ch != ".":
                continue
            has_neighbor = False
            for nx, ny in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)):
                nch = sym.get(nx, ny)
                if nch != "." and nch not in skip_set:
                    has_neighbor = True
                    break
            if has_neighbor:
                base.px(x, y, outline_ch)
    # 2) Symbol pixels on top
    for y in range(sym.h):
        for x in range(sym.w):
            ch = sym.grid[y][x]
            if ch != ".":
                base.px(x, y, ch)


# ---------------------------------------------------------------------------
# BASE SPEECH BUBBLES (16x16 and 32x32)
# ---------------------------------------------------------------------------
BUBBLE_16_BASE = [
    "..OOOOOOOOOOOO..",
    ".OHHHHHHHHHHHBO.",
    "OHBBBBBBBBBBBBwO",
    "OHBBBBBBBBBBBBwO",
    "OHBBBBBBBBBBBBwO",
    "OHBBBBBBBBBBBBwO",
    "OHBBBBBBBBBBBBwO",
    "OHBBBBBBBBBBBBwO",
    "OHBBBBBBBBBBBBwO",
    "OHBBBBBBBBBBBBwO",
    "OBBBBBBBBBBBBBSO",
    ".OwBBBwwwwwwSSO.",
    "..OBBSOOOOOOOO..",
    "..OBSO..........",
    "..OSO...........",
    "..OO............",
]


def make_base_bubble_16(palette: Dict[str, Tuple[int, int, int, int]]) -> PixelCanvas:
    c = PixelCanvas(16, 16, palette)
    for y, row in enumerate(BUBBLE_16_BASE):
        for x, ch in enumerate(row):
            c.px(x, y, ch)
    return c


def make_base_bubble_32(palette: Dict[str, Tuple[int, int, int, int]]) -> PixelCanvas:
    c = PixelCanvas(32, 32, palette)
    # Fill interior body
    c.rect(2, 2, 29, 23, "B")
    c.rect(4, 1, 27, 24, "B")
    c.rect(1, 4, 30, 21, "B")

    # Top-left bright light highlight
    c.hline(4, 27, 1, "H")
    c.hline(2, 27, 2, "H")
    c.px(2, 3, "H")
    c.vline(1, 4, 19, "H")

    # Subtle bottom-right inner shadow (warm shade + cool slate edge)
    c.vline(29, 4, 22, "w")
    c.vline(30, 6, 21, "S")
    c.hline(2, 28, 23, "w")
    c.px(29, 22, "S")
    c.px(28, 23, "S")
    c.px(29, 23, "S")
    c.hline(4, 27, 24, "S")
    c.hline(5, 9, 24, "B")  # Open into tail smoothly
    c.px(10, 24, "w")

    # Crisp 1px dark navy rounded outline
    c.hline(4, 27, 0, "O")
    c.hline(2, 3, 1, "O")
    c.hline(28, 29, 1, "O")
    c.px(1, 2, "O")
    c.px(30, 2, "O")
    c.px(1, 3, "O")
    c.px(30, 3, "O")
    c.vline(0, 4, 21, "O")
    c.vline(31, 4, 21, "O")
    c.px(1, 22, "O")
    c.px(30, 22, "O")
    c.px(1, 23, "O")
    c.px(30, 23, "O")
    c.hline(2, 3, 24, "O")
    c.hline(28, 29, 24, "O")
    c.px(4, 25, "O")
    c.hline(11, 27, 25, "O")

    # Tapered comic tail pointing down-left toward car
    tail_rows = [
        (25, "OBBBBwS"),
        (26, "OBBBwSO"),
        (27, "OBBwSO."),
        (28, "OBwSO.."),
        (29, "OwSO..."),
        (30, "OSO...."),
        (31, "OO....."),
    ]
    for y, pattern in tail_rows:
        for dx, ch in enumerate(pattern):
            if ch != ".":
                c.px(4 + dx, y, ch)
    return c


# ---------------------------------------------------------------------------
# 16x16 HANDCRAFTED PIXEL ART (12 cols x 9 rows centered at x=2..13, y=2..10,
# or 14x11 at x=1..14, y=1..11 for tall icons)
# Space ' ' leaves bubble background untouched.
# ---------------------------------------------------------------------------
ICONS_16: Dict[str, Tuple[int, int, List[str]]] = {
    # A — HAPPY
    "happy_smile.png": (3, 1, [
        "  OOOOOO  ",
        " OyyYYYYO ",
        "OyYYYYYYYO",
        "OYYOYYOYYO",
        "OYPYYYYPYO",
        "OYYOYYOYYO",
        "OYYDOODYYO",
        " ODYYYYDO ",
        "  OOOOOO  ",
    ]),
    "happy_laugh.png": (3, 1, [
        "  OOOOOO  ",
        " OyyYYYYO ",
        "OyOYYYYOYO",
        "OYOYOOYOYO",
        "OYPYYYYPYO",
        "OYYOOOOYYO",
        "OYDRPPRYYO",
        " ODDrrDDO ",
        "  OOOOOO  ",
    ]),
    "happy_star.png": (3, 1, [
        "    OO    ",
        " a  OyO   ",
        "   OyYYO  ",
        "OOOyyYYOOO",
        "OyyYYYYYDO",
        " OYYYYYDO ",
        "  OYYYDO  ",
        " OYYOOYYO ",
        " ODO  ODO ",
        " OO    OO ",
    ]),
    "happy_sparkle.png": (2, 1, [
        "    O       ",
        "   OyO   a  ",
        "  OyHyO aHa ",
        "   OYO   a  ",
        "    O    O  ",
        "  a     ONO ",
        " aHa   ONyNO",
        "  a     ONO ",
        "         O  ",
    ]),

    # B — LOVE
    "love_heart.png": (3, 2, [
        " OOO  OOO ",
        "OLLROORRO ",
        "OLHRRRRRRO",
        "ORRRRRRRrO",
        "ORRRRRRRrO",
        " ORRRRRrO ",
        "  ORRRrO  ",
        "   ORrO   ",
        "    OO    ",
    ]),
    "love_double_heart.png": (2, 1, [
        "       OO OO",
        "      OPPOPO",
        "      OPPPqO",
        " OO OO OPPqO",
        "OpPPOPO OqO ",
        "OpHPPPPqOO  ",
        "OPPPPPPqO   ",
        " OPPPPqO    ",
        "  OPPqO     ",
        "   OO       ",
    ]),
    "love_kiss.png": (2, 1, [
        "  OOOOO     ",
        " OyyYYYO    ",
        "OyYYYYYYO   ",
        "OYOYOOYYO   ",
        "OYPYYYYPO R ",
        "OYYYYOOYORHR",
        "OYYYYOOYO R ",
        " ODDYYDDO   ",
        "  OOOOO     ",
    ]),
    "love_blush.png": (3, 1, [
        "  OOOOOO  ",
        " OyyYYYYO ",
        "OyYYYYYYYO",
        "OYYOYYOYYO",
        "OPPYYYYPPO",
        "OPpYOOYpPO",
        "OYYYYYYYYO",
        " ODDYYDDO ",
        "  OOOOOO  ",
    ]),

    # C — ANGRY
    "angry_face.png": (3, 1, [
        "  OOOOOO  ",
        " OLLRRRRO ",
        "OLRRRRRRRO",
        "ORORRRRORO",
        "ORROOORRrO",
        "ORRRRRRRrO",
        "ORROOOORrO",
        " OrrRRrrO ",
        "  OOOOOO  ",
    ]),
    "angry_exclamation.png": (5, 1, [
        " OOOO ",
        "OLRRRO",
        "OLRRrO",
        "ORRRrO",
        "ORRRrO",
        " OrrrO",
        "  OO  ",
        " OLRRO",
        " ORrrO",
        "  OO  ",
    ]),
    "angry_fire.png": (3, 1, [
        "    O   R ",
        "   ORO    ",
        "   ORNO   ",
        "  ORNNRO  ",
        " ORNYYNRO ",
        "ORNYYyNNRO",
        "ORNyHHYNrO",
        "ORNNYYNNrO",
        " ORrrrrRO ",
        "  OOOOOO  ",
    ]),
    "angry_symbol.png": (3, 2, [
        "  OO  OO  ",
        "  OR  RO  ",
        "OORROORROO",
        "          ",
        "OORROORROO",
        "  OR  RO  ",
        "  OO  OO  ",
    ]),

    # D — SLEEPY
    "sleepy_zzz.png": (2, 1, [
        "      OOOOOO",
        "      OVVVvO",
        "       OOVvO",
        "  OOOO  OVvO",
        "  OUUuO OVVv",
        "   OUuO OOOO",
        " OOUUuO     ",
        " OCCCcO     ",
        "  OCcO      ",
        " OCCCcO     ",
    ]),
    "sleepy_moon.png": (2, 1, [
        "   OOOO     ",
        "  OyyYYO  H ",
        " OyYYO   aHa",
        " OYYO     H ",
        " OYYO    y  ",
        " OYYO       ",
        " OYYDO  O   ",
        "  OYYDOOYO  ",
        "   OODDDYO  ",
        "    OOOOO   ",
    ]),
    "sleepy_yawn.png": (3, 1, [
        "  OOOOOO  ",
        " OyyYYYYO ",
        "OyYYYYYYYO",
        "OYOOYYOOYO",
        "OYYYYYYYYO",
        "OYYOOOOYYO",
        "OYDORROYYO",
        " ODDPPDDO ",
        "  OOOOOO  ",
    ]),
    "sleepy_dream.png": (2, 2, [
        "  OOOOOO  U ",
        " OyyYYYYOaHa",
        "OyYYYYYYYOa ",
        "OYYYYYYYYO  ",
        "OYOOYYOOYO  ",
        "OYPYYYYPYO  ",
        "OYYYOOYYYO  ",
        " ODDYYDDO   ",
        "  OOOOOO    ",
    ]),

    # E — CURIOUS
    "curious_question.png": (4, 1, [
        "  OOOOO ",
        " OaUUUUO",
        "OaUOOOUO",
        " OUO OUO",
        "  O OUUO",
        "   OUuO ",
        "   OUuO ",
        "    OO  ",
        "   OaUO ",
        "    OO  ",
    ]),
    "curious_search.png": (2, 1, [
        "  OOOOO     ",
        " OaHHaUO    ",
        "OaHaaUUUO   ",
        "OaaaUUUUO   ",
        "OaaUUUUuO   ",
        " OUUUUuO    ",
        "  OOOOONO   ",
        "      ONnO  ",
        "       ONnO ",
        "        OO  ",
    ]),
    "curious_bulb.png": (2, 1, [
        "  Y  OO  Y  ",
        "   OyyYYO   ",
        "Y OyHYYYYO Y",
        "  OyYYYYYO  ",
        "   OYYYYO   ",
        "    OYYO    ",
        "   OSSgSO   ",
        "    OddO    ",
        "    OOOO    ",
    ]),
    "curious_thinking.png": (2, 4, [
        " O  OO  OO  ",
        "OaOOVVOOCcO ",
        " O  OO  OO  ",
    ]),

    # F — SCARED
    "scared_sweat.png": (4, 1, [
        "   OO   ",
        "  OaUO  ",
        "  OaUO  ",
        " OaHUUO ",
        "OaHUUUUO",
        "OaUUUUuO",
        "OUUUUUuO",
        " OUUUuO ",
        "  OOOO  ",
    ]),
    "scared_surprise.png": (3, 1, [
        "  OOOOOO  ",
        " OyyYYYYO ",
        "OyHOYYOHO ",
        "OYHOYYOHYO",
        "OYYOYYOYYO",
        "OYYYOOYYYO",
        "OYYORROYYO",
        " ODDYYDDO ",
        "  OOOOOO  ",
    ]),
    "scared_shiver.png": (2, 1, [
        "  OOOOOOO   ",
        " OaaaffffO  ",
        "UOfOOYYOOfaU",
        " OfOfOOfaO  ",
        "UOfffffffaOU",
        " OfOYOYOfaO ",
        "UOfOYYYOfaOU",
        "  OaaSSaaO  ",
        "   OOOOOO   ",
    ]),
    "scared_panic.png": (3, 1, [
        "  OOOOOO  ",
        " OaaUUaaO ",
        "OaHOffOHaO",
        "OfHOYYOHfO",
        "OfYYOOYYfO",
        "OfYORROYfO",
        "OfYORROYfO",
        " OafOOfaO ",
        "  OOOOOO  ",
    ]),

    # G — SAD
    "sad_tear.png": (3, 1, [
        "  OOOOOO  ",
        " OffffffO ",
        "OfOafffOfO",
        "OfaOaaOafO",
        "OffaOOaUfO",
        "OffffOOaUO",
        "OfOaaaaOfO",
        " OaaSSaaO ",
        "  OOOOOO  ",
    ]),
    "sad_broken_heart.png": (2, 2, [
        " OOO   OOO ",
        "OLLRO ORRO ",
        "OLHRROORrO ",
        "ORRRRORrrO ",
        "ORRRORrrO  ",
        " ORRROrrO  ",
        "  ORRORO   ",
        "   OO OO   ",
    ]),
    "sad_rain.png": (2, 2, [
        "    OOOO    ",
        "  OOHHHHOO  ",
        " OHHHHHHHHO ",
        " OHSSSSSSSO ",
        "  OOOOOOOO  ",
        "  a  a   a  ",
        "  U  U   U  ",
        "    a  a    ",
        "    U  U    ",
    ]),
    "sad_lonely.png": (3, 2, [
        "  OOOOOO  ",
        " OaSSSSaO ",
        "OafHHHHfaO",
        "OafOafOfaO",
        "OfffffffaO",
        "OffaOOafaO",
        "OffOaaOffO",
        " OaaSSaaO ",
        "  OOOOOO  ",
    ]),

    # H — PLAYFUL
    "playful_music.png": (2, 1, [
        "    OOOOOOO ",
        "    OVVVVVO ",
        "    OVOOOVO ",
        "    OVO OVO ",
        "    OVO OVO ",
        "  OOVO OOVO ",
        " OCCHOOPPHOO",
        " OCCcOOPPqO ",
        "  OOO  OOO  ",
    ]),
    "playful_confetti.png": (2, 2, [
        " R   Y  U   ",
        "  RR  G  PP ",
        "   Y    C   ",
        " G  OO   RR ",
        "   OYNO  Y  ",
        "  OYYNO GG  ",
        " OYNNO   U  ",
        " OOO        ",
    ]),
    "playful_trophy.png": (2, 1, [
        "  OOOOOOOO  ",
        "OOOyYYYYYDOO",
        "O OyyYYYYO O",
        "O  OYYYYDO O",
        " OO OYYDOOO ",
        "    OYYDO   ",
        "     ODO    ",
        "   OOODDOO  ",
        "   OdddddO  ",
        "   OOOOOOO  ",
    ]),
    "playful_race.png": (2, 1, [
        "  O OOOOOOO ",
        " OyOOHHOOHHO",
        "  OOHHOOHHSO",
        "  OOHHOOHHSO",
        "  OOOHHOOHHO",
        "  OdOHHOOHSO",
        "  OdOOOOOOO ",
        "  OdO       ",
        "  OdO       ",
        "   O        ",
    ]),
}


def fix_16_grid_tweaks() -> None:
    """Ensure every 16x16 grid is centered with crisp silhouette and balanced breathing room."""
    ICONS_16["happy_smile.png"] = (3, 2, [
        "  OOOOOO  ",
        " OyyYYYYO ",
        "OyYYYYYYYO",
        "OYYOYYOYYO",
        "OYPYYYYPYO",
        "OYOYYYYOYO",
        "OYYOOOOYYO",
        " ODDYYDDO ",
        "  OOOOOO  ",
    ])
    ICONS_16["happy_laugh.png"] = (3, 2, [
        "  OOOOOO  ",
        " OyyYYYYO ",
        "OyOOYYOOYO",
        "OYOYYYYOYO",
        "OYPYYYYPYO",
        "OYYOOOOYYO",
        "OYDRPPRYYO",
        " ODDrrDDO ",
        "  OOOOOO  ",
    ])
    ICONS_16["love_kiss.png"] = (2, 2, [
        "  OOOOO     ",
        " OyyYYYO    ",
        "OyYYYYYYO   ",
        "OYOYYOYYO   ",
        "OYPYYYYPOR R",
        "OYYYYOOYORRR",
        "OYYYYOOYO R ",
        " ODDYYDDO   ",
        "  OOOOO     ",
    ])
    ICONS_16["love_blush.png"] = (3, 2, [
        "  OOOOOO  ",
        " OyyYYYYO ",
        "OyYYYYYYYO",
        "OYYOYYOYYO",
        "OPPYYYYPPO",
        "OPpYOOYpPO",
        "OYYYYYYYYO",
        " ODDYYDDO ",
        "  OOOOOO  ",
    ])
    ICONS_16["angry_face.png"] = (3, 2, [
        "  OOOOOO  ",
        " OLLRRRRO ",
        "OLRRRRRRRO",
        "ORORRRRORO",
        "ORROOORRrO",
        "ORRRRRRRrO",
        "ORROOOORrO",
        " OrrRRrrO ",
        "  OOOOOO  ",
    ])
    ICONS_16["angry_symbol.png"] = (3, 2, [
        "  OR  RO  ",
        "  OR  RO  ",
        "RRR    RRR",
        "          ",
        "RRR    RRR",
        "  OR  RO  ",
        "  OR  RO  ",
    ])
    ICONS_16["sleepy_zzz.png"] = (2, 2, [
        "       VVVV ",
        "         VV ",
        "  UUU   VV  ",
        "    U  VVVV ",
        "   U        ",
        "  UUU       ",
        " CCC        ",
        "  C         ",
        " CCC        ",
    ])
    ICONS_16["sleepy_yawn.png"] = (3, 2, [
        "  OOOOOO  ",
        " OyyYYYYO ",
        "OyYYYYYYYO",
        "OYOOYYOOYO",
        "OYYYYYYYYO",
        "OYYOOOOYYO",
        "OYDORROYYO",
        " ODDPPDDO ",
        "  OOOOOO  ",
    ])
    ICONS_16["curious_thinking.png"] = (2, 4, [
        " O   O   O ",
        "OUO OVO OCO",
        " O   O   O ",
    ])
    ICONS_16["scared_surprise.png"] = (3, 2, [
        "  OOOOOO  ",
        " OyyYYYYO ",
        "OyHHYYHHYO",
        "OYHOYYOHYO",
        "OYYYYYYYYO",
        "OYYYOOYYYO",
        "OYYORROYYO",
        " ODDYYDDO ",
        "  OOOOOO  ",
    ])
    ICONS_16["scared_shiver.png"] = (2, 2, [
        "   OOOOOO   ",
        "  OaaaffaO  ",
        "U OffffffO U",
        "  OfOffOfO  ",
        "U OffffffO U",
        "  OfOfOafO  ",
        "U OffOfOfO U",
        "  OaaSSaaO  ",
        "   OOOOOO   ",
    ])
    ICONS_16["scared_panic.png"] = (3, 2, [
        "  OOOOOO  ",
        " OaaUUaaO ",
        "OaHOffOHaO",
        "OfHOYYOHfO",
        "OfYYOOYYfO",
        "OfYORROYfO",
        "OfYORROYfO",
        " OafOOfaO ",
        "  OOOOOO  ",
    ])
    ICONS_16["sad_tear.png"] = (3, 2, [
        "  OOOOOO  ",
        " OffffffO ",
        "OfffffffaO",
        "OfOaffOafO",
        "OffffffUfO",
        "OfffOOaUaO",
        "OffOaaOUfO",
        " OaaSSaaO ",
        "  OOOOOO  ",
    ])
    ICONS_16["playful_music.png"] = (2, 2, [
        "    OOOOOO  ",
        "    OVVVVO  ",
        "    OVOOVO  ",
        "    OVOOVO  ",
        "  OOVO OVO  ",
        " OCCHOPPHO  ",
        " OCCcOPPqO  ",
        "  OOO OOO   ",
    ])
    ICONS_16["playful_race.png"] = (2, 2, [
        " O OOOOOOOO ",
        " O OOHHOOHHO",
        " O OOHHOOHHO",
        " O OHHOOHHSO",
        " O OHHOOHHSO",
        " O OOOOOOOO ",
        " O          ",
        " O          ",
        " O          ",
    ])


def render_16(file_name: str, palette: Dict[str, Tuple[int, int, int, int]]) -> Image.Image:
    c = make_base_bubble_16(palette)
    ox, oy, rows = ICONS_16[file_name]
    c.stamp(ox, oy, rows, skip=" ")
    return c.to_image()


# ---------------------------------------------------------------------------
# 32x32 HANDCRAFTED HIGH-DETAIL PIXEL ART (dedicated 32x32 compositions)
# Interior safe box: x = 3..28 (center 15.5), y = 3..22 (center 12.5)
# ---------------------------------------------------------------------------
def draw_face_base_32(
    c: PixelCanvas,
    cx: float = 15.5,
    cy: float = 12.5,
    rx: float = 8.4,
    ry: float = 8.2,
    fill: str = "Y",
    light: str = "y",
    shade: str = "D",
) -> None:
    sym = PixelCanvas(32, 32, c.palette)
    sym.ellipse(cx, cy, rx, ry, fill)
    # Bottom-right shading crescent
    for y in range(32):
        for x in range(32):
            if sym.grid[y][x] != fill:
                continue
            nx = (x - cx) / rx
            ny = (y - cy) / ry
            if (nx * 0.45 + ny * 0.85) > 0.56:
                sym.px(x, y, shade)
            elif (nx * 0.65 + ny * 0.75) < -0.52:
                sym.px(x, y, light)
    composite_symbol_with_outline(c, sym, "O")


def draw_heart_32(
    c: PixelCanvas,
    cx: float,
    cy: float,
    scale: float,
    fill: str = "R",
    light: str = "L",
    shade: str = "r",
    specular: str = "H",
) -> None:
    sym = PixelCanvas(32, 32, c.palette)
    for y in range(32):
        for x in range(32):
            nx = (x - cx) / scale
            ny = -(y - cy) / scale
            # Classic smooth algebraic heart curve rasterized sharply on pixel grid
            v = ((nx * nx + ny * ny - 1.0) ** 3) - (nx * nx * ny * ny * ny)
            if v <= 0.0:
                sym.px(x, y, fill)
    # Add pixel shading & upper-left specular highlight
    for y in range(32):
        for x in range(32):
            if sym.grid[y][x] != fill:
                continue
            if (x - cx) > scale * 0.35 or (y - cy) > scale * 0.38:
                sym.px(x, y, shade)
            elif (x - cx) < -scale * 0.15 and (y - cy) < -scale * 0.15:
                sym.px(x, y, light)
    # Crisp 2-3px specular glint on upper-left lobe
    gx = int(round(cx - scale * 0.48))
    gy = int(round(cy - scale * 0.42))
    if sym.get(gx, gy) != ".":
        sym.px(gx, gy, specular)
    if scale >= 5.0 and sym.get(gx + 1, gy) != ".":
        sym.px(gx + 1, gy, specular)
    if scale >= 5.0 and sym.get(gx, gy + 1) != ".":
        sym.px(gx, gy + 1, specular)
    composite_symbol_with_outline(c, sym, "O")


def draw_4point_sparkle_32(c: PixelCanvas, cx: int, cy: int, radius: int, core: str, mid: str, tip: str, outline: bool = True) -> None:
    sym = PixelCanvas(32, 32, c.palette)
    for dy in range(-radius, radius + 1):
        for dx in range(-radius, radius + 1):
            adx, ady = abs(dx), abs(dy)
            # Crisp concave 4-point star metric
            if (adx == 0 and ady <= radius) or (ady == 0 and adx <= radius) or (adx + ady <= max(1, radius // 2)):
                dist = adx + ady
                if dist <= max(0, radius // 4):
                    ch = core
                elif dist <= max(1, radius * 2 // 3):
                    ch = mid
                else:
                    ch = tip
                sym.px(cx + dx, cy + dy, ch)
    if outline:
        composite_symbol_with_outline(c, sym, "O")
    else:
        for y in range(32):
            for x in range(32):
                if sym.grid[y][x] != ".":
                    c.px(x, y, sym.grid[y][x])


def render_32(file_name: str, palette: Dict[str, Tuple[int, int, int, int]]) -> Image.Image:
    c = make_base_bubble_32(palette)

    # ------------------------- A — HAPPY -------------------------
    if file_name == "happy_smile.png":
        draw_face_base_32(c, fill="Y", light="y", shade="D")
        # Bright eyes with white glint
        for ex in (12, 19):
            c.rect(ex - 1, 10, ex, 12, "O")
            c.px(ex - 1, 10, "H")
        # Rosy cheeks
        c.rect(9, 13, 11, 14, "P")
        c.px(10, 13, "p")
        c.rect(20, 13, 22, 14, "P")
        c.px(21, 13, "p")
        # Warm curved smile
        c.px(12, 15, "O")
        c.hline(13, 18, 16, "O")
        c.px(19, 15, "O")

    elif file_name == "happy_laugh.png":
        draw_face_base_32(c, fill="Y", light="y", shade="D")
        # Happy arched closed eyes (^ ^)
        for ex in (11, 19):
            c.px(ex - 1, 11, "O")
            c.hline(ex, ex + 1, 10, "O")
            c.px(ex + 2, 11, "O")
        # Rosy cheeks
        c.rect(8, 12, 10, 13, "P")
        c.rect(21, 12, 23, 13, "P")
        # Wide laughing open mouth with white teeth strip and pink tongue
        c.hline(12, 19, 14, "O")
        c.hline(12, 19, 15, "H")
        c.px(11, 15, "O")
        c.px(20, 15, "O")
        c.hline(12, 19, 16, "R")
        c.px(11, 16, "O")
        c.px(20, 16, "O")
        c.hline(13, 18, 17, "P")
        c.px(12, 17, "O")
        c.px(19, 17, "O")
        c.hline(13, 18, 18, "O")
        # Joy sparkle outside corner
        draw_4point_sparkle_32(c, 26, 6, 2, "H", "Y", "Y", outline=False)

    elif file_name == "happy_star.png":
        sym = PixelCanvas(32, 32, palette)
        cx, cy = 15.5, 13.0
        r_outer, r_inner = 9.2, 4.1
        pts = []
        for i in range(10):
            ang = -math.pi / 2.0 + i * (math.pi / 5.0)
            r = r_outer if i % 2 == 0 else r_inner
            pts.append((cx + math.cos(ang) * r, cy + math.sin(ang) * r))

        def point_in_poly(px_f: float, py_f: float) -> bool:
            inside = False
            n = len(pts)
            j = n - 1
            for i in range(n):
                xi, yi = pts[i]
                xj, yj = pts[j]
                if ((yi > py_f) != (yj > py_f)) and (px_f < (xj - xi) * (py_f - yi) / (yj - yi + 1e-9) + xi):
                    inside = not inside
                j = i
            return inside

        for y in range(2, 24):
            for x in range(3, 29):
                if point_in_poly(x + 0.0, y + 0.0):
                    if x < 15 and y < 13:
                        sym.px(x, y, "y")
                    elif x > 16 and y > 13:
                        sym.px(x, y, "D")
                    else:
                        sym.px(x, y, "Y")
        # Bright center glint
        sym.rect(14, 10, 15, 11, "H")
        composite_symbol_with_outline(c, sym, "O")
        # Flanking tiny cyan & white sparkles
        draw_4point_sparkle_32(c, 7, 7, 2, "H", "a", "U", outline=False)
        draw_4point_sparkle_32(c, 25, 19, 2, "H", "y", "Y", outline=False)
        c.px(25, 7, "H")

    elif file_name == "happy_sparkle.png":
        draw_4point_sparkle_32(c, 13, 12, 7, "H", "y", "Y", outline=True)
        draw_4point_sparkle_32(c, 23, 8, 4, "H", "Y", "N", outline=True)
        draw_4point_sparkle_32(c, 22, 18, 3, "H", "a", "C", outline=True)
        c.px(7, 19, "Y")
        c.px(8, 19, "y")
        c.px(7, 18, "y")

    # ------------------------- B — LOVE -------------------------
    elif file_name == "love_heart.png":
        draw_heart_32(c, 15.5, 13.0, 7.6, fill="R", light="L", shade="r", specular="H")
        # Crispen the top-center heart cleft slightly for iconic silhouette
        c.px(15, 6, "O")
        c.px(16, 6, "O")
        c.px(15, 5, "B")
        c.px(16, 5, "B")

    elif file_name == "love_double_heart.png":
        draw_heart_32(c, 12.2, 15.0, 5.8, fill="P", light="p", shade="q", specular="H")
        draw_heart_32(c, 22.0, 9.2, 4.0, fill="R", light="L", shade="r", specular="H")

    elif file_name == "love_kiss.png":
        draw_face_base_32(c, cx=13.2, cy=12.8, rx=7.4, ry=7.4, fill="Y", light="y", shade="D")
        # Left happy eye
        c.rect(9, 10, 10, 12, "O")
        c.px(9, 10, "H")
        # Right playful wink (>)
        c.px(15, 10, "O")
        c.px(16, 11, "O")
        c.px(15, 12, "O")
        # Rosy cheek
        c.rect(7, 13, 9, 14, "P")
        c.rect(16, 13, 17, 14, "P")
        # Puckered '3' kiss lips
        c.hline(14, 15, 14, "O")
        c.px(16, 15, "O")
        c.px(15, 16, "O")
        c.px(16, 17, "O")
        c.hline(14, 15, 18, "O")
        # Floating glossy red heart
        draw_heart_32(c, 24.0, 13.5, 3.3, fill="R", light="L", shade="r", specular="H")

    elif file_name == "love_blush.png":
        draw_face_base_32(c, fill="Y", light="y", shade="D")
        # Sweet bashful eyes looking slightly inward/soft
        for ex in (12, 19):
            c.rect(ex - 1, 10, ex, 12, "O")
            c.px(ex - 1, 10, "H")
        # Prominent glowing pink blush ovals with diagonal cute ticks
        c.rect(8, 13, 12, 15, "P")
        c.px(9, 13, "p")
        c.px(11, 14, "p")
        c.rect(19, 13, 23, 15, "P")
        c.px(20, 13, "p")
        c.px(22, 14, "p")
        # Tiny shy 'w' / gentle smile
        c.px(14, 16, "O")
        c.px(15, 17, "O")
        c.px(16, 17, "O")
        c.px(17, 16, "O")

    # ------------------------- C — ANGRY -------------------------
    elif file_name == "angry_face.png":
        draw_face_base_32(c, fill="R", light="L", shade="r")
        # Steep V-shaped furrowed eyebrows
        c.line(9, 9, 14, 12, "O")
        c.line(9, 10, 13, 12, "O")
        c.line(22, 9, 17, 12, "O")
        c.line(22, 10, 18, 12, "O")
        # Glaring eyes underneath brows
        c.rect(11, 12, 12, 13, "O")
        c.px(11, 12, "y")
        c.rect(19, 12, 20, 13, "O")
        c.px(19, 12, "y")
        # Clenched angry frown
        c.hline(12, 19, 16, "O")
        c.px(11, 17, "O")
        c.hline(12, 19, 17, "H")
        c.px(20, 17, "O")
        c.hline(12, 19, 18, "O")

    elif file_name == "angry_exclamation.png":
        sym = PixelCanvas(32, 32, palette)
        # Chunky tapered exclamation bar
        for y in range(4, 16):
            half = 3 if y < 9 else (2 if y < 14 else 1)
            for x in range(15 - half + 1, 16 + half):
                if x <= 14 and y <= 11:
                    sym.px(x, y, "L")
                elif x >= 17 or y >= 14:
                    sym.px(x, y, "r")
                else:
                    sym.px(x, y, "R")
        sym.vline(14, 5, 9, "H")
        # Rounded dot below
        sym.rect(14, 18, 17, 21, "R")
        sym.px(14, 18, "L")
        sym.px(17, 21, "r")
        sym.px(14, 19, "H")
        composite_symbol_with_outline(c, sym, "O")
        # Crisp red emphasis ticks on sides
        c.line(7, 7, 9, 9, "R")
        c.line(24, 7, 22, 9, "R")
        c.hline(6, 8, 13, "N")
        c.hline(23, 25, 13, "N")

    elif file_name == "angry_fire.png":
        sym = PixelCanvas(32, 32, palette)
        # Layered pixel flame silhouette
        for y in range(4, 22):
            t = (y - 4) / 17.0  # 0 at tip, 1 at base
            # Asymmetrical organic flame profile
            center = 15.5 + math.sin(t * 4.5) * 1.4
            half_w = math.sin(t * math.pi * 0.85) * 7.6 + 0.6
            if y < 8:
                half_w = max(0.8, (y - 3) * 0.7)
            for x in range(32):
                if abs(x - center) <= half_w:
                    sym.px(x, y, "R")
        # Secondary side flame lick on right
        sym.ellipse(21.0, 12.5, 2.5, 4.2, "R")
        sym.ellipse(10.5, 14.0, 2.2, 3.6, "R")
        # Orange mid-body
        sym.ellipse(15.5, 15.8, 5.2, 5.5, "N")
        sym.ellipse(14.5, 11.5, 2.5, 3.5, "N")
        # Bright yellow inner core
        sym.ellipse(15.5, 17.2, 3.4, 3.8, "Y")
        sym.ellipse(15.5, 18.2, 1.8, 2.0, "y")
        sym.px(15, 18, "H")
        sym.px(16, 18, "H")
        # Deep red base rim
        for x in range(10, 22):
            if sym.get(x, 21) != ".":
                sym.px(x, 21, "r")
        composite_symbol_with_outline(c, sym, "O")
        # Rising ember sparks
        c.rect(22, 5, 23, 6, "N")
        c.px(22, 5, "Y")
        c.px(9, 7, "R")

    elif file_name == "angry_symbol.png":
        sym = PixelCanvas(32, 32, palette)
        # 4 curved comic anger brackets radiating symmetrically from center (15.5, 12.5)
        # Top-left L-curve
        sym.rect(11, 5, 13, 10, "R")
        sym.rect(6, 9, 13, 11, "R")
        sym.vline(12, 6, 9, "L")
        # Top-right
        sym.rect(18, 5, 20, 10, "R")
        sym.rect(18, 9, 25, 11, "R")
        sym.vline(19, 6, 9, "L")
        # Bottom-left
        sym.rect(11, 15, 13, 20, "R")
        sym.rect(6, 14, 13, 16, "R")
        sym.hline(7, 12, 15, "r")
        # Bottom-right
        sym.rect(18, 15, 20, 20, "R")
        sym.rect(18, 14, 25, 16, "R")
        sym.hline(19, 24, 15, "r")
        # Round outer corner cutouts so it curves cleanly
        for cx_cut, cy_cut in ((13, 11), (18, 11), (13, 14), (18, 14)):
            sym.px(cx_cut, cy_cut, "r")
        composite_symbol_with_outline(c, sym, "O")

    # ------------------------- D — SLEEPY -------------------------
    elif file_name == "sleepy_zzz.png":
        sym = PixelCanvas(32, 32, palette)
        # Small Z (bottom-left, cyan)
        sym.hline(6, 10, 16, "C")
        sym.line(10, 16, 6, 20, "C")
        sym.hline(6, 10, 20, "c")
        sym.px(6, 16, "H")
        # Medium Z (middle, sky blue)
        sym.rect(11, 10, 17, 11, "U")
        sym.line(17, 11, 11, 16, "U")
        sym.line(16, 11, 11, 15, "a")
        sym.rect(11, 16, 17, 17, "u")
        # Large Z (top-right, purple)
        sym.rect(18, 4, 26, 5, "V")
        sym.hline(18, 25, 4, "l")
        for step in range(7):
            sym.rect(25 - step, 5 + step, 26 - step, 6 + step, "V")
        sym.rect(18, 12, 26, 13, "v")
        sym.hline(18, 26, 12, "V")
        composite_symbol_with_outline(c, sym, "O")

    elif file_name == "sleepy_moon.png":
        sym = PixelCanvas(32, 32, palette)
        # Crescent moon: full disc minus shifted inner circle
        for y in range(3, 23):
            for x in range(4, 24):
                d_outer = math.hypot(x - 13.5, y - 12.8)
                d_inner = math.hypot(x - 18.0, y - 10.6)
                if d_outer <= 8.4 and d_inner >= 6.8:
                    if y < 11:
                        sym.px(x, y, "y")
                    elif y > 17:
                        sym.px(x, y, "D")
                    else:
                        sym.px(x, y, "Y")
        sym.px(11, 6, "H")
        sym.px(10, 7, "H")
        composite_symbol_with_outline(c, sym, "O")
        # Companion twinkling star in the crescent hollow
        draw_4point_sparkle_32(c, 22, 9, 4, "H", "y", "Y", outline=True)
        draw_4point_sparkle_32(c, 25, 16, 2, "H", "a", "U", outline=False)

    elif file_name == "sleepy_yawn.png":
        draw_face_base_32(c, fill="Y", light="y", shade="D")
        # Heavy half-closed sleepy eyelids (- -) with lavender shadow
        for ex in (10, 18):
            c.hline(ex, ex + 3, 9, "l")
            c.hline(ex, ex + 3, 10, "O")
            c.px(ex + 1, 11, "d")
            c.px(ex + 2, 11, "d")
        # Rosy drowsy cheeks
        c.rect(8, 12, 10, 13, "p")
        c.rect(21, 12, 23, 13, "p")
        # Tall oval yawning mouth
        mouth = PixelCanvas(32, 32, palette)
        mouth.ellipse(15.5, 16.0, 2.7, 3.3, "r")
        mouth.ellipse(15.5, 17.5, 1.8, 1.5, "P")
        composite_symbol_with_outline(c, mouth, "O")

    elif file_name == "sleepy_dream.png":
        draw_face_base_32(c, cx=14.2, cy=13.0, rx=7.8, ry=7.8, fill="Y", light="y", shade="D")
        # Gentle peaceful closed curved eyes (u u)
        for ex in (9, 16):
            c.px(ex, 11, "O")
            c.hline(ex + 1, ex + 2, 12, "O")
            c.px(ex + 3, 11, "O")
        # Soft blush
        c.rect(8, 13, 10, 14, "p")
        c.rect(18, 13, 20, 14, "p")
        # Serene tiny smile
        c.hline(13, 15, 16, "O")
        # Floating dreamy translucent-look blue sleep bubble on right
        bub = PixelCanvas(32, 32, palette)
        bub.ellipse(24.0, 9.0, 3.0, 3.0, "a")
        bub.ellipse(24.5, 9.8, 2.0, 1.8, "U")
        bub.rect(22, 7, 23, 8, "H")
        composite_symbol_with_outline(c, bub, "O")

    # ------------------------- E — CURIOUS -------------------------
    elif file_name == "curious_question.png":
        sym = PixelCanvas(32, 32, palette)
        # Bold rounded question mark hook
        sym.rect(11, 4, 19, 6, "U")
        sym.rect(10, 5, 13, 9, "U")
        sym.rect(18, 5, 21, 10, "U")
        sym.rect(14, 10, 20, 12, "U")
        sym.rect(14, 12, 17, 15, "U")
        # Shading & highlight
        sym.hline(12, 18, 4, "a")
        sym.vline(11, 5, 8, "a")
        sym.px(12, 5, "H")
        sym.px(13, 5, "H")
        sym.vline(20, 6, 10, "u")
        sym.hline(15, 17, 15, "u")
        # Dot
        sym.rect(14, 18, 17, 21, "U")
        sym.px(14, 18, "H")
        sym.px(15, 18, "a")
        sym.px(17, 21, "u")
        composite_symbol_with_outline(c, sym, "O")

    elif file_name == "curious_search.png":
        sym = PixelCanvas(32, 32, palette)
        # Angled handle (bottom-right)
        for i in range(8):
            sym.rect(18 + i, 15 + i, 20 + i, 16 + i, "N")
            sym.px(18 + i, 16 + i, "n")
        # Collar ring connecting lens & handle
        sym.rect(17, 14, 19, 16, "S")
        # Outer dark ring + bright sky-blue/cyan glass lens
        sym.ellipse(12.5, 11.0, 6.8, 6.8, "g")
        sym.ellipse(12.5, 11.0, 5.2, 5.2, "a")
        sym.ellipse(13.5, 12.0, 3.8, 3.8, "C")
        # Crisp diagonal glass reflection
        sym.line(9, 10, 12, 7, "H")
        sym.line(10, 11, 13, 8, "H")
        composite_symbol_with_outline(c, sym, "O")

    elif file_name == "curious_bulb.png":
        sym = PixelCanvas(32, 32, palette)
        # Bulb glass dome
        sym.ellipse(15.5, 10.8, 5.8, 5.8, "Y")
        sym.rect(12, 14, 19, 17, "Y")
        # Highlight & shade
        sym.ellipse(13.5, 8.8, 2.5, 2.5, "y")
        sym.rect(12, 8, 13, 9, "H")
        sym.vline(19, 10, 16, "D")
        # Warm glowing filament inside
        sym.line(14, 16, 14, 12, "N")
        sym.line(17, 16, 17, 12, "N")
        sym.hline(14, 17, 11, "H")
        # Screw metal base
        sym.rect(12, 18, 19, 19, "S")
        sym.rect(13, 20, 18, 21, "g")
        sym.hline(14, 17, 22, "d")
        composite_symbol_with_outline(c, sym, "O")
        # Radial light rays around bulb
        c.vline(15, 2, 3, "N")
        c.vline(16, 2, 3, "Y")
        c.line(7, 5, 8, 6, "Y")
        c.line(24, 5, 23, 6, "Y")
        c.hline(5, 7, 11, "Y")
        c.hline(24, 26, 11, "Y")

    elif file_name == "curious_thinking.png":
        sym = PixelCanvas(32, 32, palette)
        dots = [
            (7.8, 12.5, "U", "a", "u"),
            (15.5, 12.5, "V", "l", "v"),
            (23.2, 12.5, "C", "a", "c"),
        ]
        for dx, dy, fill, hi, sh in dots:
            sym.ellipse(dx, dy, 2.2, 2.2, fill)
            sym.px(int(round(dx)) - 1, int(round(dy)) - 1, "H")
            sym.px(int(round(dx)), int(round(dy)) - 1, hi)
            sym.px(int(round(dx)) + 1, int(round(dy)) + 1, sh)
        composite_symbol_with_outline(c, sym, "O")

    # ------------------------- F — SCARED -------------------------
    elif file_name == "scared_sweat.png":
        sym = PixelCanvas(32, 32, palette)
        for y in range(4, 22):
            t = (y - 4) / 17.0
            if t < 0.55:
                half_w = (t / 0.55) * 6.0 + 0.4
            else:
                ang = (t - 0.55) / 0.45 * (math.pi / 2.0)
                half_w = math.cos(ang) * 6.4
            for x in range(32):
                if abs(x - 15.5) <= half_w:
                    if x < 14 and y < 17:
                        sym.px(x, y, "a")
                    elif x > 17 or y > 18:
                        sym.px(x, y, "u")
                    else:
                        sym.px(x, y, "U")
        # Glossy white curved highlight
        sym.line(13, 10, 11, 14, "H")
        sym.px(12, 15, "H")
        sym.px(18, 17, "C")
        composite_symbol_with_outline(c, sym, "O")

    elif file_name == "scared_surprise.png":
        draw_face_base_32(c, fill="Y", light="y", shade="D")
        # High arched eyebrows
        c.hline(10, 12, 7, "O")
        c.hline(19, 21, 7, "O")
        # Huge wide round white eyes with tiny startled pupils
        for ex in (11.5, 19.5):
            eye = PixelCanvas(32, 32, palette)
            eye.ellipse(ex, 11.0, 2.3, 2.5, "H")
            composite_symbol_with_outline(c, eye, "O")
            c.px(int(round(ex)), 11, "O")
        # Shocked neat "O" mouth
        mouth = PixelCanvas(32, 32, palette)
        mouth.ellipse(15.5, 16.8, 2.1, 2.3, "r")
        mouth.px(15, 16, "R")
        composite_symbol_with_outline(c, mouth, "O")

    elif file_name == "scared_shiver.png":
        draw_face_base_32(c, cx=15.5, cy=12.5, rx=7.2, ry=7.4, fill="f", light="H", shade="a")
        # Worried squeezed eyes (> <)
        c.line(11, 10, 13, 11, "O")
        c.line(13, 11, 11, 12, "O")
        c.line(20, 10, 18, 11, "O")
        c.line(18, 11, 20, 12, "O")
        # Chattering zigzag trembling mouth
        zig = [(11, 16), (12, 15), (13, 16), (14, 15), (15, 16), (16, 15), (17, 16), (18, 15), (19, 16), (20, 15)]
        for x, y in zig:
            c.px(x, y, "O")
        # Crisp shivering motion lines ((  )) on both sides
        for x, y0, y1 in ((5, 8, 16), (3, 10, 14), (26, 8, 16), (28, 10, 14)):
            c.vline(x, y0, y1, "U")
            c.px(x, y0, "u")
            c.px(x, y1, "u")

    elif file_name == "scared_panic.png":
        # Pale-yellow face with cool blue forehead dread tint
        draw_face_base_32(c, fill="Y", light="y", shade="D")
        for y in range(5, 10):
            for x in range(8, 24):
                if c.get(x, y) in ("Y", "y", "D"):
                    c.px(x, y, "a" if y < 8 else "f")
        # Slanted terrified brows
        c.line(9, 10, 12, 8, "O")
        c.line(22, 10, 19, 8, "O")
        # Frantic wide eyes
        for ex in (11.5, 19.5):
            eye = PixelCanvas(32, 32, palette)
            eye.ellipse(ex, 11.2, 2.2, 2.2, "H")
            composite_symbol_with_outline(c, eye, "O")
            c.px(int(round(ex)), 11, "O")
        # Huge screaming mouth with upper teeth & red interior
        mouth = PixelCanvas(32, 32, palette)
        mouth.ellipse(15.5, 16.8, 3.8, 3.0, "R")
        mouth.hline(13, 18, 15, "H")
        mouth.hline(14, 17, 18, "r")
        composite_symbol_with_outline(c, mouth, "O")
        # Mini temple sweat drop
        c.rect(24, 7, 25, 10, "U")
        c.px(24, 7, "H")
        c.px(25, 10, "u")

    # ------------------------- G — SAD -------------------------
    elif file_name == "sad_tear.png":
        draw_face_base_32(c, fill="f", light="H", shade="a")
        # Drooping sad eyebrows
        c.line(9, 10, 12, 8, "O")
        c.line(22, 10, 19, 8, "O")
        # Sad eyes
        for ex in (11, 19):
            c.rect(ex, 10, ex + 1, 12, "O")
            c.px(ex, 10, "H")
        # Frown
        c.px(12, 17, "O")
        c.hline(13, 18, 16, "O")
        c.px(19, 17, "O")
        # Prominent glowing teardrop below right eye
        tear = PixelCanvas(32, 32, palette)
        tear.px(20, 13, "a")
        tear.rect(19, 14, 21, 16, "U")
        tear.px(19, 14, "H")
        tear.px(21, 16, "u")
        composite_symbol_with_outline(c, tear, "O")

    elif file_name == "sad_broken_heart.png":
        sym = PixelCanvas(32, 32, palette)
        # Left half shifted left (-1px), right half shifted right (+1px) with sharp zigzag split
        for y in range(3, 23):
            for x in range(3, 29):
                # Zigzag boundary around x=15.5
                zig_offset = 1.1 if ((y // 3) % 2 == 0) else -1.1
                split_x = 15.5 + zig_offset
                if abs(x - split_x) < 1.15:
                    continue  # crisp gap along fracture
                shift = -1.0 if x < split_x else 1.0
                nx = (x - (15.5 + shift)) / 7.2
                ny = -(y - 13.0) / 7.2
                v = ((nx * nx + ny * ny - 1.0) ** 3) - (nx * nx * ny * ny * ny)
                if v <= 0.0:
                    if x < 13 and y < 12:
                        sym.px(x, y, "L")
                    elif x > 18 or y > 16:
                        sym.px(x, y, "r")
                    else:
                        sym.px(x, y, "R")
        sym.rect(9, 8, 10, 9, "H")
        composite_symbol_with_outline(c, sym, "O")

    elif file_name == "sad_rain.png":
        # Fluffy cool rain cloud at top
        cloud = PixelCanvas(32, 32, palette)
        cloud.ellipse(10.5, 10.5, 4.2, 3.6, "H")
        cloud.ellipse(15.5, 8.2, 5.2, 4.4, "H")
        cloud.ellipse(21.0, 10.5, 4.2, 3.6, "H")
        cloud.rect(9, 9, 22, 13, "H")
        # Cloud underside shadow
        for x in range(7, 25):
            if cloud.get(x, 12) == "H":
                cloud.px(x, 12, "S")
            if cloud.get(x, 13) == "H":
                cloud.px(x, 13, "g")
        composite_symbol_with_outline(c, cloud, "O")
        # Diagonal falling sky-blue raindrops
        for rx, ry in ((9, 16), (14, 17), (19, 16), (23, 18), (11, 20), (17, 20)):
            c.px(rx, ry, "a")
            c.px(rx - 1, ry + 1, "U")
            c.px(rx - 1, ry + 2, "u")

    elif file_name == "sad_lonely.png":
        draw_face_base_32(c, fill="f", light="H", shade="a")
        # Heavy shadow over brow to emphasize quiet loneliness
        for y in range(5, 10):
            for x in range(9, 23):
                if c.get(x, y) in ("f", "H"):
                    c.px(x, y, "S" if y < 8 else "a")
        # Downcast half-lidded eyes with pupils looking down
        for ex in (11, 18):
            c.hline(ex, ex + 2, 11, "O")
            c.rect(ex, 12, ex + 2, 13, "H")
            c.rect(ex + 1, 13, ex + 2, 13, "O")
        # Small low sad mouth
        c.px(13, 18, "O")
        c.hline(14, 17, 17, "O")
        c.px(18, 18, "O")

    # ------------------------- H — PLAYFUL -------------------------
    elif file_name == "playful_music.png":
        sym = PixelCanvas(32, 32, palette)
        # Beamed eighth notes (purple beam, cyan & pink note heads)
        sym.line(12, 6, 23, 4, "V")
        sym.line(12, 7, 23, 5, "V")
        sym.line(12, 8, 23, 6, "v")
        sym.rect(12, 7, 13, 17, "V")
        sym.rect(22, 5, 23, 15, "P")
        # Left note head (cyan)
        sym.ellipse(10.0, 17.5, 3.1, 2.4, "C")
        sym.px(9, 16, "H")
        sym.px(11, 19, "c")
        # Right note head (pink)
        sym.ellipse(20.0, 15.5, 3.1, 2.4, "P")
        sym.px(19, 14, "H")
        sym.px(21, 17, "q")
        composite_symbol_with_outline(c, sym, "O")
        # Tiny joyful accent note sparkle
        c.px(6, 8, "Y")
        c.px(26, 9, "C")

    elif file_name == "playful_confetti.png":
        # Festive party popper cone bottom-left + vibrant chunky confetti explosion
        popper = PixelCanvas(32, 32, palette)
        for step in range(9):
            y = 20 - step
            x0 = 6 + step // 2
            x1 = 7 + step
            for x in range(x0, x1 + 1):
                popper.px(x, y, "Y" if (x + y) % 3 != 0 else "N")
        composite_symbol_with_outline(c, popper, "O")
        # Chunky 2x2 and 2x1 colorful confetti streamers & bursts (readable at 34x34!)
        blocks = [
            (15, 7, 16, 8, "R"), (17, 6, 17, 7, "L"),
            (20, 10, 21, 11, "U"), (22, 10, 22, 10, "a"),
            (19, 16, 20, 17, "G"), (21, 17, 21, 17, "e"),
            (11, 5, 12, 6, "V"), (12, 5, 12, 5, "l"),
            (23, 5, 24, 6, "P"), (24, 6, 24, 7, "q"),
            (24, 13, 25, 14, "Y"), (25, 14, 25, 14, "N"),
            (15, 13, 16, 14, "C"), (23, 19, 24, 19, "R"),
            (18, 4, 19, 4, "Y"), (26, 9, 27, 10, "C"),
        ]
        for x0, y0, x1, y1, ch in blocks:
            c.rect(x0, y0, x1, y1, ch)
        c.px(21, 5, "H")
        c.px(26, 16, "H")

    elif file_name == "playful_trophy.png":
        sym = PixelCanvas(32, 32, palette)
        # Cup body
        sym.rect(10, 5, 21, 12, "Y")
        sym.rect(11, 12, 20, 14, "Y")
        sym.rect(13, 14, 18, 16, "D")
        # Left & right curved handles
        sym.rect(7, 6, 9, 11, "Y")
        sym.rect(8, 7, 9, 10, ".")  # hollow loop
        sym.rect(22, 6, 24, 11, "D")
        sym.rect(22, 7, 23, 10, ".")
        # Specular shine & gold shadow on cup
        sym.vline(11, 6, 12, "y")
        sym.vline(12, 6, 11, "H")
        sym.vline(20, 6, 13, "D")
        sym.hline(10, 21, 5, "y")
        # Stem & pedestal base
        sym.rect(14, 16, 17, 18, "Y")
        sym.px(17, 17, "D")
        sym.rect(11, 19, 20, 21, "d")
        sym.hline(12, 19, 19, "S")
        sym.rect(14, 20, 17, 20, "Y")  # tiny nameplate plaque
        composite_symbol_with_outline(c, sym, "O")
        # Gleam sparkle top-right
        draw_4point_sparkle_32(c, 25, 5, 2, "H", "y", "Y", outline=False)

    elif file_name == "playful_race.png":
        sym = PixelCanvas(32, 32, palette)
        # Flagpole with golden finial top
        sym.rect(7, 4, 8, 5, "Y")
        sym.px(7, 4, "H")
        sym.rect(7, 6, 8, 21, "d")
        sym.vline(7, 6, 20, "S")
        # Waving 5x3 checkered flag cloth
        for col in range(16):
            wave = 0 if col < 5 else (1 if col < 11 else 0)
            for row in range(11):
                fx = 9 + col
                fy = 6 + row + wave
                cell_x = col // 3
                cell_y = row // 3
                is_dark = (cell_x + cell_y) % 2 == 0
                if is_dark:
                    sym.px(fx, fy, "O")
                else:
                    sym.px(fx, fy, "S" if wave == 1 and col >= 8 else "H")
        composite_symbol_with_outline(c, sym, "O")

    else:
        raise ValueError(f"Unknown icon: {file_name}")

    return c.to_image()


# ---------------------------------------------------------------------------
# PIXEL FONT FOR PREVIEW LABELS (tiny crisp 3x5 / 5x7 bitmap renderer via PIL)
# ---------------------------------------------------------------------------
def build_previews(
    imgs_16: Dict[str, Image.Image],
    imgs_32: Dict[str, Image.Image],
) -> None:
    OUT_PREVIEWS.mkdir(parents=True, exist_ok=True)

    # 1) preview_16x16.png (8 rows x 4 cols, 8x Nearest Neighbor -> 128x128 tiles)
    _make_grid_preview(
        imgs_16,
        scale=8,
        title="DesktopCar Custom Emotion Bubbles — 16x16 (8x Nearest Neighbor)",
        out_path=OUT_PREVIEWS / "preview_16x16.png",
    )

    # 2) preview_32x32.png (8 rows x 4 cols, 4x Nearest Neighbor -> 128x128 tiles)
    _make_grid_preview(
        imgs_32,
        scale=4,
        title="DesktopCar Custom Emotion Bubbles — 32x32 (4x Nearest Neighbor)",
        out_path=OUT_PREVIEWS / "preview_32x32.png",
    )

    # 3) preview_actual_size.png (34x34 on Light, Dark, and Colorful desktop themes)
    _make_actual_size_preview(imgs_16, imgs_32, OUT_PREVIEWS / "preview_actual_size.png")

    # 4) preview_comparison.png (16x16 vs 32x32 side-by-side at 96x96 display size)
    _make_comparison_preview(imgs_16, imgs_32, OUT_PREVIEWS / "preview_comparison.png")

    # 5) preview_on_cars.png (Misket [sport] & Kivilcim [supercar], 8 examples each)
    _make_on_cars_preview(imgs_16, imgs_32, OUT_PREVIEWS / "preview_on_cars.png")


def _load_preview_font(size: int) -> ImageFont.ImageFont:
    for candidate in (
        r"C:\Windows\Fonts\segoeuib.ttf" if size >= 15 else r"C:\Windows\Fonts\segoeui.ttf",
        r"C:\Windows\Fonts\segoeui.ttf",
        r"C:\Windows\Fonts\arial.ttf",
    ):
        if Path(candidate).exists():
            try:
                return ImageFont.truetype(candidate, size=size)
            except OSError:
                pass
    return ImageFont.load_default()


def _make_grid_preview(
    imgs: Dict[str, Image.Image],
    scale: int,
    title: str,
    out_path: Path,
) -> None:
    font_title = _load_preview_font(17)
    font_cat = _load_preview_font(14)
    font_sub = _load_preview_font(13)
    tile = 128
    cell_w, cell_h = 216, 180
    left_label_w = 136
    top_header = 58
    pad = 24
    w = pad * 2 + left_label_w + 4 * cell_w
    h = top_header + 8 * cell_h + pad

    sheet = Image.new("RGBA", (w, h), (26, 30, 46, 255))
    draw = ImageDraw.Draw(sheet)
    draw.text((pad, 16), title, fill=(255, 246, 229, 255), font=font_title)

    for idx, spec in enumerate(BUBBLE_SPECS):
        row = idx // 4
        col = idx % 4
        x0 = pad + left_label_w + col * cell_w
        y0 = top_header + row * cell_h

        if col == 0:
            draw.rectangle([pad, y0 + 10, pad + left_label_w - 14, y0 + cell_h - 12], fill=(38, 44, 68, 255))
            draw.text((pad + 12, y0 + 66), spec["category"], fill=(255, 212, 92, 255), font=font_cat)
            draw.text((pad + 12, y0 + 88), spec["category_tr"], fill=(185, 198, 218, 255), font=font_sub)

        card_x = x0 + (cell_w - tile) // 2
        card_y = y0 + 8
        for cy in range(0, tile, 16):
            for cx in range(0, tile, 16):
                bg = (52, 58, 82, 255) if ((cx // 16 + cy // 16) % 2 == 0) else (62, 69, 96, 255)
                draw.rectangle([card_x + cx, card_y + cy, card_x + cx + 15, card_y + cy + 15], fill=bg)

        im = imgs[spec["file"]]
        scaled = im.resize((im.width * scale, im.height * scale), Image.Resampling.NEAREST)
        sheet.alpha_composite(scaled, (card_x, card_y))

        label = f"{spec['id']}. {spec['file'].replace('.png', '')}"
        draw.text((x0 + 18, card_y + tile + 10), label, fill=(235, 240, 250, 255), font=font_sub)

    sheet.save(out_path, "PNG")


def _make_actual_size_preview(
    imgs_16: Dict[str, Image.Image],
    imgs_32: Dict[str, Image.Image],
    out_path: Path,
) -> None:
    font_title = _load_preview_font(16)
    font_sub = _load_preview_font(13)
    themes = [
        ("Light Desktop (#EAEFF5)", (234, 239, 245, 255), (32, 35, 56, 255)),
        ("Dark Desktop (#1B1F2E)", (27, 31, 46, 255), (240, 244, 252, 255)),
        ("Teal/Sky Desktop (#2C7A8C)", (44, 122, 140, 255), (255, 255, 255, 255)),
        ("Warm Sunset Desktop (#C85B52)", (200, 91, 82, 255), (255, 255, 255, 255)),
    ]
    disp = 34
    cols = 16
    cell = 44
    block_h = 38 + 2 * cell + 14
    w = 40 + cols * cell + 40
    h = 64 + len(themes) * (block_h * 2 + 14) + 24

    sheet = Image.new("RGBA", (w, h), (22, 25, 38, 255))
    draw = ImageDraw.Draw(sheet)
    draw.text((24, 16), "Actual Display Size Preview (34x34 Nearest Neighbor) — 16x16 vs 32x32 Source", fill=(255, 246, 229, 255), font=font_title)

    y = 56
    for theme_name, bg, fg in themes:
        for src_label, img_map in (("16x16 -> 34x34", imgs_16), ("32x32 -> 34x34", imgs_32)):
            draw.rectangle([20, y, w - 20, y + block_h - 6], fill=bg)
            draw.text((32, y + 8), f"{theme_name}  |  {src_label}", fill=fg, font=font_sub)
            for idx, spec in enumerate(BUBBLE_SPECS):
                r = idx // cols
                c_i = idx % cols
                im = img_map[spec["file"]].resize((disp, disp), Image.Resampling.NEAREST)
                sheet.alpha_composite(im, (36 + c_i * cell, y + 32 + r * cell))
            y += block_h
        y += 12

    sheet.save(out_path, "PNG")


def _make_comparison_preview(
    imgs_16: Dict[str, Image.Image],
    imgs_32: Dict[str, Image.Image],
    out_path: Path,
) -> None:
    font_title = _load_preview_font(17)
    font_sub = _load_preview_font(13)
    disp = 96
    cell_w = 248
    cell_h = 140
    cols = 4
    rows = 8
    pad = 24
    top = 58
    w = pad * 2 + cols * cell_w
    h = top + rows * cell_h + pad

    sheet = Image.new("RGBA", (w, h), (26, 30, 46, 255))
    draw = ImageDraw.Draw(sheet)
    draw.text((pad, 16), "Side-by-Side Comparison: 16x16 (Left, 6x) vs 32x32 (Right, 3x) at 96x96 Display Size", fill=(255, 246, 229, 255), font=font_title)

    for idx, spec in enumerate(BUBBLE_SPECS):
        r = idx // cols
        col = idx % cols
        x0 = pad + col * cell_w
        y0 = top + r * cell_h
        draw.rectangle([x0 + 4, y0 + 4, x0 + cell_w - 8, y0 + cell_h - 8], fill=(38, 43, 64, 255))

        s16 = imgs_16[spec["file"]].resize((disp, disp), Image.Resampling.NEAREST)
        s32 = imgs_32[spec["file"]].resize((disp, disp), Image.Resampling.NEAREST)
        sheet.alpha_composite(s16, (x0 + 14, y0 + 10))
        sheet.alpha_composite(s32, (x0 + 14 + disp + 12, y0 + 10))

        draw.text((x0 + 14, y0 + 110), f"{spec['id']}. {spec['file'].replace('.png', '')}", fill=(255, 246, 229, 255), font=font_sub)

    sheet.save(out_path, "PNG")


def _make_on_cars_preview(
    imgs_16: Dict[str, Image.Image],
    imgs_32: Dict[str, Image.Image],
    out_path: Path,
) -> None:
    font_title = _load_preview_font(16)
    font_sec = _load_preview_font(14)
    font_sub = _load_preview_font(12)
    sport_path = CAR_ASSETS_ROOT / "sport" / "00.png"
    super_path = CAR_ASSETS_ROOT / "supercar" / "0.png"
    car_sport = Image.open(sport_path).convert("RGBA") if sport_path.exists() else None
    car_super = Image.open(super_path).convert("RGBA") if super_path.exists() else None

    samples_misket = [
        "happy_smile.png", "happy_star.png", "love_heart.png", "sleepy_zzz.png",
        "curious_bulb.png", "scared_surprise.png", "sad_rain.png", "playful_race.png",
    ]
    samples_kivilcim = [
        "happy_laugh.png", "love_kiss.png", "angry_fire.png", "angry_symbol.png",
        "sleepy_moon.png", "curious_search.png", "scared_panic.png", "playful_trophy.png",
    ]

    cell_w, cell_h = 190, 172
    pad = 24
    w = pad * 2 + 4 * cell_w
    h = 74 + 4 * cell_h + 70

    sheet = Image.new("RGBA", (w, h), (30, 35, 52, 255))
    draw = ImageDraw.Draw(sheet)
    draw.text((pad, 16), "In-Context Car Preview — Actual 1:1 Ratio (100x100 Cars + 34x34 Bubbles from 32x32 Source)", fill=(255, 246, 229, 255), font=font_title)

    sections = [
        ("Misket (sport) — 8 Emotion Examples (Light & Dark Backgrounds)", car_sport, samples_misket, 54),
        ("Kıvılcım (supercar) — 8 Emotion Examples (Light & Dark Backgrounds)", car_super, samples_kivilcim, 54 + 2 * cell_h + 38),
    ]

    for sec_title, car_img, file_list, start_y in sections:
        draw.text((pad, start_y), sec_title, fill=(255, 212, 92, 255), font=font_sec)
        for i, fname in enumerate(file_list):
            r = i // 4
            col = i % 4
            x0 = pad + col * cell_w
            y0 = start_y + 24 + r * cell_h
            bg = (224, 232, 242, 255) if (i % 2 == 0) else (28, 33, 48, 255)
            fg = (32, 35, 56, 255) if (i % 2 == 0) else (235, 240, 250, 255)
            draw.rectangle([x0 + 6, y0 + 6, x0 + cell_w - 6, y0 + cell_h - 6], fill=bg)

            if car_img is not None:
                cx = x0 + (cell_w - car_img.width) // 2 - 8
                cy = y0 + 50
                sheet.alpha_composite(car_img, (cx, cy))
                bub = imgs_32[fname].resize((34, 34), Image.Resampling.NEAREST)
                bx = cx + car_img.width - 34 - 10
                by = cy - 34 + 26
                sheet.alpha_composite(bub, (bx, by))

            draw.text((x0 + 14, y0 + cell_h - 24), fname.replace(".png", ""), fill=fg, font=font_sub)

    sheet.save(out_path, "PNG")


def write_manifest() -> None:
    manifest = {
        "collection": "DesktopCar Custom Emotion Bubbles",
        "version": "1.0.0",
        "total_icons": len(BUBBLE_SPECS),
        "resolutions": ["16x16", "32x32"],
        "format": "PNG RGBA (binary alpha: 0 or 255, no anti-aliasing, no #FF00FF)",
        "palette_file": "source/palette.json",
        "icons": [
            {
                "id": spec["id"],
                "name": spec["file"].replace(".png", ""),
                "file": spec["file"],
                "category": spec["category"],
                "description": spec["desc"],
                "paths": {
                    "16x16": f"16x16/{spec['file']}",
                    "32x32": f"32x32/{spec['file']}",
                },
            }
            for spec in BUBBLE_SPECS
        ],
    }
    (ROOT_DIR / "manifest.json").write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")


def main() -> None:
    fix_16_grid_tweaks()
    palette = load_palette()

    OUT_16.mkdir(parents=True, exist_ok=True)
    OUT_32.mkdir(parents=True, exist_ok=True)
    OUT_PREVIEWS.mkdir(parents=True, exist_ok=True)

    imgs_16: Dict[str, Image.Image] = {}
    imgs_32: Dict[str, Image.Image] = {}

    for spec in BUBBLE_SPECS:
        fname = spec["file"]
        im16 = render_16(fname, palette)
        im32 = render_32(fname, palette)
        im16.save(OUT_16 / fname, "PNG")
        im32.save(OUT_32 / fname, "PNG")
        imgs_16[fname] = im16
        imgs_32[fname] = im32

    build_previews(imgs_16, imgs_32)
    write_manifest()
    print(f"Generated {len(imgs_16)} 16x16 icons, {len(imgs_32)} 32x32 icons, 5 previews, and manifest.json.")


if __name__ == "__main__":
    main()
