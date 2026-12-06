"""Поиск TTF-шрифтов с кириллицей на Windows, Linux и macOS."""

from __future__ import annotations

import os
import sys
from functools import cache, lru_cache
from pathlib import Path

# Сначала шрифты, которые есть и в Windows, и в пакете msttcorefonts на Linux, —
# тогда набор данных одинаков на разных машинах.
_CANDIDATES = {
    "mono": ("courbd.ttf", "consolab.ttf", "LiberationMono-Bold.ttf", "DejaVuSansMono-Bold.ttf"),
    "sans": ("arial.ttf", "LiberationSans-Regular.ttf", "DejaVuSans.ttf", "Arial.ttf"),
    "sans_bold": (
        "arialbd.ttf",
        "LiberationSans-Bold.ttf",
        "DejaVuSans-Bold.ttf",
        "Arial Bold.ttf",
    ),
}


def _font_dirs() -> list[Path]:
    dirs: list[Path] = []
    if sys.platform == "win32":
        dirs.append(Path(os.environ.get("WINDIR", r"C:\Windows")) / "Fonts")
        local = os.environ.get("LOCALAPPDATA")
        if local:
            dirs.append(Path(local) / "Microsoft" / "Windows" / "Fonts")
    elif sys.platform == "darwin":
        dirs += [
            Path("/Library/Fonts"),
            Path("/System/Library/Fonts"),
            Path.home() / "Library/Fonts",
        ]
    else:
        dirs += [Path("/usr/share/fonts"), Path("/usr/local/share/fonts"), Path.home() / ".fonts"]
    return [d for d in dirs if d.is_dir()]


@lru_cache(maxsize=1)
def _index() -> dict[str, Path]:
    found: dict[str, Path] = {}
    for directory in _font_dirs():
        for path in directory.rglob("*.tt[fc]"):
            found.setdefault(path.name.lower(), path)
    return found


@cache
def find_font(role: str) -> Path:
    """Путь к шрифту роли mono / sans / sans_bold; ошибка с подсказкой, если не нашёлся."""
    index = _index()
    for name in _CANDIDATES[role]:
        path = index.get(name.lower())
        if path:
            return path
    raise FileNotFoundError(
        f"Не найден шрифт с кириллицей ({', '.join(_CANDIDATES[role])}). "
        "Установите Arial/Courier New (Windows) или пакет fonts-liberation (Linux)."
    )


@cache
def has_glyph(role: str, char: str) -> bool:
    """Есть ли символ в шрифте роли (например, знак рубля есть не во всех версиях Arial)."""
    import pymupdf

    return bool(pymupdf.Font(fontfile=str(find_font(role))).has_glyph(ord(char)))
