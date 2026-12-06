from datetime import date

import pytest

from docengine.extract.filename import parse_filename


@pytest.mark.parametrize(
    ("name", "expected_date", "expected_total"),
    [
        ("2026-07-15_1234,56_такси.pdf", date(2026, 7, 15), 123456),
        ("15.07.2026 350р парковка.jpg", date(2026, 7, 15), 35000),
        ("20260712_99_кофе.png", date(2026, 7, 12), 9900),
        ("чек 12.07.26.jpg", date(2026, 7, 12), None),
        ("такси 350руб.jpg", None, 35000),
        ("01_чек_такси.jpg", None, None),  # счётчик — не сумма
        ("IMG_20260713_123437.jpg", None, None),  # имя придумал телефон
        ("Screenshot_20260720-174200.png", None, None),
        ("20260715_143210.jpg", None, None),
        (None, None, None),
    ],
)
def test_parse_filename(
    name: str | None, expected_date: date | None, expected_total: int | None
) -> None:
    fields = parse_filename(name)
    assert fields.date == expected_date
    assert fields.total_kopecks == expected_total
