// Runs in the page's own JS world at document_start: replaces navigator.geolocation
// so every site gets the configured location. Config arrives from bridge.js.
(() => {
  const geo = navigator.geolocation;
  if (!geo || geo.__fakeLocation) return;

  const orig = {
    get: geo.getCurrentPosition.bind(geo),
    watch: geo.watchPosition.bind(geo),
    clear: geo.clearWatch.bind(geo),
  };

  let cfg = null;              // {enabled, lat, lon, acc}
  const waiting = [];          // calls made before config arrived
  const watches = new Map();   // our id -> {success, error, options, origId}
  let nextId = 1;

  function makePosition(c) {
    const coords = Object.create(GeolocationCoordinates.prototype);
    const values = {
      latitude: c.lat, longitude: c.lon, accuracy: c.acc || 20,
      altitude: null, altitudeAccuracy: null, heading: null, speed: null,
    };
    for (const [k, v] of Object.entries(values)) Object.defineProperty(coords, k, { value: v, enumerable: true });
    Object.defineProperty(coords, 'toJSON', { value: () => ({ ...values }) });

    const pos = Object.create(GeolocationPosition.prototype);
    const timestamp = Date.now();
    Object.defineProperty(pos, 'coords', { value: coords, enumerable: true });
    Object.defineProperty(pos, 'timestamp', { value: timestamp, enumerable: true });
    Object.defineProperty(pos, 'toJSON', { value: () => ({ coords: { ...values }, timestamp }) });
    return pos;
  }

  const fire = (success) => {
    const p = makePosition(cfg);
    setTimeout(() => { try { success(p); } catch (e) { setTimeout(() => { throw e; }); } }, 0);
  };

  function startWatch(id) {
    const w = watches.get(id);
    if (!w) return;
    if (w.origId != null) { orig.clear(w.origId); w.origId = null; }
    if (cfg.enabled) fire(w.success);
    else w.origId = orig.watch(w.success, w.error, w.options);
  }

  function onConfig(next) {
    const first = cfg === null;
    cfg = next;
    if (first) waiting.splice(0).forEach((f) => f());
    else watches.forEach((_, id) => startWatch(id));   // location changed: re-report to watchers
  }

  window.addEventListener('fakeloc:cfg', (e) => {
    try { onConfig(JSON.parse(e.detail)); } catch { /* ignore malformed */ }
  });
  window.dispatchEvent(new CustomEvent('fakeloc:ready'));
  // If the bridge never answers (e.g. extension context gone), behave like the real API.
  setTimeout(() => { if (cfg === null) onConfig({ enabled: false }); }, 1500);

  const whenReady = (f) => (cfg === null ? waiting.push(f) : f());

  const api = {
    getCurrentPosition(success, error, options) {
      if (typeof success !== 'function') return orig.get(success, error, options); // let the real API throw
      whenReady(() => (cfg.enabled ? fire(success) : orig.get(success, error, options)));
    },
    watchPosition(success, error, options) {
      if (typeof success !== 'function') return orig.watch(success, error, options);
      const id = nextId++;
      watches.set(id, { success, error, options, origId: null });
      whenReady(() => startWatch(id));
      return id;
    },
    clearWatch(id) {
      const w = watches.get(id);
      if (!w) return orig.clear(id);
      if (w.origId != null) orig.clear(w.origId);
      watches.delete(id);
    },
  };

  for (const name of Object.keys(api)) {
    const f = api[name];
    Object.defineProperty(f, 'toString', { value: () => `function ${name}() { [native code] }` });
    Object.defineProperty(Geolocation.prototype, name, { value: f, writable: true, configurable: true });
  }
  Object.defineProperty(geo, '__fakeLocation', { value: true });

  // Sites often check the permission first; report "granted" while faking.
  if (navigator.permissions?.query) {
    const origQuery = navigator.permissions.query.bind(navigator.permissions);
    const query = function query(desc) {
      return origQuery(desc).then((status) => {
        if (desc?.name === 'geolocation' && cfg?.enabled) {
          Object.defineProperty(status, 'state', { get: () => 'granted', configurable: true });
        }
        return status;
      });
    };
    Object.defineProperty(query, 'toString', { value: () => 'function query() { [native code] }' });
    Object.defineProperty(Permissions.prototype, 'query', { value: query, writable: true, configurable: true });
  }
})();
