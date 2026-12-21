#!/usr/bin/env python3
"""Reference spike: Paramiko can multiplex shell + SFTP on one Transport.

This is supporting evidence that the SSH protocol requirement is feasible.
Paramiko is not a candidate product library (Python, LGPL).
Connects only to the local Phase 0 test server.
"""
from __future__ import annotations

import os
import socket
import sys
import time

import paramiko

HOST = "127.0.0.1"
PORT = 2222
USER = "ncuritytest"
PASSWORD = os.environ["NCURITY_PHASE0_PASSWORD"]
OUT = sys.argv[1] if len(sys.argv) > 1 else "/tmp/ncurity-phase0/out"
os.makedirs(OUT, exist_ok=True)

lines: list[str] = []
failed = 0
passed = 0


def log(kind: str, msg: str) -> None:
    global failed, passed
    line = f"{kind}  {msg}"
    print(line)
    lines.append(line)
    if kind == "PASS":
        passed += 1
    elif kind == "FAIL":
        failed += 1


def count_client_sockets() -> int:
    count = 0
    specs = (
        ("/proc/net/tcp", {"0100007F:08AE"}),
        ("/proc/net/tcp6", {
            "00000000000000000000000001000000:08AE",
            "0000000000000000FFFF00000100007F:08AE",
        }),
    )
    for path, remotes in specs:
        try:
            fh = open(path, encoding="ascii")
        except FileNotFoundError:
            continue
        with fh:
            next(fh)
            for line in fh:
                parts = line.split()
                remote = parts[2].upper()
                state = parts[3]
                if state == "01" and remote in remotes:
                    count += 1
    return count


def main() -> int:
    if HOST not in ("127.0.0.1", "localhost"):
        raise SystemExit("refusing non-local host")

    before = count_client_sockets()
    log("INFO", f"paramiko {paramiko.__version__} license=LGPL-2.1 reference only")
    sock = socket.create_connection((HOST, PORT), timeout=5)
    transport = paramiko.Transport(sock)
    transport.connect(username=USER, password=PASSWORD)
    log("PASS" if transport.is_authenticated() else "FAIL", "paramiko-connect: authenticated")

    chan = transport.open_session()
    chan.get_pty(term="xterm", width=80, height=24)
    chan.invoke_shell()
    chan.send("echo PARAMIKO_PTY_OK\n")
    time.sleep(0.4)
    pty = b""
    while chan.recv_ready():
        pty += chan.recv(4096)
    pty_text = pty.decode("utf-8", "replace")
    log("PASS" if "PARAMIKO_PTY_OK" in pty_text else "FAIL", f"paramiko-pty-shell: {pty_text!r}"[:240])

    sockets_shell = count_client_sockets()
    sftp = paramiko.SFTPClient.from_transport(transport)
    listing = sftp.listdir(".")
    sockets_both = count_client_sockets()
    log(
        "PASS" if sockets_both == sockets_shell and sockets_both - before == 1 else "FAIL",
        f"paramiko-sftp-same-transport: listing={listing} sockets shell={sockets_shell} both={sockets_both} before={before}",
    )

    chan.send("echo PARAMIKO_DURING_SFTP\n")
    time.sleep(0.3)
    during = b""
    while chan.recv_ready():
        during += chan.recv(4096)
    log(
        "PASS" if b"PARAMIKO_DURING_SFTP" in during else "FAIL",
        f"paramiko-shell-during-sftp: {during!r}"[:240],
    )

    sftp.close()
    chan.send("echo PARAMIKO_AFTER_SFTP_CLOSE\n")
    time.sleep(0.3)
    after = b""
    while chan.recv_ready():
        after += chan.recv(4096)
    log(
        "PASS" if b"PARAMIKO_AFTER_SFTP_CLOSE" in after and transport.is_active() else "FAIL",
        f"paramiko-shell-survives-sftp-close: {after!r}"[:240],
    )

    chan.close()
    transport.close()
    path = os.path.join(OUT, "paramiko.txt")
    with open(path, "w", encoding="utf-8") as fh:
        fh.write("\n".join(lines) + "\n")
    return 1 if failed else 0


if __name__ == "__main__":
    raise SystemExit(main())
