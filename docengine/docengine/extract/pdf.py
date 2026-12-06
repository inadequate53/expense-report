"""Работа с PDF через PyMuPDF: текстовый слой и растеризация страниц."""

from __future__ import annotations

from collections.abc import Iterator
from dataclasses import dataclass

import pymupdf
from PIL import Image

# Сколько символов на странице считаем «настоящим» текстовым слоем, а не мусором сканера.
MIN_TEXT_CHARS = 40


@dataclass(slots=True)
class PdfPage:
    number: int
    text_lines: list[str]
    image: Image.Image

    @property
    def has_text_layer(self) -> bool:
        return sum(len(line.strip()) for line in self.text_lines) >= MIN_TEXT_CHARS


def page_count(data: bytes) -> int:
    with pymupdf.open(stream=data, filetype="pdf") as document:
        return document.page_count


def iter_pages(data: bytes, max_pages: int, dpi: int = 200) -> Iterator[PdfPage]:
    """Первые max_pages страниц: строки текстового слоя и картинка страницы."""
    with pymupdf.open(stream=data, filetype="pdf") as document:
        if document.needs_pass:
            raise ValueError("PDF защищён паролем.")
        for number in range(min(document.page_count, max_pages)):
            page = document[number]
            text = page.get_text("text", sort=True)
            lines = [line for line in text.splitlines() if line.strip()]
            pixmap = page.get_pixmap(dpi=dpi, alpha=False)
            image = Image.frombytes("RGB", (pixmap.width, pixmap.height), pixmap.samples)
            yield PdfPage(number + 1, lines, image)
