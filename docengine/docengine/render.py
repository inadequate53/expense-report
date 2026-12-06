"""Картинка страницы для просмотра в интерфейсе.

PDF растеризуется, фото уменьшается до нужной ширины. Поворот задаётся по часовой стрелке:
так пользователь выпрямляет снимок, сделанный боком. Ориентация из EXIF учитывается всегда.
"""

from __future__ import annotations

import io
from dataclasses import dataclass

from PIL import Image

from .extract.images import IMAGE_KINDS, detect_kind, load_image

MIN_WIDTH = 200
MAX_WIDTH = 4000
# Ограничение на размер картинки страницы: длинная лента чека не должна съесть память.
MAX_PIXELS = 40_000_000
ROTATIONS = (0, 90, 180, 270)
# Скриншоты и картинки без потерь отдаём в PNG, фото — в JPEG.
_LOSSLESS_KINDS = ("png", "gif", "bmp")
_TRANSPOSE = {
    90: Image.Transpose.ROTATE_270,
    180: Image.Transpose.ROTATE_180,
    270: Image.Transpose.ROTATE_90,
}


class RenderError(ValueError):
    """Страницу нельзя показать: файл повреждён, защищён паролем или такой страницы нет."""


@dataclass(frozen=True, slots=True)
class RenderedPage:
    content: bytes
    media_type: str
    page_count: int
    width: int
    height: int


def render_page(data: bytes, page: int = 1, width: int = 1200, rotate: int = 0) -> RenderedPage:
    """Страница page (с единицы) шириной не больше width пикселей, повёрнутая на rotate градусов."""
    if rotate not in ROTATIONS:
        raise RenderError("Поворот задаётся в градусах: 0, 90, 180 или 270.")
    if not MIN_WIDTH <= width <= MAX_WIDTH:
        raise RenderError(f"Ширина — от {MIN_WIDTH} до {MAX_WIDTH} пикселей.")
    if page < 1:
        raise RenderError("Страницы нумеруются с единицы.")

    kind = detect_kind(data)
    if kind == "pdf":
        return _render_pdf(data, page, width, rotate)
    if kind in IMAGE_KINDS:
        return _render_image(data, kind, page, width, rotate)
    raise RenderError("Файл не PDF и не изображение.")


def _render_pdf(data: bytes, page: int, width: int, rotate: int) -> RenderedPage:
    import pymupdf

    try:
        document = pymupdf.open(stream=data, filetype="pdf")
    except (RuntimeError, ValueError) as error:  # FileDataError наследует RuntimeError
        raise RenderError("PDF повреждён.") from error

    with document:
        if document.needs_pass:
            raise RenderError("PDF защищён паролем.")
        count = document.page_count
        if page > count:
            raise RenderError(f"В документе {count} стр., страницы {page} нет.")

        rect = document[page - 1].rect
        source_width = rect.height if rotate in (90, 270) else rect.width
        zoom = width / max(source_width, 1.0)
        area = rect.width * rect.height * zoom * zoom
        if area > MAX_PIXELS:
            zoom *= (MAX_PIXELS / area) ** 0.5

        matrix = pymupdf.Matrix(zoom, zoom).prerotate(rotate)  # prerotate поворачивает по часовой
        pixmap = document[page - 1].get_pixmap(matrix=matrix, alpha=False)
        return RenderedPage(pixmap.tobytes("png"), "image/png", count, pixmap.width, pixmap.height)


def _render_image(data: bytes, kind: str, page: int, width: int, rotate: int) -> RenderedPage:
    if page != 1:
        raise RenderError("У изображения одна страница.")
    try:
        image = load_image(data)
    except (OSError, ValueError, Image.DecompressionBombError) as error:
        raise RenderError("Изображение повреждено или этот формат не поддерживается.") from error

    if rotate:
        image = image.transpose(_TRANSPOSE[rotate])
    if image.width > width:
        height = max(1, round(image.height * width / image.width))
        image = image.resize((width, height), Image.Resampling.LANCZOS)

    buffer = io.BytesIO()
    if kind in _LOSSLESS_KINDS:
        image.save(buffer, format="PNG", optimize=True)
        media_type = "image/png"
    else:
        image.save(buffer, format="JPEG", quality=85, optimize=True)
        media_type = "image/jpeg"
    return RenderedPage(buffer.getvalue(), media_type, 1, image.width, image.height)
