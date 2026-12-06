"""Имитация фотографии чека телефоном: фон, наклон, перспектива, тени, размытие, шум, JPEG."""

from __future__ import annotations

import io
import random

import cv2
import numpy as np
from PIL import Image, ImageFilter


def _background(rng: random.Random, width: int, height: int) -> np.ndarray:
    base = np.array([rng.randint(90, 200), rng.randint(80, 180), rng.randint(60, 160)], np.float32)
    generator = np.random.default_rng(rng.randint(0, 2**31))
    noise = generator.normal(0, 12, (height // 8 + 1, width // 8 + 1)).astype(np.float32)
    texture = cv2.resize(noise, (width, height), interpolation=cv2.INTER_CUBIC)
    return np.clip(base + texture[..., None], 0, 255)


def photo(receipt: Image.Image, rng: random.Random, strength: float = 1.0) -> Image.Image:
    """Делает из «скана» чека правдоподобное фото. strength=1 — обычное, >2 — нечитаемое."""
    source = np.asarray(receipt.convert("RGB"), np.float32)
    height, width = source.shape[:2]
    pad_x, pad_y = int(width * 0.18), int(height * 0.08)
    canvas_w, canvas_h = width + 2 * pad_x, height + 2 * pad_y
    background = _background(rng, canvas_w, canvas_h)

    # Перспектива и поворот: углы чека смещаются случайно.
    jitter = 0.035 * strength
    src = np.float32([[0, 0], [width, 0], [width, height], [0, height]])
    dst = np.float32(
        [
            [
                pad_x + rng.uniform(-jitter, jitter) * width,
                pad_y + rng.uniform(-jitter, jitter) * height,
            ],
            [
                pad_x + width + rng.uniform(-jitter, jitter) * width,
                pad_y + rng.uniform(-jitter, jitter) * height,
            ],
            [
                pad_x + width + rng.uniform(-jitter, jitter) * width,
                pad_y + height + rng.uniform(-jitter, jitter) * height,
            ],
            [
                pad_x + rng.uniform(-jitter, jitter) * width,
                pad_y + height + rng.uniform(-jitter, jitter) * height,
            ],
        ]
    )
    angle = rng.uniform(-4, 4) * strength
    center = (canvas_w / 2, canvas_h / 2)
    rotation = cv2.getRotationMatrix2D(center, angle, 1.0)
    dst = cv2.transform(dst[None, :, :], rotation)[0].astype(np.float32)
    matrix = cv2.getPerspectiveTransform(src, dst)
    warped = cv2.warpPerspective(source, matrix, (canvas_w, canvas_h), flags=cv2.INTER_LINEAR)
    mask = cv2.warpPerspective(np.ones((height, width), np.float32), matrix, (canvas_w, canvas_h))
    composed = warped * mask[..., None] + background * (1 - mask[..., None])

    # Неравномерное освещение и мягкая тень.
    yy, xx = np.mgrid[0:canvas_h, 0:canvas_w].astype(np.float32)
    gx, gy = rng.uniform(-1, 1), rng.uniform(-1, 1)
    light = 1.0 + 0.12 * strength * ((xx / canvas_w - 0.5) * gx + (yy / canvas_h - 0.5) * gy)
    if rng.random() < 0.6:
        cx, cy = rng.uniform(0, canvas_w), rng.uniform(0, canvas_h)
        radius = rng.uniform(0.3, 0.6) * max(canvas_w, canvas_h)
        shadow = np.exp(-(((xx - cx) ** 2 + (yy - cy) ** 2) / (2 * radius**2)))
        light -= 0.18 * strength * shadow
    composed = composed * np.clip(light, 0.5, 1.2)[..., None]
    composed[..., 0] *= 1.02  # тёплый оттенок лампы
    composed[..., 2] *= 0.96

    noise = np.random.default_rng(rng.randint(0, 2**31)).normal(0, 3 + 2 * strength, composed.shape)
    image = Image.fromarray(np.clip(composed + noise, 0, 255).astype(np.uint8))
    blur = rng.uniform(0.4, 1.0) * strength
    if strength > 2:  # нечитаемое фото: сильно уменьшено и размыто
        small = image.resize((image.width // 5, image.height // 5), Image.BILINEAR)
        image = small.resize(image.size, Image.BILINEAR)
    image = image.filter(ImageFilter.GaussianBlur(blur))
    scale = rng.uniform(1.05, 1.35)
    return image.resize((round(image.width * scale), round(image.height * scale)), Image.BICUBIC)


def scan(receipt: Image.Image, rng: random.Random) -> Image.Image:
    """Скан на планшетном сканере: ровно, чуть серый фон, лёгкий шум."""
    array = np.asarray(receipt.convert("L"), np.float32)
    noise = np.random.default_rng(rng.randint(0, 2**31)).normal(0, 4, array.shape)
    array = np.clip(array * rng.uniform(0.93, 0.98) + noise, 0, 255)
    image = Image.fromarray(array.astype(np.uint8))
    return image.rotate(rng.uniform(-0.8, 0.8), resample=Image.BICUBIC, expand=True, fillcolor=245)


def jpeg_bytes(image: Image.Image, quality: int) -> bytes:
    buffer = io.BytesIO()
    image.convert("RGB").save(buffer, format="JPEG", quality=quality)
    return buffer.getvalue()


def png_bytes(image: Image.Image) -> bytes:
    buffer = io.BytesIO()
    image.save(buffer, format="PNG", optimize=True)
    return buffer.getvalue()


def heic_bytes(image: Image.Image, quality: int = 80) -> bytes:
    from pillow_heif import from_pillow

    buffer = io.BytesIO()
    from_pillow(image.convert("RGB")).save(buffer, format="HEIF", quality=quality)
    return buffer.getvalue()
