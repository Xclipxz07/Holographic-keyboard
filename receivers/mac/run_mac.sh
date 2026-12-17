#!/usr/bin/env bash
set -euo pipefail
DIR="$(cd "$(dirname "$0")" && pwd)"
echo "[DHAR-MAC] Compiling DharReceiver..."
swiftc -O "$DIR/DharReceiver.swift" -framework IOBluetooth -framework CoreGraphics -o /tmp/DharReceiverMac
echo "[DHAR-MAC] Note: Grant Terminal Accessibility permission in System Settings > Privacy & Security > Accessibility."
exec /tmp/DharReceiverMac "$@"
