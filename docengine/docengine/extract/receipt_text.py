"""Разбор текста чека или банковской квитанции в реквизиты.

На вход — строки текста (из текстового слоя PDF или OCR), на выход — найденные значения
полей. Разбор рассчитан на типовые формы: кассовый чек 54-ФЗ (бумажный и электронный от ОФД)
и квитанции банков о переводе. Ключевые слова ищутся в «поисковой» форме строки
(см. textnorm.search_form), значения вырезаются из исходной строки.
"""

from __future__ import annotations

import re
from dataclasses import dataclass, field
from datetime import date, time

from .fiscal import is_valid_inn
from .textnorm import (
    clean_line,
    digits_only,
    fix_mixed_words,
    fix_org_form,
    normalize_quotes,
    search_form,
)

MONTHS = {
    "ЯНВАР": 1,
    "ФЕВРАЛ": 2,
    "МАРТ": 3,
    "АПРЕЛ": 4,
    "МАЯ": 5,
    "МАЙ": 5,
    "ИЮН": 6,
    "ИЮЛ": 7,
    "АВГУСТ": 8,
    "СЕНТЯБР": 9,
    "ОКТЯБР": 10,
    "НОЯБР": 11,
    "ДЕКАБР": 12,
}

_TIME = r"(?P<h>[01]?\d|2[0-3])\s?[:.]\s?(?P<mi>[0-5]\d)(?:\s?[:.]\s?(?P<s>[0-5]\d))?(?![\d])"
_NUMERIC_DATE = re.compile(
    r"(?<![\d.])(?P<d>[0-3]?\d)[./-](?P<m>[01]?\d)[./-](?P<y>20\d{2}|\d{2})(?![\d])"
    r"(?:[\s,]+(?:В\s+)?" + _TIME + r")?"
)
_ISO_DATE = re.compile(
    r"(?<!\d)(?P<y>20\d{2})-(?P<m>[01]\d)-(?P<d>[0-3]\d)(?:[T\s]+" + _TIME + r")?"
)
_TEXT_DATE = re.compile(
    r"(?<!\d)(?P<d>[0-3]?\d)\s+(?P<mon>[А-Я]{3,9})\s+(?P<y>20\d{2})(?:\s*Г\.?)?"
    r"(?:[\s,]+(?:В\s+)?" + _TIME + r")?"
)
_TIME_ONLY = re.compile(r"(?<![\d:.])" + _TIME)

# Сумма: «1 234,56», «1234.56», «=3490.00», «5 000 ₽». Разделитель тысяч — пробел.
_AMOUNT = re.compile(
    r"(?<![\d.,])(?P<int>\d{1,3}(?: \d{3})+|\d+)(?:\s?[.,]\s?(?P<frac>\d{2}))?(?![\d]|[.,]\d)"
)

_ORG_FORM = re.compile(
    r"(?<![А-Я0-9])(?:(ООО|ОАО|ЗАО|ПАО|НАО)(?=[\s\"А-Я])|(АО|ИП|ФГУП|ГУП|МУП|АНО)(?=[\s\"]))"
)
_ORG_FORM_ZEROS = re.compile(r"(?<![А-Я0-9])[0О]{3}(?=\s?\")")
# «ИНН» в OCR бывает «IHH», «HHH», «ИHH»: после замены похожих букв — «IНН», «ННН».
_INN = re.compile(r"(?<![А-Я])[ИIН1|]НН(?P<who>\s*[А-Я]+)?[\s:№.]*(?P<num>[0-9О ]{10,15})")
_FN = re.compile(r"(?<![А-Я])ФН[\s:№.]*(?P<num>[\d ]{16,22})")
_FD = re.compile(r"(?<![А-Я])ФД[\s:№.]*(?P<num>\d{1,10})(?!\d)")
_FP = re.compile(r"(?<![А-Я])ФПД?[\s:№.]*(?P<num>\d{6,10})(?!\d)")

# Ключевые слова итоговой суммы по убыванию приоритета.
_FISCAL_TOTAL_KEYS = ("ИТОГО", "ИТОГ", "К ОПЛАТЕ", "СУММА ЧЕКА", "ВСЕГО", "СУММА")
_BANK_TOTAL_KEYS = (
    "СУММА ПЕРЕВОДА",
    "СУММА ПЛАТЕЖА",
    "СУММА ОПЕРАЦИИ",
    "СУММА",
    "ИТОГО",
    "ИТОГ",
    "СПИСАНО",
)
# «Ы» OCR часто читает как «b» или «bI», поэтому одна буква перед «МИ» — любая.
_PAYMENT = re.compile(
    r"(?<![А-Я])(БЕЗНАЛИЧН\S{1,2}МИ|НАЛИЧН\S{1,2}МИ|ЭЛЕКТРОНН\S{1,2}МИ|КАРТОЙ|ОПЛАЧЕНО|ПОЛУЧЕНО)"
)
_TOTAL_STOP_WORDS = ("НДС", "КОМИСС", "СКИДК", "СДАЧ", "БАЛЛ", "БОНУС", "КЕШБЭК", "КЭШБЭК")
_SELLER_KEYS = (
    "ПРОДАВЕЦ",
    "ОРГАНИЗАЦИЯ",
    "НАИМЕНОВАНИЕ ПОЛЬЗОВАТЕЛЯ",
    "ПОЛЬЗОВАТЕЛЬ",
    "ФИО ПОЛУЧАТЕЛЯ",
    "ПОЛУЧАТЕЛЬ",
)
_FOREIGN_INN = ("ПОКУПАТЕЛ", "КЛИЕНТ", "ОТПРАВИТЕЛ", "ПЛАТЕЛЬЩИК")
_DATE_STOP_WORDS = ("СРОК", "ДЕЙСТВ", "РОЖДЕН", "ВЫДАН", "ГОДЕН")
_BANK_MARKERS = (
    "ЧЕК ПО ОПЕРАЦИИ",
    "КВИТАНЦИЯ",
    "ПЕРЕВОД",
    "ПЛАТЕЖНОЕ ПОРУЧЕНИЕ",
    "СТАТУС ОПЕРАЦИИ",
    "БАНК ПОЛУЧАТЕЛЯ",
)


@dataclass(frozen=True, slots=True)
class Found:
    """Найденное значение и строка, где оно найдено (для пояснений и подсветки)."""

    value: object
    line: int
    note: str | None = None
    confirmed: bool = False  # значение подтверждено другой строкой того же документа


@dataclass(slots=True)
class ParsedText:
    doc_type: str = "other"  # fiscal_receipt | bank_transfer | other
    fields: dict[str, Found] = field(default_factory=dict)
    fee_kopecks: int | None = None
    warnings: list[str] = field(default_factory=list)


def parse_amount(text: str) -> int | None:
    """Первая сумма в строке, в копейках."""
    match = _AMOUNT.search(text.replace("=", " "))
    if match is None:
        return None
    rubles = int(match.group("int").replace(" ", ""))
    kopecks = int(match.group("frac") or 0)
    if rubles > 100_000_000:
        return None
    return rubles * 100 + kopecks


def _make_date(year: str, month: int, day: str) -> date | None:
    y = int(year)
    if y < 100:
        y += 2000
    try:
        value = date(y, month, int(day))
    except ValueError:
        return None
    return value if 2000 <= value.year <= 2100 else None


def _make_time(match: re.Match[str]) -> time | None:
    if match.group("h") is None:
        return None
    return time(int(match.group("h")), int(match.group("mi")), int(match.group("s") or 0))


def _month(word: str) -> int | None:
    return next((num for stem, num in MONTHS.items() if word.startswith(stem)), None)


def find_dates(line: str) -> list[tuple[date, time | None]]:
    """Все даты в строке (поисковая форма) с временем, если оно указано рядом."""
    results: list[tuple[date, time | None]] = []
    for match in _NUMERIC_DATE.finditer(line):
        value = _make_date(match.group("y"), int(match.group("m")), match.group("d"))
        if value:
            results.append((value, _make_time(match)))
    for match in _ISO_DATE.finditer(line):
        value = _make_date(match.group("y"), int(match.group("m")), match.group("d"))
        if value:
            results.append((value, _make_time(match)))
    for match in _TEXT_DATE.finditer(line):
        month = _month(match.group("mon"))
        value = _make_date(match.group("y"), month, match.group("d")) if month else None
        if value:
            results.append((value, _make_time(match)))
    return results


def _amount_after(lines: list[str], keys: list[str], index: int, key_end: int) -> int | None:
    """Сумма после ключевого слова в той же строке или в следующей строке."""
    rest = lines[index][key_end:]
    amount = parse_amount(rest)
    if amount is None and not rest.strip(" :=.") and index + 1 < len(lines):
        following = keys[index + 1]
        if not any(word in following for word in _TOTAL_STOP_WORDS):
            amount = parse_amount(lines[index + 1])
    return amount


class _Parser:
    def __init__(self, lines: list[str]) -> None:
        cleaned = (fix_mixed_words(clean_line(line)) for line in lines)
        self.lines = [line for line in cleaned if line]
        self.keys = [search_form(line) for line in self.lines]
        self.result = ParsedText()

    def run(self) -> ParsedText:
        self._doc_type()
        self._date_time()
        self._total()
        self._fee()
        self._inn()
        self._seller()
        self._fiscal_numbers()
        self._operation()
        return self.result

    def _put(
        self, name: str, value: object, line: int, note: str | None = None, confirmed: bool = False
    ) -> None:
        self.result.fields.setdefault(name, Found(value, line, note, confirmed))

    def _doc_type(self) -> None:
        text = "\n".join(self.keys)
        if re.search(r"(?<![А-Я])(ФН|ФПД?|ФД)[\s:№.]*\d", text) or "КАССОВЫЙ ЧЕК" in text:
            self.result.doc_type = "fiscal_receipt"
        elif any(marker in text for marker in _BANK_MARKERS):
            self.result.doc_type = "bank_transfer"

    def _date_time(self) -> None:
        best: tuple[int, int, date, time | None] | None = None
        for index, key in enumerate(self.keys):
            if any(word in key for word in _DATE_STOP_WORDS):
                continue
            for value, at in find_dates(key):
                if at is None:
                    at = self._time_near(index)
                score = (2 if at else 0) + (1 if "ДАТА" in key or "ОПЕРАЦ" in key else 0)
                if best is None or score > best[0]:
                    best = (score, index, value, at)
        if best is None:
            return
        _, index, value, at = best
        self._put("date", value, index)
        if at is not None:
            self._put("time", at, index)

    def _time_near(self, index: int) -> time | None:
        for candidate in self.keys[index : index + 2]:
            without_dates = _NUMERIC_DATE.sub(" ", candidate)
            match = _TIME_ONLY.search(without_dates)
            if match:
                return _make_time(match)
        return None

    def _total(self) -> None:
        keys = _BANK_TOTAL_KEYS if self.result.doc_type == "bank_transfer" else _FISCAL_TOTAL_KEYS
        for word in keys:
            pattern = re.compile(r"(?<![А-Я])" + word + r"(?![А-Я])")
            for index, key in enumerate(self.keys):
                match = pattern.search(key)
                if match is None or any(stop in key for stop in _TOTAL_STOP_WORDS):
                    continue
                amount = _amount_after(self.lines, self.keys, index, match.end())
                if amount is not None:
                    confirmed = amount in self._payment_amounts(index)
                    note = f"строка «{self.lines[index]}»"
                    self._put("total_kopecks", amount, index, note, confirmed)
                    return

    def _payment_amounts(self, total_line: int) -> set[int]:
        """Суммы в строках оплаты («БЕЗНАЛИЧНЫМИ =479.00»): совпадение подтверждает итог."""
        amounts: set[int] = set()
        for index, key in enumerate(self.keys):
            if index == total_line:
                continue
            match = _PAYMENT.search(key)
            if match:
                amount = _amount_after(self.lines, self.keys, index, match.end())
                if amount is not None:
                    amounts.add(amount)
        return amounts

    def _fee(self) -> None:
        for index, key in enumerate(self.keys):
            match = re.search(r"КОМИСС[А-Я]*", key)
            if match:
                amount = _amount_after(self.lines, self.keys, index, match.end())
                if amount:
                    self.result.fee_kopecks = amount
                    rubles, kopecks = divmod(amount, 100)
                    self.result.warnings.append(
                        f"Комиссия банка {rubles},{kopecks:02d} ₽ не включена в сумму расхода."
                    )
                return

    def _inn(self) -> None:
        for index, key in enumerate(self.keys):
            for match in _INN.finditer(key):
                who = (match.group("who") or "").strip()
                if any(word in who for word in _FOREIGN_INN):
                    continue
                number = digits_only(match.group("num").replace("О", "0"))
                if len(number) not in (10, 12):
                    number = number[:12] if is_valid_inn(number[:12]) else number[:10]
                if is_valid_inn(number):
                    self._put("seller_inn", number, index)
                    return
                if len(number) in (10, 12):
                    self.result.warnings.append(
                        f"ИНН «{number}» не прошёл проверку контрольной суммы."
                    )

    def _seller(self) -> None:
        for word in _SELLER_KEYS:
            for index, key in enumerate(self.keys):
                position = key.find(word)
                if position < 0:
                    continue
                rest = self.lines[index][position + len(word) :].strip(" :")
                if not rest and index + 1 < len(self.lines):
                    rest = self.lines[index + 1]
                name = _clean_seller(rest)
                if name and not _looks_like_requisite(search_form(name)):
                    self._put("seller", name, index)
                    return
        for index, key in enumerate(self.keys):
            match = _ORG_FORM.search(key) or _ORG_FORM_ZEROS.search(key)
            if match is None:
                continue
            name = _clean_seller(self.lines[index][match.start() :])
            if name and len(name) > 4:
                self._put("seller", name, index)
                return

    def _fiscal_numbers(self) -> None:
        for name, pattern, length in (("fn", _FN, 16), ("fd", _FD, None), ("fp", _FP, None)):
            for index, key in enumerate(self.keys):
                match = pattern.search(key)
                if match is None:
                    continue
                number = digits_only(match.group("num"))
                if length is not None:
                    if len(number) < length:
                        continue
                    number = number[:length]
                self._put(name, number, index)
                break

    def _operation(self) -> None:
        if self.result.doc_type != "fiscal_receipt":
            return
        for index, key in enumerate(self.keys):
            if "ВОЗВРАТ ПРИХОДА" in key:
                self._put("operation", "income_return", index)
                return
            if "ВОЗВРАТ РАСХОДА" in key:
                self._put("operation", "expense_return", index)
                return
            if re.search(r"(?<![А-Я])ПРИХОД(?![А-Я])", key):
                self._put("operation", "income", index)
                return
            if re.search(r"(?<![А-Я])РАСХОД(?![А-Я])", key):
                self._put("operation", "expense", index)
                return


def _looks_like_requisite(key: str) -> bool:
    return bool(re.match(r"^(ИНН|ТЕЛ|\+7|\d)", key))


def _clean_seller(text: str) -> str:
    name = fix_org_form(normalize_quotes(clean_line(text)))
    name = re.split(r"\s+ИНН\b|\s{2,}|\s+тел\.?", name, maxsplit=1)[0]
    name = name.strip(" ,;:-")
    if name.count('"') == 1:
        name = name + '"' if not name.endswith('"') else name.rstrip('"').strip()
    return name[:200]


def parse_receipt_text(lines: list[str]) -> ParsedText:
    """Ищет в строках дату, время, сумму, продавца, ИНН, ФН/ФД/ФП и признак расчёта."""
    return _Parser(lines).run()
