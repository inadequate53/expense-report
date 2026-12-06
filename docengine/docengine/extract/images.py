"""Загрузка изображений (включая HEIC с iPhone) и определение типа файла по сигнатуре."""

from __future__ import annotations

import io

from PIL import Image, ImageOps

try:  # HEIC/HEIF — необязательная зависимость.
    from pillow_heif import register_heif_opener

    register_heif_opener()
    HEIC_SUPPORTED = True
except ImportError:  # pragma: no cover — зависит от окружения
    HEIC_SUPPORTED = False

# Ограничение против «бомб» распаковки: ~120 Мпикс хватает даже для фото с телефона.
Image.MAX_IMAGE_PIXELS = 120_000_000

IMAGE_KINDS = ("jpeg", "png", "heic", "webp", "tiff", "bmp", "gif")
_HEIF_BRANDS = (b"heic", b"heix", b"mif1", b"msf1", b"heim", b"hevc")


def detect_kind(data: bytes) -> str | None:
    """Тип файла по первым байтам (как FileKindDetector в .NET-части)."""
    head = data[:32]
    if head.startswith(b"%PDF-"):
        return "pdf"
    if head.startswith(b"\xff\xd8\xff"):
        return "jpeg"
    if head.startswith(b"\x89PNG\r\n\x1a\n"):
        return "png"
    if head[4:8] == b"ftyp" and head[8:12] in _HEIF_BRANDS:
        return "heic"
    if head.startswith(b"RIFF") and head[8:12] == b"WEBP":
        return "webp"
    if head.startswith((b"II*\x00", b"MM\x00*")):
        return "tiff"
    if head.startswith(b"BM"):
        return "bmp"
    if head.startswith((b"GIF87a", b"GIF89a")):
        return "gif"
    return None


def load_image(data: bytes) -> Image.Image:
    """Открывает изображение, поворачивает по EXIF и приводит к RGB."""
    with Image.open(io.BytesIO(data)) as source:
        source.seek(0)  # у GIF/TIFF берём первый кадр
        image = ImageOps.exif_transpose(source)
        if image.mode in ("RGBA", "LA", "P"):
            image = image.convert("RGBA")
            background = Image.new("RGB", image.size, "white")
            background.paste(image, mask=image.getchannel("A"))
            return background
        return image.convert("RGB")
