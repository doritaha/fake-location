# FakeLocation — تغییر لوکیشن ویندوز، لینوکس و مک

لوکیشنی که سیستم‌عامل و مرورگر به برنامه‌ها و سایت‌ها می‌دهند را روی هر نقطه‌ای که بخواهید می‌گذارد
(مثلاً کتابخانه مرجع تورنتو)، آن را با IP فعلی (سرور VPN) هماهنگ نگه می‌دارد و ساعت سیستم را هم با منطقه زمانی
همان لوکیشن تنظیم می‌کند؛ به‌علاوه سه ساعت (لوکیشن جعلی + دو شهر دلخواه) روی نوار ابزار.

*Sets the location that Windows / Linux / browsers report to apps and websites, keeps it matched to your current
public IP (VPN exit), syncs the system time zone, and shows three city clocks on the taskbar.*

![Windows](docs/screenshot-windows.png)

| ساعت روی نوار ابزار ویندوز | ویجت شناور |
|---|---|
| ![taskbar](docs/screenshot-taskbar.png) | ![widget](docs/screenshot-widget.png) |

## دانلود

فایل‌های آماده: **https://github.com/doritaha/fake-location/releases/latest**
(سورس: [GitHub](https://github.com/doritaha/fake-location) · [GitLab](https://gitlab.telirco.com/tahadorri/fake-location))

| سیستم | فایل | نصب |
|---|---|---|
| ویندوز ۱۰ (2004+) / ۱۱، x64 | `FakeLocation-Setup-1.2.3.exe` | دوبار کلیک. بدون ادمین، .NET لازم نیست. حذف از Settings › Apps |
| لینوکس x64 | `FakeLocation-linux-x64.tar.gz` | `tar xzf FakeLocation-linux-x64.tar.gz && cd FakeLocation-linux-x64 && ./install.sh` |
| مک Apple Silicon (M1…M4) | `FakeLocation-macOS-AppleSilicon.zip` | باز کردن zip ← راست‌کلیک روی `install-mac.command` ← Open |
| مک Intel | `FakeLocation-macOS-Intel.zip` | همان |

افزونه مرورگر (Chrome / Edge / Brave) داخل هر بسته در پوشه `extension` است:
`chrome://extensions` یا `edge://extensions` ← Developer mode ← **Load unpacked** ← پوشه `extension`.

## چه کاری می‌کند

| کجا | روش | ویندوز | لینوکس | مک |
|---|---|---|---|---|
| برنامه‌های سیستم (Maps، Weather، …) | ویندوز: «Default location» (`Geolocator.DefaultGeoposition`)، لینوکس: GeoClue static source | ✅ | ✅ (GeoClue ۲.۶+) | ❌ اپل اجازه نمی‌دهد |
| همه اینترنت‌ها (وای‌فای، سیم‌کارت، کابل) | خاموش کردن مکان‌یابی واقعی (Wi-Fi/دکل/IP) و GPS تا فقط لوکیشن جعلی بماند | ✅ (یک بار اجازه ادمین) | ✅ | — |
| Firefox (و LibreWolf/Waterfox) | `user.js` در همه پروفایل‌ها: `geo.provider.network.url` = data: با مختصات جعلی، منابع سیستم خاموش (بعد از تغییر، Firefox را ببندید و باز کنید) | ✅ | ✅ | ✅ |
| مرورگرها (Chrome، Edge، Brave) و سایت‌ها مثل gemini.google.com | افزونه `extension` که `navigator.geolocation` را عوض می‌کند و با برنامه هماهنگ می‌شود | ✅ | ✅ | ✅ |
| هماهنگی با VPN | IP فعلی ← شهر ← نزدیک‌ترین مکان معروف (حداکثر ۱۲۰ کیلومتر) | ✅ | ✅ | ✅ |
| ساعت سیستم | منطقه زمانی با لوکیشن جعلی عوض می‌شود | ✅ `tzutil` | ✅ `timedatectl` | ✅ (رمز ادمین) |
| سه ساعت | لوکیشن جعلی + دو شهر دلخواه | ✅ روی نوار ابزار، ویجت شناور، Additional clocks ویندوز | ✅ نوار شناور | ✅ نوار شناور |

### ویندوز
- **Default location**: ویندوز این لوکیشن را به همه برنامه‌ها می‌دهد وقتی منبع بهتری ندارد. تنظیمش ادمین نمی‌خواهد.
- **قفل «همه اینترنت‌ها»**: گزینه «همیشه لوکیشن جعلی…» (یا `FakeLocation lock on`) با یک بار UAC:
  سیاست `DisableWindowsLocationProvider=1` در `HKLM\SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors`،
  غیرفعال کردن سنسورهای GNSS/GPS (فهرستشان در `%ProgramData%\FakeLocation\disabled-sensors.txt`) و ری‌استارت `lfsvc`.
  با برداشتن تیک (`lock off`) همه برمی‌گردد. تست شده: با قفل روشن، برنامه‌ها لوکیشن جعلی را با منبع `Default` می‌گیرند.
- **ساعت روی نوار ابزار**: وقتی برنامه کوچک یا بسته شود، سه ساعت کنار ساعت ویندوز روی نوار ابزار می‌نشیند
  (ویندوز ۱۱ deskband ندارد؛ یک پنجره بی‌قاب همیشه‌رو روی نوار است). روی نوار به چپ/راست کشیده می‌شود،
  دوبار کلیک = باز کردن برنامه. رنگ با تم روشن/تیره نوار عوض می‌شود.
- **ویجت شناور**: کارت سه ساعت روی دسکتاپ، هر جا بکشید جایش ذخیره می‌شود.
- با بستن پنجره، برنامه کنار ساعت ویندوز می‌ماند؛ خروج: راست‌کلیک روی آیکن ← خروج.

### لینوکس
- «روشن کردن لوکیشن کل سیستم» با یک بار رمز (pkexec): `/etc/geoclue/conf.d/90-fakelocation.conf` (static source روشن؛ wifi/3g/modem خاموش)
  و `/etc/geolocation` که مالکش کاربر می‌شود تا تغییرهای بعدی رمز نخواهند. GNOME Maps/Weather، Firefox، KDE و هر برنامه GeoClue.
- منطقه زمانی با `timedatectl`. پیش‌نیاز معمولاً نصب است: libicu، fontconfig، X11/XWayland. برای فارسی: فونت Vazirmatn یا Noto Sans Arabic.

### مک
- Core Location بدون خاموش کردن SIP قابل تغییر نیست؛ برای همین در مک: افزونه مرورگر، هماهنگی با VPN، منطقه زمانی و ساعت‌ها.
- «Set time zone automatically» را در System Settings › General › Date & Time خاموش کنید.
- برنامه امضای Developer ID ندارد؛ `install-mac.command` امضای ad-hoc می‌زند. اگر مک گفت damaged: `xattr -cr <پوشه>`.

### Gemini دسکتاپ
برنامه دسکتاپ Gemini لوکیشن دستگاه را نمی‌خواهد و موقعیت را از IP (و حساب گوگل) می‌گیرد؛ با VPN همان شهر را می‌بیند.
برای لوکیشن دقیق، gemini.google.com را در مرورگری که افزونه دارد باز کنید. (Gemini عمداً با سوییچ‌های دیباگ اجرا نمی‌شود و این قفل دور زده نشده.)

## خط فرمان
```
FakeLocation set 43.67193 -79.38689
FakeLocation set "https://www.google.com/maps/@43.67193,-79.38689,17z"
FakeLocation auto              # یک بار با IP فعلی
FakeLocation get | clear
FakeLocation lock on|off|status   # فقط ویندوز
FakeLocation register | unregister   # اتصال به افزونه مرورگر
```
روی لینوکس بعد از نصب: `fakelocation …`

## ساختار پروژه
```
FakeLocation/        نسخه ویندوز (WPF، .NET 8)
  LocationCore.cs    Default location ویندوز، پارس مختصات/لینک نقشه، مکان‌ها
  IpMatch.cs         IP → شهر → نزدیک‌ترین مکان معروف (مشترک)
  TimeSync.cs        منطقه زمانی و ساعت‌ها (مشترک، ویندوز/لینوکس/مک)
  NativeHost.cs      native messaging برای افزونه (مشترک)
  SourceLock.cs      قفل همه اینترنت‌ها
  TaskbarClock.cs    ساعت روی نوار ابزار
  ClockWidget.*      ویجت شناور
FakeLocation.Cross/  نسخه لینوکس و مک (Avalonia)
extension/           افزونه MV3 برای Chrome/Edge/Brave (شناسه ثابت khgemblgebcbophnlobnjpaiefgkbcik)
installer/           FakeLocation.iss (Inno Setup) و package_unix.py
docs/                تصاویر
```

## ساخت از سورس
پیش‌نیاز: .NET 8 SDK؛ برای نصب‌کننده ویندوز Inno Setup 6؛ Python 3 برای بسته‌های لینوکس/مک.
```
# ویندوز
cd FakeLocation
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o ..\dist-sc
ISCC ..\installer\FakeLocation.iss

# لینوکس و مک
cd ..\FakeLocation.Cross
dotnet publish -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o ..\build\linux-x64
dotnet publish -c Release -r osx-arm64 … -o ..\build\osx-arm64
dotnet publish -c Release -r osx-x64   … -o ..\build\osx-x64
python ..\installer\package_unix.py      # → release/
```

## فایل‌ها و تنظیمات
- ویندوز: `%APPDATA%\FakeLocation\places.json` و `settings.json`؛ `%LOCALAPPDATA%\FakeLocation\com.fakelocation.host.json`
- لینوکس: `~/.config/FakeLocation/`؛ مک: `~/Library/Application Support/FakeLocation/` (یا `~/.config/FakeLocation`)
- نکته شبکه: بعضی کلاینت‌های VPN سوکت‌های IPv6/dual-mode را می‌بندند (خطای 10013)، برای همین درخواست IP اول با IPv4 است.
- سرویس‌های IP: ipinfo.io، ipwho.is، ip-api.com (به‌ترتیب).

## وضعیت تست (نسخه 1.2.3)
- Firefox: تست شده (Firefox با user.js ساخته‌شده توسط برنامه، `navigator.geolocation` = 43.67193, -79.38689).
- ویندوز ۱۱: کامل (Default location، قفل، هماهنگی با IP، منطقه زمانی، ساعت نوار ابزار، ویجت، نصب‌کننده نصب/حذف بی‌صدا، افزونه روی Edge).
- لینوکس و مک: رابط کاربری، فارسی، ساعت‌ها و هماهنگی IP روی ویندوز اجرا و تست شده؛ فرمت فایل‌ها (ELF / Mach-O) و مجوز اجرا بررسی شده؛
  **روی دستگاه لینوکس/مک واقعی هنوز اجرا نشده** (GeoClue و تغییر منطقه زمانی آنجا تست نشده).
