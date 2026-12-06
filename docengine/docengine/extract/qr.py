"""Поиск QR-кодов на изображении (zxing-cpp) с несколькими попытками предобработки."""

from __future__ import annotations

import numpy as np
import zxingcpp
from PIL import Image, ImageFilter, ImageOps


def _otsu(gray: np.ndarray) -> np.ndarray:
    if gray.min() == gray.max():  # однотонная картинка — бинаризовать нечего
        return gray
    histogram = np.bincount(gray.ravel(), minlength=256).astype(np.float64)
    total = gray.size
    cumulative = np.cumsum(histogram)
    weighted = np.cumsum(histogram * np.arange(256))
    mean_all = weighted[-1] / total
    with np.errstate(divide="ignore", invalid="ignore"):
        between = (mean_all * cumulative - weighted) ** 2 / (cumulative * (total - cumulative))
    threshold = int(np.argmax(np.nan_to_num(between)))
    return np.where(gray > threshold, 255, 0).astype(np.uint8)


def _variants(image: Image.Image):
    gray = ImageOps.grayscale(image)
    yield np.asarray(gray)
    longest = max(gray.size)
    if longest < 1600:  # мелкий QR на скриншоте — увеличиваем
        scale = 1600 / longest
        bigger = gray.resize((round(gray.width * scale), round(gray.height * scale)), Image.LANCZOS)
        yield np.asarray(bigger)
    elif longest > 2400:  # огромное фото — уменьшаем, чтобы модули QR стали чётче
        scale = 2000 / longest
        yield np.asarray(
            gray.resize((round(gray.width * scale), round(gray.height * scale)), Image.LANCZOS)
        )
    yield _otsu(np.asarray(gray))
    yield np.asarray(gray.filter(ImageFilter.MedianFilter(3)))


def decode_qr(image: Image.Image) -> list[str]:
    """Тексты всех найденных QR-кодов (без повторов, в порядке обнаружения)."""
    found: list[str] = []
    for variant in _variants(image):
        for binarizer in (zxingcpp.Binarizer.LocalAverage, zxingcpp.Binarizer.GlobalHistogram):
            results = zxingcpp.read_barcodes(
                variant,
                formats=zxingcpp.BarcodeFormat.QRCode,
                try_rotate=True,
                try_downscale=True,
                binarizer=binarizer,
            )
            for result in results:
                if result.valid and result.text and result.text not in found:
                    found.append(result.text)
            if found:
                return found
    return found
