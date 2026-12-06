"""Отрисовка синтетических документов: бумажный чек, электронный чек ОФД (PDF),
банковская квитанция (PDF), скриншоты приложений, скан без текстового слоя."""

from __future__ import annotations

import io
from dataclasses import dataclass
from datetime import datetime

import pymupdf
import zxingcpp
from PIL import Image, ImageDraw, ImageFont

from ..extract.fiscal import OPERATION_TITLES, build_fiscal_qr
from .fonts import find_font, has_glyph

MONTHS_GENITIVE = (
    "января",
    "февраля",
    "марта",
    "апреля",
    "мая",
    "июня",
    "июля",
    "августа",
    "сентября",
    "октября",
    "ноября",
    "декабря",
)


@dataclass(frozen=True, slots=True)
class Item:
    name: str
    quantity: int
    price_kopecks: int

    @property
    def sum_kopecks(self) -> int:
        return self.quantity * self.price_kopecks


@dataclass(frozen=True, slots=True)
class FiscalReceipt:
    seller: str
    inn: str
    address: str
    when: datetime
    items: tuple[Item, ...]
    fn: str
    fd: str
    fp: str
    operation: str = "income"
    cashless: bool = True
    qr_total_kopecks: int | None = None  # для случая «сумма в QR не совпадает с чеком»

    @property
    def total_kopecks(self) -> int:
        return sum(item.sum_kopecks for item in self.items)

    @property
    def qr_text(self) -> str:
        total = self.qr_total_kopecks if self.qr_total_kopecks is not None else self.total_kopecks
        return build_fiscal_qr(self.when, total, self.fn, self.fd, self.fp, self.operation)


@dataclass(frozen=True, slots=True)
class BankTransfer:
    bank: str
    layout: str  # "stacked" — подпись над значением, "columns" — подпись слева
    when: datetime
    amount_kopecks: int
    fee_kopecks: int
    recipient: str
    sender: str
    phone_tail: str
    document_number: str


@dataclass(frozen=True, slots=True)
class TaxiRide:
    when: datetime
    total_kopecks: int
    carrier: str
    inn: str
    origin: str
    destination: str


def money(kopecks: int, sep: str = ".", group: bool = False) -> str:
    rubles, rest = divmod(kopecks, 100)
    whole = f"{rubles:,}".replace(",", " ") if group else str(rubles)
    return f"{whole}{sep}{rest:02d}"


def ruble_sign() -> str:
    """«₽», если шрифт его поддерживает, иначе «руб.» (встречается в реальных чеках)."""
    return "₽" if has_glyph("sans", "₽") and has_glyph("sans_bold", "₽") else "руб."


def rubles_short(kopecks: int) -> str:
    """«5 000 ₽» или «456,50 ₽» — как в банковских приложениях."""
    rubles, rest = divmod(kopecks, 100)
    whole = f"{rubles:,}".replace(",", " ")
    return f"{whole} {ruble_sign()}" if rest == 0 else f"{whole},{rest:02d} {ruble_sign()}"


def text_date(when: datetime, seconds: bool = False) -> str:
    clock = f"{when:%H:%M:%S}" if seconds else f"{when:%H:%M}"
    return f"{when.day} {MONTHS_GENITIVE[when.month - 1]} {when.year} {clock}"


def qr_image(text: str, scale: int) -> Image.Image:
    barcode = zxingcpp.create_barcode(text, zxingcpp.BarcodeFormat.QRCode, ec_level="M")
    return Image.fromarray(barcode.to_image(scale=scale)).convert("L")


def _font(role: str, size: int) -> ImageFont.FreeTypeFont:
    return ImageFont.truetype(str(find_font(role)), size)


# ---------------------------------------------------------------- бумажный чек


def paper_receipt_lines(receipt: FiscalReceipt, width: int, short_year: bool) -> list[str]:
    def center(text: str) -> str:
        return text.center(width).rstrip()

    def pair(left: str, right: str) -> str:
        return left + right.rjust(width - len(left))

    date_format = "%d.%m.%y %H:%M" if short_year else "%d.%m.%Y %H:%M"
    lines = [
        center(receipt.seller.upper()),
        center(receipt.address),
        center(f"ИНН {receipt.inn}"),
        "",
        center("КАССОВЫЙ ЧЕК"),
        center(OPERATION_TITLES[receipt.operation].upper()),
        pair(f"Смена {int(receipt.fd) % 300 + 1}", f"Чек {int(receipt.fd) % 97 + 1}"),
        receipt.when.strftime(date_format),
        "Кассир: Смирнова А.",
        "-" * width,
    ]
    for item in receipt.items:
        lines.append(item.name[:width])
        lines.append(
            pair(f"  {item.quantity} x {money(item.price_kopecks)}", f"={money(item.sum_kopecks)}")
        )
    total = receipt.total_kopecks
    vat = round(total * 20 / 120)
    lines += [
        "-" * width,
        pair("ИТОГ", f"={money(total)}"),
        pair("БЕЗНАЛИЧНЫМИ" if receipt.cashless else "НАЛИЧНЫМИ", f"={money(total)}"),
        pair("СУММА НДС 20%", f"={money(vat)}"),
        "-" * width,
        "СНО: ОСН",
        f"РН ККТ 000{receipt.fn[:13]}",
        f"ФН {receipt.fn}",
        pair(f"ФД {receipt.fd}", f"ФП {receipt.fp}"),
        "Сайт ФНС: www.nalog.gov.ru",
    ]
    return lines


def render_paper_receipt(
    receipt: FiscalReceipt, with_qr: bool = True, short_year: bool = False
) -> Image.Image:
    """Кассовая лента 80 мм: моноширинный шрифт, QR внизу; изображение в градациях серого."""
    width_chars = 36
    font = _font("mono", 26)
    char_w = font.getlength("М")
    line_h = 34
    margin = 36
    lines = paper_receipt_lines(receipt, width_chars, short_year)
    qr = qr_image(receipt.qr_text, scale=5) if with_qr else None
    width = round(char_w * width_chars) + 2 * margin
    height = margin * 2 + line_h * len(lines) + ((qr.height + 30) if qr else 0)
    image = Image.new("L", (width, height), 250)
    draw = ImageDraw.Draw(image)
    y = margin
    for line in lines:
        draw.text((margin, y), line, font=font, fill=35)
        y += line_h
    if qr is not None:
        image.paste(qr, ((width - qr.width) // 2, y + 15))
    return image


# ------------------------------------------------------------ электронный чек


class _PdfWriter:
    def __init__(self, width: float, height: float) -> None:
        self.document = pymupdf.open()
        self.page = self.document.new_page(width=width, height=height)
        self.page.insert_font(fontname="sans", fontfile=str(find_font("sans")))
        self.page.insert_font(fontname="bold", fontfile=str(find_font("sans_bold")))
        self.regular = pymupdf.Font(fontfile=str(find_font("sans")))
        self.bold = pymupdf.Font(fontfile=str(find_font("sans_bold")))

    def text(
        self,
        x: float,
        y: float,
        text: str,
        size: float = 10,
        bold: bool = False,
        gray: bool = False,
    ) -> None:
        color = (0.45, 0.45, 0.45) if gray else (0.05, 0.05, 0.05)
        self.page.insert_text(
            (x, y), text, fontname="bold" if bold else "sans", fontsize=size, color=color
        )

    def right(self, x: float, y: float, text: str, size: float = 10, bold: bool = False) -> None:
        font = self.bold if bold else self.regular
        self.text(x - font.text_length(text, fontsize=size), y, text, size, bold)

    def line(self, x0: float, y: float, x1: float) -> None:
        self.page.draw_line((x0, y), (x1, y), color=(0.8, 0.8, 0.8), width=0.7)

    def image(self, rect: tuple[float, float, float, float], image: Image.Image) -> None:
        buffer = io.BytesIO()
        image.save(buffer, format="PNG")
        self.page.insert_image(pymupdf.Rect(*rect), stream=buffer.getvalue())

    def save(self) -> bytes:
        data = self.document.tobytes(garbage=3, deflate=True)
        self.document.close()
        return data


def render_ofd_pdf(receipt: FiscalReceipt) -> bytes:
    """Электронный чек, как его присылает оператор фискальных данных: текстовый слой + QR."""
    pdf = _PdfWriter(320, 620)
    left, right = 24, 296
    y = 40
    pdf.text(left, y, f"Кассовый чек № {int(receipt.fd) % 97 + 1}", 14, bold=True)
    y += 20
    pdf.text(left, y, OPERATION_TITLES[receipt.operation], 11)
    y += 24
    pdf.text(left, y, receipt.seller, 11, bold=True)
    y += 15
    pdf.text(left, y, f"ИНН {receipt.inn}", 9, gray=True)
    y += 13
    pdf.text(left, y, receipt.address, 9, gray=True)
    y += 20
    pdf.text(left, y, "Дата и время", 9, gray=True)
    pdf.right(right, y, receipt.when.strftime("%d.%m.%Y %H:%M"), 9)
    y += 10
    pdf.line(left, y, right)
    for item in receipt.items:
        y += 16
        pdf.text(left, y, item.name, 9)
        y += 13
        pdf.text(left + 8, y, f"{item.quantity} × {money(item.price_kopecks, ',')}", 9, gray=True)
        pdf.right(right, y, money(item.sum_kopecks, ",", group=True), 9)
    y += 10
    pdf.line(left, y, right)
    y += 18
    pdf.text(left, y, "ИТОГО", 12, bold=True)
    pdf.right(right, y, money(receipt.total_kopecks, ",", group=True), 12, bold=True)
    y += 16
    pdf.text(left, y, "Безналичными" if receipt.cashless else "Наличными", 9)
    pdf.right(right, y, money(receipt.total_kopecks, ",", group=True), 9)
    y += 14
    pdf.text(left, y, "в т.ч. НДС 20%", 9, gray=True)
    pdf.right(right, y, money(round(receipt.total_kopecks * 20 / 120), ",", group=True), 9)
    y += 20
    for label, value in (("ФН", receipt.fn), ("ФД", receipt.fd), ("ФП", receipt.fp)):
        pdf.text(left, y, label, 9, gray=True)
        pdf.right(right, y, value, 9)
        y += 13
    pdf.image((110, y + 10, 210, y + 110), qr_image(receipt.qr_text, scale=4))
    return pdf.save()


def render_scanned_pdf(scan: Image.Image) -> bytes:
    """PDF-скан: только картинка, без текстового слоя."""
    document = pymupdf.open()
    page = document.new_page(width=595, height=842)  # A4
    buffer = io.BytesIO()
    scan.convert("L").save(buffer, format="JPEG", quality=85)
    scale = min(400 / scan.width, 780 / scan.height)
    rect = pymupdf.Rect(40, 30, 40 + scan.width * scale, 30 + scan.height * scale)
    page.insert_image(rect, stream=buffer.getvalue())
    data = document.tobytes(garbage=3, deflate=True)
    document.close()
    return data


# ---------------------------------------------------------- банковская квитанция


def render_bank_pdf(transfer: BankTransfer) -> bytes:
    pdf = _PdfWriter(360, 600)
    left, right = 28, 332
    y = 44
    pdf.text(left, y, transfer.bank, 16, bold=True)
    if transfer.layout == "stacked":
        y += 30
        pdf.text(left, y, "Чек по операции", 13, bold=True)
        y += 18
        pdf.text(left, y, text_date(transfer.when, seconds=True) + " (МСК)", 10, gray=True)
        rows = [
            ("Операция", "Перевод клиенту банка"),
            ("ФИО получателя", transfer.recipient),
            ("Телефон получателя", f"+7 (9**) ***-{transfer.phone_tail}"),
            ("ФИО отправителя", transfer.sender),
            ("Счёт отправителя", "**** " + transfer.document_number[-4:]),
            ("Сумма перевода", f"{money(transfer.amount_kopecks, ',', True)} {ruble_sign()}"),
            ("Комиссия", f"{money(transfer.fee_kopecks, ',', True)} {ruble_sign()}"),
            ("Номер документа", transfer.document_number),
            ("Код авторизации", transfer.document_number[3:9]),
        ]
        for label, value in rows:
            y += 24
            pdf.text(left, y, label, 9, gray=True)
            y += 14
            pdf.text(left, y, value, 11)
    else:
        pdf.right(right, y, transfer.when.strftime("%d.%m.%Y %H:%M:%S"), 9)
        y += 30
        pdf.text(
            left,
            y,
            f"Квитанция № 1-{transfer.document_number[:4]}-{transfer.document_number[4:9]}",
            12,
            bold=True,
        )
        y += 24
        pdf.text(left, y, "Итого", 14, bold=True)
        pdf.right(
            right, y, rubles_short(transfer.amount_kopecks + transfer.fee_kopecks), 14, bold=True
        )
        y += 8
        pdf.line(left, y, right)
        rows = [
            ("Перевод", "По номеру телефона"),
            ("Статус", "Успешно"),
            ("Сумма", rubles_short(transfer.amount_kopecks)),
            (
                "Комиссия",
                rubles_short(transfer.fee_kopecks) if transfer.fee_kopecks else "Без комиссии",
            ),
            ("Отправитель", transfer.sender),
            ("Телефон получателя", f"+7 (9**) ***-{transfer.phone_tail}"),
            ("Получатель", transfer.recipient),
            ("Банк получателя", "Банк «Пример»"),
            ("Идентификатор операции", "A" + transfer.document_number),
        ]
        for label, value in rows:
            y += 22
            pdf.text(left, y, label, 10, gray=True)
            pdf.right(right, y, value, 10)
    pdf.text(left, 580, "Документ сформирован автоматически. Синтетические данные.", 7, gray=True)
    return pdf.save()


# --------------------------------------------------------------- скриншоты


def _status_bar(draw: ImageDraw.ImageDraw, width: int, clock: str) -> None:
    font = _font("sans_bold", 30)
    draw.text((40, 22), clock, font=font, fill=20)
    draw.text((width - 140, 22), "87%", font=font, fill=20)


def render_taxi_screenshot(ride: TaxiRide, status_clock: str) -> Image.Image:
    width, height = 900, 1800
    image = Image.new("RGB", (width, height), (255, 255, 255))
    draw = ImageDraw.Draw(image)
    _status_bar(draw, width, status_clock)
    title, regular, small = _font("sans_bold", 48), _font("sans", 36), _font("sans", 30)
    big = _font("sans_bold", 64)
    gray = (120, 120, 120)
    y = 140
    draw.text((50, y), "Детали поездки", font=title, fill=(10, 10, 10))
    y += 100
    draw.text(
        (50, y),
        f"{text_date(ride.when).rsplit(' ', 1)[0]}, {ride.when:%H:%M}",
        font=regular,
        fill=gray,
    )
    y += 70
    draw.text((50, y), "Эконом", font=regular, fill=(10, 10, 10))
    y += 90
    draw.text((50, y), f"Откуда: {ride.origin}", font=small, fill=(10, 10, 10))
    y += 55
    draw.text((50, y), f"Куда: {ride.destination}", font=small, fill=(10, 10, 10))
    y += 110
    draw.rounded_rectangle((30, y - 30, width - 30, y + 110), radius=24, fill=(244, 244, 246))
    draw.text((60, y), "Итого", font=big, fill=(10, 10, 10))
    total = rubles_short(ride.total_kopecks)
    draw.text(
        (width - 60 - draw.textlength(total, font=big), y), total, font=big, fill=(10, 10, 10)
    )
    y += 170
    draw.text((50, y), "Оплата картой •• 4417", font=small, fill=gray)
    y += 90
    draw.text(
        (50, y),
        f"Перевозчик: {ride.carrier.replace(chr(34), '«', 1).replace(chr(34), '»', 1)}",
        font=small,
        fill=(10, 10, 10),
    )
    y += 55
    draw.text((50, y), f"ИНН {ride.inn}", font=small, fill=gray)
    y += 90
    draw.text((50, y), "Кассовый чек отправлен на почту", font=small, fill=gray)
    return image


def render_receipt_screenshot(receipt: FiscalReceipt, status_clock: str) -> Image.Image:
    """Скриншот чека в приложении: те же реквизиты, что в PDF, и QR-код."""
    width, height = 900, 1950
    image = Image.new("RGB", (width, height), (242, 242, 247))
    draw = ImageDraw.Draw(image)
    _status_bar(draw, width, status_clock)
    title, regular, small = _font("sans_bold", 44), _font("sans", 32), _font("sans", 28)
    draw.rounded_rectangle((30, 120, width - 30, height - 40), radius=30, fill=(255, 255, 255))
    gray, black = (125, 125, 130), (15, 15, 15)
    x, right = 70, width - 70

    def pair(y: int, label: str, value: str, font=small, color=black) -> None:
        draw.text((x, y), label, font=font, fill=color)
        draw.text((right - draw.textlength(value, font=font), y), value, font=font, fill=color)

    y = 160
    draw.text((x, y), "Кассовый чек", font=title, fill=black)
    y += 70
    draw.text((x, y), OPERATION_TITLES[receipt.operation], font=regular, fill=gray)
    y += 60
    draw.text(
        (x, y), receipt.seller.replace('"', "«", 1).replace('"', "»", 1), font=regular, fill=black
    )
    y += 50
    draw.text((x, y), f"ИНН {receipt.inn}", font=small, fill=gray)
    y += 50
    pair(y, "Дата и время", receipt.when.strftime("%d.%m.%Y %H:%M"), color=gray)
    y += 70
    for item in receipt.items:
        draw.text((x, y), item.name, font=small, fill=black)
        y += 42
        pair(
            y,
            f"{item.quantity} × {money(item.price_kopecks, ',')}",
            money(item.sum_kopecks, ",", True),
            color=gray,
        )
        y += 56
    pair(y, "Итого", money(receipt.total_kopecks, ",", True), font=_font("sans_bold", 40))
    y += 80
    for label, value in (("ФН", receipt.fn), ("ФД", receipt.fd), ("ФП", receipt.fp)):
        pair(y, label, value, color=gray)
        y += 46
    qr = qr_image(receipt.qr_text, scale=6).convert("RGB")
    image.paste(qr, ((width - qr.width) // 2, y + 30))
    return image
