// Caché de canciones sin conexión. Guarda canciones enteras en Cache Storage (con un presupuesto en MB) y, mientras
// suena la cola, descarga las siguientes para poder seguir sin cobertura. Se reproduce desde la caché con una URL de
// blob, así que no depende del service worker. El índice (qué hay, cuánto pesa, cuándo se usó) va en localStorage; la
// fuente de verdad de los bytes es Cache Storage y se reconcilia al arrancar.

const CACHE = 'chibicast-audio';
const SETTINGS_KEY = 'chibicast.offline.settings';
const INDEX_KEY = 'chibicast.offline.index';
const USER_KEY = 'chibicast.offline.user';
const MB = 1024 * 1024;

export const DEFAULTS = { enabled: true, budgetMB: 500, ahead: 30, wifiOnly: false };

const read = (key, fallback) => { try { return JSON.parse(localStorage.getItem(key)) ?? fallback; } catch { return fallback; } };
const streamUrl = (id) => `/api/stream/${id}`;
const supported = typeof caches !== 'undefined' && typeof localStorage !== 'undefined';

let settings = { ...DEFAULTS, ...read(SETTINGS_KEY, {}) };
const index = new Map(read(INDEX_KEY, []).map((e) => [e.id, e]));
const listeners = new Set();
let downloading = null;           // id de la pista que se está descargando
let plan = null, lastPlan = null, running = false;

const emit = () => listeners.forEach((fn) => { try { fn(); } catch { /* un oyente roto no frena a los demás */ } });
const saveIndex = () => { try { localStorage.setItem(INDEX_KEY, JSON.stringify([...index.values()])); } catch { /* sin espacio */ } };
const saveSettings = () => { try { localStorage.setItem(SETTINGS_KEY, JSON.stringify(settings)); } catch { /* idem */ } };
const usedBytes = () => [...index.values()].reduce((n, e) => n + e.size, 0);
const budgetBytes = () => settings.budgetMB * MB;

const clamp = (n, lo, hi) => Math.min(hi, Math.max(lo, Math.round(Number(n)) || lo));

/** ¿Se puede descargar ahora? Con conexión y, si se pidió, sin datos móviles (solo donde el navegador lo dice). */
function connectionOk() {
  if (typeof navigator !== 'undefined' && navigator.onLine === false) return false;
  return !(settings.wifiOnly && navigator.connection?.type === 'cellular');
}

async function removeEntry(id) {
  index.delete(id);
  try { await (await caches.open(CACHE)).delete(streamUrl(id)); } catch { /* ya no estaba */ }
}

/**
 * Deja sitio para <need> bytes quitando primero las canciones usadas hace más tiempo que no estén protegidas.
 * No borra nada si, aun así, no cabría.
 */
async function makeRoom(need, protectedIds) {
  const budget = budgetBytes();
  if (need > budget) return false;
  let used = usedBytes();
  if (used + need <= budget) return true;
  const victims = [...index.values()].filter((e) => !protectedIds.has(e.id)).sort((a, b) => a.used - b.used);
  if (used + need - victims.reduce((n, v) => n + v.size, 0) > budget) return false;
  for (const v of victims) {
    if (used + need <= budget) break;
    await removeEntry(v.id);
    used -= v.size;
  }
  saveIndex();
  emit();
  return used + need <= budget;
}

/** Descarga una pista entera. Devuelve 'ok', 'full' (no cabe) o 'error'. */
async function download(track, protectedIds) {
  downloading = track.id;
  emit();
  try {
    let resp;
    try { resp = await fetch(streamUrl(track.id), { credentials: 'same-origin' }); } catch { return 'error'; }
    if (!resp.ok) return 'error';
    const declared = Number(resp.headers.get('content-length')) || 0;
    if (declared && !(await makeRoom(declared, protectedIds))) { resp.body?.cancel().catch(() => {}); return 'full'; }
    let blob;
    try { blob = await resp.blob(); } catch { return 'error'; }
    if (!declared && !(await makeRoom(blob.size, protectedIds))) return 'full';
    const cache = await caches.open(CACHE);
    await cache.put(streamUrl(track.id), new Response(blob));
    index.set(track.id, { id: track.id, title: track.title, artist: track.artist ?? '', album: track.album ?? '',
      albumId: track.albumId ?? null, size: blob.size, used: Date.now() });
    saveIndex();
    return 'ok';
  } catch { return 'error'; }
  finally { downloading = null; emit(); }
}

async function run() {
  running = true;
  try {
    while (plan) {
      const p = plan;
      plan = null;
      const protectedIds = new Set(p.protect);
      for (const track of p.tracks) {
        if (plan) break;                                  // la cola cambió: se empieza de nuevo con la nueva
        if (!settings.enabled || !connectionOk()) break;
        if (index.has(track.id)) { index.get(track.id).used = Date.now(); continue; }
        if ((await download(track, protectedIds)) !== 'ok') break;   // no cabe o falla: las siguientes tampoco
      }
      saveIndex();
    }
  } finally { running = false; }
}

if (typeof window !== 'undefined') {
  window.addEventListener('online', () => { if (lastPlan && settings.enabled) { plan = lastPlan; if (!running) run(); } });
}

export const offline = {
  supported,

  get settings() { return { ...settings }; },
  usedBytes, budgetBytes,
  has: (id) => index.has(id),
  entries: () => [...index.values()].sort((a, b) => a.artist.localeCompare(b.artist) || a.title.localeCompare(b.title)),
  status: () => ({ downloading, title: downloading ? (lastPlan?.tracks.find((x) => x.id === downloading)?.title ?? '') : '' }),

  onChange(fn) { listeners.add(fn); return () => listeners.delete(fn); },

  /** Cambia ajustes (activar, presupuesto en MB, cuántas siguientes, solo Wi-Fi) y aplica el nuevo presupuesto. */
  async configure(change) {
    if ('enabled' in change) settings.enabled = !!change.enabled;
    if ('budgetMB' in change) settings.budgetMB = clamp(change.budgetMB, 50, 50000);
    if ('ahead' in change) settings.ahead = clamp(change.ahead, 1, 200);
    if ('wifiOnly' in change) settings.wifiOnly = !!change.wifiOnly;
    saveSettings();
    emit();
    if (settings.enabled) navigator.storage?.persist?.().catch(() => {});     // que el navegador no la borre por su cuenta
    // Presupuesto menor: se libera lo menos usado.
    while (usedBytes() > budgetBytes() && index.size) {
      const oldest = [...index.values()].sort((a, b) => a.used - b.used)[0];
      await removeEntry(oldest.id);
    }
    saveIndex();
    emit();
    if (settings.enabled && lastPlan) { plan = lastPlan; if (!running) run(); }
  },

  /** La cola y la posición actual: descarga las siguientes (hasta <ahead> y mientras quepan en el presupuesto). */
  prefetch(queue, position) {
    if (!supported) return;
    const tracks = queue.slice(position + 1, position + 1 + settings.ahead);
    const protect = [queue[position], ...tracks].filter(Boolean).map((x) => x.id);
    lastPlan = { tracks, protect };
    if (!settings.enabled) return;
    plan = lastPlan;
    if (!running) run();
  },

  /** URL de blob para reproducir la pista desde la caché, o <c>null</c> si ya no está. El llamador debe revocarla. */
  async urlFor(id) {
    if (!index.has(id)) return null;
    try {
      const hit = await (await caches.open(CACHE)).match(streamUrl(id));
      if (!hit) throw new Error('perdida');
      index.get(id).used = Date.now();
      return URL.createObjectURL(await hit.blob());
    } catch {
      index.delete(id);                                   // el navegador la había quitado
      saveIndex();
      emit();
      return null;
    }
  },

  async remove(id) { await removeEntry(id); saveIndex(); emit(); },

  async clear() {
    index.clear();
    saveIndex();
    try { await caches.delete(CACHE); } catch { /* nada */ }
    emit();
  },

  /** Si ahora entra otro usuario en este navegador, lo descargado por el anterior se borra. */
  async bindUser(userId) {
    const before = localStorage.getItem(USER_KEY);
    if (before !== null && before !== userId) await offline.clear();
    try { localStorage.setItem(USER_KEY, userId); } catch { /* nada */ }
  },

  /** Cuadra el índice con lo que de verdad hay en la caché (el navegador puede haberla vaciado). */
  async init() {
    if (!supported) return;
    try {
      const keys = new Set((await (await caches.open(CACHE)).keys()).map((r) => new URL(r.url).pathname));
      let changed = false;
      for (const e of [...index.values()]) if (!keys.has(streamUrl(e.id))) { index.delete(e.id); changed = true; }
      const cache = await caches.open(CACHE);
      for (const k of keys) if (!index.has(k.split('/').pop())) { await cache.delete(k); changed = true; }
      if (changed) { saveIndex(); emit(); }
    } catch { /* sin caché en este navegador */ }
  },

  /** Cuánto espacio queda en el dispositivo, si el navegador lo dice. */
  async estimate() {
    try { const e = await navigator.storage?.estimate?.(); return e?.quota ? { quota: e.quota, usage: e.usage ?? 0 } : null; } catch { return null; }
  },
};
