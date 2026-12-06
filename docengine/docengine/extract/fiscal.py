"""Фискальные реквизиты: разбор QR-кода чека (54-ФЗ) и проверка ИНН."""

from __future__ import annotations

import re
from dataclasses import dataclass
from datetime import date, datetime, time
from decimal import Decimal, InvalidOperation
from urllib.parse import parse_qs

# Признак расчёта (тег 1054): значение параметра n в QR-коде.
OPERATIONS = {
    "1": "income",  # приход
    "2": "income_return",  # возврат прихода
    "3": "expense",  # расход
    "4": "expense_return",  # возврат расхода
}

OPERATION_TITLES = {
    "income": "Приход",
    "income_return": "Возврат прихода",
    "expense": "Расход",
    "expense_return": "Возврат расхода",
}

_QR_TIME = re.compile(r"^(\d{4})(\d{2})(\d{2})T(\d{2})(\d{2})(\d{2})?$")


@dataclass(frozen=True, slots=True)
class FiscalQr:
    """Данные QR-кода кассового чека: t=…&s=…&fn=…&i=…&fp=…&n=…"""

    date: date
    time: time
    total_kopecks: int
    fn: str
    fd: str
    fp: str
    operation: str | None
    raw: str


def parse_fiscal_qr(text: str) -> FiscalQr | None:
    """Разбирает строку QR-кода чека. Возвращает None, если это не фискальный QR."""
    raw = text.strip()
    if "?" in raw:  # ссылка вида https://…/?t=…&s=…
        raw = raw.split("?", 1)[1]
    params = {k.lower(): v[0].strip() for k, v in parse_qs(raw, keep_blank_values=True).items()}
    required = ("t", "s", "fn", "i", "fp")
    if not all(params.get(key) for key in required):
        return None

    match = _QR_TIME.match(params["t"])
    if match is None:
        return None
    year, month, day, hour, minute, second = match.groups()
    try:
        when = datetime(int(year), int(month), int(day), int(hour), int(minute), int(second or 0))
        amount = Decimal(params["s"].replace(",", "."))
    except (ValueError, InvalidOperation):
        return None
    if amount < 0 or amount.as_tuple().exponent < -2:  # type: ignore[operator]
        return None

    fn, fd, fp = params["fn"], params["i"], params["fp"]
    if not (fn.isdigit() and fd.isdigit() and fp.isdigit()):
        return None

    return FiscalQr(
        date=when.date(),
        time=when.time(),
        total_kopecks=int(amount * 100),
        fn=fn,
        fd=fd,
        fp=fp,
        operation=OPERATIONS.get(params.get("n", "")),
        raw=text.strip(),
    )


def build_fiscal_qr(
    when: datetime, total_kopecks: int, fn: str, fd: str, fp: str, operation: str = "income"
) -> str:
    """Строка QR-кода в формате ФНС (нужна генератору тестовых чеков и тестам)."""
    n = next(code for code, name in OPERATIONS.items() if name == operation)
    rubles, kopecks = divmod(total_kopecks, 100)
    return f"t={when:%Y%m%dT%H%M}&s={rubles}.{kopecks:02d}&fn={fn}&i={fd}&fp={fp}&n={n}"


_INN10_WEIGHTS = (2, 4, 10, 3, 5, 9, 4, 6, 8)
_INN12_WEIGHTS_1 = (7, 2, 4, 10, 3, 5, 9, 4, 6, 8)
_INN12_WEIGHTS_2 = (3, 7, 2, 4, 10, 3, 5, 9, 4, 6, 8)


def _check_digit(digits: str, weights: tuple[int, ...]) -> int:
    return sum(int(d) * w for d, w in zip(digits, weights, strict=False)) % 11 % 10


def is_valid_inn(inn: str) -> bool:
    """Проверка контрольных цифр ИНН организации (10 цифр) или ИП/физлица (12 цифр)."""
    if not inn.isdigit():
        return False
    if len(inn) == 10:
        return _check_digit(inn, _INN10_WEIGHTS) == int(inn[9])
    if len(inn) == 12:
        return _check_digit(inn, _INN12_WEIGHTS_1) == int(inn[10]) and _check_digit(
            inn, _INN12_WEIGHTS_2
        ) == int(inn[11])
    return False


def complete_inn(prefix: str) -> str:
    """Дописывает контрольные цифры к 9 или 10 цифрам (для генератора тестовых данных)."""
    if len(prefix) == 9:
        return prefix + str(_check_digit(prefix, _INN10_WEIGHTS))
    if len(prefix) == 10:
        first = prefix + str(_check_digit(prefix, _INN12_WEIGHTS_1))
        return first + str(_check_digit(first, _INN12_WEIGHTS_2))
    raise ValueError("Нужно 9 цифр (организация) или 10 цифр (ИП).")
