#!/usr/bin/env python3
import argparse
import subprocess
import sys


MODES = [
    ("passive", []),
    ("once", ["--mode", "once"]),
    ("periodic-1.0", ["--mode", "periodic", "--keepalive-interval", "1.0"]),
    ("periodic-2.0", ["--mode", "periodic", "--keepalive-interval", "2.0"]),
    ("periodic-5.0", ["--mode", "periodic", "--keepalive-interval", "5.0"]),
]


def main() -> int:
    parser = argparse.ArgumentParser(description="Run a small matrix of DJI RC stream strategies")
    parser.add_argument("ip", help="controller IP address")
    parser.add_argument("--duration", type=float, default=12.0)
    args = parser.parse_args()

    probe = "/Users/miha/Documents/dev/dji-rc-gaming/repo/experiments/rc_stream_probe.py"
    for name, extra in MODES:
        print(f"\n=== {name} ===")
        cmd = [probe, args.ip, "--duration", str(args.duration), "--hexdump-first", "0"] + extra
        proc = subprocess.run(cmd, check=False)
        print(f"exit={proc.returncode}")

    return 0


if __name__ == "__main__":
    sys.exit(main())
