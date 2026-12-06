"""Реквизиты из имени файла: «2026-07-15_1234,56_такси.pdf», «15.07.2026 350р парковка.jpg».

Имя файла — запасной источник: его заполняет человек, поэтому значения из него всегда имеют
низкую уверенность и используются, только если в самом документе ничего не нашлось.
"""

from __future__ import annotations

import re
from dataclasses import dataclass
from datetime import date
from pathlib import PurePath

_DATE_PATTERNS = (
    re.compile(r"(?<!\d)(?P<y>20\d{2})[-._](?P<m>[01]\d)[-._](?P<d>[0-3]\d)(?!\d)"),
    re.compile(r"(?<!\d)(?P<d>[0-3]\d)[-._](?P<m>[01]\d)[-._](?P<y>20\d{2})(?!\d)"),
    re.compile(r"(?<!\d)(?P<d>[0-3]\d)\.(?P<m>[01]\d)\.(?P<y>\d{2})(?!\d)"),
    re.compile(r"(?<!\d)(?P<y>20\d{2})(?P<m>[01]\d)(?P<d>[0-3]\d)(?!\d)"),
)
_AMOUNT = re.compile(
    r"(?<![\d.,])(?P<int>\d{1,7})(?:[.,](?P<frac>\d{1,2}))?\s?(?P<cur>₽|руб\.?|р\.?|rub)?(?!\d|[^\W\d_])",
    re.IGNORECASE,
)


# Имена, которые придумал телефон или сканер, а не человек: дата в них — дата снимка,
# а цифры — время или счётчик, поэтому реквизиты из таких имён не берём.
_AUTO_NAME = re.compile(
    r"^(img|dsc|dscn|dcim|pxl|mvimg|vid|photo|scan|screenshot|скриншот|снимок экрана|скан"
    r"|whatsapp image|telegram|file|document|изображение)[\s_\-(.]|^\d{8}[_-]\d{6}",
    re.IGNORECASE,
)


@dataclass(frozen=True, slots=True)
class FilenameFields:
    date: date | None
    total_kopecks: int | None


def parse_filename(name: str | None) -> FilenameFields:
    if not name:
        return FilenameFields(None, None)
    stem = PurePath(name.replace("\\", "/")).stem
    if _AUTO_NAME.search(stem):
        return FilenameFields(None, None)
    found_date: date | None = None
    rest = stem
    for pattern in _DATE_PATTERNS:
        match = pattern.search(stem)
        if match is None:
            continue
        try:
            year = int(match.group("y")) % 100 + 2000
            found_date = date(year, int(match.group("m")), int(match.group("d")))
        except ValueError:
            continue
        rest = stem[: match.start()] + " " + stem[match.end() :]
        tail_start = match.start()
        break
    else:
        tail_start = 0

    total: int | None = None
    for match in _AMOUNT.finditer(rest):
        has_marker = match.group("frac") is not None or match.group("cur") is not None
        # Без даты в имени число считаем суммой, только если есть копейки или «р/₽»:
        # иначе «01_чек.jpg» превратился бы в 1 рубль.
        after_date = found_date is not None and match.start() >= tail_start
        if not (has_marker or (after_date and len(match.group("int")) >= 2)):
            continue
        frac = (match.group("frac") or "0").ljust(2, "0")
        total = int(match.group("int")) * 100 + int(frac)
        if total > 0:
            break
        total = None
    return FilenameFields(found_date, total)
