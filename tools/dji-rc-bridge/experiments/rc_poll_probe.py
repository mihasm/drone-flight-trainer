#!/usr/bin/env python3
import argparse
import errno
import os
import select
import socket
import struct
import sys
import time


TCP_MAGIC = b"\x55\xCC\x30\x75"


def consume_complete_frames(buffer: bytearray) -> tuple[int, int]:
    offset = 0
    last_frame_end = 0
    frames = 0

    while offset + 8 <= len(buffer):
        if buffer[offset:offset + 4] != TCP_MAGIC:
            offset += 1
            continue

        payload_len = struct.unpack("<I", buffer[offset + 4:offset + 8])[0]
        frame_end = offset + 8 + payload_len
        if frame_end > len(buffer):
            break
        last_frame_end = frame_end
        frames += 1
        offset = frame_end

    if last_frame_end:
        del buffer[:last_frame_end]
    return frames, len(buffer)


def connect_nonblocking(ip: str, port: int, timeout: float) -> socket.socket:
    sock = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    sock.setblocking(False)
    sock.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
    try:
        sock.connect((ip, port))
    except BlockingIOError:
        pass

    poller = select.poll()
    poller.register(sock, select.POLLOUT)
    events = poller.poll(int(timeout * 1000))
    if not events:
        raise TimeoutError("connect timeout")
    err = sock.getsockopt(socket.SOL_SOCKET, socket.SO_ERROR)
    if err:
        raise OSError(err, os.strerror(err))
    return sock


def main() -> int:
    parser = argparse.ArgumentParser(description="Probe the same poll-based loop used by the C driver")
    parser.add_argument("ip")
    parser.add_argument("--port", type=int, default=40007)
    parser.add_argument("--duration", type=float, default=20.0)
    parser.add_argument("--poll-ms", type=int, default=20)
    args = parser.parse_args()

    start = time.monotonic()
    sock = connect_nonblocking(args.ip, args.port, 3.0)
    print(f"connected to {args.ip}:{args.port}")

    poller = select.poll()
    poller.register(sock, select.POLLIN | select.POLLERR | select.POLLHUP | select.POLLNVAL)

    reads = 0
    frames = 0
    errors = 0
    reconnects = 0
    timeouts = 0
    stream = bytearray()
    max_stream_len = 0

    while time.monotonic() - start < args.duration:
        events = poller.poll(args.poll_ms)
        if not events:
            timeouts += 1
            continue

        fd, revents = events[0]
        del fd
        now = time.monotonic() - start

        if revents & (select.POLLERR | select.POLLHUP | select.POLLNVAL):
            print(
                f"event-error t={now:.3f}s"
                f" revents=0x{revents:x}"
                f" reads={reads} timeouts={timeouts}"
                f" stream_len={len(stream)}"
            )
            errors += 1
            reconnects += 1
            poller.unregister(sock)
            sock.close()
            sock = connect_nonblocking(args.ip, args.port, 3.0)
            poller.register(sock, select.POLLIN | select.POLLERR | select.POLLHUP | select.POLLNVAL)
            stream.clear()
            continue

        try:
            recv_len = 8192 - len(stream)
            if recv_len <= 0:
                print(f"buffer-full t={now:.3f}s frames={frames} reads={reads}")
                errors += 1
                reconnects += 1
                poller.unregister(sock)
                sock.close()
                sock = connect_nonblocking(args.ip, args.port, 3.0)
                poller.register(sock, select.POLLIN | select.POLLERR | select.POLLHUP | select.POLLNVAL)
                stream.clear()
                continue

            chunk = sock.recv(recv_len)
        except BlockingIOError:
            continue
        except InterruptedError:
            continue
        except OSError as exc:
            print(
                f"recv-error t={now:.3f}s errno={exc.errno}"
                f" name={errno.errorcode.get(exc.errno, '?')}"
                f" stream_len={len(stream)}"
            )
            errors += 1
            reconnects += 1
            poller.unregister(sock)
            sock.close()
            sock = connect_nonblocking(args.ip, args.port, 3.0)
            poller.register(sock, select.POLLIN | select.POLLERR | select.POLLHUP | select.POLLNVAL)
            stream.clear()
            continue

        if chunk == b"":
            print(f"peer-close t={now:.3f}s reads={reads} stream_len={len(stream)}")
            errors += 1
            reconnects += 1
            poller.unregister(sock)
            sock.close()
            sock = connect_nonblocking(args.ip, args.port, 3.0)
            poller.register(sock, select.POLLIN | select.POLLERR | select.POLLHUP | select.POLLNVAL)
            stream.clear()
            continue

        reads += 1
        stream.extend(chunk)
        frames_read, trailing = consume_complete_frames(stream)
        frames += frames_read
        if trailing > max_stream_len:
            max_stream_len = trailing

    print(
        f"final reads={reads} frames={frames} errors={errors} reconnects={reconnects}"
        f" timeouts={timeouts} trailing={len(stream)} max_stream_len={max_stream_len}"
    )
    sock.close()
    return 0


if __name__ == "__main__":
    sys.exit(main())
