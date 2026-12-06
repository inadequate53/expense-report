"""OCR: абстракция движка и реализация на RapidOCR (PP-OCRv5, модель для кириллицы).

Модели скачиваются при первом запуске (scripts/setup.ps1 делает это заранее командой
``python -m docengine.extract.ocr --warmup``). Устройство выбирается переменной
DOCENGINE_OCR_DEVICE: cpu (по умолчанию), cuda или dml (DirectML на Windows; нужен пакет
onnxruntime-directml вместо onnxruntime).
"""

from __future__ import annotations

import logging
import math
import os
import statistics
import sys
import threading
from dataclasses import dataclass
from functools import lru_cache
from typing import Protocol

from PIL import Image

log = logging.getLogger("docengine.ocr")


@dataclass(frozen=True, slots=True)
class OcrLine:
    text: str
    score: float
    center_y: float
    left: float


@dataclass(frozen=True, slots=True)
class OcrResult:
    engine: str
    lines: list[OcrLine]

    @property
    def texts(self) -> list[str]:
        return [line.text for line in self.lines]

    @property
    def mean_score(self) -> float:
        """Средняя уверенность, взвешенная по длине строк."""
        total = sum(len(line.text) for line in self.lines)
        if total == 0:
            return 0.0
        return sum(line.score * len(line.text) for line in self.lines) / total


class OcrEngine(Protocol):
    name: str

    def recognize(self, image: Image.Image) -> OcrResult: ...


@dataclass(frozen=True, slots=True)
class _Box:
    """Фрагмент текста: центр и высота в координатах, выровненных по наклону страницы."""

    text: str
    score: float
    center_y: float
    height: float
    left: float


def _deskewed_boxes(raw: list[tuple[list[list[float]], str, float]]) -> list[_Box]:
    """Поворачивает координаты на средний наклон текста, чтобы строки снова стали горизонтальными.

    На фото чек обычно чуть повёрнут: без поправки фрагменты соседних строк перекрываются по
    вертикали и склеиваются в одну строку.
    """
    angles = []
    for points, _, _ in raw:
        (x0, y0), (x1, y1) = points[0], points[1]
        if abs(x1 - x0) > 1:
            angles.append(math.atan2(y1 - y0, x1 - x0))
    angle = statistics.median(angles) if angles else 0.0
    cos, sin = math.cos(angle), math.sin(angle)
    boxes: list[_Box] = []
    for points, text, score in raw:
        rotated = [(x * cos + y * sin, -x * sin + y * cos) for x, y in points]
        ys = [y for _, y in rotated]
        xs = [x for x, _ in rotated]
        top, bottom = min(ys), max(ys)
        boxes.append(_Box(text, score, (top + bottom) / 2, max(bottom - top, 1.0), min(xs)))
    return boxes


def group_into_lines(boxes: list[_Box]) -> list[OcrLine]:
    """Склеивает фрагменты текста, стоящие на одной строке, слева направо."""
    rows: list[list[_Box]] = []
    for box in sorted(boxes, key=lambda b: b.center_y):
        for row in rows:
            row_center = statistics.fmean(b.center_y for b in row)
            row_height = statistics.fmean(b.height for b in row)
            if abs(box.center_y - row_center) <= 0.5 * min(box.height, row_height):
                row.append(box)
                break
        else:
            rows.append([box])

    lines: list[OcrLine] = []
    for row in rows:
        row.sort(key=lambda b: b.left)
        text = " ".join(b.text.strip() for b in row if b.text.strip())
        if not text:
            continue
        chars = sum(len(b.text) for b in row) or 1
        score = sum(b.score * len(b.text) for b in row) / chars
        center = statistics.fmean(b.center_y for b in row)
        lines.append(OcrLine(text, score, center, row[0].left))
    lines.sort(key=lambda line: line.center_y)
    return lines


class RapidOcrEngine:
    """RapidOCR на onnxruntime: детектор PP-OCRv5 + распознаватель eslav (кириллица+латиница)."""

    name = "rapidocr-ppocrv5-eslav"

    def __init__(self, device: str = "cpu") -> None:
        self._device = device
        self._engine = None
        self._lock = threading.Lock()

    def _load(self):
        from rapidocr import LangDet, LangRec, ModelType, OCRVersion, RapidOCR

        params: dict[str, object] = {
            "Det.ocr_version": OCRVersion.PPOCRV5,
            "Det.model_type": ModelType.MOBILE,
            "Det.lang_type": LangDet.CH,
            "Rec.ocr_version": OCRVersion.PPOCRV5,
            "Rec.model_type": ModelType.MOBILE,
            "Rec.lang_type": LangRec.ESLAV,
            "Global.use_cls": False,
            "Global.log_level": "warning",
        }
        if self._device == "cuda":
            params["EngineConfig.onnxruntime.use_cuda"] = True
        elif self._device == "dml":
            params["EngineConfig.onnxruntime.use_dml"] = True
        models_dir = os.environ.get("DOCENGINE_MODELS_DIR")
        if models_dir:
            params["Global.model_root_dir"] = models_dir
        return RapidOCR(params=params)

    def recognize(self, image: Image.Image) -> OcrResult:
        with self._lock:
            if self._engine is None:
                self._engine = self._load()
            output = self._engine(image)
        raw: list[tuple[list[list[float]], str, float]] = []
        if output.boxes is not None and output.txts is not None:
            for points, text, score in zip(output.boxes, output.txts, output.scores, strict=True):
                raw.append(([[float(x), float(y)] for x, y in points], text, float(score)))
        return OcrResult(self.name, group_into_lines(_deskewed_boxes(raw)))


def ocr_available() -> bool:
    try:
        import rapidocr  # noqa: F401
    except ImportError:
        return False
    return True


@lru_cache(maxsize=1)
def get_ocr_engine() -> OcrEngine | None:
    """Общий экземпляр движка (модели загружаются один раз) или None, если OCR не установлен."""
    if not ocr_available():
        return None
    device = os.environ.get("DOCENGINE_OCR_DEVICE", "cpu").strip().lower() or "cpu"
    return RapidOcrEngine(device)


def warmup() -> int:
    """Скачивает модели и проверяет, что OCR работает."""
    engine = get_ocr_engine()
    if engine is None:
        print("OCR не установлен: pip install rapidocr onnxruntime", file=sys.stderr)
        return 1
    image = Image.new("RGB", (400, 120), "white")
    from PIL import ImageDraw

    ImageDraw.Draw(image).text((20, 40), "ITOG 123.45", fill="black")
    result = engine.recognize(image)
    print(f"OCR готов ({engine.name}): {' | '.join(result.texts) or 'текст не найден'}")
    return 0


if __name__ == "__main__":
    logging.basicConfig(level=logging.INFO)
    if "--warmup" in sys.argv:
        sys.exit(warmup())
    print("Использование: python -m docengine.extract.ocr --warmup")
