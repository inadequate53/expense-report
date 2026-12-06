"""python -m docengine.synth OUTDIR [--count 40] [--seed 42] [--month 2026-07]"""

from __future__ import annotations

import argparse
import sys
from collections import Counter
from pathlib import Path

from .generate import generate


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(
        prog="python -m docengine.synth", description="Генератор синтетических чеков"
    )
    parser.add_argument("out", type=Path, help="папка для набора (будет создана)")
    parser.add_argument("--count", type=int, default=40, help="сколько документов создать")
    parser.add_argument("--seed", type=int, default=42, help="зерно случайности")
    parser.add_argument("--month", default="2026-07", help="месяц документов, ГГГГ-ММ")
    parser.add_argument(
        "--hard", action="store_true", help="сильные искажения фото (размытие, наклон, JPEG)"
    )
    args = parser.parse_args(argv)

    if args.out.exists() and any(args.out.iterdir()):
        print(f"Папка {args.out} не пуста — выберите новую.", file=sys.stderr)
        return 2
    args.out.mkdir(parents=True, exist_ok=True)
    entries = generate(args.out, count=args.count, seed=args.seed, month=args.month, hard=args.hard)
    kinds = Counter(entry.variant for entry in entries)
    print(f"Создано документов: {len(entries)} → {args.out}")
    for variant, number in sorted(kinds.items()):
        print(f"  {variant}: {number}")
    print("Эталон: ground_truth.json")
    return 0


if __name__ == "__main__":
    sys.exit(main())
