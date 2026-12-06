from datetime import date, datetime, time

import pytest

from docengine.extract.fiscal import build_fiscal_qr, complete_inn, is_valid_inn, parse_fiscal_qr

QR = "t=20260715T1432&s=1234.56&fn=7380440700123456&i=12345&fp=1234567890&n=1"


def test_parses_fiscal_qr() -> None:
    qr = parse_fiscal_qr(QR)
    assert qr is not None
    assert qr.date == date(2026, 7, 15)
    assert qr.time == time(14, 32)
    assert qr.total_kopecks == 123456
    assert (qr.fn, qr.fd, qr.fp) == ("7380440700123456", "12345", "1234567890")
    assert qr.operation == "income"


def test_parses_qr_with_seconds_url_and_return() -> None:
    qr = parse_fiscal_qr("https://check.example/?t=20260701T090507&s=10&fn=1&i=2&fp=3&n=2")
    assert qr is not None
    assert qr.time == time(9, 5, 7)
    assert qr.total_kopecks == 1000
    assert qr.operation == "income_return"


@pytest.mark.parametrize(
    "text",
    [
        "https://example.com",
        "t=20260715T1432&s=1234.56&fn=7380440700123456&i=12345",  # нет fp
        "t=2026-07-15&s=1&fn=1&i=1&fp=1",  # неверный формат времени
        "t=20260715T1432&s=abc&fn=1&i=1&fp=1",
        "t=20260715T1432&s=1.234&fn=1&i=1&fp=1",  # доли копеек
        "t=20261315T1432&s=1&fn=1&i=1&fp=1",  # 13-й месяц
    ],
)
def test_rejects_non_fiscal_qr(text: str) -> None:
    assert parse_fiscal_qr(text) is None


def test_build_and_parse_roundtrip() -> None:
    text = build_fiscal_qr(
        datetime(2026, 7, 3, 8, 5), 99950, "9999078900004312", "77", "1", "expense"
    )
    qr = parse_fiscal_qr(text)
    assert qr is not None
    assert qr.total_kopecks == 99950
    assert qr.operation == "expense"


@pytest.mark.parametrize(
    ("inn", "valid"),
    [
        ("7707083893", True),  # 10 цифр, организация
        ("500100732259", True),  # 12 цифр, ИП
        ("7707083894", False),
        ("500100732258", False),
        ("77070838", False),
        ("77070838ab", False),
    ],
)
def test_inn_checksum(inn: str, valid: bool) -> None:
    assert is_valid_inn(inn) is valid


def test_complete_inn_produces_valid_numbers() -> None:
    assert is_valid_inn(complete_inn("990123456"))
    assert is_valid_inn(complete_inn("9901234567"))
    with pytest.raises(ValueError):
        complete_inn("12")
