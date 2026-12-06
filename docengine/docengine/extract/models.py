"""Модель результата извлечения (она же — JSON-ответ POST /v1/extract)."""

from __future__ import annotations

from typing import Literal

from pydantic import BaseModel, Field

Source = Literal["qr", "pdf_text", "ocr", "filename"]
Confidence = Literal["high", "medium", "low"]
DocType = Literal["fiscal_receipt", "bank_transfer", "other"]

FIELD_NAMES = (
    "date",
    "time",
    "total_kopecks",
    "seller",
    "seller_inn",
    "fn",
    "fd",
    "fp",
    "operation",
)
KEY_FIELDS = ("date", "total_kopecks")


class Alternative(BaseModel):
    source: Source
    value: str | int


class FieldValue(BaseModel):
    """Значение поля: дата и время — строки ISO 8601, сумма — целое число копеек."""

    value: str | int
    source: Source
    confidence: Confidence
    alternatives: list[Alternative] = Field(default_factory=list)


class OcrInfo(BaseModel):
    engine: str
    mean_score: float
    line_count: int
    pages: int


class Sources(BaseModel):
    qr: list[str] = Field(default_factory=list)
    pdf_text: bool = False
    ocr: OcrInfo | None = None
    filename: bool = False


class ExtractionResult(BaseModel):
    kind: str
    doc_type: DocType
    page_count: int
    fields: dict[str, FieldValue]
    fee_kopecks: int | None = None
    needs_review: bool
    warnings: list[str]
    sources: Sources
    text: str
    duration_ms: int
