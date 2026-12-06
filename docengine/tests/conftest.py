from __future__ import annotations

import io
from datetime import datetime

import pytest
from PIL import Image

from docengine.extract.ocr import OcrLine, OcrResult
from docengine.synth.render import (
    BankTransfer,
    FiscalReceipt,
    Item,
    render_bank_pdf,
    render_ofd_pdf,
    render_paper_receipt,
)


class FakeOcr:
    """Подменяет OCR: возвращает заранее заданные строки, не загружая модели."""

    name = "fake"

    def __init__(self, lines: list[str], score: float = 0.95) -> None:
        self.lines = lines
        self.score = score
        self.calls = 0

    def recognize(self, image: Image.Image) -> OcrResult:
        self.calls += 1
        return OcrResult(
            self.name,
            [OcrLine(text, self.score, float(i), 0.0) for i, text in enumerate(self.lines)],
        )


@pytest.fixture
def receipt() -> FiscalReceipt:
    return FiscalReceipt(
        seller='ООО "Канцлер"',
        inn="7707083893",
        address="г. Москва, ул. Бумажная, д. 7",
        when=datetime(2026, 7, 15, 14, 32),
        items=(Item("Бумага А4", 2, 45000), Item("Ручка", 3, 4550)),
        fn="7380440700123456",
        fd="12345",
        fp="1234567890",
    )


@pytest.fixture
def ofd_pdf(receipt: FiscalReceipt) -> bytes:
    return render_ofd_pdf(receipt)


@pytest.fixture
def paper_png(receipt: FiscalReceipt) -> bytes:
    buffer = io.BytesIO()
    render_paper_receipt(receipt).save(buffer, format="PNG")
    return buffer.getvalue()


@pytest.fixture
def bank_pdf() -> bytes:
    return render_bank_pdf(
        BankTransfer(
            bank="Банк «Восход»",
            layout="stacked",
            when=datetime(2026, 7, 5, 19, 27, 41),
            amount_kopecks=193000,
            fee_kopecks=5000,
            recipient="Алексей Петрович С.",
            sender="Пётр Петрович П.",
            phone_tail="48-68",
            document_number="1163520327555",
        )
    )
