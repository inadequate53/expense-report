"""HTTP-приложение DocEngine. Слушает только loopback и принимает запросы с токеном."""

from __future__ import annotations

import secrets
from typing import Annotated

from fastapi import Depends, FastAPI, Header, HTTPException, Query, Request, Response, status
from fastapi.concurrency import run_in_threadpool
from pydantic import BaseModel

from . import __version__
from .capabilities import detect_capabilities, missing_message, missing_packages
from .extract.models import ExtractionResult

TOKEN_HEADER = "X-DocEngine-Token"  # noqa: S105 — имя, а не значение
PAGE_COUNT_HEADER = "X-Page-Count"
MAX_DOCUMENT_BYTES = 128 * 1024 * 1024  # не меньше лимита импорта в .NET (100 МБ)


class HealthResponse(BaseModel):
    status: str
    version: str
    capabilities: list[str]
    # Пакеты из pyproject.toml, которых нет в окружении: пока список не пуст, распознавание стоит.
    missing: list[str]


def create_app(token: str) -> FastAPI:
    """Создаёт приложение; все методы требуют заголовок X-DocEngine-Token."""
    if not token:
        raise ValueError("Токен DocEngine не задан.")

    expected = token.encode("utf-8")

    def require_token(
        provided: Annotated[str | None, Header(alias=TOKEN_HEADER)] = None,
    ) -> None:
        if provided is None or not secrets.compare_digest(provided.encode("utf-8"), expected):
            raise HTTPException(
                status_code=status.HTTP_401_UNAUTHORIZED,
                detail="Неверный или отсутствующий токен DocEngine.",
            )

    app = FastAPI(
        title="DocEngine",
        version=__version__,
        dependencies=[Depends(require_token)],
        docs_url=None,
        redoc_url=None,
        openapi_url=None,
    )

    capabilities = detect_capabilities()
    missing = missing_packages()

    @app.get("/health", response_model=HealthResponse)
    def health() -> HealthResponse:
        return HealthResponse(
            status="ok", version=__version__, capabilities=capabilities, missing=missing
        )

    @app.post("/v1/extract", response_model=ExtractionResult)
    async def extract(
        request: Request,
        filename: Annotated[str | None, Query(max_length=260)] = None,
        kind: Annotated[str | None, Query(max_length=10)] = None,
    ) -> ExtractionResult:
        """Реквизиты документа. Тело запроса — содержимое файла (application/octet-stream).

        Файл передаётся байтами, а не путём: DocEngine не читает файловую систему и не может
        получить доступ к чему-то кроме присланного документа.
        """
        try:
            from .extract.pipeline import UnsupportedDocumentError, extract_document
        except ImportError as error:
            raise _not_installed() from error

        data = await _read_document(request)
        try:
            return await run_in_threadpool(extract_document, data, filename, kind)
        except ImportError as error:  # модуль, который загружается только по необходимости
            raise _not_installed() from error
        except UnsupportedDocumentError as error:
            raise HTTPException(status.HTTP_422_UNPROCESSABLE_CONTENT, str(error)) from error
        except ValueError as error:  # например, PDF с паролем
            raise HTTPException(status.HTTP_422_UNPROCESSABLE_CONTENT, str(error)) from error

    @app.post("/v1/render")
    async def render(
        request: Request, page: int = 1, width: int = 1200, rotate: int = 0
    ) -> Response:
        """Картинка страницы для просмотра: PNG для PDF и скриншотов, JPEG для фото.

        Число страниц документа возвращается в заголовке X-Page-Count.
        """
        try:
            from .render import RenderError, render_page
        except ImportError as error:
            raise _not_installed() from error

        data = await _read_document(request)
        try:
            result = await run_in_threadpool(render_page, data, page, width, rotate)
        except ImportError as error:
            raise _not_installed() from error
        except RenderError as error:
            raise HTTPException(status.HTTP_422_UNPROCESSABLE_CONTENT, str(error)) from error
        return Response(
            result.content,
            media_type=result.media_type,
            headers={PAGE_COUNT_HEADER: str(result.page_count)},
        )

    return app


def _not_installed() -> HTTPException:
    """503, а не 500: документ не испорчен, просто окружение не готово — API подождёт и повторит."""
    return HTTPException(status.HTTP_503_SERVICE_UNAVAILABLE, missing_message(missing_packages()))


async def _read_document(request: Request) -> bytes:
    """Тело запроса с содержимым файла: не пустое и не больше MAX_DOCUMENT_BYTES."""
    length = request.headers.get("content-length")
    if length and length.isdigit() and int(length) > MAX_DOCUMENT_BYTES:
        raise HTTPException(status.HTTP_413_CONTENT_TOO_LARGE, "Файл больше 128 МБ.")
    data = await request.body()
    if not data:
        raise HTTPException(status.HTTP_422_UNPROCESSABLE_CONTENT, "Пустой файл.")
    if len(data) > MAX_DOCUMENT_BYTES:
        raise HTTPException(status.HTTP_413_CONTENT_TOO_LARGE, "Файл больше 128 МБ.")
    return data
