import Foundation
import IOBluetooth
import CoreGraphics

let KEY_MAP: [String: CGKeyCode] = [
    "KeyA": 0x00, "KeyS": 0x01, "KeyD": 0x02, "KeyF": 0x03, "KeyH": 0x04, "KeyG": 0x05,
    "KeyZ": 0x06, "KeyX": 0x07, "KeyC": 0x08, "KeyV": 0x09, "KeyB": 0x0B, "KeyQ": 0x0C,
    "KeyW": 0x0D, "KeyE": 0x0E, "KeyR": 0x0F, "KeyY": 0x10, "KeyT": 0x11,
    "Digit1": 0x12, "Digit2": 0x13, "Digit3": 0x14, "Digit4": 0x15, "Digit6": 0x16,
    "Digit5": 0x17, "Equal": 0x18, "Digit9": 0x19, "Digit7": 0x1A, "Minus": 0x1B,
    "Digit8": 0x1C, "Digit0": 0x1D, "BracketRight": 0x1E, "KeyO": 0x1F, "KeyU": 0x20,
    "BracketLeft": 0x21, "KeyI": 0x22, "KeyP": 0x23, "Enter": 0x24, "KeyL": 0x25,
    "KeyJ": 0x26, "Quote": 0x27, "KeyK": 0x28, "Semicolon": 0x29, "Backslash": 0x2A,
    "Comma": 0x2B, "Slash": 0x2C, "KeyN": 0x2D, "KeyM": 0x2E, "Period": 0x2F,
    "Tab": 0x30, "Space": 0x31, "Backquote": 0x32, "Backspace": 0x33, "Escape": 0x35,
    "MetaRight": 0x36, "MetaLeft": 0x37, "ShiftLeft": 0x38, "CapsLock": 0x39,
    "AltLeft": 0x3A, "ControlLeft": 0x3B, "ShiftRight": 0x3C, "AltRight": 0x3D, "ControlRight": 0x3E,
    "F1": 0x7A, "F2": 0x78, "F3": 0x63, "F4": 0x76, "F5": 0x60, "F6": 0x61,
    "F7": 0x62, "F8": 0x64, "F9": 0x65, "F10": 0x6D, "F11": 0x67, "F12": 0x6F,
    "Delete": 0x75, "Home": 0x73, "End": 0x77, "PageUp": 0x74, "PageDown": 0x79,
    "ArrowLeft": 0x7B, "ArrowRight": 0x7C, "ArrowDown": 0x7D, "ArrowUp": 0x7E
]

class MacInputInjector {
    private var flags = CGEventFlags()

    func handle(jsonLine: String) {
        guard let data = jsonLine.data(using: .utf8),
              let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let t = obj["t"] as? String else { return }

        if t == "key" {
            let code = obj["code"] as? String ?? ""
            let action = obj["action"] as? String ?? "tap"
            if let mods = obj["mods"] as? [String: Any] {
                var f = CGEventFlags()
                if mods["shift"] as? Bool == true { f.insert(.maskShift) }
                if mods["ctrl"] as? Bool == true { f.insert(.maskControl) }
                if mods["alt"] as? Bool == true { f.insert(.maskAlternate) }
                if mods["meta"] as? Bool == true { f.insert(.maskCommand) }
                flags = f
            }
            guard let vk = KEY_MAP[code] else { return }
            if action == "down" {
                postKey(vk: vk, down: true)
            } else if action == "up" {
                postKey(vk: vk, down: false)
            } else {
                postKey(vk: vk, down: true)
                postKey(vk: vk, down: false)
            }
        } else if t == "mouse" {
            let action = obj["action"] as? String ?? ""
            let dx = Double(obj["dx"] as? Int ?? 0)
            let dy = Double(obj["dy"] as? Int ?? 0)
            let currentLoc = CGEvent(source: nil)?.location ?? .zero
            let nextLoc = CGPoint(x: max(0, currentLoc.x + dx), y: max(0, currentLoc.y + dy))

            if action == "move" {
                CGEvent(mouseEventSource: nil, mouseType: .mouseMoved, mouseCursorPosition: nextLoc, mouseButton: .left)?.post(tap: .cghidEventTap)
            } else if action == "click" {
                CGEvent(mouseEventSource: nil, mouseType: .leftMouseDown, mouseCursorPosition: currentLoc, mouseButton: .left)?.post(tap: .cghidEventTap)
                CGEvent(mouseEventSource: nil, mouseType: .leftMouseUp, mouseCursorPosition: currentLoc, mouseButton: .left)?.post(tap: .cghidEventTap)
            } else if action == "rclick" {
                CGEvent(mouseEventSource: nil, mouseType: .rightMouseDown, mouseCursorPosition: currentLoc, mouseButton: .right)?.post(tap: .cghidEventTap)
                CGEvent(mouseEventSource: nil, mouseType: .rightMouseUp, mouseCursorPosition: currentLoc, mouseButton: .right)?.post(tap: .cghidEventTap)
            } else if action == "scroll" {
                CGEvent(scrollWheelEvent2Source: nil, units: .pixel, wheelCount: 1, wheel1: Int32(-dy), wheel2: 0, wheel3: 0)?.post(tap: .cghidEventTap)
            }
        }
    }

    private func postKey(vk: CGKeyCode, down: Bool) {
        let src = CGEventSource(stateID: .hidSystemState)
        guard let ev = CGEvent(keyboardEventSource: src, virtualKey: vk, keyDown: down) else { return }
        ev.flags = flags
        ev.post(tap: .cghidEventTap)
    }
}

class DharBtClient: NSObject, IOBluetoothRFCOMMChannelDelegate {
    let injector = MacInputInjector()
    var channel: IOBluetoothRFCOMMChannel?
    var lineBuffer = ""

    func connect(address: String?, explicitChannel: BluetoothRFCOMMChannelID? = nil) {
        var targetDevice: IOBluetoothDevice? = nil
        if let addr = address, !addr.isEmpty {
            targetDevice = IOBluetoothDevice(addressString: addr)
        } else if let paired = IOBluetoothDevice.pairedDevices() as? [IOBluetoothDevice] {
            for d in paired {
                print("[DHAR-MAC] Paired device: \(d.name ?? "Unknown") (\(d.addressString ?? ""))")
            }
            targetDevice = paired.first(where: { ($0.name ?? "").lowercased().contains("thinkpad") }) ?? paired.first
        }

        guard let dev = targetDevice else {
            print("[DHAR-MAC] No paired ThinkPad found. Pair in System Settings > Bluetooth or pass MAC address.")
            exit(1)
        }

        var channelId: BluetoothRFCOMMChannelID = explicitChannel ?? 0
        if channelId == 0 {
            print("[DHAR-MAC] Querying SDP on \(dev.name ?? dev.addressString ?? "ThinkPad")...")
            let sppUuid = IOBluetoothSDPUUID(uuid16: 0x1101)
            dev.performSDPQuery(nil, uuids: [sppUuid as Any])
            Thread.sleep(forTimeInterval: 1.8)

            if let services = dev.services as? [IOBluetoothSDPServiceRecord] {
                for svc in services {
                    let svcName = svc.getServiceName() ?? ""
                    var cid: BluetoothRFCOMMChannelID = 0
                    if svc.getRFCOMMChannelID(&cid) == kIOReturnSuccess {
                        print("[DHAR-MAC] Found RFCOMM service '\(svcName)' on channel \(cid)")
                        if svcName.contains("Dhar") {
                            channelId = cid
                            break
                        }
                    }
                }
            }
            if channelId == 0 {
                channelId = 4 // Default Win32 BtRfcommServer channel
                print("[DHAR-MAC] Using direct RFCOMM channel \(channelId)...")
            }
        } else {
            print("[DHAR-MAC] Connecting directly to RFCOMM channel \(channelId)...")
        }

        var chRef: IOBluetoothRFCOMMChannel?
        let res = dev.openRFCOMMChannelSync(&chRef, withChannelID: channelId, delegate: self)
        if res != kIOReturnSuccess || chRef == nil {
            print("[DHAR-MAC] Failed to open RFCOMM channel \(channelId) (err=\(res)). Ensure DharKeyboard.exe is running & BT paired.")
            exit(1)
        }
        self.channel = chRef
        print("[DHAR-MAC] Bluetooth RFCOMM Connected on channel \(channelId)!")

        let host = Host.current().localizedName ?? "Mac"
        let hello = "{\"t\":\"hello\",\"name\":\"\(host)\",\"os\":\"mac\"}\n"
        if var bytes = hello.data(using: .utf8) {
            let byteCount = UInt16(bytes.count)
            bytes.withUnsafeMutableBytes { ptr in
                if let base = ptr.baseAddress {
                    _ = chRef?.writeSync(base, length: byteCount)
                }
            }
        }
        RunLoop.main.run()
    }

    func rfcommChannelData(_ rfcommChannel: IOBluetoothRFCOMMChannel!, data dataPointer: UnsafeMutableRawPointer!, length dataLength: Int) {
        let data = Data(bytes: dataPointer, count: dataLength)
        guard let chunk = String(data: data, encoding: .utf8) else { return }
        lineBuffer.append(chunk)
        while let idx = lineBuffer.firstIndex(of: "\n") {
            let line = String(lineBuffer[..<idx]).trimmingCharacters(in: .whitespacesAndNewlines)
            lineBuffer = String(lineBuffer[lineBuffer.index(after: idx)...])
            if !line.isEmpty { injector.handle(jsonLine: line) }
        }
    }

    func rfcommChannelClosed(_ rfcommChannel: IOBluetoothRFCOMMChannel!) {
        print("[DHAR-MAC] Bluetooth connection closed.")
        exit(0)
    }
}

func runWebSocket(urlStr: String) {
    guard let url = URL(string: urlStr) else {
        print("[DHAR-MAC] Invalid WebSocket URL")
        exit(1)
    }
    let injector = MacInputInjector()
    let task = URLSession.shared.webSocketTask(with: url)
    task.resume()
    let host = Host.current().localizedName ?? "Mac"
    task.send(.string("{\"t\":\"hello\",\"name\":\"\(host)\",\"os\":\"mac\"}")) { _ in }
    print("[DHAR-MAC] Connected via LAN WebSocket: \(urlStr)")

    func listen() {
        task.receive { result in
            switch result {
            case .success(let msg):
                if case .string(let text) = msg {
                    injector.handle(jsonLine: text)
                }
                listen()
            case .failure(let err):
                print("[DHAR-MAC] WebSocket closed: \(err.localizedDescription)")
                exit(0)
            }
        }
    }
    listen()
    RunLoop.main.run()
}

let args = CommandLine.arguments
if let wsIdx = args.firstIndex(of: "--ws"), wsIdx + 1 < args.count {
    runWebSocket(urlStr: args[wsIdx + 1])
} else {
    let btAddr = (args.count > 1 && !args[1].hasPrefix("--")) ? args[1] : nil
    let chArg: BluetoothRFCOMMChannelID? = (args.count > 2) ? BluetoothRFCOMMChannelID(args[2]) : nil
    DharBtClient().connect(address: btAddr, explicitChannel: chArg)
}
