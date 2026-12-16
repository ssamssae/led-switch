#!/bin/bash
# LED 스위치.app 만들기(애플 칩·인텔 둘 다). 사용: mac/scripts/build-app.sh
# 서명: SIGN_IDENTITY 가 있으면 그 인증서로, 없으면 임시 서명.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
APP="$ROOT/build/LED 스위치.app"
cd "$ROOT"
swift build -c release --arch arm64 --arch x86_64
BIN="$(swift build -c release --arch arm64 --arch x86_64 --show-bin-path)/LEDSwitch"
mkdir -p build/cache
python3 - "$ROOT/openrgb-mac.lock.json" "$ROOT/build/cache" <<'PY'
import hashlib, json, pathlib, sys, urllib.request
lock, cache = json.loads(pathlib.Path(sys.argv[1]).read_text()), pathlib.Path(sys.argv[2])
cache.mkdir(parents=True, exist_ok=True)
for build in lock["builds"]:
    dest = cache / build["file"]
    if not dest.exists():
        urllib.request.urlretrieve(build["url"], dest)
    digest = hashlib.sha256(dest.read_bytes()).hexdigest()
    if digest != build["sha256"]:
        raise SystemExit(f"sha256 mismatch for {build['file']}")
PY
if [[ -d "$APP" ]]; then mkdir -p build/old; mv "$APP" "build/old/$(date +%s).app"; fi
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp "$BIN" "$APP/Contents/MacOS/LEDSwitch"
cp Resources/Info.plist "$APP/Contents/Info.plist"
if [[ ! -f build/AppIcon.icns ]]; then
  swift scripts/make-icon.swift build/AppIcon.iconset
  iconutil -c icns build/AppIcon.iconset -o build/AppIcon.icns
fi
cp build/AppIcon.icns "$APP/Contents/Resources/AppIcon.icns"
rm -rf "$APP/Contents/Resources/OpenRGB"
mkdir -p "$APP/Contents/Resources/OpenRGB"
unzip -q "$ROOT/build/cache/OpenRGB_1.1_MacOS_ARM64_8e16de2.zip" -d "$APP/Contents/Resources/OpenRGB/arm64"
unzip -q "$ROOT/build/cache/OpenRGB_1.1_MacOS_Intel_8e16de2.zip" -d "$APP/Contents/Resources/OpenRGB/x86_64"
mkdir -p "$APP/Contents/Resources/Licenses"
cp ../LICENSE ../THIRD-PARTY-NOTICES.md THIRD-PARTY-MAC.txt "$APP/Contents/Resources/Licenses/"
xattr -cr "$APP" || true
SIGN="${SIGN_IDENTITY:--}"
TIME=(--timestamp=none)
[[ "$SIGN" == "Developer ID"* ]] && TIME=(--timestamp)
python3 - "$APP" "$SIGN" "$ROOT/Resources/OpenRGB.entitlements" "${TIME[@]}" <<'PY'
import os, pathlib, subprocess, sys
app, ident, ent = sys.argv[1], sys.argv[2], sys.argv[3]
time_args = sys.argv[4:]
magics = {b"\xfe\xed\xfa\xcf", b"\xfe\xed\xfa\xce", b"\xcf\xfa\xed\xfe", b"\xce\xfa\xed\xfe", b"\xca\xfe\xba\xbe", b"\xbe\xba\xfe\xca"}

def sign(path, entitlements=None):
    cmd = ["codesign", "--force", "--options", "runtime", *time_args, "--sign", ident]
    if entitlements:
        cmd += ["--entitlements", entitlements]
    subprocess.check_call(cmd + [path])

machos = []
for dirpath, _, names in os.walk(app):
    for name in names:
        path = os.path.join(dirpath, name)
        try:
            with open(path, "rb") as handle:
                if handle.read(4) in magics:
                    machos.append(path)
        except OSError:
            pass
for path in sorted(machos, key=len, reverse=True):
    sign(path, ent if path.endswith("/MacOS/OpenRGB") else None)
for dirpath, dirnames, _ in os.walk(app, topdown=False):
    for name in dirnames:
        if name.endswith((".framework", ".app", ".plugin", ".bundle")):
            path = os.path.join(dirpath, name)
            sign(path, ent if name == "OpenRGB.app" else None)
sign(os.path.join(app, "Contents/MacOS/LEDSwitch"))
sign(app, os.path.join(os.path.dirname(ent), "LEDSwitch.entitlements"))
PY
codesign --verify --strict "$APP"
lipo -archs "$APP/Contents/MacOS/LEDSwitch"
echo "$APP"
