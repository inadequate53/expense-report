from datetime import date, time

from docengine.extract.receipt_text import parse_amount, parse_receipt_text


def values(lines: list[str]) -> dict[str, object]:
    return {name: found.value for name, found in parse_receipt_text(lines).fields.items()}


OCR_RECEIPT = [
    'г. Москва, 000 "КАФЕ ПРИМЕР"',
    "HHH 7707083893 Тверская ул., д. 20",  # «ИНН» прочитано как «HHH»
    "КАССОВЫЙ ЧЕК",
    "Смена 284 ПРИХОД",
    "04.07.26 19:14 Чек 58",
    "Капучино =408.00",
    "ИТОГ",
    "=1 880,60",
    "БЕЗНАЛИЧНbМИ =1880.60",
    "CYMMA HДC 20% =313.43",
    "ΦH 7359862126690003",
    "ФД 63883 ΦП 4131356954",
]


def test_fiscal_receipt_with_ocr_quirks() -> None:
    parsed = parse_receipt_text(OCR_RECEIPT)
    assert parsed.doc_type == "fiscal_receipt"
    found = {name: f.value for name, f in parsed.fields.items()}
    assert found["date"] == date(2026, 7, 4)
    assert found["time"] == time(19, 14)
    assert found["total_kopecks"] == 188060
    assert parsed.fields["total_kopecks"].confirmed  # совпало со строкой оплаты
    assert found["seller"] == 'ООО "КАФЕ ПРИМЕР"'
    assert found["seller_inn"] == "7707083893"
    assert found["fn"] == "7359862126690003"
    assert found["fd"] == "63883"
    assert found["fp"] == "4131356954"
    assert found["operation"] == "income"


def test_vat_line_is_not_total() -> None:
    assert values(["СУММА НДС 20% =50.00", "ИТОГО: 300,00"])["total_kopecks"] == 30000


def test_bank_stacked_layout_ignores_fee() -> None:
    parsed = parse_receipt_text(
        [
            "Банк «Восход»",
            "Чек по операции",
            "15 июля 2026 14:32:10 (МСК)",
            "ФИО получателя",
            "Иван Иванович И.",
            "Сумма перевода",
            "5 000,00 ₽",
            "Комиссия",
            "50,00 ₽",
        ]
    )
    assert parsed.doc_type == "bank_transfer"
    found = {name: f.value for name, f in parsed.fields.items()}
    assert found["date"] == date(2026, 7, 15)
    assert found["time"] == time(14, 32, 10)
    assert found["total_kopecks"] == 500000
    assert found["seller"] == "Иван Иванович И."
    assert parsed.fee_kopecks == 5000
    assert parsed.warnings and "Комиссия" in parsed.warnings[0]


def test_bank_columns_layout_prefers_transfer_sum_over_total() -> None:
    found = values(
        [
            "Сфера Банк 05.07.2026 19:27:41",
            "Квитанция № 1-1163-52032",
            "Итого 1 980 руб.",
            "Сумма 1 930 руб.",
            "Комиссия 50 руб.",
            "Телефон получателя +7 (9**) ***-48-68",
            "Получатель Алексей Петрович С.",
        ]
    )
    assert found["total_kopecks"] == 193000
    assert found["seller"] == "Алексей Петрович С."


def test_app_screenshot_text_date_and_org_in_line() -> None:
    found = values(
        [
            "23:05 87%",
            "Детали поездки",
            "28 июля 2026, 22:40",
            "Итого 1 289 ₽",
            "Перевозчик: ООО «Таксопарк Пример»",
            "ИНН 7707083893",
        ]
    )
    assert found["date"] == date(2026, 7, 28)
    assert found["time"] == time(22, 40)
    assert found["total_kopecks"] == 128900
    assert found["seller"] == 'ООО "Таксопарк Пример"'


def test_invalid_inn_is_reported_not_used() -> None:
    parsed = parse_receipt_text(["ИНН 7707083894", "ИТОГ =10.00"])
    assert "seller_inn" not in parsed.fields
    assert any("контрольной суммы" in w for w in parsed.warnings)


def test_buyer_inn_is_ignored() -> None:
    assert "seller_inn" not in values(["ИНН покупателя 7707083893"])


def test_return_operation() -> None:
    assert values(["КАССОВЫЙ ЧЕК", "ВОЗВРАТ ПРИХОДА", "ФН 7380440700123456"])["operation"] == (
        "income_return"
    )


def test_expiry_dates_are_skipped() -> None:
    found = values(["Срок действия до 01.01.2030", "Дата 02.07.2026"])
    assert found["date"] == date(2026, 7, 2)


def test_parse_amount_formats() -> None:
    assert parse_amount("=1 234,56") == 123456
    assert parse_amount("3490.00 ₽") == 349000
    assert parse_amount("5 000 руб.") == 500000
    assert parse_amount("нет суммы") is None
