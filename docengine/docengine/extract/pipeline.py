"""Каскад извлечения реквизитов и выбор итоговых значений.

Порядок надёжности источников: QR-код чека → текстовый слой PDF → OCR → имя файла.
Значение берётся из самого надёжного источника, где оно нашлось; совпадение с другим
источником повышает уверенность, расхождение — понижает и помечает документ для проверки.
Подробное обоснование — docs/adr/0004-recognition.md.
"""

from __future__ import annotations

import logging
import time as clock
from dataclasses import dataclass, field
from datetime import date, time

from .filename import parse_filename
from .fiscal import FiscalQr, parse_fiscal_qr
from .images import IMAGE_KINDS, detect_kind, load_image
from .models import (
    FIELD_NAMES,
    KEY_FIELDS,
    Alternative,
    Confidence,
    ExtractionResult,
    FieldValue,
    OcrInfo,
    Source,
    Sources,
)
from .ocr import OcrEngine, get_ocr_engine
from .qr import decode_qr
from .receipt_text import ParsedText, parse_receipt_text

log = logging.getLogger("docengine.extract")

MAX_PAGES = 5  # чеки и квитанции — 1–2 страницы; длинные PDF разбираем по началу
MAX_TEXT_CHARS = 20_000
OCR_GOOD_SCORE = 0.9
_RANK: dict[str, int] = {"qr": 3, "pdf_text": 2, "ocr": 1, "filename": 0}
_FIELD_TITLES = {
    "date": "дата",
    "time": "время",
    "total_kopecks": "сумма",
    "seller": "продавец",
    "seller_inn": "ИНН",
    "fn": "ФН",
    "fd": "ФД",
    "fp": "ФП",
    "operation": "признак расчёта",
}


class UnsupportedDocumentError(ValueError):
    """Файл не PDF и не изображение либо повреждён."""


@dataclass(slots=True)
class _Collected:
    qr_texts: list[str] = field(default_factory=list)
    qr: FiscalQr | None = None
    text_source: Source | None = None
    text_lines: list[str] = field(default_factory=list)
    ocr_scores: list[tuple[float, int]] = field(default_factory=list)
    ocr_engine: str | None = None
    ocr_pages: int = 0
    page_count: int = 1
    warnings: list[str] = field(default_factory=list)


def _to_json(value: object) -> str | int:
    if isinstance(value, date):
        return value.isoformat()
    if isinstance(value, time):
        return value.strftime("%H:%M:%S")
    if isinstance(value, int):
        return value
    return str(value)


def _same(name: str, left: str | int, right: str | int) -> bool:
    if name == "time":  # в QR время без секунд
        return str(left)[:5] == str(right)[:5]
    if name == "seller":
        return _seller_key(str(left)) == _seller_key(str(right))
    return left == right


def _seller_key(name: str) -> str:
    from .textnorm import search_form

    return "".join(ch for ch in search_form(name) if ch.isalnum())


def _base_confidence(source: Source, ocr_score: float, confirmed: bool) -> Confidence:
    if source == "qr":
        return "high"
    if source == "pdf_text":
        return "medium"
    if source == "ocr":
        return "medium" if ocr_score >= OCR_GOOD_SCORE or confirmed else "low"
    return "low"


def _qr_values(qr: FiscalQr) -> dict[str, object]:
    values: dict[str, object] = {
        "date": qr.date,
        "time": qr.time,
        "total_kopecks": qr.total_kopecks,
        "fn": qr.fn,
        "fd": qr.fd,
        "fp": qr.fp,
    }
    if qr.operation:
        values["operation"] = qr.operation
    return values


def combine(
    candidates: dict[Source, dict[str, object]],
    ocr_score: float,
    confirmed: frozenset[str] = frozenset(),
) -> tuple[dict[str, FieldValue], list[str], bool]:
    """Выбирает значение каждого поля, оценивает уверенность и находит расхождения.

    confirmed — поля, подтверждённые внутри текста документа (итог = сумма оплаты).
    """
    fields: dict[str, FieldValue] = {}
    warnings: list[str] = []
    conflict = False
    ordered: list[Source] = sorted(candidates, key=lambda s: _RANK[s], reverse=True)
    for name in FIELD_NAMES:
        found = [(s, _to_json(candidates[s][name])) for s in ordered if name in candidates[s]]
        if not found:
            continue
        source, value = found[0]
        confidence = _base_confidence(source, ocr_score, name in confirmed)
        alternatives = [Alternative(source=s, value=v) for s, v in found[1:]]
        agree = [s for s, v in found[1:] if _same(name, value, v)]
        differ = [(s, v) for s, v in found[1:] if not _same(name, value, v)]
        if agree:
            confidence = "high"
        significant = [(s, v) for s, v in differ if not (source == "qr" and s == "ocr")]
        if significant:
            confidence = "low"
            conflict = conflict or name in KEY_FIELDS
            shown = ", ".join(f"{_source_title(s)}: {_display(name, v)}" for s, v in significant)
            warnings.append(
                f"Расходится {_FIELD_TITLES[name]}: "
                f"{_source_title(source)}: {_display(name, value)}; {shown}."
            )
        fields[name] = FieldValue(
            value=value, source=source, confidence=confidence, alternatives=alternatives
        )
    return fields, warnings, conflict


def _display(name: str, value: object) -> str:
    """Значение для сообщения человеку: сумма в рублях, дата в формате ДД.ММ.ГГГГ."""
    if name == "total_kopecks" and isinstance(value, int):
        rubles, kopecks = divmod(abs(value), 100)
        sign = "-" if value < 0 else ""
        return f"{sign}{rubles:,}".replace(",", " ") + f",{kopecks:02d} ₽"
    if name == "date" and isinstance(value, str) and len(value) == 10:
        year, month, day = value.split("-")
        return f"{day}.{month}.{year}"
    return str(value)


def _source_title(source: Source) -> str:
    return {"qr": "QR", "pdf_text": "текст PDF", "ocr": "OCR", "filename": "имя файла"}[source]


def _run_ocr(engine: OcrEngine | None, image, collected: _Collected) -> list[str]:
    if engine is None:
        return []
    result = engine.recognize(image)
    collected.ocr_engine = engine.name
    collected.ocr_pages += 1
    chars = sum(len(t) for t in result.texts)
    collected.ocr_scores.append((result.mean_score, chars))
    return result.texts


def _collect_qr(image, collected: _Collected) -> None:
    for text in decode_qr(image):
        if text not in collected.qr_texts:
            collected.qr_texts.append(text)
        if collected.qr is None:
            collected.qr = parse_fiscal_qr(text)


def _process_pdf(data: bytes, engine: OcrEngine | None, collected: _Collected) -> None:
    from .pdf import iter_pages, page_count

    try:
        collected.page_count = page_count(data)
        pages = list(iter_pages(data, MAX_PAGES))
    except ValueError:
        raise
    except Exception as error:  # PyMuPDF бросает свои исключения на битых файлах
        raise UnsupportedDocumentError(f"Не удалось открыть PDF: {error}") from error

    if any(page.has_text_layer for page in pages):
        collected.text_source = "pdf_text"
        for page in pages:
            collected.text_lines.extend(page.text_lines)
    else:
        collected.text_source = "ocr" if engine else None
        for page in pages:
            collected.text_lines.extend(_run_ocr(engine, page.image, collected))
    for page in pages:
        if collected.qr is None:
            _collect_qr(page.image, collected)
    if collected.page_count > MAX_PAGES:
        collected.warnings.append(
            f"В PDF {collected.page_count} страниц, разобраны первые {MAX_PAGES}."
        )


def _process_image(data: bytes, engine: OcrEngine | None, collected: _Collected) -> None:
    try:
        image = load_image(data)
    except Exception as error:  # Pillow: битый или неподдерживаемый файл
        raise UnsupportedDocumentError(f"Не удалось открыть изображение: {error}") from error
    _collect_qr(image, collected)
    if engine is not None:
        collected.text_source = "ocr"
        collected.text_lines = _run_ocr(engine, image, collected)


def extract_document(
    data: bytes,
    filename: str | None = None,
    kind: str | None = None,
    engine: OcrEngine | None = None,
    use_ocr: bool = True,
) -> ExtractionResult:
    """Извлекает реквизиты из файла. Без engine берётся общий OCR-движок (если use_ocr)."""
    started = clock.perf_counter()
    detected = detect_kind(data)
    kind = detected or kind
    if kind != "pdf" and kind not in IMAGE_KINDS:
        raise UnsupportedDocumentError("Поддерживаются только PDF и изображения.")
    ocr = (engine or get_ocr_engine()) if use_ocr else None

    collected = _Collected()
    if kind == "pdf":
        _process_pdf(data, ocr, collected)
    else:
        _process_image(data, ocr, collected)

    parsed: ParsedText = parse_receipt_text(collected.text_lines)
    candidates: dict[Source, dict[str, object]] = {}
    if collected.qr is not None:
        candidates["qr"] = _qr_values(collected.qr)
    if collected.text_source and parsed.fields:
        candidates[collected.text_source] = {k: f.value for k, f in parsed.fields.items()}
    from_name = parse_filename(filename)
    name_values = {
        k: v
        for k, v in (("date", from_name.date), ("total_kopecks", from_name.total_kopecks))
        if v is not None
    }
    if name_values:
        candidates["filename"] = name_values

    ocr_score = _mean_ocr_score(collected)
    confirmed = frozenset(name for name, found in parsed.fields.items() if found.confirmed)
    fields, conflict_warnings, conflict = combine(candidates, ocr_score, confirmed)

    doc_type = parsed.doc_type
    if collected.qr is not None:
        doc_type = "fiscal_receipt"
    warnings = [*collected.warnings, *parsed.warnings, *conflict_warnings]
    if collected.qr_texts and collected.qr is None:
        warnings.append("Найден QR-код, но это не QR кассового чека.")
    if not collected.text_lines and collected.qr is None:
        warnings.append(
            "В документе не найден текст."
            if ocr
            else "OCR недоступен: текст изображения не прочитан."
        )
    missing = [_FIELD_TITLES[name] for name in KEY_FIELDS if name not in fields]
    if missing:
        warnings.append("Не найдены: " + ", ".join(missing) + ".")
    is_return = "operation" in fields and str(fields["operation"].value).endswith("_return")
    if is_return:
        warnings.append("Это чек возврата — проверьте, как учитывать его в отчёте.")
    needs_review = (
        conflict
        or is_return
        or bool(missing)
        or any(fields[name].confidence == "low" for name in KEY_FIELDS if name in fields)
    )

    text = "\n".join(collected.text_lines)
    return ExtractionResult(
        kind=kind,
        doc_type=doc_type,
        page_count=collected.page_count,
        fields=fields,
        fee_kopecks=parsed.fee_kopecks,
        needs_review=needs_review,
        warnings=warnings,
        sources=Sources(
            qr=collected.qr_texts,
            pdf_text=collected.text_source == "pdf_text",
            ocr=OcrInfo(
                engine=collected.ocr_engine,
                mean_score=round(ocr_score, 3),
                line_count=len(collected.text_lines),
                pages=collected.ocr_pages,
            )
            if collected.ocr_engine
            else None,
            filename=bool(name_values),
        ),
        text=text[:MAX_TEXT_CHARS],
        duration_ms=round((clock.perf_counter() - started) * 1000),
    )


def _mean_ocr_score(collected: _Collected) -> float:
    total = sum(chars for _, chars in collected.ocr_scores)
    if total == 0:
        return 0.0
    return sum(score * chars for score, chars in collected.ocr_scores) / total
