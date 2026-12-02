import { DEFAULT, pullFromWindows } from './shared.js';

chrome.runtime.onInstalled.addListener(async () => {
  const s = await chrome.storage.local.get(Object.keys(DEFAULT));
  const missing = Object.fromEntries(Object.entries(DEFAULT).filter(([k]) => s[k] === undefined));
  if (Object.keys(missing).length) await chrome.storage.local.set(missing);
  chrome.alarms.create('sync', { periodInMinutes: 1 });
  pullFromWindows();
});

chrome.runtime.onStartup.addListener(() => {
  chrome.alarms.create('sync', { periodInMinutes: 1 });
  pullFromWindows();
});

// Keep up with changes made in the Windows app.
chrome.alarms.onAlarm.addListener((a) => { if (a.name === 'sync') pullFromWindows(); });
