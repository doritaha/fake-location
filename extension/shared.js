export const HOST = 'com.fakelocation.host';

export const DEFAULT = { enabled: true, lat: 43.67193, lon: -79.38689, acc: 20, name: 'کتابخانه مرجع تورنتو', syncWindows: true };

export const PRESETS = [
  { name: 'کتابخانه مرجع تورنتو (Toronto Reference Library)', lat: 43.67193, lon: -79.38689 },
  { name: 'کتابخانه رابارتس، دانشگاه تورنتو', lat: 43.66449, lon: -79.39953 },
  { name: 'کتابخانه کتاب‌های نایاب فیشر، تورنتو', lat: 43.66462, lon: -79.39894 },
  { name: 'برج سی‌ان، تورنتو', lat: 43.64257, lon: -79.38706 },
  { name: 'کتابخانه پارلمان کانادا، اتاوا', lat: 45.42533, lon: -75.70047 },
  { name: 'کتابخانه عمومی نیویورک', lat: 40.75318, lon: -73.98225 },
  { name: 'کتابخانه بریتانیا، لندن', lat: 51.5299, lon: -0.1272 },
  { name: 'میدان آزادی، تهران', lat: 35.6997, lon: 51.3378 },
];

/** Talk to FakeLocation.exe (native messaging). Resolves null if the host is not installed. */
export async function native(msg) {
  try {
    const r = await chrome.runtime.sendNativeMessage(HOST, msg);
    return r && !r.error ? r : null;
  } catch {
    return null;
  }
}

const near = (a, b) => Math.abs(a - b) < 1e-5;

/** Pull the Windows default location into the extension (if sync is on and it differs). */
export async function pullFromWindows() {
  const s = await chrome.storage.local.get(['syncWindows', 'lat', 'lon']);
  if (s.syncWindows === false) return null;
  const r = await native({ cmd: 'get' });
  if (!r || typeof r.lat !== 'number') return r;
  if (!near(r.lat, s.lat) || !near(r.lon, s.lon)) {
    const all = [...PRESETS, ...((await chrome.storage.local.get('saved')).saved || [])];
    const match = all.find((p) => near(p.lat, r.lat) && near(p.lon, r.lon));
    await chrome.storage.local.set({ lat: r.lat, lon: r.lon, name: match?.name || 'از ویندوز' });
  }
  return r;
}

export function normalizeDigits(s) {
  return s
    .replace(/[۰-۹]/g, (d) => String(d.charCodeAt(0) - 0x06f0))
    .replace(/[٠-٩]/g, (d) => String(d.charCodeAt(0) - 0x0660))
    .replace(/٫/g, '.')
    .replace(/−/g, '-');
}

const PATTERNS = [
  /!3d(-?\d+(?:\.\d+)?)!4d(-?\d+(?:\.\d+)?)/,
  /@(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?)/,
  /[?&](?:q|ll|query|center|mlat)=(-?\d+(?:\.\d+)?)(?:,|%2C|&mlon=)(-?\d+(?:\.\d+)?)/i,
  /#map=\d+\/(-?\d+(?:\.\d+)?)\/(-?\d+(?:\.\d+)?)/,
  /(-?\d+(?:\.\d+)?)\s*[,،;\s]\s*(-?\d+(?:\.\d+)?)/,
];

/** "43.67, -79.38", a Google Maps or OSM link, Persian digits too. */
export function parseCoords(text) {
  if (!text || !text.trim()) return null;
  let t = normalizeDigits(text.trim());
  try { t = decodeURIComponent(t); } catch { /* keep as is */ }
  for (const re of PATTERNS) {
    const m = t.match(re);
    if (!m) continue;
    const lat = parseFloat(m[1]), lon = parseFloat(m[2]);
    if (lat >= -90 && lat <= 90 && lon >= -180 && lon <= 180) return { lat, lon };
  }
  return null;
}

export const fmt = (v) => String(Math.round(v * 1e6) / 1e6);
