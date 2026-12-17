#!/usr/bin/env python3
"""
DHAR // LINUX BLUETOOTH & LAN RECEIVER
Supports:
  - Bluetooth Classic RFCOMM SPP (--bt <THINKPAD_MAC> [--channel N])
  - LAN WebSocket fallback (--ws ws://<THINKPAD_IP>:47200/remote)
Input injection:
  - Primary: /dev/uinput via python3-evdev (works on BOTH X11 & Wayland)
  - Fallback: ydotool (Wayland) or xdotool (X11)
"""

import argparse
import base64
import hashlib
import json
import os
import re
import shutil
import socket
import struct
import subprocess
import sys

EVDEV_MAP = {
    "Escape": 1, "Digit1": 2, "Digit2": 3, "Digit3": 4, "Digit4": 5, "Digit5": 6,
    "Digit6": 7, "Digit7": 8, "Digit8": 9, "Digit9": 10, "Digit0": 11,
    "Minus": 12, "Equal": 13, "Backspace": 14, "Tab": 15,
    "KeyQ": 16, "KeyW": 17, "KeyE": 18, "KeyR": 19, "KeyT": 20, "KeyY": 21,
    "KeyU": 22, "KeyI": 23, "KeyO": 24, "KeyP": 25, "BracketLeft": 26, "BracketRight": 27,
    "Enter": 28, "ControlLeft": 29, "KeyA": 30, "KeyS": 31, "KeyD": 32, "KeyF": 33,
    "KeyG": 34, "KeyH": 35, "KeyJ": 36, "KeyK": 37, "KeyL": 38, "Semicolon": 39,
    "Quote": 40, "Backquote": 41, "ShiftLeft": 42, "Backslash": 43,
    "KeyZ": 44, "KeyX": 45, "KeyC": 46, "KeyV": 47, "KeyB": 48, "KeyN": 49,
    "KeyM": 50, "Comma": 51, "Period": 52, "Slash": 53, "ShiftRight": 54,
    "AltLeft": 56, "Space": 57, "CapsLock": 58,
    "F1": 59, "F2": 60, "F3": 61, "F4": 62, "F5": 63, "F6": 64,
    "F7": 65, "F8": 66, "F9": 67, "F10": 68, "F11": 87, "F12": 88,
    "ControlRight": 97, "AltRight": 100, "Home": 102, "ArrowUp": 103, "PageUp": 104,
    "ArrowLeft": 105, "ArrowRight": 106, "End": 107, "ArrowDown": 108, "PageDown": 109,
    "Insert": 110, "Delete": 111, "MetaLeft": 125, "MetaRight": 126
}

XDO_MAP = {
    "Escape": "Escape", "Backspace": "BackSpace", "Tab": "Tab", "Enter": "Return",
    "Space": "space", "CapsLock": "Caps_Lock", "Delete": "Delete",
    "ShiftLeft": "Shift_L", "ShiftRight": "Shift_R",
    "ControlLeft": "Control_L", "ControlRight": "Control_R",
    "AltLeft": "Alt_L", "AltRight": "Alt_R",
    "MetaLeft": "Super_L", "MetaRight": "Super_R",
    "ArrowLeft": "Left", "ArrowUp": "Up", "ArrowRight": "Right", "ArrowDown": "Down",
    "Minus": "minus", "Equal": "equal", "BracketLeft": "bracketleft",
    "BracketRight": "bracketright", "Backslash": "backslash", "Semicolon": "semicolon",
    "Quote": "apostrophe", "Comma": "comma", "Period": "period",
    "Slash": "slash", "Backquote": "grave", "Home": "Home", "End": "End",
    "PageUp": "Page_Up", "PageDown": "Page_Down"
}


class LinuxInjector:
    def __init__(self):
        self.uinput = None
        self.ecodes = None
        self.xdotool = shutil.which("xdotool")
        try:
            from evdev import UInput, ecodes
            caps = {
                ecodes.EV_KEY: list(EVDEV_MAP.values()) + [ecodes.BTN_LEFT, ecodes.BTN_RIGHT],
                ecodes.EV_REL: [ecodes.REL_X, ecodes.REL_Y, ecodes.REL_WHEEL]
            }
            self.uinput = UInput(caps, name="Dhar-Holographic-Keyboard")
            self.ecodes = ecodes
            print("[DHAR-LINUX] Using /dev/uinput (X11 + Wayland native virtual HID)")
        except Exception as exc:
            print(f"[DHAR-LINUX] /dev/uinput unavailable ({exc}); falling back to xdotool={bool(self.xdotool)}")

    def handle(self, line: str):
        try:
            msg = json.loads(line)
        except Exception:
            return
        t = msg.get("t")
        if t == "key":
            code = msg.get("code", "")
            action = msg.get("action", "tap")
            if self.uinput:
                kc = EVDEV_MAP.get(code)
                if kc is None:
                    return
                if action in ("down", "tap"):
                    self.uinput.write(self.ecodes.EV_KEY, kc, 1)
                    self.uinput.syn()
                if action in ("up", "tap"):
                    self.uinput.write(self.ecodes.EV_KEY, kc, 0)
                    self.uinput.syn()
            elif self.xdotool:
                xk = self._to_xdo(code)
                if not xk:
                    return
                cmd = "keydown" if action == "down" else ("keyup" if action == "up" else "key")
                subprocess.Popen([self.xdotool, cmd, xk])
        elif t == "mouse":
            action = msg.get("action", "")
            dx = int(msg.get("dx", 0))
            dy = int(msg.get("dy", 0))
            if self.uinput:
                if action == "move":
                    self.uinput.write(self.ecodes.EV_REL, self.ecodes.REL_X, dx)
                    self.uinput.write(self.ecodes.EV_REL, self.ecodes.REL_Y, dy)
                    self.uinput.syn()
                elif action == "click":
                    self.uinput.write(self.ecodes.EV_KEY, self.ecodes.BTN_LEFT, 1)
                    self.uinput.syn()
                    self.uinput.write(self.ecodes.EV_KEY, self.ecodes.BTN_LEFT, 0)
                    self.uinput.syn()
                elif action == "rclick":
                    self.uinput.write(self.ecodes.EV_KEY, self.ecodes.BTN_RIGHT, 1)
                    self.uinput.syn()
                    self.uinput.write(self.ecodes.EV_KEY, self.ecodes.BTN_RIGHT, 0)
                    self.uinput.syn()
                elif action == "scroll":
                    step = -1 if dy > 0 else (1 if dy < 0 else 0)
                    if step:
                        self.uinput.write(self.ecodes.EV_REL, self.ecodes.REL_WHEEL, step)
                        self.uinput.syn()
            elif self.xdotool:
                if action == "move":
                    subprocess.Popen([self.xdotool, "mousemove_relative", "--", str(dx), str(dy)])
                elif action == "click":
                    subprocess.Popen([self.xdotool, "click", "1"])
                elif action == "rclick":
                    subprocess.Popen([self.xdotool, "click", "3"])

    def _to_xdo(self, code: str):
        if code in XDO_MAP:
            return XDO_MAP[code]
        if code.startswith("Key") and len(code) == 4:
            return code[3].lower()
        if code.startswith("Digit") and len(code) == 6:
            return code[5]
        if re.match(r"^F\d{1,2}$", code):
            return code
        return None


def find_spp_channel(mac: str) -> int:
    try:
        out = subprocess.check_output(["sdptool", "browse", mac], stderr=subprocess.DEVNULL, text=True)
        blocks = out.split("Service Name:")
        for b in blocks:
            if "Dhar" in b or "Serial Port" in b:
                m = re.search(r"Channel:\s*(\d+)", b)
                if m:
                    return int(m.group(1))
    except Exception:
        pass
    return 1


def run_bluetooth(mac: str, channel: int, injector: LinuxInjector):
    if channel <= 0:
        channel = find_spp_channel(mac)
    print(f"[DHAR-LINUX] Connecting via Bluetooth RFCOMM to {mac} channel {channel}...")
    sock = socket.socket(socket.AF_BLUETOOTH, socket.SOCK_STREAM, socket.BTPROTO_RFCOMM)
    sock.connect((mac, channel))
    hello = json.dumps({"t": "hello", "name": socket.gethostname(), "os": "linux"}) + "\n"
    sock.sendall(hello.encode("utf-8"))
    print("[DHAR-LINUX] Connected via Bluetooth! Listening for keystrokes...")

    buf = ""
    while True:
        chunk = sock.recv(4096)
        if not chunk:
            break
        buf += chunk.decode("utf-8", errors="ignore")
        while "\n" in buf:
            line, buf = buf.split("\n", 1)
            line = line.strip()
            if line:
                injector.handle(line)


def run_ws(ws_url: str, injector: LinuxInjector):
    m = re.match(r"^ws://([^:/]+):(\d+)(/.*)$", ws_url)
    if not m:
        raise ValueError(f"Unsupported URL (expected ws://host:port/path): {ws_url}")
    host, port, path = m.group(1), int(m.group(2)), m.group(3)

    sock = socket.create_connection((host, port))
    key = base64.b64encode(os.urandom(16)).decode("ascii")
    req = (
        f"GET {path} HTTP/1.1\r\n"
        f"Host: {host}:{port}\r\n"
        f"Upgrade: websocket\r\n"
        f"Connection: Upgrade\r\n"
        f"Sec-WebSocket-Key: {key}\r\n"
        f"Sec-WebSocket-Version: 13\r\n\r\n"
    )
    sock.sendall(req.encode("ascii"))
    resp = b""
    while b"\r\n\r\n" not in resp:
        resp += sock.recv(4096)
    if b"101" not in resp.split(b"\r\n", 1)[0]:
        raise RuntimeError("WebSocket handshake failed")

    def send_text(text: str):
        data = text.encode("utf-8")
        mask = os.urandom(4)
        header = bytearray([0x81])
        if len(data) < 126:
            header.append(0x80 | len(data))
        else:
            header.append(0x80 | 126)
            header.extend(struct.pack("!H", len(data)))
        header.extend(mask)
        masked = bytes(b ^ mask[i % 4] for i, b in enumerate(data))
        sock.sendall(bytes(header) + masked)

    send_text(json.dumps({"t": "hello", "name": socket.gethostname(), "os": "linux"}))
    print(f"[DHAR-LINUX] Connected via LAN WebSocket {ws_url}")

    while True:
        hdr = sock.recv(2)
        if len(hdr) < 2:
            break
        opcode = hdr[0] & 0x0F
        if opcode == 0x8:
            break
        ln = hdr[1] & 0x7F
        if ln == 126:
            ln = struct.unpack("!H", sock.recv(2))[0]
        elif ln == 127:
            ln = struct.unpack("!Q", sock.recv(8))[0]
        payload = b""
        while len(payload) < ln:
            chunk = sock.recv(ln - len(payload))
            if not chunk:
                break
            payload += chunk
        if opcode == 0x1:
            injector.handle(payload.decode("utf-8", errors="ignore"))


def main():
    parser = argparse.ArgumentParser(description="Dhar Keyboard Linux Receiver")
    parser.add_argument("--bt", help="ThinkPad Bluetooth MAC address (XX:XX:XX:XX:XX:XX)")
    parser.add_argument("--channel", type=int, default=0, help="RFCOMM channel (auto-detected if 0)")
    parser.add_argument("--ws", help="LAN WebSocket fallback URL ws://<IP>:47200/remote")
    args = parser.parse_args()

    injector = LinuxInjector()
    if args.ws:
        run_ws(args.ws, injector)
    elif args.bt:
        run_bluetooth(args.bt, args.channel, injector)
    else:
        parser.print_help()
        sys.exit(1)


if __name__ == "__main__":
    main()
