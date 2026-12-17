# DHAR // HOLOGRAPHIC TOUCH KEYBOARD

A holographic touchscreen keyboard built for **Lenovo ThinkPad (Windows 11)** that types locally on your ThinkPad or remotely onto **macOS, Windows, and Linux** over **Bluetooth Classic (RFCOMM SPP)** or **LAN WebSocket** (Wi-Fi / Hotspot / Tailscale) — with an optional **ESP32 USB dongle** for driverless Bluetooth HID.

> [!IMPORTANT]
> **Best on a Touchscreen Device:** DHAR KEYBOARD is designed specifically for **touchscreen laptops and tablets** (e.g., Windows 11 2-in-1s / touchscreen ThinkPads) to unlock multi-finger modifier holds, smooth ring scrubbing, 3D tilt gestures, and glass trackpad control. It also works with a mouse or stylus, though touch gives the best experience.

- **Live Demo & Showcase:** [xclipxz07.github.io/Portfolio/apex/#dhar-keyboard-demo](https://xclipxz07.github.io/Portfolio/apex/index.html#dhar-keyboard-demo) (or watch [dhar-keyboard-demo.mp4](./dhar-keyboard-demo.mp4))

---

## 0. Installation (Windows 11)

1. Download **`DharKeyboard-Setup-1.0.0.exe`** (or **`DharKeyboard-Portable-v1.0.0.zip`**) from [GitHub Releases](https://github.com/Xclipxz07/Holographic-keyboard/releases/latest) — or grab the ready-to-run bundle directly at [`installer/DharKeyboard-Windows-Installer.zip`](./installer/DharKeyboard-Windows-Installer.zip).
2. Run **`DharKeyboard-Setup-1.0.0.exe`** — or extract the `.zip` and double-click **`installer\Setup.bat`** to install to `%LOCALAPPDATA%\Programs\DharKeyboard` and create Desktop & Start Menu shortcuts.
3. For manual portable use, double-click **`DharKeyboard(Use this).bat`** directly from the project folder.

---

## 1. How to Launch the App

1. Double-click **`DharKeyboard.bat`** in `c:\Prabhat Personal\keyboard\`.
   - Starts the host (`DharKeyboard.ps1` + `host/DharCore.cs` on port `47200` and Win32 Bluetooth RFCOMM SPP) and opens the keyboard in a standalone **Edge/Chrome App Window**.
2. *(Optional)* Right-click `DharKeyboard.bat` → **Show more options → Send to → Desktop (create shortcut)** to launch it from your Desktop anytime.

---

## 2. Local Mode (ThinkPad Only)

1. Double-click **`DharKeyboard.bat`**.
2. In the bottom-right micro-bar, tap **`LOCAL`** (the status dot turns green and reads `LOCAL`).
   - In `LOCAL` mode, the keyboard window automatically enables **Always on Top + No Focus Stealing (`WS_EX_NOACTIVATE`)**.
3. Click once inside **Notepad**, **Chrome**, **Word**, or **VS Code**, then tap keys on the DHAR keyboard — keystrokes go straight into that app.
4. Switching back to **`MAC`**, **`WIN`**, or **`LINUX`** restores normal window behavior.

---

## 3. Connect via Bluetooth Classic (Works Completely Offline)

> Your ThinkPad hosts a native **Win32 Bluetooth RFCOMM SPP** server (`BtRfcommServer`, typically **Channel 4**). No Wi-Fi or internet is needed once the receiver is on the target device.

1. Turn **Bluetooth ON** on your ThinkPad and pair your **Mac**, **Linux**, or **Windows** target device in standard Bluetooth Settings.
2. Open **`DharKeyboard.bat`** and tap **`LINK`** to see your **ThinkPad BT MAC** and active RFCOMM channel (e.g. `Advertising SPP Ch 4`).
3. Run the receiver on your target device:
   - **Mac** *(first-time compile & save to `~/DharReceiverMac` while on LAN/Wi-Fi, or copy `receivers/mac/DharReceiver.swift`)*:
     ```bash
     curl -fsSL http://<THINKPAD_IP>:47200/DharReceiver.swift -o /tmp/DharReceiver.swift && swiftc -O /tmp/DharReceiver.swift -framework IOBluetooth -framework CoreGraphics -o ~/DharReceiverMac && ~/DharReceiverMac <THINKPAD_BT_MAC> 4
     ```
     **Every time after** *(offline, no Wi-Fi needed)*:
     ```bash
     ~/DharReceiverMac <THINKPAD_BT_MAC> 4
     ```
     *(Grant **Accessibility** permission to **Terminal** in System Settings → Privacy & Security → Accessibility if prompted.)*
   - **Linux** *(requires `python3-evdev` or `xdotool`)*:
     ```bash
     python3 /tmp/dhar_receiver.py --bt <THINKPAD_BT_MAC>
     ```
   - **Windows**:
     ```powershell
     powershell -ExecutionPolicy Bypass -File receivers\windows\DharReceiver.ps1 -Bt <THINKPAD_BT_MAC>
     ```
4. Tap **`MAC`**, **`LINUX`**, or **`WIN`** in the ThinkPad keyboard micro-bar — the status dot will show **`LINKED (1)`**.

---

## 4. Connect via LAN WebSocket (Wi-Fi / Hotspot / Tailscale — Zero Pairing)

### Step 1 — One-Time Windows Firewall Rule (ThinkPad)
Open **Windows PowerShell as Administrator** and run:
```powershell
New-NetFirewallRule -DisplayName "DharKeyboard47200" -Direction Inbound -Protocol TCP -LocalPort 47200 -Action Allow -Profile Any
```

### Step 2 — Run the One-Line Receiver on Target Device
Replace `<THINKPAD_IP>` with your ThinkPad's Wi-Fi, hotspot, or Tailscale IP shown in **`LINK`**:

- **Mac** *(first-time, compiles & saves to `~/DharReceiverMac`)*:
  ```bash
  curl -fsSL http://<THINKPAD_IP>:47200/DharReceiver.swift -o /tmp/DharReceiver.swift && swiftc -O /tmp/DharReceiver.swift -framework IOBluetooth -framework CoreGraphics -o ~/DharReceiverMac && ~/DharReceiverMac --ws ws://<THINKPAD_IP>:47200/remote
  ```
  **Every time after on Mac**:
  ```bash
  ~/DharReceiverMac --ws ws://<THINKPAD_IP>:47200/remote
  ```
- **Linux** *(first-time — requires `python3-evdev` or `xdotool`)*:
  ```bash
  curl -fsSL http://<THINKPAD_IP>:47200/dhar_receiver.py -o /tmp/dhar_receiver.py && python3 /tmp/dhar_receiver.py --ws ws://<THINKPAD_IP>:47200/remote
  ```
  **Every time after on Linux** *(until reboot)*:
  ```bash
  python3 /tmp/dhar_receiver.py --ws ws://<THINKPAD_IP>:47200/remote
  ```
- **Windows** *(first-time)*:
  ```powershell
  irm http://<THINKPAD_IP>:47200/DharWinClient.ps1 -OutFile $env:TEMP\DharWinClient.ps1; powershell -ExecutionPolicy Bypass -File $env:TEMP\DharWinClient.ps1 -Ws ws://<THINKPAD_IP>:47200/remote
  ```
  **Every time after on Windows**:
  ```powershell
  powershell -ExecutionPolicy Bypass -File $env:TEMP\DharWinClient.ps1 -Ws ws://<THINKPAD_IP>:47200/remote
  ```

---

## 5. Optional Hardware Bridge (Zero-Software Bluetooth HID)

If you want target devices (Mac, Windows, Linux, iPad, etc.) to see a standard driverless Bluetooth keyboard & mouse with **no receiver script**, flash an inexpensive **ESP32** with `hardware/esp32_ble_hid/esp32_ble_hid.ino`, plug it into your ThinkPad USB port, and select its **`COM` port** + **`USB DONGLE`** in **`LINK`**.

---

## 6. UI & Gesture Manual

| Control | Action |
|---|---|
| **Top Center Bar / Top-Left Orb** | Tap to collapse or deploy the keyboard |
| **`DIAL` / `ARC` Core Button** | Toggle between **Arc Wave** mode and **360° Radial Dial** mode |
| **Color Dots (Bottom Left)** | Switch between **Blue**, **Green**, **Red**, and **DHAR (White/Red)** |
| **Ring Scrubber** | Slide finger across any curved ring sector to scrub smoothly |
| **Curved Slider (`DIAL` mode)** | Drag along the right outer arc of the dial (`0%–100%` brightness + scroll) |
| **3D Perspective Swipe** | Swipe across the deck to tilt in 3D; double-tap to reset |
| **Modifiers (`⇧`, `⌃`, `⌥`, `⌘`)** | Single-tap to arm for next key (amber), double-tap to lock, or hold while typing with another finger |
| **`MAC` / `WIN` / `LINUX` / `LOCAL`** | Switch target OS key mappings (`⌘ CMD` vs `⊞ WIN` vs `LOCAL`) |
| **`PAD` / `LINK` / `SFX` / `⤢`** | Toggle Trackpad, open Connection Modal, mute/unmute audio, or toggle Fullscreen |

---

## 7. Project Files

- `DharKeyboard.bat` — One-click Windows launcher
- `DharKeyboard.ps1` — PowerShell host & Bluetooth radio initializer
- `host/DharCore.cs` — HTTP, WebSocket (`/ws`, `/remote`), Win32 Bluetooth RFCOMM SPP (`BtRfcommServer`), `SendInput`, and `WS_EX_NOACTIVATE` local focus helper
- `ui/` — Holographic SVG keyboard (`index.html`, `styles.css`, `app.js`, `audio.js`) and HTTP-served receivers (`DharReceiver.swift`, `dhar_receiver.py`, `DharWinClient.ps1`)
- `receivers/` — Standalone receivers for `mac/`, `windows/`, and `linux/`
- `hardware/esp32_ble_hid/` — Optional ESP32 BLE HID bridge firmware
