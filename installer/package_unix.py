"""Builds the Linux (.tar.gz) and macOS (.zip with .app) packages from ../build/<rid>.
Run from Windows: python installer/package_unix.py   (keeps Unix exec bits, which Windows zip tools lose)."""
import io, os, tarfile, zipfile, time

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BUILD = os.path.join(ROOT, "build")
VERSION = "1.2.4"
# each version in its own folder, so a release upload in progress is never overwritten
OUT = os.path.join(ROOT, "release", VERSION)
EXT = os.path.join(ROOT, "extension")
os.makedirs(OUT, exist_ok=True)

LINUX_INSTALL = r'''#!/bin/sh
# FakeLocation for Linux — installs for the current user (no root).  ./install.sh [--autostart]
set -e
DIR="$(cd "$(dirname "$0")" && pwd)"
DEST="$HOME/.local/share/fakelocation"
mkdir -p "$DEST" "$HOME/.local/bin" "$HOME/.local/share/applications"
cp -f "$DIR/FakeLocation" "$DEST/FakeLocation"
chmod +x "$DEST/FakeLocation"
rm -rf "$DEST/extension" && cp -r "$DIR/extension" "$DEST/extension"
cp -f "$DIR/uninstall.sh" "$DEST/uninstall.sh" && chmod +x "$DEST/uninstall.sh"
ln -sf "$DEST/FakeLocation" "$HOME/.local/bin/fakelocation"
cat > "$HOME/.local/share/applications/fakelocation.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=FakeLocation
Name[fa]=تغییر لوکیشن
Comment=Fake location, VPN-matched place and three clocks
Exec=$DEST/FakeLocation
Icon=find-location
Terminal=false
Categories=Utility;
EOF
if [ "$1" = "--autostart" ]; then
  mkdir -p "$HOME/.config/autostart"
  cp "$HOME/.local/share/applications/fakelocation.desktop" "$HOME/.config/autostart/"
fi
"$DEST/FakeLocation" register >/dev/null 2>&1 || true
echo "نصب شد: از منوی برنامه‌ها «FakeLocation» را باز کنید (یا دستور fakelocation)."
echo "افزونه مرورگر: $DEST/extension  (chrome://extensions › Developer mode › Load unpacked)"
'''

LINUX_UNINSTALL = r'''#!/bin/sh
DEST="$HOME/.local/share/fakelocation"
"$DEST/FakeLocation" unregister >/dev/null 2>&1 || true
rm -f "$HOME/.local/bin/fakelocation" "$HOME/.local/share/applications/fakelocation.desktop" "$HOME/.config/autostart/fakelocation.desktop"
rm -rf "$DEST"
echo "حذف شد. (اگر لوکیشن کل سیستم/GeoClue را روشن کرده بودید: sudo rm /etc/geoclue/conf.d/90-fakelocation.conf /etc/geolocation)"
'''

LINUX_README = '''FakeLocation برای لینوکس (x64)
================================
نصب:   tar xzf FakeLocation-linux-x64.tar.gz && cd FakeLocation-linux-x64 && ./install.sh
       (با --autostart با روشن شدن سیستم هم اجرا می‌شود)
حذف:   ~/.local/share/fakelocation/uninstall.sh

- لوکیشن کل سیستم: در برنامه «روشن کردن لوکیشن کل سیستم» (GeoClue 2.6+، یک بار رمز). GNOME Maps/Weather، Firefox، KDE.
- مرورگر Chrome/Edge/Brave: افزونه extension با Load unpacked.
- ساعت سیستم با منطقه زمانی لوکیشن (timedatectl)، سه ساعت، نوار ساعت شناور روی پنل.
- پیش‌نیاز معمولاً نصب است: libicu، fontconfig، X11 یا XWayland. برای فارسی بهتر: فونت Vazirmatn یا Noto Sans Arabic.
- خط فرمان: fakelocation set 43.67193 -79.38689 | auto | get | clear
'''

MAC_INSTALL = r'''#!/bin/sh
# FakeLocation for macOS — double-click (first time: right-click › Open).
cd "$(dirname "$0")"
echo "Installing FakeLocation…"
xattr -cr FakeLocation.app 2>/dev/null
codesign --force --deep -s - FakeLocation.app 2>/dev/null   # ad-hoc signature (needed on Apple Silicon)
TARGET=/Applications
[ -w "$TARGET" ] || TARGET="$HOME/Applications"
mkdir -p "$TARGET"
rm -rf "$TARGET/FakeLocation.app"
cp -R FakeLocation.app "$TARGET/"
SUP="$HOME/Library/Application Support/FakeLocation"
mkdir -p "$SUP"
rm -rf "$SUP/extension" && cp -R extension "$SUP/extension"
"$TARGET/FakeLocation.app/Contents/MacOS/FakeLocation" register >/dev/null 2>&1
echo "Done: $TARGET/FakeLocation.app"
echo "Browser extension folder: $SUP/extension  (chrome://extensions › Developer mode › Load unpacked)"
open "$TARGET/FakeLocation.app"
'''

MAC_README = '''FakeLocation برای مک
=====================
نصب: فایل zip را باز کنید، روی install-mac.command راست‌کلیک › Open (بار اول) — برنامه در Applications نصب و باز می‌شود.
اگر مک گفت «damaged» یا «unidentified developer»: در Terminal:
    xattr -cr ~/Downloads/FakeLocation-macOS-*/ && open ~/Downloads/FakeLocation-macOS-*/install-mac.command

مهم: اپل اجازه نمی‌دهد لوکیشن کل سیستم (Core Location) بدون خاموش کردن SIP عوض شود.
در مک این برنامه: افزونه مرورگر (Chrome/Edge/Brave → لوکیشن دقیق کتابخانه)، هماهنگی با IP/VPN،
منطقه زمانی سیستم (با رمز ادمین)، سه ساعت و نوار ساعت شناور.
«Set time zone automatically» را در System Settings › General › Date & Time خاموش کنید.
'''

INFO_PLIST = '''<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleName</key><string>FakeLocation</string>
  <key>CFBundleDisplayName</key><string>FakeLocation</string>
  <key>CFBundleIdentifier</key><string>top.lovedones.fakelocation</string>
  <key>CFBundleVersion</key><string>%s</string>
  <key>CFBundleShortVersionString</key><string>%s</string>
  <key>CFBundleExecutable</key><string>FakeLocation</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>LSMinimumSystemVersion</key><string>11.0</string>
  <key>NSHighResolutionCapable</key><true/>
</dict></plist>
''' % (VERSION, VERSION)

now = time.time()

def tar_add_bytes(tf, name, data, mode):
    ti = tarfile.TarInfo(name); ti.size = len(data); ti.mode = mode; ti.mtime = now
    tf.addfile(ti, io.BytesIO(data))

def zip_add_bytes(zf, name, data, mode):
    zi = zipfile.ZipInfo(name, time.localtime(now)[:6])
    zi.create_system = 3  # unix, so the mode bits are honoured
    zi.external_attr = (0o100000 | mode) << 16
    zi.compress_type = zipfile.ZIP_DEFLATED
    zf.writestr(zi, data)

def ext_files():
    for dp, _, fs in os.walk(EXT):
        for f in fs:
            full = os.path.join(dp, f)
            yield os.path.relpath(full, EXT).replace("\\", "/"), open(full, "rb").read()

# ---- Linux ----
lin = os.path.join(OUT, "FakeLocation-linux-x64.tar.gz")
with tarfile.open(lin, "w:gz") as tf:
    base = "FakeLocation-linux-x64/"
    tar_add_bytes(tf, base + "FakeLocation", open(os.path.join(BUILD, "linux-x64", "FakeLocation"), "rb").read(), 0o755)
    tar_add_bytes(tf, base + "install.sh", LINUX_INSTALL.encode(), 0o755)
    tar_add_bytes(tf, base + "uninstall.sh", LINUX_UNINSTALL.encode(), 0o755)
    tar_add_bytes(tf, base + "README.txt", LINUX_README.encode(), 0o644)
    for rel, data in ext_files():
        tar_add_bytes(tf, base + "extension/" + rel, data, 0o644)
print("built", lin, os.path.getsize(lin))

# ---- macOS ----
for rid, label in (("osx-arm64", "AppleSilicon"), ("osx-x64", "Intel")):
    path = os.path.join(OUT, f"FakeLocation-macOS-{label}.zip")
    with zipfile.ZipFile(path, "w") as zf:
        base = f"FakeLocation-macOS-{label}/"
        app = base + "FakeLocation.app/Contents/"
        zip_add_bytes(zf, app + "Info.plist", INFO_PLIST.encode(), 0o644)
        for f in os.listdir(os.path.join(BUILD, rid)):
            if f.endswith(".pdb"): continue
            data = open(os.path.join(BUILD, rid, f), "rb").read()
            zip_add_bytes(zf, app + "MacOS/" + f, data, 0o755)
        zip_add_bytes(zf, base + "install-mac.command", MAC_INSTALL.encode(), 0o755)
        zip_add_bytes(zf, base + "README.txt", MAC_README.encode(), 0o644)
        for rel, data in ext_files():
            zip_add_bytes(zf, base + "extension/" + rel, data, 0o644)
    print("built", path, os.path.getsize(path))
