"""Запуск: python -m docengine --port 5081 [--host 127.0.0.1] [--parent-pid PID].

Токен передаётся через переменную окружения DOCENGINE_TOKEN, а не аргументом,
чтобы его не было видно в списке процессов.
"""

from __future__ import annotations

import argparse
import ipaddress
import logging
import os
import sys

from .parent_watch import watch_parent

TOKEN_ENV = "DOCENGINE_TOKEN"  # noqa: S105 — имя, а не значение

log = logging.getLogger("docengine")


def is_loopback(host: str) -> bool:
    if host.lower() == "localhost":
        return True
    try:
        return ipaddress.ip_address(host).is_loopback
    except ValueError:
        return False


def parse_args(argv: list[str] | None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(prog="docengine", description="Сервис обработки документов")
    parser.add_argument("--host", default="127.0.0.1", help="только loopback-адрес")
    parser.add_argument("--port", type=int, required=True)
    parser.add_argument(
        "--parent-pid", type=int, default=None, help="завершиться вместе с этим процессом"
    )
    return parser.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    logging.basicConfig(level=logging.INFO, format="%(levelname)s %(name)s: %(message)s")
    args = parse_args(argv)

    if not is_loopback(args.host):
        log.error("DocEngine может слушать только локальный адрес, получено: %s", args.host)
        return 2

    token = os.environ.get(TOKEN_ENV, "")
    if not token:
        log.error("Не задана переменная окружения %s.", TOKEN_ENV)
        return 2

    if args.parent_pid:

        def on_parent_exit() -> None:
            log.warning(
                "Родительский процесс %s завершился — DocEngine останавливается.", args.parent_pid
            )
            os._exit(0)

        watch_parent(args.parent_pid, on_parent_exit)

    import uvicorn

    from .app import create_app

    uvicorn.run(
        create_app(token), host=args.host, port=args.port, log_level="info", access_log=False
    )
    return 0


if __name__ == "__main__":
    sys.exit(main())
