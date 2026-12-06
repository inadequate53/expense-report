"""Окружение без пакетов распознавания: ошибка 503 с подсказкой вместо «500»."""

import sys

import pytest
from fastapi.testclient import TestClient

from docengine import capabilities
from docengine.app import TOKEN_HEADER, create_app

TOKEN = "test-token"
HEADERS = {TOKEN_HEADER: TOKEN, "Content-Type": "application/octet-stream"}


@pytest.fixture
def bare_environment(monkeypatch: pytest.MonkeyPatch) -> None:
    """Как venv, созданный до этапа 2: FastAPI есть, PyMuPDF, Pillow и OCR — нет."""
    absent = {"pymupdf", "PIL", "zxingcpp", "rapidocr"}
    real = capabilities._installed
    monkeypatch.setattr(
        capabilities, "_installed", lambda module: module not in absent and real(module)
    )
    monkeypatch.setitem(sys.modules, "docengine.extract.pipeline", None)
    monkeypatch.setitem(sys.modules, "docengine.render", None)


def test_missing_packages_are_named(bare_environment: None) -> None:
    assert capabilities.missing_packages() == ["PyMuPDF", "Pillow", "zxing-cpp", "rapidocr"]


def test_health_reports_missing_packages(bare_environment: None) -> None:
    body = TestClient(create_app(TOKEN)).get("/health", headers={TOKEN_HEADER: TOKEN}).json()
    assert body["status"] == "ok"
    assert body["capabilities"] == ["heic"]
    assert "PyMuPDF" in body["missing"]


@pytest.mark.parametrize("path", ["/v1/extract", "/v1/render"])
def test_processing_returns_503_with_hint(bare_environment: None, path: str) -> None:
    response = TestClient(create_app(TOKEN)).post(path, content=b"%PDF-1.7", headers=HEADERS)
    assert response.status_code == 503
    detail = response.json()["detail"]
    assert "PyMuPDF" in detail
    assert r"scripts\setup.ps1" in detail
