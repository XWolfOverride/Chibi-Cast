// Pantalla «Reproduciendo» (pensada para ponerla a pantalla completa en tableta o televisión): carátula cuadrada del 80 % del
// alto o del ancho (lo que llegue antes), datos de la canción, controles, barra de progreso y volumen. Es una capa sobre la
// aplicación, no una ruta: la música no se interrumpe al abrirla ni al cerrarla. El que la usa le pasa el estado de la cola.
import { icon } from './icons.js';

const VOLUME_KEY = 'chibicast.volume';
const fmt = (s) => {
  if (!Number.isFinite(s) || s < 0) return '0:00';
  s = Math.floor(s);
  return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;
};
const pct = (v) => `${Math.max(0, Math.min(100, v))}%`;

/**
 * @param o.audio elemento de audio; o.h creador de elementos; o.t textos; o.current() pista actual;
 *   o.prev/o.next/o.toggleShuffle/o.cycleRepeat acciones; o.shuffled()/o.repeat() estado; o.stars(pista) valoración.
 */
export function createNowPlaying(o) {
  const { audio, h, t } = o;
  let isOpen = false, seeking = false, wake = null, pushed = false;

  // iOS no deja cambiar el volumen del audio desde la página (lo lleva el sistema): ahí no se muestra el control.
  const volumeOk = (() => {
    const before = audio.volume;
    try { audio.volume = 0.5; const ok = audio.volume === 0.5; audio.volume = before; return ok; } catch { return false; }
  })();
  if (volumeOk) {
    const saved = localStorage.getItem(VOLUME_KEY);
    if (saved !== null && Number.isFinite(Number(saved)) && Number(saved) >= 0 && Number(saved) <= 1) audio.volume = Number(saved);
  }
  const canFullscreen = !!(document.fullscreenEnabled || document.webkitFullscreenEnabled);

  const btn = (cls, label, ic, onclick) =>
    h('button', { type: 'button', class: `np-btn ${cls}`, title: label, 'aria-label': label, onclick }, ic);
  const range = (cls, label, max, input, change) => {
    const r = h('input', { type: 'range', class: `np-range ${cls}`, min: 0, max, step: 1, value: 0, 'aria-label': label });
    r.addEventListener('input', input);
    if (change) r.addEventListener('change', change);
    return r;
  };

  // ---- Piezas ----
  const bg = h('div', { class: 'np-bg', 'aria-hidden': 'true' });
  const art = h('img', { class: 'np-art', alt: '', draggable: 'false' });
  const title = h('h2', { class: 'np-title' });
  const artist = h('p', { class: 'np-artist' });
  const album = h('p', { class: 'np-album' });
  const rating = h('div', { class: 'np-rating' });
  const cur = h('span', { class: 'np-time' }, '0:00');
  const dur = h('span', { class: 'np-time' }, '0:00');
  const seek = range('seek', t('seek'), 1000,
    () => { seeking = true; const d = audio.duration; if (d) { cur.textContent = fmt(d * seek.value / 1000); seek.style.setProperty('--p', pct(seek.value / 10)); } },
    () => { const d = audio.duration; if (d) audio.currentTime = d * seek.value / 1000; seeking = false; });

  const shuffle = btn('side', t('shuffle'), icon('shuffle'), () => { o.toggleShuffle(); paint(); });
  const prev = btn('skip', t('prev'), icon('prev'), () => o.prev());
  const play = btn('main', t('play'), icon('play'), () => { if (audio.paused) audio.play().catch(() => {}); else audio.pause(); });
  const next = btn('skip', t('next'), icon('next'), () => o.next());
  const repeat = btn('side', t('repeat'), icon('repeat'), () => { o.cycleRepeat(); paint(); });

  const mute = btn('mute', t('mute'), icon('volume'), () => { audio.muted = !audio.muted; });
  const vol = range('vol', t('volume'), 100,
    () => { audio.muted = false; audio.volume = vol.value / 100; });
  const volume = volumeOk ? h('div', { class: 'np-volume' }, mute, vol) : null;

  const close = btn('top', t('close'), icon('down'), () => hide());
  const fullscreen = canFullscreen ? btn('top', t('fullscreen'), icon('fullscreen'), toggleFullscreen) : null;

  const root = h('div', { id: 'np', hidden: true, role: 'dialog', 'aria-modal': 'true', 'aria-label': t('nowPlaying') },
    bg,
    h('div', { class: 'np-top' }, close, fullscreen),
    art,
    h('div', { class: 'np-info' },
      h('div', { class: 'np-text' }, title, artist, album, rating),
      h('div', { class: 'np-progress' }, cur, seek, dur),
      h('div', { class: 'np-controls' }, shuffle, prev, play, next, repeat),
      volume));
  document.body.append(root);

  // ---- Estado ----
  function setCover(track) {
    const urls = track.albumId ? [`/api/track-covers/${track.id}`, `/api/covers/${track.albumId}`, 'mascota.png'] : ['mascota.png'];
    let i = 0;
    art.onerror = () => { if (++i < urls.length) art.src = urls[i]; };
    art.onload = () => { bg.style.backgroundImage = `url("${art.currentSrc || art.src}")`; };
    art.src = urls[0];
  }

  function update() {
    const track = o.current();
    if (!track) return;
    title.textContent = track.title || t('unknown');
    artist.textContent = track.artist ?? '';
    album.textContent = track.album ?? '';
    artist.hidden = !track.artist;
    album.hidden = !track.album;
    rating.replaceChildren(o.stars(track));
    setCover(track);
    seek.value = 0;
    seek.style.setProperty('--p', '0%');
    cur.textContent = '0:00';
    dur.textContent = '0:00';
    paint();
  }

  function paintProgress() {
    const d = audio.duration;
    dur.textContent = Number.isFinite(d) ? fmt(d) : '0:00';
    if (seeking) return;
    const p = d ? (audio.currentTime / d) * 1000 : 0;
    seek.value = p;
    seek.style.setProperty('--p', pct(p / 10));
    cur.textContent = fmt(audio.currentTime);
  }

  function paintVolume() {
    if (!volume) return;
    const v = audio.muted ? 0 : audio.volume;
    vol.value = Math.round(v * 100);
    vol.style.setProperty('--p', pct(v * 100));
    mute.replaceChildren(icon(v === 0 ? 'volumeMute' : v < 0.5 ? 'volumeLow' : 'volume'));
    mute.setAttribute('aria-label', t(audio.muted ? 'unmute' : 'mute'));
    mute.title = mute.getAttribute('aria-label');
    try { localStorage.setItem(VOLUME_KEY, String(audio.volume)); } catch { /* sin espacio */ }
  }

  function paint() {
    const playing = !audio.paused && !audio.ended;
    play.replaceChildren(icon(playing ? 'pause' : 'play'));
    play.setAttribute('aria-label', t(playing ? 'pause' : 'play'));
    play.title = play.getAttribute('aria-label');
    shuffle.classList.toggle('on', o.shuffled());
    shuffle.setAttribute('aria-pressed', String(o.shuffled()));
    const mode = o.repeat();
    repeat.replaceChildren(icon(mode === 'one' ? 'repeatOne' : 'repeat'));
    repeat.classList.toggle('on', mode !== 'off');
    repeat.setAttribute('aria-pressed', String(mode !== 'off'));
    const label = t(mode === 'one' ? 'repeatOne' : mode === 'all' ? 'repeatAll' : 'repeat');
    repeat.setAttribute('aria-label', label);
    repeat.title = label;
    paintProgress();
    paintVolume();
  }

  for (const ev of ['play', 'pause', 'ended', 'emptied']) audio.addEventListener(ev, () => { if (isOpen) paint(); });
  for (const ev of ['timeupdate', 'durationchange', 'loadedmetadata']) audio.addEventListener(ev, () => { if (isOpen) paintProgress(); });
  audio.addEventListener('volumechange', paintVolume);

  // ---- Abrir, cerrar, pantalla completa ----
  function toggleFullscreen() {
    const on = document.fullscreenElement || document.webkitFullscreenElement;
    const done = on ? (document.exitFullscreen ?? document.webkitExitFullscreen)?.call(document)
      : (root.requestFullscreen ?? root.webkitRequestFullscreen)?.call(root);
    done?.catch?.(() => {});
  }
  const paintFullscreen = () => {
    if (!fullscreen) return;
    const on = !!(document.fullscreenElement || document.webkitFullscreenElement);
    fullscreen.replaceChildren(icon(on ? 'fullscreenExit' : 'fullscreen'));
    const label = t(on ? 'exitFullscreen' : 'fullscreen');
    fullscreen.setAttribute('aria-label', label);
    fullscreen.title = label;
  };
  document.addEventListener('fullscreenchange', paintFullscreen);
  document.addEventListener('webkitfullscreenchange', paintFullscreen);

  // Que la pantalla no se apague mientras se mira (tableta, televisión).
  async function keepAwake() {
    try { wake = (await navigator.wakeLock?.request('screen')) ?? null; } catch { wake = null; }
  }
  document.addEventListener('visibilitychange', () => { if (isOpen && document.visibilityState === 'visible') keepAwake(); });

  function show() {
    if (isOpen || !o.current()) return;
    isOpen = true;
    root.hidden = false;
    document.body.classList.add('np-open');
    update();
    history.pushState({ np: 1 }, '');          // «atrás» (también el mando de la tele) cierra la pantalla
    pushed = true;
    keepAwake();
    play.focus({ preventScroll: true });
  }

  function hide(fromHistory = false) {
    if (!isOpen) return;
    isOpen = false;
    root.hidden = true;
    document.body.classList.remove('np-open');
    wake?.release?.().catch?.(() => {});
    wake = null;
    if (document.fullscreenElement || document.webkitFullscreenElement) (document.exitFullscreen ?? document.webkitExitFullscreen)?.call(document)?.catch?.(() => {});
    if (!fromHistory && pushed) history.back();
    pushed = false;
  }

  window.addEventListener('popstate', () => { if (isOpen) hide(true); });
  root.addEventListener('keydown', (e) => { if (e.key === 'Escape') { e.preventDefault(); hide(); } });

  paintFullscreen();
  paintVolume();
  return { open: show, close: hide, update: () => { if (isOpen) update(); }, paint: () => { if (isOpen) paint(); }, get isOpen() { return isOpen; }, volumeOk };
}
