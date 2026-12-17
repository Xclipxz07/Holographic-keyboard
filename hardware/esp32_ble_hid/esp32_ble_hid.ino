/*
 * DHAR // OPTIONAL ESP32-S3 / ESP32 USB-TO-BLE HID DONGLE
 * Use this ONLY if you want target Mac/Windows/Linux devices to pair
 * directly in Bluetooth Settings as a native hardware keyboard with ZERO
 * software installed on the target device.
 *
 * Flash onto an ESP32 with Arduino IDE + "ESP32 BLE Keyboard" library,
 * plug into ThinkPad USB port, and choose "USB HID DONGLE" in Dhar UI.
 */
#include <BleKeyboard.h>
#include <ArduinoJson.h>

BleKeyboard bleKeyboard("Dhar Mk-I Keyboard", "Dhar Industries", 100);

uint8_t mapCode(const char* code) {
  if (strncmp(code, "Key", 3) == 0 && strlen(code) == 4) {
    char c = code[3];
    if (c >= 'A' && c <= 'Z') return (uint8_t)(c - 'A' + 'a');
  }
  if (strncmp(code, "Digit", 5) == 0 && strlen(code) == 6) {
    return (uint8_t)code[5];
  }
  if (strcmp(code, "Enter") == 0) return KEY_RETURN;
  if (strcmp(code, "Escape") == 0) return KEY_ESC;
  if (strcmp(code, "Backspace") == 0) return KEY_BACKSPACE;
  if (strcmp(code, "Tab") == 0) return KEY_TAB;
  if (strcmp(code, "Space") == 0) return ' ';
  if (strcmp(code, "ShiftLeft") == 0) return KEY_LEFT_SHIFT;
  if (strcmp(code, "ShiftRight") == 0) return KEY_RIGHT_SHIFT;
  if (strcmp(code, "ControlLeft") == 0) return KEY_LEFT_CTRL;
  if (strcmp(code, "ControlRight") == 0) return KEY_RIGHT_CTRL;
  if (strcmp(code, "AltLeft") == 0) return KEY_LEFT_ALT;
  if (strcmp(code, "AltRight") == 0) return KEY_RIGHT_ALT;
  if (strcmp(code, "MetaLeft") == 0) return KEY_LEFT_GUI;
  if (strcmp(code, "MetaRight") == 0) return KEY_RIGHT_GUI;
  if (strcmp(code, "ArrowUp") == 0) return KEY_UP_ARROW;
  if (strcmp(code, "ArrowDown") == 0) return KEY_DOWN_ARROW;
  if (strcmp(code, "ArrowLeft") == 0) return KEY_LEFT_ARROW;
  if (strcmp(code, "ArrowRight") == 0) return KEY_RIGHT_ARROW;
  if (strcmp(code, "Delete") == 0) return KEY_DELETE;
  return 0;
}

void setup() {
  Serial.begin(115200);
  bleKeyboard.begin();
}

void loop() {
  if (!Serial.available()) return;
  String line = Serial.readStringUntil('\n');
  StaticJsonDocument<512> doc;
  if (deserializeJson(doc, line)) return;
  if (!bleKeyboard.isConnected()) return;

  const char* t = doc["t"] | "";
  if (strcmp(t, "key") == 0) {
    const char* code = doc["code"] | "";
    const char* action = doc["action"] | "tap";
    uint8_t k = mapCode(code);
    if (!k) return;
    if (strcmp(action, "down") == 0) bleKeyboard.press(k);
    else if (strcmp(action, "up") == 0) bleKeyboard.release(k);
    else {
      bleKeyboard.press(k);
      delay(8);
      bleKeyboard.release(k);
    }
  }
}
