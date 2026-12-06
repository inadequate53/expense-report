from __future__ import annotations

import io

import pytest
from conftest import FakeOcr
from PIL import Image

from docengine.extract.pipeline import UnsupportedDocumentError, combine, extract_document
from docengine.synth.render import FiscalReceipt, render_scanned_pdf


def test_qr_alone_is_high_confidence() -> None:
    fields, warnings, conflict = combine({"qr": {"total_kopecks": 100}}, 0.0)
    assert fields["total_kopecks"].confidence == "high"
    assert not warnings
    assert not conflict


def test_agreeing_sources_raise_confidence() -> None:
    fields, _, _ = combine({"ocr": {"date": "2026-07-01"}, "filename": {"date": "2026-07-01"}}, 0.5)
    assert fields["date"].source == "ocr"
    assert fields["date"].confidence == "high"


def test_low_ocr_score_gives_low_confidence_unless_confirmed() -> None:
    fields, _, _ = combine({"ocr": {"total_kopecks": 500}}, 0.6)
    assert fields["total_kopecks"].confidence == "low"
    fields, _, _ = combine({"ocr": {"total_kopecks": 500}}, 0.6, frozenset({"total_kopecks"}))
    assert fields["total_kopecks"].confidence == "medium"


def test_qr_wins_over_ocr_misread_without_review() -> None:
    fields, warnings, conflict = combine(
        {"qr": {"total_kopecks": 123456}, "ocr": {"total_kopecks": 128456}}, 0.95
    )
    assert fields["total_kopecks"].value == 123456
    assert fields["total_kopecks"].confidence == "high"
    assert fields["total_kopecks"].alternatives[0].source == "ocr"
    assert not conflict
    assert not warnings


def test_qr_and_pdf_text_disagreement_needs_review() -> None:
    fields, warnings, conflict = combine(
        {"qr": {"total_kopecks": 150000}, "pdf_text": {"total_kopecks": 145000}}, 0.0
    )
    assert fields["total_kopecks"].value == 150000
    assert fields["total_kopecks"].confidence == "low"
    assert conflict
    assert warnings == ["Расходится сумма: QR: 1 500,00 ₽; текст PDF: 1 450,00 ₽."]


def test_time_without_seconds_matches() -> None:
    fields, _, conflict = combine({"qr": {"time": "14:32:00"}, "pdf_text": {"time": "14:32:00"}}, 0)
    assert fields["time"].confidence == "high"
    assert not conflict


def test_ofd_pdf_uses_text_layer_and_qr(ofd_pdf: bytes, receipt: FiscalReceipt) -> None:
    ocr = FakeOcr([])
    result = extract_document(ofd_pdf, filename="чек.pdf", engine=ocr)
    assert ocr.calls == 0  # текстовый слой есть — OCR не нужен
    assert result.kind == "pdf"
    assert result.doc_type == "fiscal_receipt"
    assert result.sources.pdf_text
    assert result.sources.qr == [receipt.qr_text]
    assert result.fields["total_kopecks"].value == receipt.total_kopecks
    assert result.fields["total_kopecks"].confidence == "high"
    assert result.fields["date"].value == "2026-07-15"
    assert result.fields["seller"].value == 'ООО "Канцлер"'
    assert result.fields["seller_inn"].value == "7707083893"
    assert not result.needs_review


def test_bank_pdf_reports_fee(bank_pdf: bytes) -> None:
    result = extract_document(bank_pdf, filename="Квитанция.pdf", use_ocr=False)
    assert result.doc_type == "bank_transfer"
    assert result.fields["total_kopecks"].value == 193000
    assert result.fields["time"].value == "19:27:41"
    assert result.fee_kopecks == 5000
    assert any("Комиссия" in w for w in result.warnings)


def test_scanned_pdf_goes_to_ocr(paper_png: bytes) -> None:
    pdf = render_scanned_pdf(Image.open(io.BytesIO(paper_png)))
    ocr = FakeOcr(["КАССОВЫЙ ЧЕК", "15.07.2026 14:32", "ИТОГ =1036.50"])
    result = extract_document(pdf, engine=ocr)
    assert ocr.calls == 1
    assert not result.sources.pdf_text
    assert result.sources.ocr is not None
    # QR на картинке страницы прочитан, OCR с ним согласен.
    assert result.fields["total_kopecks"].source == "qr"
    assert result.fields["total_kopecks"].confidence == "high"


def test_image_without_ocr_uses_qr_and_filename(paper_png: bytes) -> None:
    result = extract_document(paper_png, filename="2026-07-15_1036,50_чек.png", use_ocr=False)
    assert result.kind == "png"
    assert result.fields["total_kopecks"].confidence == "high"
    assert {a.source for a in result.fields["date"].alternatives} == {"filename"}


def test_nothing_found_needs_review() -> None:
    buffer = io.BytesIO()
    Image.new("RGB", (200, 100), "white").save(buffer, format="JPEG")
    result = extract_document(buffer.getvalue(), engine=FakeOcr([]))
    assert result.needs_review
    assert any("Не найдены" in w for w in result.warnings)


def test_return_receipt_needs_review() -> None:
    buffer = io.BytesIO()
    Image.new("RGB", (200, 100), "white").save(buffer, format="PNG")
    lines = [
        "КАССОВЫЙ ЧЕК",
        "ВОЗВРАТ ПРИХОДА",
        "01.07.2026 10:00",
        "ИТОГ =100.00",
        "ФН 1234567890123456",
    ]
    result = extract_document(buffer.getvalue(), engine=FakeOcr(lines))
    assert result.fields["operation"].value == "income_return"
    assert result.needs_review


def test_rejects_unknown_files() -> None:
    with pytest.raises(UnsupportedDocumentError):
        extract_document(b"hello world")
    with pytest.raises(UnsupportedDocumentError):
        extract_document(b"%PDF-1.7 broken")
