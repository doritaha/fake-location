import { DEFAULT, PRESETS, native, pullFromWindows, parseCoords, fmt } from './shared.js';

const $ = (id) => document.getElementById(id);
const near = (a, b) => Math.abs(a - b) < 1e-5;
let state = {};

async function load() {
  state = { ...DEFAULT, ...(await chrome.storage.local.get(null)) };
  render();
}

function render() {
  $('enabled').checked = state.enabled !== false;
  $('sync').checked = state.syncWindows !== false;
  $('current').innerHTML = '';
  const name = document.createElement('div');
  name.textContent = state.enabled === false ? 'خاموش — سایت‌ها لوکیشن واقعی را می‌گیرند' : state.name || 'دلخواه';
  const c = document.createElement('div');
  c.className = 'muted ltr';
  c.textContent = `${fmt(state.lat)}, ${fmt(state.lon)}`;
  $('current').append(name, c);

  const ul = $('places');
  ul.innerHTML = '';
  const saved = state.saved || [];
  for (const p of [...PRESETS, ...saved]) {
    const li = document.createElement('li');
    if (near(p.lat, state.lat) && near(p.lon, state.lon)) li.className = 'on';
    const n = document.createElement('span');
    n.className = 'n';
    n.textContent = p.name;
    li.append(n);
    if (saved.includes(p)) {
      const x = document.createElement('button');
      x.className = 'x';
      x.title = 'حذف';
      x.textContent = '✕';
      x.onclick = async (e) => {
        e.stopPropagation();
        await chrome.storage.local.set({ saved: saved.filter((s) => s !== p) });
        load();
      };
      li.append(x);
    }
    li.onclick = () => apply(p.lat, p.lon, p.name);
    ul.append(li);
  }
}

async function apply(lat, lon, name) {
  await chrome.storage.local.set({ lat, lon, name, enabled: true });
  if (state.syncWindows !== false) {
    const r = await native({ cmd: 'set', lat, lon });
    showWin(r ? 'لوکیشن ویندوز هم عوض شد.' : null);
  }
  load();
}

function showWin(okText) {
  const el = $('winState');
  if (okText) { el.textContent = okText; el.className = 'ok'; }
  else {
    el.textContent = 'برنامه FakeLocation پیدا نشد. یک بار FakeLocation.exe را باز کنید تا به مرورگر وصل شود، بعد مرورگر را ببندید و باز کنید.';
    el.className = 'bad';
  }
}

$('coords').addEventListener('input', () => {
  const p = parseCoords($('coords').value);
  $('err').textContent = '';
  $('parsed').textContent = p ? `lat ${fmt(p.lat)}   lon ${fmt(p.lon)}` : $('coords').value.trim() ? 'مختصات پیدا نشد' : '';
});

function manual() {
  const p = parseCoords($('coords').value);
  if (!p) $('err').textContent = 'مختصات معتبر وارد کنید، مثلاً 43.6719, -79.3869';
  return p;
}

$('apply').onclick = () => {
  const p = manual();
  if (p) apply(p.lat, p.lon, $('name').value.trim() || 'دلخواه');
};

$('save').onclick = async () => {
  const p = manual();
  if (!p) return;
  const name = $('name').value.trim() || `${fmt(p.lat)}, ${fmt(p.lon)}`;
  const saved = [...(state.saved || []), { name, lat: p.lat, lon: p.lon }];
  await chrome.storage.local.set({ saved });
  $('coords').value = $('name').value = $('parsed').textContent = '';
  load();
};

$('enabled').onchange = async () => { await chrome.storage.local.set({ enabled: $('enabled').checked }); load(); };

$('sync').onchange = async () => {
  await chrome.storage.local.set({ syncWindows: $('sync').checked });
  if ($('sync').checked) await checkWindows();
  else $('winState').textContent = '';
  load();
};

async function checkWindows() {
  if (state.syncWindows === false && !$('sync').checked) return;
  const r = await pullFromWindows();
  if (!r) return showWin(null);
  showWin(typeof r.lat === 'number'
    ? `وصل است — ویندوز: ${fmt(r.lat)}, ${fmt(r.lon)}`
    : 'وصل است — در ویندوز لوکیشن جعلی تنظیم نشده.');
}

await load();
await checkWindows();
load();
