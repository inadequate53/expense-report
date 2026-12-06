import io

import pymupdf
import pytest
from fastapi.testclient import TestClient
from PIL import Image

from docengine.app import PAGE_COUNT_HEADER, TOKEN_HEADER, create_app
from docengine.render import RenderError, render_page

TOKEN = "test-token"


def client() -> TestClient:
    return TestClient(create_app(TOKEN))


def two_page_pdf() -> bytes:
    document = pymupdf.open()
    for text in ("Первая", "Вторая"):
        page = document.new_page(width=300, height=600)
        page.insert_text((20, 40), text, fontsize=20)
    return document.tobytes()


def photo(width: int = 1600, height: int = 900) -> bytes:
    image = Image.new("RGB", (width, height), "white")
    image.paste((0, 0, 0), (0, 0, 100, 100))  # чёрный квадрат в левом верхнем углу
    buffer = io.BytesIO()
    image.save(buffer, format="JPEG")
    return buffer.getvalue()


def opened(content: bytes) -> Image.Image:
    return Image.open(io.BytesIO(content))


def test_pdf_page_is_rendered_to_requested_width() -> None:
    result = render_page(two_page_pdf(), page=2, width=600)
    assert result.media_type == "image/png"
    assert result.page_count == 2
    assert opened(result.content).size == (600, 1200)


def test_pdf_rotation_swaps_sides() -> None:
    result = render_page(two_page_pdf(), width=600, rotate=90)
    assert opened(result.content).size == (600, 300)


def test_photo_is_downscaled_and_rotated_clockwise() -> None:
    result = render_page(photo(), width=450, rotate=90)
    image = opened(result.content).convert("L")
    assert result.media_type == "image/jpeg"
    assert image.size == (450, 800)
    # После поворота по часовой левый верхний угол оказывается справа сверху.
    assert image.getpixel((440, 10)) < 60
    assert image.getpixel((10, 10)) > 200


def test_small_image_is_not_upscaled_and_screenshot_stays_png() -> None:
    buffer = io.BytesIO()
    Image.new("RGB", (300, 500), "white").save(buffer, format="PNG")
    result = render_page(buffer.getvalue(), width=1200)
    assert result.media_type == "image/png"
    assert opened(result.content).size == (300, 500)


@pytest.mark.parametrize(
    ("data", "kwargs", "message"),
    [
        (b"not a document", {}, "не PDF"),
        (b"%PDF-1.4 broken", {}, "повреждён"),
        (two_page_pdf(), {"page": 3}, "страницы 3 нет"),
        (photo(), {"page": 2}, "одна страница"),
        (photo(), {"rotate": 45}, "Поворот"),
        (photo(), {"width": 50}, "Ширина"),
        (photo(), {"page": 0}, "с единицы"),
    ],
)
def test_invalid_requests_are_explained(data: bytes, kwargs: dict, message: str) -> None:
    with pytest.raises(RenderError, match=message):
        render_page(data, **kwargs)


def test_render_endpoint_returns_image_and_page_count() -> None:
    response = client().post(
        "/v1/render",
        params={"page": 1, "width": 600},
        content=two_page_pdf(),
        headers={TOKEN_HEADER: TOKEN, "Content-Type": "application/octet-stream"},
    )
    assert response.status_code == 200
    assert response.headers["content-type"] == "image/png"
    assert response.headers[PAGE_COUNT_HEADER] == "2"
    assert opened(response.content).width == 600


def test_render_endpoint_requires_token_and_explains_errors() -> None:
    assert client().post("/v1/render", content=photo()).status_code == 401
    response = client().post(
        "/v1/render", params={"page": 5}, content=photo(), headers={TOKEN_HEADER: TOKEN}
    )
    assert response.status_code == 422
    assert response.json()["detail"] == "У изображения одна страница."
