#!/usr/bin/env python3
"""Fails when a RimBridge assembly contains the test-only hooks.

.NET stores string literals as UTF-16 and type or method names as ASCII (UTF-8), so both encodings are searched.
Usage: check-no-hooks.py <RimBridge.dll> [more assemblies]
"""
import sys

UTF16 = ["RIMBRIDGE_AUTOLOAD", "RIMBRIDGE_TEST", "RIMBRIDGE_SHOTS", "RIMBRIDGE_SCRATCH", "Demo Colony"]
ASCII = ["ShotsTick", "ScreenCapture"]

def findings(data: bytes):
    out = [s for s in UTF16 if s.encode("utf-16-le") in data]
    out += [s for s in ASCII if s.encode("ascii") in data]
    return out

if __name__ == "__main__":
    if len(sys.argv) < 2:
        sys.exit("usage: check-no-hooks.py <assembly> [...]")
    bad = False
    for path in sys.argv[1:]:
        hits = findings(open(path, "rb").read())
        if hits:
            bad = True
            print(f"{path}: contains test hooks ({', '.join(hits)})")
    sys.exit(1 if bad else 0)
