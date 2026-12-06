"""Какие возможности доступны в текущем окружении (зависит от установленных пакетов)."""

from __future__ import annotations

import importlib.util

# Модуль Python → пакет pip из pyproject.toml. Без них распознавание и просмотр не работают.
REQUIRED_PACKAGES: dict[str, str] = {
    "pymupdf": "PyMuPDF",
    "PIL": "Pillow",
    "numpy": "numpy",
    "cv2": "opencv-python-headless",
    "zxingcpp": "zxing-cpp",
    "rapidocr": "rapidocr",
    "onnxruntime": "onnxruntime",
    "pillow_heif": "pillow-heif",
}

SETUP_HINT = (
    r"Закройте приложение и выполните scripts\setup.ps1 — документы распознаются после запуска."
)


def _installed(module: str) -> bool:
    try:
        return importlib.util.find_spec(module) is not None
    except (ImportError, ValueError):
        return False


def detect_capabilities() -> list[str]:
    """qr — zxing-cpp, pdf_text — PyMuPDF, ocr — RapidOCR + onnxruntime, heic — pillow-heif."""
    result: list[str] = []
    if _installed("zxingcpp") and _installed("PIL"):
        result.append("qr")
    if _installed("pymupdf"):
        result.append("pdf_text")
    if _installed("rapidocr") and _installed("onnxruntime"):
        result.append("ocr")
    if _installed("pillow_heif"):
        result.append("heic")
    return result


def missing_packages() -> list[str]:
    """Пакеты из pyproject.toml, которых нет в окружении: значит, scripts/setup.ps1 не запускали."""
    return [package for module, package in REQUIRED_PACKAGES.items() if not _installed(module)]


def missing_message(missing: list[str]) -> str:
    """Понятная ошибка вместо «500»: чего не хватает и что сделать."""
    listed = ", ".join(missing) if missing else "часть пакетов"
    return f"Не установлены компоненты DocEngine: {listed}. {SETUP_HINT}"
