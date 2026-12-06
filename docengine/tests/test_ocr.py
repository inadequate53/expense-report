"""Интеграционная проверка настоящего OCR (RapidOCR). Модели скачиваются при первом запуске."""

import io

import pytest
from PIL import Image

from docengine.extract.ocr import _Box, get_ocr_engine, group_into_lines
from docengine.extract.pipeline import extract_document
from docengine.synth.render import FiscalReceipt, render_paper_receipt


def test_group_into_lines_joins_fragments_left_to_right() -> None:
    boxes = [
        _Box("=1880.60", 0.9, 101, 20, 300),
        _Box("ИТОГ", 0.99, 100, 20, 10),
        _Box("Кассир", 0.95, 140, 20, 10),
    ]
    lines = group_into_lines(boxes)
    assert [line.text for line in lines] == ["ИТОГ =1880.60", "Кассир"]


@pytest.mark.skipif(get_ocr_engine() is None, reason="OCR не установлен")
def test_real_ocr_reads_receipt_without_qr(receipt: FiscalReceipt) -> None:
    buffer = io.BytesIO()
    render_paper_receipt(receipt, with_qr=False).save(buffer, format="PNG")
    result = extract_document(buffer.getvalue(), filename="scan.png")
    assert result.sources.ocr is not None
    assert result.sources.ocr.mean_score > 0.8
    assert result.fields["total_kopecks"].value == receipt.total_kopecks
    assert result.fields["total_kopecks"].source == "ocr"
    assert result.fields["date"].value == "2026-07-15"
    assert result.fields["seller_inn"].value == receipt.inn
    assert not result.needs_review


def test_ocr_engine_reads_plain_image() -> None:
    engine = get_ocr_engine()
    if engine is None:
        pytest.skip("OCR не установлен")
    image = Image.new("RGB", (10, 10), "white")
    assert engine.recognize(image).texts == []
