// Isolated-world content script: hands the stored location to inject.js (page world).
const KEYS = ['enabled', 'lat', 'lon', 'acc'];

async function send() {
  const c = await chrome.storage.local.get(KEYS);
  const cfg = {
    enabled: c.enabled !== false && typeof c.lat === 'number' && typeof c.lon === 'number',
    lat: c.lat, lon: c.lon, acc: c.acc || 20,
  };
  window.dispatchEvent(new CustomEvent('fakeloc:cfg', { detail: JSON.stringify(cfg) }));
}

window.addEventListener('fakeloc:ready', send);
send();
chrome.storage.onChanged.addListener((changes, area) => {
  if (area === 'local' && KEYS.some((k) => k in changes)) send();
});
