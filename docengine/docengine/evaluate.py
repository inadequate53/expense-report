"""Оценка точности распознавания на наборе с эталоном (ground_truth.json).

Запуск: ``python -m docengine.evaluate DATASET [--report report.md] [--json report.json]``.
Набор создаётся генератором ``python -m docengine.synth`` или собирается вручную из реальных
чеков в том же формате. Отчёт — таблицы Markdown для пояснительной записки.
"""

from __future__ import annotations

import argparse
import json
import sys
import time
from collections import Counter, defaultdict
from dataclasses import dataclass, field
from pathlib import Path, PurePosixPath

from .extract.models import FIELD_NAMES, KEY_FIELDS
from .extract.pipeline import extract_document
from .extract.textnorm import search_form

FIELD_TITLES = {
    "date": "Дата",
    "time": "Время",
    "total_kopecks": "Сумма",
    "seller": "Продавец / получатель",
    "seller_inn": "ИНН",
    "fn": "ФН",
    "fd": "ФД",
    "fp": "ФП",
    "operation": "Признак расчёта",
}
VARIANT_TITLES = {
    "paper_photo": "Фото бумажного чека",
    "paper_photo_no_qr": "Фото чека без QR",
    "paper_scan": "Скан бумажного чека",
    "scan_pdf": "PDF-скан без текста",
    "ofd_pdf": "Электронный чек PDF",
    "receipt_screenshot": "Скриншот чека",
    "taxi_screenshot": "Скриншот такси",
    "bank_pdf": "Квитанция банка",
    "bank_fee": "Квитанция с комиссией",
    "photo_heic": "Фото HEIC",
    "return_receipt": "Чек возврата",
    "qr_total_mismatch": "QR ≠ итог",
    "filename_mismatch": "Имя файла ≠ чек",
    "unreadable_photo": "Нечитаемое фото",
}


def same_value(name: str, expected: object, actual: object) -> bool:
    if actual is None:
        return False
    if name == "time":
        return str(expected)[:5] == str(actual)[:5]
    if name == "seller":
        return _key(str(expected)) == _key(str(actual))
    return expected == actual


def _key(text: str) -> str:
    return "".join(ch for ch in search_form(text) if ch.isalnum())


@dataclass(slots=True)
class FieldStats:
    expected: int = 0
    correct: int = 0
    wrong: int = 0
    missing: int = 0
    sources: Counter[str] = field(default_factory=Counter)

    @property
    def accuracy(self) -> float:
        return self.correct / self.expected if self.expected else 0.0


@dataclass(slots=True)
class VariantStats:
    documents: int = 0
    key_correct: int = 0
    seconds: float = 0.0


def evaluate(dataset: Path) -> dict[str, object]:
    truth = json.loads((dataset / "ground_truth.json").read_text(encoding="utf-8"))
    fields: dict[str, FieldStats] = defaultdict(FieldStats)
    variants: dict[str, VariantStats] = defaultdict(VariantStats)
    review = Counter()
    silent_errors: list[str] = []
    details: list[dict[str, object]] = []

    for document in truth["documents"]:
        path = dataset / document["path"]
        started = time.perf_counter()
        result = extract_document(path.read_bytes(), filename=PurePosixPath(document["path"]).name)
        elapsed = time.perf_counter() - started

        expected: dict[str, object] = document["expected"]
        checks: dict[str, dict[str, object]] = {}
        key_ok = True
        silent = False
        for name, value in expected.items():
            stats = fields[name]
            stats.expected += 1
            got = result.fields.get(name)
            ok = got is not None and same_value(name, value, got.value)
            if got is None:
                stats.missing += 1
            elif ok:
                stats.correct += 1
                stats.sources[got.source] += 1
            else:
                stats.wrong += 1
                if name in KEY_FIELDS and not result.needs_review:
                    silent = True
            if name in KEY_FIELDS and not ok:
                key_ok = False
            checks[name] = {
                "expected": value,
                "actual": got.value if got else None,
                "source": got.source if got else None,
                "confidence": got.confidence if got else None,
                "ok": ok,
            }

        variant = variants[document["variant"]]
        variant.documents += 1
        variant.key_correct += key_ok
        variant.seconds += elapsed
        expect_review = bool(document.get("expect_review"))
        review[(expect_review, result.needs_review)] += 1
        if silent:
            silent_errors.append(document["path"])
        details.append(
            {
                "path": document["path"],
                "variant": document["variant"],
                "needs_review": result.needs_review,
                "expect_review": expect_review,
                "warnings": result.warnings,
                "seconds": round(elapsed, 2),
                "fields": checks,
            }
        )

    return {
        "documents": len(details),
        "fields": {
            name: {
                "expected": s.expected,
                "correct": s.correct,
                "wrong": s.wrong,
                "missing": s.missing,
                "accuracy": round(s.accuracy, 4),
                "sources": dict(s.sources),
            }
            for name, s in sorted(fields.items(), key=lambda item: FIELD_NAMES.index(item[0]))
        },
        "variants": {
            name: {
                "documents": v.documents,
                "key_correct": v.key_correct,
                "avg_seconds": round(v.seconds / v.documents, 2),
            }
            for name, v in sorted(variants.items())
        },
        "review": {
            "flagged_expected": review[(True, True)],
            "missed": review[(True, False)],
            "flagged_extra": review[(False, True)],
            "clean": review[(False, False)],
        },
        "silent_errors": silent_errors,
        "details": details,
    }


def _percent(value: float) -> str:
    return f"{value * 100:.1f} %"


def to_markdown(report: dict[str, object]) -> str:
    lines = [
        f"# Точность распознавания: {report['documents']} документов",
        "",
        "## По полям",
        "",
        "| Поле | Ожидалось | Верно | Ошибка | Не найдено | Точность | Источники верных |",
        "|---|---:|---:|---:|---:|---:|---|",
    ]
    for name, s in report["fields"].items():  # type: ignore[union-attr]
        sources = ", ".join(f"{k}: {v}" for k, v in sorted(s["sources"].items())) or "—"
        lines.append(
            f"| {FIELD_TITLES[name]} | {s['expected']} | {s['correct']} | {s['wrong']} "
            f"| {s['missing']} | {_percent(s['accuracy'])} | {sources} |"
        )
    lines += [
        "",
        "## По типам документов",
        "",
        "| Тип | Документов | Дата и сумма верны | Среднее время, с |",
        "|---|---:|---:|---:|",
    ]
    for name, v in report["variants"].items():  # type: ignore[union-attr]
        lines.append(
            f"| {VARIANT_TITLES.get(name, name)} | {v['documents']} "
            f"| {v['key_correct']} | {v['avg_seconds']:.2f} |"
        )
    r = report["review"]
    lines += [
        "",
        "## Пометка «требует проверки»",
        "",
        f"- Помечены и должны были: {r['flagged_expected']}",  # type: ignore[index]
        f"- Не помечены, хотя должны были: {r['missed']}",  # type: ignore[index]
        f"- Помечены «на всякий случай»: {r['flagged_extra']}",  # type: ignore[index]
        f"- Не помечены и всё верно: {r['clean']}",  # type: ignore[index]
        "",
        "## Тихие ошибки",
        "",
        "Документы, где дата или сумма распознаны неверно, но не помечены для проверки:",
        "",
    ]
    silent = report["silent_errors"]
    lines += [f"- `{path}`" for path in silent] if silent else ["- нет"]  # type: ignore[union-attr]
    return "\n".join(lines) + "\n"


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(
        prog="python -m docengine.evaluate", description="Оценка точности распознавания"
    )
    parser.add_argument("dataset", type=Path, help="папка с ground_truth.json")
    parser.add_argument("--report", type=Path, help="сохранить отчёт Markdown")
    parser.add_argument("--json", type=Path, help="сохранить подробный отчёт JSON")
    args = parser.parse_args(argv)

    if not (args.dataset / "ground_truth.json").is_file():
        print(f"Нет файла {args.dataset / 'ground_truth.json'}", file=sys.stderr)
        return 2
    report = evaluate(args.dataset)
    markdown = to_markdown(report)
    print(markdown)
    if args.report:
        args.report.write_text(markdown, encoding="utf-8")
    if args.json:
        args.json.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
    return 0


if __name__ == "__main__":
    sys.exit(main())
