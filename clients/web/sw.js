// Service worker de Chibi Cast. Solo toca los ficheros de la propia aplicación (nunca la API, ni la música ni el
// vídeo): los pide siempre a la red —así una versión nueva llega en cuanto se recarga— y guarda la última copia
// para poder abrir la aplicación sin conexión.
const CACHE = 'chibicast-shell';
const SHELL = ['/', '/index.html', '/app.js', '/style.css', '/mascota.png', '/favicon.png', '/icon-512.png', '/manifest.webmanifest', '/offline.js', '/icons.js', '/nowplaying.js', '/ios/touch-icon-180.png'];

self.addEventListener('install', (event) => {
  event.waitUntil(caches.open(CACHE)
    .then((cache) => cache.addAll(SHELL.map((u) => new Request(u, { cache: 'reload' }))))
    .catch(() => {})
    .then(() => self.skipWaiting()));
});

self.addEventListener('activate', (event) => event.waitUntil(self.clients.claim()));

self.addEventListener('fetch', (event) => {
  const req = event.request;
  const url = new URL(req.url);
  if (req.method !== 'GET' || url.origin !== self.location.origin || !SHELL.includes(url.pathname)) return;
  event.respondWith(fetch(req).then((res) => {
    if (res.ok) { const copy = res.clone(); caches.open(CACHE).then((c) => c.put(req, copy)); }
    return res;
  }).catch(() => caches.match(req, { ignoreSearch: true }).then((hit) => hit ?? caches.match('/index.html'))));
});
