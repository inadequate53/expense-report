from fastapi.testclient import TestClient

from docengine import app as app_module
from docengine.app import TOKEN_HEADER, create_app

TOKEN = "test-token"


def client() -> TestClient:
    return TestClient(create_app(TOKEN))


def test_extract_requires_token(ofd_pdf: bytes) -> None:
    assert client().post("/v1/extract", content=ofd_pdf).status_code == 401


def test_extract_returns_fields(ofd_pdf: bytes) -> None:
    response = client().post(
        "/v1/extract",
        params={"filename": "чек_12345.pdf"},
        content=ofd_pdf,
        headers={TOKEN_HEADER: TOKEN, "Content-Type": "application/octet-stream"},
    )
    assert response.status_code == 200
    body = response.json()
    assert body["kind"] == "pdf"
    assert body["fields"]["total_kopecks"] == {
        "value": 103650,
        "source": "qr",
        "confidence": "high",
        "alternatives": [{"source": "pdf_text", "value": 103650}],
    }
    assert body["needs_review"] is False


def test_extract_rejects_garbage_and_empty() -> None:
    headers = {TOKEN_HEADER: TOKEN}
    assert (
        client().post("/v1/extract", content=b"not a document", headers=headers).status_code == 422
    )
    assert client().post("/v1/extract", content=b"", headers=headers).status_code == 422


def test_extract_rejects_too_large(monkeypatch, ofd_pdf: bytes) -> None:
    monkeypatch.setattr(app_module, "MAX_DOCUMENT_BYTES", 10)
    response = client().post("/v1/extract", content=ofd_pdf, headers={TOKEN_HEADER: TOKEN})
    assert response.status_code == 413
