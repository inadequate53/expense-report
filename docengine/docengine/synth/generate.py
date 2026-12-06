"""Сборка синтетического набора: файлы в структуре папок периода и эталон ground_truth.json."""

from __future__ import annotations

import json
import random
from dataclasses import dataclass, field
from datetime import datetime, timedelta
from pathlib import Path

from . import augment
from .catalog import BANKS, SELLERS, TAXI_CARRIERS, TAXI_FOLDER, TRANSFER_RECIPIENTS, seller_inn
from .render import (
    BankTransfer,
    FiscalReceipt,
    Item,
    TaxiRide,
    render_bank_pdf,
    render_ofd_pdf,
    render_paper_receipt,
    render_receipt_screenshot,
    render_scanned_pdf,
    render_taxi_screenshot,
)

MONTH_NAMES = (
    "Январь",
    "Февраль",
    "Март",
    "Апрель",
    "Май",
    "Июнь",
    "Июль",
    "Август",
    "Сентябрь",
    "Октябрь",
    "Ноябрь",
    "Декабрь",
)

# Обязательные «трудные» случаи — попадают в набор всегда (если count позволяет).
SPECIAL_VARIANTS = (
    "return_receipt",
    "qr_total_mismatch",
    "filename_mismatch",
    "unreadable_photo",
    "duplicate_pair",
    "photo_heic",
    "bank_fee",
)
# Обычные документы, из которых добирается остаток набора.
COMMON_VARIANTS = (
    ("paper_photo", 5),
    ("paper_scan", 2),
    ("paper_photo_no_qr", 2),
    ("ofd_pdf", 3),
    ("scan_pdf", 2),
    ("bank_pdf", 2),
    ("taxi_screenshot", 2),
    ("receipt_screenshot", 1),
)


@dataclass(slots=True)
class Entry:
    path: str
    variant: str
    doc_type: str
    expected: dict[str, object]
    expect_review: bool = False
    notes: str = ""
    same_as: str | None = None


@dataclass(slots=True)
class _Context:
    rng: random.Random
    year: int
    month: int
    root: Path
    period: str
    hard: bool = False
    counter: int = 0
    entries: list[Entry] = field(default_factory=list)

    def photo_strength(self) -> float:
        """Сила искажений фото: обычный режим — аккуратный снимок, hard — «на бегу»."""
        return self.rng.uniform(1.5, 2.0) if self.hard else self.rng.uniform(0.8, 1.2)

    def jpeg_quality(self) -> int:
        return self.rng.randint(55, 70) if self.hard else self.rng.randint(78, 92)

    def when(self, seconds: bool = False) -> datetime:
        start = datetime(self.year, self.month, 1, 8, 0)
        days = 27
        moment = start + timedelta(
            days=self.rng.randint(0, days), minutes=self.rng.randint(0, 14 * 60)
        )
        if seconds:
            moment = moment.replace(second=self.rng.randint(0, 59))
        return moment

    def number(self, digits: int) -> str:
        return str(self.rng.randint(10 ** (digits - 1), 10**digits - 1))

    def write(self, folder: str, name: str, data: bytes) -> str:
        self.counter += 1
        relative = f"{self.period}/{folder}/{name}"
        target = self.root / relative
        stem, dot, ext = name.rpartition(".")
        copy = 2
        while target.exists():  # одинаковые имена в одной папке — как «файл (2).jpg»
            relative = f"{self.period}/{folder}/{stem} ({copy}){dot}{ext}"
            target = self.root / relative
            copy += 1
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(data)
        return relative


def _receipt(ctx: _Context, operation: str = "income") -> tuple[FiscalReceipt, str]:
    seller = ctx.rng.choice(SELLERS)
    picks = ctx.rng.sample(seller.items, k=min(len(seller.items), ctx.rng.randint(1, 3)))
    items = tuple(
        Item(
            name,
            ctx.rng.randint(1, 3) if high < 3000 else 1,
            ctx.rng.randint(low, high) * 100 + ctx.rng.choice((0, 0, 50, 90)),
        )
        for name, low, high in picks
    )
    receipt = FiscalReceipt(
        seller=seller.name,
        inn=seller_inn(seller.inn_seed),
        address=seller.address,
        when=ctx.when(),
        items=items,
        fn="73" + ctx.number(14),
        fd=ctx.number(ctx.rng.randint(4, 6)),
        fp=ctx.number(10),
        operation=operation,
        cashless=ctx.rng.random() < 0.8,
    )
    return receipt, seller.folder


def _fiscal_expected(receipt: FiscalReceipt) -> dict[str, object]:
    return {
        "date": receipt.when.date().isoformat(),
        "time": receipt.when.strftime("%H:%M:00"),
        "total_kopecks": receipt.total_kopecks,
        "seller": receipt.seller,
        "seller_inn": receipt.inn,
        "fn": receipt.fn,
        "fd": receipt.fd,
        "fp": receipt.fp,
        "operation": receipt.operation,
    }


def _photo_name(ctx: _Context, when: datetime) -> str:
    return f"IMG_{when:%Y%m%d}_{when:%H%M}{ctx.rng.randint(10, 59)}.jpg"


def _human_name(receipt: FiscalReceipt, words: str, total: int | None = None) -> str:
    amount = receipt.total_kopecks if total is None else total
    rubles, kopecks = divmod(amount, 100)
    value = f"{rubles},{kopecks:02d}" if kopecks else str(rubles)
    return f"{receipt.when:%Y-%m-%d}_{value}_{words}"


def _add_fiscal(ctx: _Context, variant: str) -> None:
    rng = ctx.rng
    operation = "income_return" if variant == "return_receipt" else "income"
    receipt, folder = _receipt(ctx, operation)
    expected = _fiscal_expected(receipt)
    expect_review = False
    notes = ""
    paper = render_paper_receipt(
        receipt, with_qr=variant != "paper_photo_no_qr", short_year=rng.random() < 0.3
    )

    if variant in ("paper_photo", "photo_heic", "filename_mismatch"):
        image = augment.photo(paper, rng, strength=ctx.photo_strength())
        if variant == "photo_heic":
            name = _photo_name(ctx, receipt.when).replace(".jpg", ".heic")
            data = augment.heic_bytes(image)
            notes = "Фото с iPhone в формате HEIC."
        elif variant == "filename_mismatch":
            wrong = receipt.total_kopecks + 100 * rng.randint(10, 90)
            name = _human_name(receipt, "покупка", wrong) + ".jpg"
            data = augment.jpeg_bytes(image, ctx.jpeg_quality())
            expect_review = True
            notes = "В имени файла указана другая сумма — расхождение должно попасть на проверку."
        else:
            name = (
                _photo_name(ctx, receipt.when)
                if rng.random() < 0.6
                else _human_name(receipt, "чек") + ".jpg"
            )
            data = augment.jpeg_bytes(image, ctx.jpeg_quality())
    elif variant == "paper_photo_no_qr":
        image = augment.photo(paper, rng, strength=ctx.photo_strength())
        name = _photo_name(ctx, receipt.when)
        data = augment.jpeg_bytes(image, ctx.jpeg_quality())
        notes = "QR-код не попал в кадр — только OCR."
    elif variant in ("paper_scan", "return_receipt"):
        image = augment.scan(paper, rng)
        name = f"scan_{ctx.counter + 1:03d}.png"
        data = augment.png_bytes(image)
        if variant == "return_receipt":
            expect_review = True
            notes = "Чек возврата: должен попасть на проверку."
    elif variant == "scan_pdf":
        data = render_scanned_pdf(augment.scan(paper, rng))
        name = f"Скан_{receipt.when:%d%m}.pdf"
        notes = "PDF без текстового слоя: OCR страницы."
    elif variant == "qr_total_mismatch":
        bonus = 100 * rng.randint(50, 300)
        receipt = _with_qr_total(receipt, receipt.total_kopecks + bonus)
        data = render_ofd_pdf(receipt)
        name = f"чек_{receipt.fd}.pdf"
        expected.pop("total_kopecks")
        expect_review = True
        notes = "Сумма в QR не совпадает с итогом в тексте — нужна проверка человеком."
    elif variant == "receipt_screenshot":
        image = render_receipt_screenshot(receipt, f"{(receipt.when + timedelta(minutes=3)):%H:%M}")
        name = f"Screenshot_{receipt.when:%Y%m%d}-{receipt.when:%H%M%S}.png"
        data = augment.png_bytes(image)
    else:  # ofd_pdf
        data = render_ofd_pdf(receipt)
        name = (
            f"чек_{receipt.fd}.pdf"
            if rng.random() < 0.5
            else _human_name(receipt, "электронный чек") + ".pdf"
        )
    path = ctx.write(folder, name, data)
    ctx.entries.append(Entry(path, variant, "fiscal_receipt", expected, expect_review, notes))


def _with_qr_total(receipt: FiscalReceipt, total: int) -> FiscalReceipt:
    from dataclasses import replace

    return replace(receipt, qr_total_kopecks=total)


def _add_duplicate_pair(ctx: _Context) -> None:
    receipt, folder = _receipt(ctx)
    expected = _fiscal_expected(receipt)
    first = ctx.write(folder, f"чек_{receipt.fd}.pdf", render_ofd_pdf(receipt))
    ctx.entries.append(Entry(first, "ofd_pdf", "fiscal_receipt", expected))
    shot = render_receipt_screenshot(receipt, f"{receipt.when:%H:%M}")
    second = ctx.write(folder, f"Screenshot_{receipt.when:%Y%m%d}.png", augment.png_bytes(shot))
    ctx.entries.append(
        Entry(
            second,
            "receipt_screenshot",
            "fiscal_receipt",
            expected,
            notes="Тот же чек, что и PDF: дубликат по фискальным реквизитам.",
            same_as=first,
        )
    )


def _add_unreadable(ctx: _Context) -> None:
    receipt, folder = _receipt(ctx)
    image = augment.photo(render_paper_receipt(receipt, with_qr=False), ctx.rng, strength=3.0)
    name = _human_name(receipt, "чек") + ".jpg"
    path = ctx.write(folder, name, augment.jpeg_bytes(image, 60))
    expected = {"date": receipt.when.date().isoformat(), "total_kopecks": receipt.total_kopecks}
    ctx.entries.append(
        Entry(
            path,
            "unreadable_photo",
            "fiscal_receipt",
            expected,
            expect_review=True,
            notes="Фото не читается — дата и сумма только из имени файла.",
        )
    )


def _add_bank(ctx: _Context, with_fee: bool) -> None:
    rng = ctx.rng
    recipient, folder = rng.choice(TRANSFER_RECIPIENTS)
    amount = rng.randint(15, 250) * 100 * (10 if rng.random() < 0.5 else 1)
    fee = rng.choice((3000, 5000, 7500)) if with_fee else 0
    transfer = BankTransfer(
        bank=rng.choice(BANKS),
        layout=rng.choice(("stacked", "columns")),
        when=ctx.when(seconds=True),
        amount_kopecks=amount,
        fee_kopecks=fee,
        recipient=recipient,
        sender="Пётр Петрович П.",
        phone_tail=f"{rng.randint(10, 99)}-{rng.randint(10, 99)}",
        document_number=ctx.number(13),
    )
    name = (
        f"Квитанция_{transfer.when:%d.%m.%Y}.pdf"
        if rng.random() < 0.5
        else f"перевод_{recipient.split()[0]}.pdf"
    )
    path = ctx.write(folder, name, render_bank_pdf(transfer))
    expected: dict[str, object] = {
        "date": transfer.when.date().isoformat(),
        "time": transfer.when.strftime("%H:%M:%S"),
        "total_kopecks": amount,
        "seller": recipient,
    }
    notes = f"Комиссия {fee // 100} ₽ не должна попасть в сумму." if fee else ""
    variant = "bank_fee" if with_fee else "bank_pdf"
    ctx.entries.append(Entry(path, variant, "bank_transfer", expected, notes=notes))


def _add_taxi(ctx: _Context) -> None:
    rng = ctx.rng
    carrier, seed = rng.choice(TAXI_CARRIERS)
    when = ctx.when().replace(hour=rng.choice((20, 21, 22, 23)))
    ride = TaxiRide(
        when=when,
        total_kopecks=rng.randint(250, 1400) * 100,
        carrier=carrier,
        inn=seller_inn(seed),
        origin="ул. Бумажная, 7",
        destination=rng.choice(("ул. Лесная, 12", "пр-т Мира, 45", "ул. Школьная, 3")),
    )
    image = render_taxi_screenshot(ride, f"{(when + timedelta(minutes=25)):%H:%M}")
    path = ctx.write(
        TAXI_FOLDER,
        f"Screenshot_{when:%Y%m%d}_{rng.randint(100000, 999999)}.png",
        augment.png_bytes(image),
    )
    expected = {
        "date": when.date().isoformat(),
        "time": when.strftime("%H:%M:00"),
        "total_kopecks": ride.total_kopecks,
        "seller": carrier,
        "seller_inn": ride.inn,
    }
    ctx.entries.append(
        Entry(path, "taxi_screenshot", "other", expected, notes="Скриншот приложения такси.")
    )


def _add(ctx: _Context, variant: str) -> None:
    if variant == "duplicate_pair":
        _add_duplicate_pair(ctx)
    elif variant == "unreadable_photo":
        _add_unreadable(ctx)
    elif variant in ("bank_pdf", "bank_fee"):
        _add_bank(ctx, with_fee=variant == "bank_fee")
    elif variant == "taxi_screenshot":
        _add_taxi(ctx)
    else:
        _add_fiscal(ctx, variant)


def generate(
    out_dir: Path, count: int = 40, seed: int = 42, month: str = "2026-07", hard: bool = False
) -> list[Entry]:
    """Создаёт count документов (примерно: пара-дубликат считается за два) и ground_truth.json."""
    year, month_number = (int(part) for part in month.split("-"))
    ctx = _Context(
        rng=random.Random(seed),
        year=year,
        month=month_number,
        root=out_dir,
        period=f"{MONTH_NAMES[month_number - 1]} {year}",
        hard=hard,
    )
    plan = list(SPECIAL_VARIANTS[: max(0, count)])
    names, weights = zip(*COMMON_VARIANTS, strict=True)
    while len(plan) + plan.count("duplicate_pair") < count:
        plan.append(ctx.rng.choices(names, weights)[0])
    ctx.rng.shuffle(plan)
    for variant in plan:
        _add(ctx, variant)

    truth = {
        "generator": "docengine.synth",
        "seed": seed,
        "month": month,
        "hard": hard,
        "documents": [_entry_dict(entry) for entry in ctx.entries],
    }
    (out_dir / "ground_truth.json").write_text(
        json.dumps(truth, ensure_ascii=False, indent=2), encoding="utf-8"
    )
    return ctx.entries


def _entry_dict(entry: Entry) -> dict[str, object]:
    data = {
        "path": entry.path,
        "variant": entry.variant,
        "doc_type": entry.doc_type,
        "expected": entry.expected,
        "expect_review": entry.expect_review,
    }
    if entry.notes:
        data["notes"] = entry.notes
    if entry.same_as:
        data["same_as"] = entry.same_as
    return data
