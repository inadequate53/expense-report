"""Нормализация распознанного текста перед разбором.

OCR и текстовые слои PDF часто подменяют кириллицу похожими латинскими или греческими
буквами («ΦH» вместо «ФН», «OOO» вместо «ООО»), а буквы «О» — нулями. Для поиска ключевых
слов строится «поисковая» форма строки той же длины, что и исходная: позиции совпадают,
поэтому значения можно вырезать из оригинала.
"""

from __future__ import annotations

import re
import unicodedata

# Латиница и греческие буквы, которые OCR путает с кириллицей (верхний регистр).
_LOOKALIKES = str.maketrans(
    {
        "A": "А",
        "B": "В",
        "C": "С",
        "E": "Е",
        "H": "Н",
        "K": "К",
        "M": "М",
        "O": "О",
        "P": "Р",
        "T": "Т",
        "X": "Х",
        "Y": "У",
        "Α": "А",
        "Β": "В",
        "Ε": "Е",
        "Η": "Н",
        "Κ": "К",
        "Μ": "М",
        "Ο": "О",
        "Ρ": "Р",
        "Τ": "Т",
        "Χ": "Х",
        "Φ": "Ф",
        "Π": "П",
        "Γ": "Г",
        "Λ": "Л",
        "Ё": "Е",
    }
)

_SPACES = re.compile(r"[ \t\u00a0\u2007\u202f]+")
_DASHES = str.maketrans({"\u2010": "-", "\u2011": "-", "\u2012": "-", "\u2013": "-", "\u2014": "-"})
_QUOTES = str.maketrans({"«": '"', "»": '"', "“": '"', "”": '"', "„": '"', "'": '"'})


def clean_line(line: str) -> str:
    """Убирает управляющие символы, приводит пробелы и тире к обычным."""
    line = unicodedata.normalize("NFC", line).translate(_DASHES)
    line = "".join(ch for ch in line if ch.isprintable() or ch == " ")
    return _SPACES.sub(" ", line).strip()


def search_form(line: str) -> str:
    """Верхний регистр + замена похожих букв на кириллицу; длина строки не меняется."""
    upper = "".join(u if len(u := ch.upper()) == 1 else ch for ch in line)
    return upper.translate(_LOOKALIKES)


_LATIN_TO_CYRILLIC = str.maketrans("ABCEHKMOPTXYaceopxyk", "АВСЕНКМОРТХУасеорхук")
_WORD = re.compile(r"[^\W_]+")
_CYRILLIC = re.compile(r"[а-яёА-ЯЁ]")
_LATIN = re.compile(r"[a-zA-Z]")


def fix_mixed_words(line: str) -> str:
    """«PРИМЕР» → «ПРИМЕР», «Би3нес» → «Бизнес»: чинит слова, где OCR смешал алфавиты.

    Трогает только слова, в которых есть и кириллица, и латиница/цифры внутри букв;
    чисто латинские слова («nalog.gov.ru») и числа не меняются.
    """

    def repair(match: re.Match[str]) -> str:
        word = match.group(0)
        if len(_CYRILLIC.findall(word)) < 2:
            return word
        if _LATIN.search(word):
            word = word.translate(_LATIN_TO_CYRILLIC)
        # Цифра между буквами: «Би3нес», «М0локо».
        return re.sub(
            r"(?<=[а-яёА-ЯЁ])[03](?=[а-яёА-ЯЁ])",
            lambda m: (
                {"0": "о", "3": "з"}[m.group(0)]
                if m.string[m.start() - 1].islower()
                else {"0": "О", "3": "З"}[m.group(0)]
            ),
            word,
        )

    return _WORD.sub(repair, line)


def fix_org_form(name: str) -> str:
    """«000 Ромашка» → «ООО Ромашка»: OCR часто читает «ООО» как нули."""
    name = re.sub(r"^[0OО]{3}(?=\s|\"|«|[А-ЯЁ])", "ООО", name)
    # «ОООКафе Пример» — OCR потерял кавычки и пробел.
    return re.sub(r"^(ООО|ОАО|ЗАО|ПАО|НАО)(?=[А-ЯЁ][а-яё])", r"\1 ", name)


def normalize_quotes(text: str) -> str:
    return text.translate(_QUOTES)


def digits_only(text: str) -> str:
    return "".join(ch for ch in text if ch.isdigit())
