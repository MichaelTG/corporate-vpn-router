# SPDX-License-Identifier: GPL-3.0-or-later
"""A stand-in for session.py in the user walkthrough: the gateway's questions without a gateway.

The walkthrough copies it over the installed Engine\\session.py, so Router.exe starts it
exactly as it starts the real engine. It speaks the same JSON lines and writes every answer
it gets to fake-replies.txt beside itself, so the walkthrough can compare them with what
was typed. fake-mode.txt beside it picks the scenario:

  signin   the gateway check, login, SMS code, password, then a working tunnel
  silent   the gateway check starts and the gateway never answers
"""
import json
import socket
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent


def say(message):
    sys.stdout.write(json.dumps(message, ensure_ascii=False) + '\n')
    sys.stdout.flush()


def answer():
    line = sys.stdin.readline()
    if not line:
        raise SystemExit(0)
    with open(HERE / 'fake-replies.txt', 'a', encoding='utf-8') as replies:
        replies.write(line.rstrip('\r\n') + '\n')
    return json.loads(line)


def wait_for_stop():
    try:
        while sys.stdin.readline():
            pass
    except KeyboardInterrupt:
        pass


def main():
    sys.stdin.reconfigure(encoding='utf-8')
    sys.stdout.reconfigure(encoding='utf-8')
    mode = (HERE / 'fake-mode.txt').read_text(encoding='utf-8').strip()
    say({'stage': 'verifying_gateway'})
    if mode == 'silent':
        try:
            time.sleep(600)
        except KeyboardInterrupt:
            pass
        return 0
    time.sleep(1)
    say({'stage': 'gateway_dns_verified'})
    time.sleep(1)
    say({'request': 'username', 'prompt': 'Логин', 'site': 'vpn.corp.example', 'pin': 'ab', 'realm': 'otp'})
    answer()
    time.sleep(1)
    say({'request': 'secret', 'prompt': 'Введите код из SMS', 'factor': 'otp'})
    answer()
    time.sleep(1)
    say({'request': 'secret', 'prompt': 'password:', 'factor': 'password'})
    answer()
    time.sleep(1)
    say({'stage': 'authenticated'})
    socks = socket.socket()
    socks.bind(('127.0.0.1', 1090))
    socks.listen()
    say({'stage': 'connected', 'socks_port': 1090})
    wait_for_stop()
    socks.close()
    return 0


if __name__ == '__main__':
    try:
        sys.exit(main())
    except KeyboardInterrupt:
        sys.exit(0)
