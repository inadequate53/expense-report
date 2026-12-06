import pytest

from docengine.__main__ import TOKEN_ENV, is_loopback, main


@pytest.mark.parametrize("host", ["127.0.0.1", "localhost", "::1"])
def test_loopback_hosts_are_allowed(host: str) -> None:
    assert is_loopback(host)


@pytest.mark.parametrize("host", ["0.0.0.0", "192.168.1.10", "example.com"])  # noqa: S104
def test_external_hosts_are_rejected(host: str) -> None:
    assert not is_loopback(host)


def test_main_refuses_external_host(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setenv(TOKEN_ENV, "x")
    assert main(["--host", "0.0.0.0", "--port", "5999"]) == 2  # noqa: S104


def test_main_requires_token(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.delenv(TOKEN_ENV, raising=False)
    assert main(["--port", "5999"]) == 2
