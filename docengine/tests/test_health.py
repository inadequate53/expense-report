from fastapi.testclient import TestClient

from docengine import __version__
from docengine.app import TOKEN_HEADER, create_app

TOKEN = "test-token"


def make_client() -> TestClient:
    return TestClient(create_app(TOKEN))


def test_health_requires_token() -> None:
    response = make_client().get("/health")
    assert response.status_code == 401


def test_health_rejects_wrong_token() -> None:
    response = make_client().get("/health", headers={TOKEN_HEADER: "wrong"})
    assert response.status_code == 401


def test_health_returns_ok_with_token() -> None:
    response = make_client().get("/health", headers={TOKEN_HEADER: TOKEN})
    assert response.status_code == 200
    body = response.json()
    assert body["status"] == "ok"
    assert body["version"] == __version__
    assert {"qr", "pdf_text"} <= set(body["capabilities"])


def test_docs_are_disabled() -> None:
    client = make_client()
    assert client.get("/docs", headers={TOKEN_HEADER: TOKEN}).status_code == 404
    assert client.get("/openapi.json", headers={TOKEN_HEADER: TOKEN}).status_code == 404


def test_health_lists_no_missing_packages_in_full_install() -> None:
    body = make_client().get("/health", headers={TOKEN_HEADER: TOKEN}).json()
    assert body["missing"] == []
