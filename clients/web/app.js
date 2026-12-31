// Cliente web de Chibi Cast: JavaScript sin framework ni dependencias. Habla directamente con la API del servidor.
// Los textos de los datos se insertan siempre con textContent / createTextNode (nunca como HTML).

import { offline } from './offline.js';
import { icon } from './icons.js';
import { createNowPlaying } from './nowplaying.js';

const T = {
  es: { movies: 'Películas', shows: 'Series', music: 'Música', search: 'Buscar…', empty: 'Nada que mostrar.',
    login: 'Acceso', user: 'Usuario', password: 'Contraseña', wrongLocal: 'Usuario o contraseña incorrectos.',
    locked: 'Demasiados intentos. Espera unos minutos.', logout: 'Cerrar sesión', accounts: 'Cuentas', accountsHelp: 'Quién puede entrar en este servidor. Las contraseñas se guardan solo como resumen (hash).',
    newAccount: 'Nueva cuenta', accName: 'Nombre', accAdmin: 'Administrador', accCreate: 'Crear', accDelete: 'Eliminar', accMakeAdmin: 'Hacer administrador', accRemoveAdmin: 'Quitar administrador',
    accPassword: 'Cambiar contraseña', accMine: 'Mi contraseña', accCurrent: 'Contraseña actual', accNew: 'Contraseña nueva (mínimo 8 caracteres)', accSaved: 'Hecho.',
    accDeleteAsk: '¿Eliminar la cuenta de', accErr_name: 'El nombre admite letras, números y . _ @ - (hasta 32).', accErr_password: 'La contraseña debe tener entre 8 y 200 caracteres.',
    accErr_exists: 'Ya hay una cuenta con ese nombre.', accErr_lastAdmin: 'Tiene que quedar al menos un administrador.', accErr_self: 'No puedes eliminar la cuenta con la que has entrado.',
    accErr_current: 'La contraseña actual no es correcta.', key: 'Clave de acceso', enter: 'Entrar', wrong: 'Clave incorrecta.', error: 'Algo ha fallado.',
    variants: 'Variantes', variant: 'Versión', season: 'Temporada', album: 'Álbum', albums: 'Álbumes', tracks: 'pistas',
    episodes: 'episodios', unknown: '(sin título)', notfound: 'No encontrado.', scan: 'Reescanear', scanning: 'Escaneando…',
    results: 'Resultados', play: 'Reproducir', specials: 'Especiales', noAlbum: '(sin álbum)',
    quality: 'Calidad', original: 'Original (directo)', converting: 'Convirtiendo…', noHls: 'Este navegador no reproduce HLS.',
    hubSignIn: 'Entrar con ID', hubPending: 'Pendiente de alta en el hub de identidad: un administrador debe aprobarla.',
    episode: 'Episodio', special: 'Especial', min: 'min', originalTitle: 'Título original',
    track: 'pista', doubtful: 'Ficha dudosa', confirm: 'Es correcta',
    fix: 'Corregir ficha', close: 'Cerrar', tabSearch: 'Buscar en TMDB', tabManual: 'Escribirla a mano', go: 'Buscar',
    searching: 'Buscando…', noResults: 'Sin resultados. Prueba con otro nombre o escríbela a mano.', use: 'Usar esta',
    noSearch: 'La búsqueda no está disponible (falta la clave de TMDB).', fTitle: 'Título', fOriginal: 'Título original',
    fYear: 'Año', fRuntime: 'Duración (min)', fGenres: 'Géneros (separados por comas)', fOverview: 'Descripción',
    cover: 'Carátula', backdrop: 'Fondo', dropHere: 'Arrastra una imagen aquí, pégala o haz clic', removeImage: 'Quitar',
    save: 'Guardar', saved: 'Guardado.', auto: 'Volver a la detección automática',
    autoAsk: '¿Descartar esta ficha y volver a detectarla automáticamente?',
    badImage: 'Formato no admitido (JPEG, PNG o WebP).', bigImage: 'La imagen es demasiado grande (máximo 8 MB).',
    badFields: 'Revisa los campos: el título es obligatorio y el año y la duración, números.',
    artists: 'Artistas', playlists: 'Playlists', playAll: 'Reproducir toda la biblioteca', shuffleAll: 'Aleatorio',
    next: 'Siguiente', prev: 'Anterior', shuffle: 'Mezclar', rating: 'Valoración', addTo: 'Añadir a una playlist',
    added: 'Añadida a', plName: 'Nombre de la playlist', newPlaylist: 'Nueva playlist', newSmart: 'Nueva playlist inteligente',
    smart: 'inteligente', by: 'de', sharedWith: 'compartida con', sharedWithMe: 'Compartidas conmigo',
    noPlaylists: 'Aún no tienes playlists.', emptyPlaylist: 'Playlist vacía: añade pistas con ＋.',
    noMatches: 'Ninguna pista cumple las reglas.', rename: 'Renombrar', share: 'Compartir', delete: 'Eliminar',
    leave: 'Dejar de ver', deleteAsk: '¿Eliminar esta playlist?', leaveAsk: '¿Dejar de ver esta playlist compartida?',
    up: 'Subir', down: 'Bajar', remove: 'Quitar', noUsers: 'Aún no hay otros usuarios: aparecen aquí cuando entran por primera vez.',
    shareHelp: 'Podrán verla y reproducirla, pero no cambiarla.', matchPre: 'Pistas que cumplan', matchPost: 'de estas condiciones:',
    all: 'todas', any: 'alguna', addRule: 'Añadir condición', sortBy: 'Ordenar por', limit: 'Máximo de pistas', value: 'Valor',
    unrated: 'sin valorar', badRules: 'Las reglas no son válidas: revisa los valores.',
    f_title: 'Título', f_artist: 'Artista', f_album: 'Álbum', f_genre: 'Género', f_format: 'Formato', f_year: 'Año', f_rating: 'Valoración',
    o_contains: 'contiene', o_notcontains: 'no contiene', o_equals: 'es', o_notequals: 'no es', o_startswith: 'empieza por',
    s_artist: 'Artista', s_title: 'Título', s_album: 'Álbum', s_year: 'Año', s_rating: 'Valoración', s_random: 'Al azar',
    cast: 'Reparto', directors: 'Dirección', creators: 'Creada por', producers: 'Producción',
    updateAvail: 'Hay una versión nueva.', updateNow: 'Actualizar',
    libraries: 'Bibliotecas', open: 'abierta', private: 'privada', owner: 'Dueño', noOwner: '(sin dueño)', you: 'tú', manage: 'Gestionar',
    openToAll: 'Abierta a todos los usuarios',
    accessHelp: 'Los usuarios marcados podrán ver y reproducir esta biblioteca.',
    accessHelpAdmin: 'Si no está abierta a todos, la ven el dueño y los usuarios marcados (y tú, como administrador).',
    offline: 'Sin conexión', offlineNo: 'Este navegador no permite guardar canciones sin conexión.',
    offlineHelp: 'Guarda canciones en este dispositivo para oírlas sin cobertura. Mientras suena la cola se descargan las siguientes; cuando se llena el espacio se borran las que hace más tiempo que no oyes.',
    offlineOn: 'Guardar canciones en este dispositivo', offlineBudget: 'Espacio máximo (MB)',
    offlineAhead: 'Descargar por adelantado (canciones)', offlineWifi: 'Solo con Wi-Fi (si el navegador lo permite)',
    offlineUsed: 'Usado', offlineFree: 'libre en el dispositivo', offlineEmpty: 'Todavía no hay canciones guardadas.',
    offlineClear: 'Borrar todo', offlineRemove: 'Quitar', offlineDownloading: 'Descargando', offlinePlayAll: 'Reproducir todo',
    offlineMiss: 'Esa canción no está guardada y no hay conexión.', cachedTrack: 'Guardada en este dispositivo',
    offlineOffline: 'Sin conexión: solo se pueden reproducir las canciones guardadas.',
    watched: 'Visto', unwatched: 'Sin ver', unseenEpisodes: 'episodios sin ver', markWatched: 'Marcar como visto',
    markUnwatched: 'Marcar como no visto', markSeason: 'Marcar la temporada como vista', unmarkSeason: 'Marcar la temporada como no vista',
    markShow: 'Marcar toda la serie como vista', unmarkShow: 'Marcar toda la serie como no vista', noLibraries: 'Todavía no hay bibliotecas.',
    libMenu: 'Bibliotecas', importPlex: 'Importar de Plex', adminOnly: 'Solo los administradores pueden importar.',
    importHelp: 'Trae de un servidor Plex lo visto, las puntuaciones de la música y las playlists (también las inteligentes) a tu cuenta. Solo añade: no quita nada visto ni pisa tus notas. El token se usa solo durante la importación y no se guarda.',
    plexUrl: 'Dirección del servidor Plex', plexToken: 'Token de Plex (opcional si Plex permite esta red)', impWatched: 'Visto y no visto', impRatings: 'Puntuaciones de música',
    impPlaylists: 'Playlists y playlists inteligentes', impStart: 'Importar', impRunning: 'Importando…', impDone: 'Importación terminada',
    impBad: 'Revisa la dirección (http o https), el token y que haya algo marcado para importar.', impBusy: 'Ya hay una importación en marcha.',
    impMovies: 'Películas vistas', impEpisodes: 'Episodios vistos', impRatingsRes: 'Canciones puntuadas', impPlaylistsRes: 'Playlists',
    impNew: 'nuevas', impFound: 'encontradas aquí de', impSmart: 'inteligente', impFixed: 'fija', impEmpty: 'vacía, no se crea',
    impUnmatched: 'Sin encontrar en esta biblioteca', impNothing: 'Nada que mostrar.',
    impStepSections: 'Leyendo las secciones', impStepMovies: 'Leyendo películas', impStepEpisodes: 'Leyendo series',
    impStepTracks: 'Leyendo música', impStepPlaylists: 'Leyendo playlists', impStepMatching: 'Emparejando con tu biblioteca', impStepIds: 'Consultando identificadores (TMDB, TVDB, IMDb)',
    impErr_connect: 'No se pudo conectar con el servidor Plex.', impErr_unauthorized: 'Plex rechazó el token.',
    impErr_timeout: 'Plex tardó demasiado en responder.', impErr_format: 'La respuesta de Plex no tiene el formato esperado.',
    impErr_other: 'La importación ha fallado.',
    settings: 'Configuración', account: 'Cuenta', admin: 'Administrador', userRole: 'Usuario', userMenu: 'Menú de usuario',
    nowPlaying: 'Reproduciendo', openPlayer: 'Abrir el reproductor', minimize: 'Minimizar', stopPlayback: 'Cerrar la reproducción', pip: 'Ventana flotante',
    pipFail: 'Este navegador no puede sacar el vídeo en una ventana flotante', zoomClose: 'Cerrar la imagen', seek: 'Posición', pause: 'Pausa',
    repeat: 'Repetir', repeatAll: 'Repetir todo', repeatOne: 'Repetir una', mute: 'Silenciar', unmute: 'Activar sonido',
    volume: 'Volumen', fullscreen: 'Pantalla completa', exitFullscreen: 'Salir de pantalla completa' },
  en: { movies: 'Movies', shows: 'Shows', music: 'Music', search: 'Search…', empty: 'Nothing to show.',
    login: 'Sign in', user: 'User', password: 'Password', wrongLocal: 'Wrong user or password.',
    locked: 'Too many attempts. Wait a few minutes.', logout: 'Sign out', accounts: 'Accounts', accountsHelp: 'Who can sign in to this server. Passwords are stored only as a hash.',
    newAccount: 'New account', accName: 'Name', accAdmin: 'Administrator', accCreate: 'Create', accDelete: 'Delete', accMakeAdmin: 'Make administrator', accRemoveAdmin: 'Remove administrator',
    accPassword: 'Change password', accMine: 'My password', accCurrent: 'Current password', accNew: 'New password (at least 8 characters)', accSaved: 'Done.',
    accDeleteAsk: 'Delete the account of', accErr_name: 'The name allows letters, numbers and . _ @ - (up to 32).', accErr_password: 'The password must be 8 to 200 characters.',
    accErr_exists: 'An account with that name already exists.', accErr_lastAdmin: 'At least one administrator must remain.', accErr_self: 'You cannot delete the account you are signed in with.',
    accErr_current: 'The current password is not right.', key: 'Access key', enter: 'Enter', wrong: 'Wrong key.', error: 'Something went wrong.',
    variants: 'Variants', variant: 'Version', season: 'Season', album: 'Album', albums: 'Albums', tracks: 'tracks',
    episodes: 'episodes', unknown: '(untitled)', notfound: 'Not found.', scan: 'Rescan', scanning: 'Scanning…',
    results: 'Results', play: 'Play', specials: 'Specials', noAlbum: '(no album)',
    quality: 'Quality', original: 'Original (direct)', converting: 'Converting…', noHls: 'This browser cannot play HLS.',
    hubSignIn: 'Sign in with ID', hubPending: 'Waiting for the identity hub to approve this application.',
    episode: 'Episode', special: 'Special', min: 'min', originalTitle: 'Original title',
    track: 'track', doubtful: 'Doubtful match', confirm: 'It is correct',
    fix: 'Fix details', close: 'Close', tabSearch: 'Search TMDB', tabManual: 'Write it by hand', go: 'Search',
    searching: 'Searching…', noResults: 'No results. Try another name or write it by hand.', use: 'Use this',
    noSearch: 'Search is not available (no TMDB key).', fTitle: 'Title', fOriginal: 'Original title',
    fYear: 'Year', fRuntime: 'Runtime (min)', fGenres: 'Genres (comma separated)', fOverview: 'Overview',
    cover: 'Cover', backdrop: 'Backdrop', dropHere: 'Drop an image here, paste it or click', removeImage: 'Remove',
    save: 'Save', saved: 'Saved.', auto: 'Back to automatic detection',
    autoAsk: 'Discard this card and detect it automatically again?',
    badImage: 'Unsupported format (JPEG, PNG or WebP).', bigImage: 'The image is too large (8 MB maximum).',
    badFields: 'Check the fields: the title is required; year and runtime must be numbers.',
    artists: 'Artists', playlists: 'Playlists', playAll: 'Play the whole library', shuffleAll: 'Shuffle',
    next: 'Next', prev: 'Previous', shuffle: 'Shuffle', rating: 'Rating', addTo: 'Add to a playlist',
    added: 'Added to', plName: 'Playlist name', newPlaylist: 'New playlist', newSmart: 'New smart playlist',
    smart: 'smart', by: 'by', sharedWith: 'shared with', sharedWithMe: 'Shared with me',
    noPlaylists: 'You have no playlists yet.', emptyPlaylist: 'Empty playlist: add tracks with ＋.',
    noMatches: 'No track matches the rules.', rename: 'Rename', share: 'Share', delete: 'Delete',
    leave: 'Stop seeing', deleteAsk: 'Delete this playlist?', leaveAsk: 'Stop seeing this shared playlist?',
    up: 'Move up', down: 'Move down', remove: 'Remove', noUsers: 'There are no other users yet: they appear here after their first visit.',
    shareHelp: 'They can see and play it, but not change it.', matchPre: 'Tracks matching', matchPost: 'of these conditions:',
    all: 'all', any: 'any', addRule: 'Add condition', sortBy: 'Sort by', limit: 'Maximum tracks', value: 'Value',
    unrated: 'unrated', badRules: 'The rules are not valid: check the values.',
    f_title: 'Title', f_artist: 'Artist', f_album: 'Album', f_genre: 'Genre', f_format: 'Format', f_year: 'Year', f_rating: 'Rating',
    o_contains: 'contains', o_notcontains: 'does not contain', o_equals: 'is', o_notequals: 'is not', o_startswith: 'starts with',
    s_artist: 'Artist', s_title: 'Title', s_album: 'Album', s_year: 'Year', s_rating: 'Rating', s_random: 'Random',
    cast: 'Cast', directors: 'Directed by', creators: 'Created by', producers: 'Produced by',
    updateAvail: 'A new version is available.', updateNow: 'Update',
    libraries: 'Libraries', open: 'open', private: 'private', owner: 'Owner', noOwner: '(no owner)', you: 'you', manage: 'Manage',
    openToAll: 'Open to all users',
    accessHelp: 'The selected users will be able to see and play this library.',
    accessHelpAdmin: 'Unless it is open to everyone, only the owner and the selected users see it (and you, as administrator).',
    offline: 'Offline', offlineNo: 'This browser cannot store songs for offline use.',
    offlineHelp: 'Keep songs on this device to listen without coverage. While the queue plays, the next ones are downloaded; when the space is full, the ones you have not played for longest are removed.',
    offlineOn: 'Keep songs on this device', offlineBudget: 'Maximum space (MB)',
    offlineAhead: 'Download ahead (songs)', offlineWifi: 'Wi-Fi only (where the browser allows it)',
    offlineUsed: 'Used', offlineFree: 'free on the device', offlineEmpty: 'No songs stored yet.',
    offlineClear: 'Remove all', offlineRemove: 'Remove', offlineDownloading: 'Downloading', offlinePlayAll: 'Play all',
    offlineMiss: 'That song is not stored and there is no connection.', cachedTrack: 'Stored on this device',
    offlineOffline: 'Offline: only stored songs can be played.',
    watched: 'Watched', unwatched: 'Unwatched', unseenEpisodes: 'unwatched episodes', markWatched: 'Mark as watched',
    markUnwatched: 'Mark as unwatched', markSeason: 'Mark season as watched', unmarkSeason: 'Mark season as unwatched',
    markShow: 'Mark the whole show as watched', unmarkShow: 'Mark the whole show as unwatched', noLibraries: 'There are no libraries yet.',
    libMenu: 'Libraries', importPlex: 'Import from Plex', adminOnly: 'Only administrators can import.',
    importHelp: 'Brings watched state, music ratings and playlists (smart ones too) from a Plex server into your account. It only adds: nothing watched is removed and your ratings are never overwritten. The token is used only during the import and is not stored.',
    plexUrl: 'Plex server address', plexToken: 'Plex token (optional if Plex allows this network)', impWatched: 'Watched and unwatched', impRatings: 'Music ratings',
    impPlaylists: 'Playlists and smart playlists', impStart: 'Import', impRunning: 'Importing…', impDone: 'Import finished',
    impBad: 'Check the address (http or https), the token and that something is selected to import.', impBusy: 'An import is already running.',
    impMovies: 'Movies watched', impEpisodes: 'Episodes watched', impRatingsRes: 'Songs rated', impPlaylistsRes: 'Playlists',
    impNew: 'new', impFound: 'found here out of', impSmart: 'smart', impFixed: 'fixed', impEmpty: 'empty, not created',
    impUnmatched: 'Not found in this library', impNothing: 'Nothing to show.',
    impStepSections: 'Reading sections', impStepMovies: 'Reading movies', impStepEpisodes: 'Reading shows',
    impStepTracks: 'Reading music', impStepPlaylists: 'Reading playlists', impStepMatching: 'Matching with your library', impStepIds: 'Looking up identifiers (TMDB, TVDB, IMDb)',
    impErr_connect: 'Could not connect to the Plex server.', impErr_unauthorized: 'Plex rejected the token.',
    impErr_timeout: 'Plex took too long to answer.', impErr_format: 'Plex answered in an unexpected format.',
    impErr_other: 'The import failed.',
    settings: 'Settings', account: 'Account', admin: 'Administrator', userRole: 'User', userMenu: 'User menu',
    nowPlaying: 'Now playing', openPlayer: 'Open the player', minimize: 'Minimize', stopPlayback: 'Close playback', pip: 'Floating window',
    pipFail: 'This browser cannot float the video in a window', zoomClose: 'Close the image', seek: 'Position', pause: 'Pause',
    repeat: 'Repeat', repeatAll: 'Repeat all', repeatOne: 'Repeat one', mute: 'Mute', unmute: 'Unmute',
    volume: 'Volume', fullscreen: 'Full screen', exitFullscreen: 'Exit full screen' },
};
const lang = (navigator.language || 'es').toLowerCase().startsWith('es') ? 'es' : 'en';
const t = (k) => T[lang][k] ?? k;
document.documentElement.lang = lang;

const $ = (s) => document.querySelector(s);
const view = $('#view');

class AuthError extends Error {}

async function api(path, options) {
  const r = await fetch('/api' + path, { credentials: 'same-origin', ...options });
  if (r.status === 401) throw new AuthError();
  if (r.status === 404) return null;
  if (!r.ok) throw new Error(String(r.status));
  return r.status === 204 ? null : r.json();
}

/** Crea un elemento; los hijos de texto van como nodos de texto. */
function h(tag, props, ...children) {
  const e = document.createElement(tag);
  for (const [k, v] of Object.entries(props ?? {})) {
    if (v === false || v == null) continue;
    if (k === 'class') e.className = v;
    else if (k.startsWith('on')) e.addEventListener(k.slice(2), v);
    else e.setAttribute(k, v === true ? '' : String(v));
  }
  for (const c of children.flat(Infinity)) if (c != null && c !== false) e.append(c.nodeType ? c : document.createTextNode(String(c)));
  return e;
}

const size = (n) => n > 1e9 ? (n / 1e9).toFixed(1) + ' GB' : (n / 1e6).toFixed(0) + ' MB';
const title = (s) => s || t('unknown');
const withYear = (name, year) => year ? `${name} (${year})` : name;
const trackCount = (n) => `${n} ${n === 1 ? t('track') : t('tracks')}`;

// ---- Navegación ----

// Una entrada por biblioteca dada de alta (no por tipo): dos bibliotecas del mismo tipo siguen separadas. Si no caben en
// la fila, se agrupan en un desplegable.

const LIBS_KEY = 'chibicast.libs';
let navLibs = null;      // las bibliotecas que ve este usuario (/api/libraries); null = sin cargar
const lastLib = {};      // última biblioteca vista de cada tipo: las fichas (película, serie, álbum…) cuelgan de ella en la barra

async function loadLibs() {
  if (navLibs) return navLibs;
  try {
    navLibs = (await api('/libraries')) ?? [];
    try { localStorage.setItem(LIBS_KEY, JSON.stringify(navLibs)); } catch { /* nada */ }
  } catch (e) {
    if (e instanceof AuthError) throw e;
    try { return JSON.parse(localStorage.getItem(LIBS_KEY)) ?? []; } catch { return []; }   // sin conexión: las últimas conocidas
  }
  return navLibs;
}
const libOf = (id) => (navLibs ?? []).find((l) => l.id === id);
const libHref = (id) => '#/library/' + encodeURIComponent(id);
/** Biblioteca de ese tipo que resalta la barra en las vistas que no son de una biblioteca concreta. */
const navFor = (kind) => (libOf(lastLib[kind]) ?? (navLibs ?? []).find((l) => l.kind === kind))?.id ?? '';

function fitNav() {
  const header = $('#top'), nav = $('#nav');
  header.classList.remove('collapsed');
  if (nav.scrollWidth > nav.clientWidth + 1) header.classList.add('collapsed');
}

function renderNav(active) {
  const libs = navLibs ?? [];
  const more = h('button', { type: 'button', class: 'navmore', 'aria-haspopup': 'menu', 'aria-label': t('libMenu'),
    onclick: (e) => {
      e.stopPropagation();
      popup(more, (m, close) => {
        m.style.right = 'auto';
        for (const l of libs) m.append(h('a', { role: 'menuitem', href: libHref(l.id), class: l.id === active ? 'on' : '', onclick: close }, l.name));
      });
    } }, h('span', null, libs.find((l) => l.id === active)?.name ?? t('libMenu')), icon('down', 18));
  $('#nav').replaceChildren(...libs.map((l) => h('a', { href: libHref(l.id), class: l.id === active ? 'on' : '' }, l.name)), more);
  fitNav();
}
window.addEventListener('resize', fitNav);
new ResizeObserver(fitNav).observe($('#top'));

function show(...nodes) { view.replaceChildren(...nodes.flat(Infinity).filter((n) => n != null && n !== false)); window.scrollTo(0, 0); }

function empty() { return h('p', { class: 'muted' }, t('empty')); }

function cards(items, href, label, sub) {
  if (!items.length) return empty();
  return h('div', { class: 'grid' }, items.map((i) =>
    h('a', { class: 'card', href: href(i) }, h('b', null, label(i)), h('span', { class: 'muted' }, sub ? sub(i) : ''))));
}

/** Carátula de la ficha; sin ella, la mascota sobre un fondo liso. Los ids son hexadecimales: seguros en la URL. */
/** Al pulsar, la imagen se ve a tamaño completo con un zoom desde la miniatura. */
function zoomable(img) {
  img.classList.add('zoomable');
  img.addEventListener('click', () => zoomImage(img));
}

function zoomImage(thumb) {
  if (!thumb.naturalWidth || document.querySelector('.zoom')) return;
  const nw = thumb.naturalWidth, nh = thumb.naturalHeight;
  const k = Math.min(innerWidth * 0.94 / nw, innerHeight * 0.92 / nh);
  const w = nw * k, hh = nh * k, left = (innerWidth - w) / 2, top = (innerHeight - hh) / 2;
  const at = (r) => `translate(${r.left - left}px, ${r.top - top}px) scale(${r.width / w}, ${r.height / hh})`;
  const img = h('img', { class: 'zoom-img', src: thumb.currentSrc || thumb.src, alt: '', draggable: 'false' });
  Object.assign(img.style, { left: left + 'px', top: top + 'px', width: w + 'px', height: hh + 'px', transform: at(thumb.getBoundingClientRect()) });
  const box = h('div', { class: 'zoom', role: 'dialog', 'aria-modal': 'true', 'aria-label': t('zoomClose') }, img);
  document.body.append(box);
  thumb.style.visibility = 'hidden';
  requestAnimationFrame(() => requestAnimationFrame(() => { box.classList.add('on'); img.style.transform = 'none'; }));
  let closing = false;
  const onKey = (e) => { if (e.key === 'Escape') close(); };
  function close() {
    if (closing) return;
    closing = true;
    removeEventListener('keydown', onKey);
    removeEventListener('hashchange', close);
    box.classList.remove('on');
    if (thumb.isConnected) img.style.transform = at(thumb.getBoundingClientRect()); else img.style.opacity = '0';
    setTimeout(() => { box.remove(); thumb.style.visibility = ''; }, 300);
  }
  box.addEventListener('click', close);
  addEventListener('keydown', onKey);
  addEventListener('hashchange', close);
}

function poster(id, has, zoom = false) {
  const placeholder = () => h('div', { class: 'poster none' }, h('img', { src: 'mascota.png', alt: '', width: 72, height: 72 }));
  if (!has) return placeholder();
  const img = h('img', { class: 'poster', src: `/api/images/${id}/poster`, alt: '', loading: 'lazy' });
  img.addEventListener('error', () => img.replaceWith(placeholder()), { once: true });
  if (zoom) zoomable(img);
  return img;
}

/** Carátula de álbum (cuadrada), sacada de la carpeta o de las etiquetas; sin ella, la mascota. */
function cover(albumId, extra = '') {
  const placeholder = () => h('div', { class: `poster square none ${extra}` }, h('img', { src: 'mascota.png', alt: '', width: 56, height: 56 }));
  const img = h('img', { class: `poster square ${extra}`, src: `/api/covers/${albumId}`, alt: '', loading: 'lazy' });
  img.addEventListener('error', () => img.replaceWith(placeholder()), { once: true });
  if (extra.split(' ').includes('big')) zoomable(img);
  return img;
}

/** Imagen del ID3 de la pista; si el fichero no tiene, la del álbum; si tampoco, un hueco vacío. */
function trackCover(trackId, albumId) {
  const img = h('img', { class: 'tcover', src: `/api/track-covers/${trackId}`, alt: '', loading: 'lazy', width: 36, height: 36 });
  img.addEventListener('error', () => {
    if (!img.dataset.album && albumId) { img.dataset.album = '1'; img.src = `/api/covers/${albumId}`; }
    else img.replaceWith(h('span', { class: 'tcover none' }));
  });
  return img;
}

/** Cuadrícula de álbumes con su carátula. */
function albumGrid(albums) {
  if (!albums.length) return empty();
  return h('div', { class: 'grid posters' }, albums.map((al) => h('a', { class: 'card tile', href: '#/album/' + al.id },
    cover(al.id),
    h('b', null, al.title || t('noAlbum')),
    h('span', { class: 'muted' }, [al.year, trackCount(al.tracks)].filter(Boolean).join(' · ')))));
}

/** Esquina iluminada en lo que no se ha visto: un triángulo en las películas y el número de episodios sin ver en las series. */
function unseenMark(i) {
  if (i.unwatched > 0) return h('span', { class: 'corner count', role: 'img', 'aria-label': `${i.unwatched} ${t('unseenEpisodes')}` }, i.unwatched);
  return i.watched === false ? h('span', { class: 'corner', role: 'img', 'aria-label': t('unwatched') }) : null;
}

const setWatched = (ids, watched) => sendJson('PUT', '/watched', { ids, watched });

/** Botón de «visto / no visto» de una sola obra; `set` lo repinta sin avisar al servidor (por ejemplo, al acabar el vídeo). */
function watchToggle(initial, apply) {
  let on = !!initial;
  const b = h('button', { type: 'button', class: 'watch' });
  const paint = () => { b.replaceChildren(icon(on ? 'eyeOff' : 'check', 18), ' ', t(on ? 'markUnwatched' : 'markWatched')); b.classList.toggle('on', on); };
  b.addEventListener('click', async () => {
    try { await apply(!on); on = !on; paint(); } catch (e) { if (e instanceof AuthError) throw e; toast(t('error')); }
  });
  b.set = (v) => { on = v; paint(); };
  b.get = () => on;
  paint();
  return b;
}

/** Botón que marca de golpe un grupo de episodios (una temporada o la serie): si están todos vistos, los desmarca. */
function bulkWatch(eps, [yes, no], repaint) {
  const b = h('button', { type: 'button', class: 'watch' });
  b.paint = () => { const all = eps.every((e) => e.watched); b.replaceChildren(icon(all ? 'eyeOff' : 'check', 18), ' ', t(all ? no : yes)); };
  b.addEventListener('click', async () => {
    const to = !eps.every((e) => e.watched);
    try { await setWatched(eps.map((e) => e.id), to); eps.forEach((e) => { e.watched = to; }); repaint(); } catch { toast(t('error')); }
  });
  b.paint();
  return b;
}

/** Cuadrícula de carátulas para películas y series. */
function posterGrid(items, href, sub) {
  if (!items.length) return empty();
  return h('div', { class: 'grid posters' }, items.map((i) => h('a', { class: 'card tile', href: href(i) },
    h('div', { class: 'pic' }, poster(i.id, i.hasPoster), unseenMark(i)),
    h('b', null, title(i.title)),
    h('span', { class: 'muted' }, [i.year, sub(i), i.rating ? '★ ' + i.rating.toFixed(1) : ''].filter(Boolean).join(' · ')))));
}

/** Cabecera de ficha: fondo, carátula, título, géneros, nota, duración y sinopsis. */
/** Foto de una persona; sin ella (o si no carga), un círculo con su inicial. */
function avatar(p) {
  const fallback = () => h('span', { class: 'avatar none', 'aria-hidden': 'true' }, [...p.name][0] ?? '?');
  if (!p.photo) return fallback();
  const img = h('img', { class: 'avatar', src: `/api/people/${p.photo}`, alt: '', loading: 'lazy', width: 64, height: 64 });
  img.addEventListener('error', () => img.replaceWith(fallback()), { once: true });
  return img;
}

/** Dirección, creadores y producción en líneas, y el reparto en una tira con foto y personaje. */
function creditsBlock(c) {
  if (!c) return null;
  const line = (label, people) => people?.length
    ? h('p', { class: 'crew' }, h('b', null, label + ': '), people.map((p) => p.name).join(', ')) : null;
  const cast = c.cast?.length ? h('div', { class: 'cast' }, h('h2', null, t('cast')),
    h('div', { class: 'cast-strip' }, c.cast.map((p) => h('div', { class: 'person' }, avatar(p),
      h('b', null, p.name), p.role ? h('span', { class: 'muted' }, p.role) : null)))) : null;
  return [line(t('directors'), c.directors), line(t('creators'), c.creators), line(t('producers'), c.producers), cast];
}

function fiche(name, year, meta, id) {
  const facts = [meta?.rating ? '★ ' + meta.rating.toFixed(1) : '', meta?.runtime ? `${meta.runtime} ${t('min')}` : '']
    .filter(Boolean).join(' · ');
  const header = h('section', { class: 'fiche' },
    meta?.hasBackdrop ? h('div', { class: 'backdrop', style: `background-image:url(/api/images/${id}/backdrop)` }) : null,
    h('div', { class: 'fiche-body' },
      poster(id, !!meta?.hasPoster, true),
      h('div', { class: 'fiche-text' },
        h('h1', null, withYear(title(name), year)),
        meta?.originalTitle ? h('p', { class: 'muted' }, `${t('originalTitle')}: ${meta.originalTitle}`) : null,
        meta?.genres?.length ? h('p', { class: 'chips' }, meta.genres.map((g) => h('span', { class: 'chip' }, g))) : null,
        facts ? h('p', { class: 'muted' }, facts) : null,
        meta?.overview ? h('p', { class: 'overview' }, meta.overview) : null,
        creditsBlock(meta?.credits))));
  return header;
}

// ---- Corregir la ficha (solo administración) ----

const IMAGE_TYPES = /^image\/(jpeg|png|webp)$/;
const MAX_IMAGE = 8 * 1024 * 1024;

/** Zona para arrastrar, pegar o elegir una imagen; muestra la vista previa y avisa de los errores con `say`. */
function dropZone(label, current, onFile, onRemove, say) {
  const input = h('input', { type: 'file', accept: 'image/jpeg,image/png,image/webp', hidden: true });
  const img = h('img', { alt: '', hidden: !current });
  if (current) img.src = current;
  const remove = h('button', { type: 'button', hidden: !current, onclick: (ev) => {
    ev.stopPropagation(); img.hidden = true; remove.hidden = true; onRemove();
  } }, t('removeImage'));
  const zone = h('div', { class: 'drop', tabindex: 0, role: 'button', 'aria-label': label },
    h('b', null, label), img, h('span', { class: 'muted' }, t('dropHere')), remove, input);
  const take = (file) => {
    if (!file) return;
    if (!IMAGE_TYPES.test(file.type)) return say(t('badImage'));
    if (file.size > MAX_IMAGE) return say(t('bigImage'));
    say('');
    img.src = URL.createObjectURL(file); img.hidden = false; remove.hidden = false;
    onFile(file);
  };
  zone.addEventListener('click', () => input.click());
  zone.addEventListener('keydown', (ev) => { if (ev.target === zone && (ev.key === 'Enter' || ev.key === ' ')) { ev.preventDefault(); input.click(); } });
  zone.addEventListener('dragover', (ev) => { ev.preventDefault(); zone.classList.add('over'); });
  zone.addEventListener('dragleave', () => zone.classList.remove('over'));
  zone.addEventListener('drop', (ev) => { ev.preventDefault(); zone.classList.remove('over'); take(ev.dataTransfer.files[0]); });
  zone.addEventListener('paste', (ev) => take([...ev.clipboardData.files][0]));
  input.addEventListener('click', (ev) => ev.stopPropagation());
  input.addEventListener('change', () => take(input.files[0]));
  return zone;
}

const field = (label, control) => h('label', { class: 'field' }, h('span', { class: 'muted' }, label), control);

/** Pestaña «Buscar»: busca en la fuente (con el nombre deducido ya limpio) y deja elegir. */
function searchTab(id, ed, say, done) {
  const q = h('input', { type: 'search', value: ed.suggestedQuery, 'aria-label': t('tabSearch') });
  const year = h('input', { type: 'number', min: 1800, max: 2200, value: ed.suggestedYear ?? '', placeholder: t('fYear'), class: 'year' });
  const results = h('div', { class: 'list' });
  async function run() {
    say(''); results.replaceChildren(h('p', { class: 'muted' }, t('searching')));
    const query = `q=${encodeURIComponent(q.value.trim())}${year.value ? '&year=' + encodeURIComponent(year.value) : ''}`;
    let list;
    try { list = await api(`/meta/${id}/search?${query}`); } catch { return results.replaceChildren(h('p', { class: 'muted' }, t('error'))); }
    if (!list?.length) return results.replaceChildren(h('p', { class: 'muted' }, t('noResults')));
    results.replaceChildren(...list.map((c) => h('div', { class: 'row result' },
      c.poster ? h('img', { class: 'thumb', src: '/api/tmdb-image/' + c.poster, alt: '', loading: 'lazy' }) : h('span', { class: 'thumb none' }),
      h('span', { class: 'grow' }, h('b', null, withYear(title(c.title), c.year)),
        c.originalTitle && c.originalTitle !== c.title ? h('span', { class: 'muted' }, ' · ' + c.originalTitle) : null),
      h('button', { class: 'primary', type: 'button', onclick: async () => {
        const r = await fetch(`/api/meta/${id}/tmdb`, { method: 'PUT', credentials: 'same-origin',
          headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ sourceId: c.id }) });
        if (r.ok) done(); else say(t('error'));
      } }, t('use')))));
  }
  const form = h('form', { class: 'bar' }, q, year, h('button', { class: 'primary' }, t('go')));
  form.addEventListener('submit', (ev) => { ev.preventDefault(); if (q.value.trim()) run(); });
  return h('div', null, ed.canSearch ? form : h('p', { class: 'muted' }, t('noSearch')), results);
}

/** Pestaña «A mano»: texto y, si se quiere, carátula y fondo arrastrados. */
function manualTab(id, ed, say, done) {
  const f = {
    title: h('input', { value: ed.title ?? '', maxlength: 200, required: true }),
    original: h('input', { value: ed.originalTitle ?? '', maxlength: 200 }),
    year: h('input', { type: 'number', min: 1800, max: 2200, value: ed.year ?? '' }),
    runtime: h('input', { type: 'number', min: 1, max: 10000, value: ed.runtime ?? '' }),
    genres: h('input', { value: (ed.genres ?? []).join(', ') }),
    overview: h('textarea', { rows: 6, maxlength: 5000 }, ed.overview ?? ''),
  };
  const files = {}, removed = {};
  const stamp = Date.now();
  const zone = (kind, label, has) => dropZone(label, has ? `/api/images/${id}/${kind}?v=${stamp}` : null,
    (file) => { files[kind] = file; removed[kind] = false; }, () => { delete files[kind]; removed[kind] = true; }, say);
  const form = h('form', { class: 'form' },
    field(t('fTitle'), f.title), field(t('fOriginal'), f.original),
    h('div', { class: 'two' }, field(t('fYear'), f.year), field(t('fRuntime'), f.runtime)),
    field(t('fGenres'), f.genres), field(t('fOverview'), f.overview),
    h('div', { class: 'drops' }, zone('poster', t('cover'), ed.hasPoster), zone('backdrop', t('backdrop'), ed.hasBackdrop)),
    h('div', { class: 'bar' }, h('button', { class: 'primary' }, t('save'))));
  form.addEventListener('submit', async (ev) => {
    ev.preventDefault();
    const body = new FormData();
    body.set('title', f.title.value); body.set('originalTitle', f.original.value); body.set('year', f.year.value);
    body.set('runtime', f.runtime.value); body.set('genres', f.genres.value); body.set('overview', f.overview.value);
    for (const kind of ['poster', 'backdrop']) {
      if (files[kind]) body.set(kind, files[kind]);
      else if (removed[kind]) body.set('remove' + kind, '1');
    }
    const r = await fetch(`/api/meta/${id}/manual`, { method: 'PUT', credentials: 'same-origin', body });
    if (r.ok) done();
    else say(r.status === 415 ? t('badImage') : r.status === 413 ? t('bigImage') : r.status === 400 ? t('badFields') : t('error'));
  });
  return form;
}

async function fixPanel(id, done) {
  const ed = await api(`/meta/${id}/editor`);
  if (!ed) return h('p', null, t('notfound'));
  const message = h('p', { class: 'muted', role: 'status' });
  const say = (text) => { message.textContent = text; };
  const body = h('div');
  const tabs = [[t('tabSearch'), () => searchTab(id, ed, say, done)], [t('tabManual'), () => manualTab(id, ed, say, done)]];
  const buttons = tabs.map(([label, make], i) => h('button', { type: 'button', class: 'tab', onclick: () => {
    buttons.forEach((b, j) => b.classList.toggle('on', i === j)); say(''); body.replaceChildren(make());
  } }, label));
  buttons[ed.canSearch ? 0 : 1].click();
  const reset = ed.source ? h('button', { type: 'button', onclick: async () => {
    if (!confirm(t('autoAsk'))) return;
    const r = await fetch(`/api/meta/${id}`, { method: 'DELETE', credentials: 'same-origin' });
    if (r.ok || r.status === 204) done(); else say(t('error'));
  } }, t('auto')) : null;
  return h('section', { class: 'panel' }, h('div', { class: 'bar' }, buttons, reset), message, body);
}

/** Botón «Corregir ficha»: solo lo ve la administración. */
function fixControls(id, meta) {
  const holder = h('div');
  const doubt = meta?.doubtful ? [h('span', { class: 'chip warn' }, t('doubtful')),
    h('button', { type: 'button', onclick: async () => {
      const r = await fetch(`/api/meta/${id}/confirm`, { method: 'POST', credentials: 'same-origin' });
      if (r.ok) route();
    } }, t('confirm'))] : [];
  const wrap = h('div', { class: 'fix bar' }, h('button', { type: 'button', onclick: async () => {
    if (holder.firstChild) return holder.replaceChildren();
    holder.replaceChildren(await fixPanel(id, () => route()));
  } }, t('fix')), doubt, h('div', { class: 'break' }), holder);
  wrap.hidden = true;
  getStatus().then((st) => { if (st?.admin) wrap.hidden = false; }).catch(() => {});
  return wrap;
}

const episodeName = (e) => e.title || (e.number ? `${t('episode')} ${e.number}` : t('special'));

// ---- Vistas ----

/** Entrada de una biblioteca en la barra: según su tipo, películas, series o música. */
async function libraryView(id, tab = 'artists') {
  const lib = libOf(id);
  if (!lib) { renderNav(''); return show(h('p', null, t('notfound'))); }
  lastLib[lib.kind] = id;
  renderNav(id);
  if (lib.kind === 'Movies') return moviesView(lib);
  if (lib.kind === 'Series') return showsView(lib);
  return musicView(lib, tab);
}

/** Enlaces antiguos (#/movies, #/shows, #/music) y la portada: llevan a la primera biblioteca de ese tipo (o a la primera). */
function kindHome(kind) {
  const id = kind ? navFor(kind) : navLibs?.[0]?.id;
  if (id) return location.replace(libHref(id));
  renderNav('');
  show(h('p', { class: 'muted' }, t('noLibraries')));
}

async function moviesView(lib) {
  const list = await api('/movies?library=' + encodeURIComponent(lib.id));
  show(h('h1', null, lib.name), posterGrid(list ?? [], (m) => '#/movie/' + m.id,
    (m) => m.variants > 1 ? `${m.variants} ${t('variants').toLowerCase()}` : ''));
}

function variantPicker(variants, onChange) {
  if (variants.length < 2) return null;
  const sel = h('select', { 'aria-label': t('variant') },
    variants.map((v) => h('option', { value: v.fileId, selected: v.isDefault },
      `${v.height ? v.height + 'p · ' : ''}${v.name} · ${size(v.size)}`)));
  sel.addEventListener('change', () => onChange(sel.value));
  return h('div', { class: 'bar' }, h('span', { class: 'muted' }, t('variants') + ':'), sel);
}

let statusCache = null;
const getStatus = () => (statusCache ??= api('/status'));
let authMode = null;     // «none», «token», «local», «hub»…: se sabe al cargar el estado

/** hls.js es opcional: si no está en /vendor/hls.min.js, solo reproducen HLS los navegadores que lo traen de serie. */
function loadHlsJs() {
  if (window.Hls) return Promise.resolve(true);
  return new Promise((resolve) => {
    document.head.append(h('script', { src: 'vendor/hls.min.js', onload: () => resolve(!!window.Hls), onerror: () => resolve(false) }));
  });
}

/** Reproduce por HLS (transcodificado por el servidor). height 0 = la del original. */
async function playHls(video, state, id, fileId, height) {
  state.hls?.destroy?.();
  state.hls = null;
  const r = await fetch(`/api/hls/${id}?variant=${encodeURIComponent(fileId)}&height=${height}`, { method: 'POST', credentials: 'same-origin' });
  if (!r.ok) throw new Error(String(r.status));
  const { url } = await r.json();
  if (video.canPlayType('application/vnd.apple.mpegurl')) video.src = url;
  else if (await loadHlsJs() && window.Hls.isSupported()) {
    state.hls = new window.Hls();
    state.hls.loadSource(url);
    state.hls.attachMedia(video);
  } else throw new Error('nohls');
}

/**
 * Controles de la ficha de una película o episodio: el botón «Reproducir», la calidad y la versión. El vídeo **no** está en la
 * ficha: «Reproducir» abre la ventana de reproducción, la misma a la que se vuelve pulsando la barra (ver «Vídeo global»).
 * Hay una única reproducción en toda la aplicación; se crea al pulsar «Reproducir» (mirar fichas no interrumpe la que suena) y,
 * si ya es la de esta obra, solo se abre la ventana, sin reiniciar nada.
 */
function videoPlayer(id, variants, onSeen, info = {}) {
  const initial = variants.find((v) => v.isDefault) ?? variants[0];
  const state = vs?.id === id ? vs.state : { fileId: initial?.fileId, height: null, hls: null, triedHls: false };   // height null = directo
  const reload = () => { if (vs?.id === id) vs.load(); };
  const play = h('button', { type: 'button', class: 'primary' }, icon('play', 20), ' ', t('play'));
  play.addEventListener('click', () => {
    if (!initial) return;
    if (vs?.id === id) { vs.onSeen = onSeen; vs.info = info; } else createVideo(id, onSeen, info, state);
    openVmode();
    vs.video.play().catch(() => {});
  });

  const picker = variantPicker(variants, (fileId) => { state.fileId = fileId; reload(); });
  const quality = h('div', { class: 'bar' });
  getStatus().then((st) => {
    if (!st?.hls) return;
    const sel = h('select', { 'aria-label': t('quality') },
      h('option', { value: '' }, t('original')),
      [0, 1080, 720, 480].map((q) => h('option', { value: String(q) }, q ? `HLS ${q}p` : 'HLS')));
    sel.value = state.height === null ? '' : String(state.height);
    sel.addEventListener('change', () => { state.height = sel.value === '' ? null : Number(sel.value); reload(); });
    quality.append(h('span', { class: 'muted' }, t('quality') + ':'), sel);
  }).catch(() => {});
  return [h('div', { class: 'bar' }, play), quality, picker];
}

/** Crea la reproducción global de una obra (cierra la anterior). El elemento `<video>` vive en la ventana o en la barra. */
function createVideo(id, onSeen, info, state) {
  closeVideo();
  const direct = (fileId) => `/api/stream/${id}?variant=${encodeURIComponent(fileId)}`;
  const video = h('video', { controls: true, preload: 'metadata', playsinline: true });
  video.autoplay = true;                                   // se llega aquí desde un clic: empieza sola (también por HLS, que tarda)
  const s = { id, info, onSeen, video, state, where: 'full', seen: false, load: () => {} };
  vs = s;
  const say = (text) => { if (vs === s) vmode.msg.textContent = text; };
  const markSeen = () => { if (!s.seen) { s.seen = true; s.onSeen?.(); } };
  video.addEventListener('timeupdate', () => { if (Number.isFinite(video.duration) && video.duration > 0 && video.currentTime >= video.duration * 0.9) markSeen(); });
  video.addEventListener('ended', markSeen);
  video.addEventListener('play', () => { video.autoplay = false; if (vs !== s) return; closeAudio(); announceVideo(s); paintDock(); }, { once: false });
  for (const ev of ['pause', 'ended', 'timeupdate', 'durationchange']) video.addEventListener(ev, paintDock);

  async function load() {
    const at = video.currentTime, playing = !video.paused;
    say('');
    try {
      if (state.height === null) { state.hls?.destroy?.(); state.hls = null; video.src = direct(state.fileId); }
      else { say(t('converting')); await playHls(video, state, id, state.fileId, state.height); say(''); }
    } catch (e) { say(e.message === 'nohls' ? t('noHls') : t('error')); return; }
    if (at > 0) video.addEventListener('loadedmetadata', () => { video.currentTime = at; if (playing) video.play(); }, { once: true });
  }
  s.load = load;

  // Si el navegador no puede con el original (códec o contenedor), se intenta una vez por HLS.
  video.addEventListener('error', () => {
    if (vs !== s || state.height !== null || state.triedHls) return;
    state.triedHls = true;
    getStatus().then((st) => { if (st?.hls) { state.height = 0; load(); } });
  });
  load();
}

async function movieView(id) {
  renderNav(navFor('Movies'));
  const m = await api('/movies/' + id);
  if (!m) return show(h('p', null, t('notfound')));
  const toggle = watchToggle(m.watched, (v) => setWatched([m.id], v));
  const seen = () => { if (!toggle.get()) setWatched([m.id], true).then(() => toggle.set(true)).catch(() => {}); };
  show(fiche(m.title, m.year, m.meta, m.id), h('div', { class: 'bar' }, toggle), fixControls(m.id, m.meta), ...videoPlayer(m.id, m.variants, seen,
    { title: withYear(title(m.title), m.year), href: '#/movie/' + m.id, poster: !!m.meta?.hasPoster }));
}

async function showsView(lib) {
  const list = await api('/shows?library=' + encodeURIComponent(lib.id));
  show(h('h1', null, lib.name), posterGrid(list ?? [], (s) => '#/show/' + s.id, (s) => `${s.episodes} ${t('episodes')}`));
}

async function showView(id) {
  renderNav(navFor('Series'));
  const s = await api('/shows/' + id);
  if (!s) return show(h('p', null, t('notfound')));
  const rows = [], bulks = [];
  const repaint = () => { rows.forEach((r) => r()); bulks.forEach((b) => b.paint()); };
  const bulk = (eps, keys) => { const b = bulkWatch(eps, keys, repaint); bulks.push(b); return b; };
  const row = (e) => {
    const mark = h('button', { type: 'button', class: 'eye' });
    const el = h('div', { class: 'row ep' },
      h('a', { class: 'eplink', href: '#/episode/' + e.id }, h('span', { class: 'n' }, e.number || ''), h('span', { class: 'grow' }, episodeName(e))), mark);
    const paint = () => {
      el.classList.toggle('seen', !!e.watched);
      mark.replaceChildren(icon(e.watched ? 'check' : 'eye', 18));
      mark.setAttribute('aria-label', t(e.watched ? 'markUnwatched' : 'markWatched'));
      mark.title = t(e.watched ? 'markUnwatched' : 'markWatched');
    };
    mark.addEventListener('click', async () => {
      try { await setWatched([e.id], !e.watched); e.watched = !e.watched; repaint(); } catch { toast(t('error')); }
    });
    rows.push(paint);
    paint();
    return el;
  };
  const seasons = Map.groupBy(s.episodes, (e) => e.season);
  const blocks = [...seasons].map(([season, eps]) => [
    h('div', { class: 'seasonhead' }, h('h2', null, season === 0 ? t('specials') : `${t('season')} ${season}`), bulk(eps, ['markSeason', 'unmarkSeason'])),
    h('div', { class: 'list' }, eps.map(row)),
  ]);
  show(fiche(s.title, s.year, s.meta, s.id), s.episodes.length ? h('div', { class: 'bar' }, bulk(s.episodes, ['markShow', 'unmarkShow'])) : null,
    fixControls(s.id, s.meta), blocks.length ? blocks : empty());
}

async function episodeView(id) {
  renderNav(navFor('Series'));
  const e = await api('/episodes/' + id);
  if (!e) return show(h('p', null, t('notfound')));
  const code = `${e.season}x${String(e.number).padStart(2, '0')}`;
  const toggle = watchToggle(e.watched, (v) => setWatched([e.id], v));
  const seen = () => { if (!toggle.get()) setWatched([e.id], true).then(() => toggle.set(true)).catch(() => {}); };
  show(h('p', null, h('a', { href: '#/show/' + e.showId }, e.showTitle)),
    h('h1', null, `${code} ${e.title}`.trim()), e.overview ? h('p', { class: 'overview' }, e.overview) : null,
    h('div', { class: 'bar' }, toggle), ...videoPlayer(e.id, e.variants, seen,
    { title: `${title(e.showTitle)} · ${code} ${e.title}`.trim(), href: '#/episode/' + e.id }));
}

const sendJson = (method, path, body) => api(path, { method,
  headers: { 'Content-Type': 'application/json' }, body: body === undefined ? undefined : JSON.stringify(body) });

function toast(text) {
  const e = h('div', { class: 'toast', role: 'status' }, text);
  document.body.append(e);
  setTimeout(() => e.remove(), 2800);
}

/** Menú flotante bajo un botón; se cierra al pulsar fuera. */
function popup(anchor, build) {
  document.querySelector('body > .menu')?.remove();   // solo los flotantes: el del cajetín de usuario cuelga de #usermenu
  const m = h('div', { class: 'menu', role: 'menu' });
  build(m, () => m.remove());
  document.body.append(m);
  const r = anchor.getBoundingClientRect();
  m.style.top = `${window.scrollY + r.bottom + 4}px`;
  m.style.left = `${Math.max(8, Math.min(window.scrollX + r.left, window.innerWidth - m.offsetWidth - 8))}px`;
  setTimeout(() => document.addEventListener('click', function close(e) {
    if (m.contains(e.target)) return;
    m.remove();
    document.removeEventListener('click', close);
  }), 0);
}

// ---- Valoración (1 a 5 estrellas; pulsar la nota actual la quita) ----

const ratings = new Map();   // notas puestas en esta sesión: mantienen coherentes todas las vistas abiertas
const ratingOf = (tr) => ratings.get(tr.id) ?? tr.rating ?? 0;

function paintStars(box, n) {
  [...box.children].forEach((b, i) => { b.classList.toggle('on', i < n); b.setAttribute('aria-pressed', String(i < n)); });
}

function stars(tr) {
  const box = h('span', { class: 'stars', 'data-stars': tr.id, role: 'group', 'aria-label': t('rating'), onclick: (e) => e.stopPropagation() },
    [1, 2, 3, 4, 5].map((n) => h('button', { type: 'button', class: 'star', title: `${n}`, 'aria-label': `${n}`,
      onclick: () => rate(tr, ratingOf(tr) === n ? 0 : n) }, icon('star', 18))));
  paintStars(box, ratingOf(tr));
  return box;
}

async function rate(tr, n) {
  const before = ratingOf(tr);
  const set = (v) => { ratings.set(tr.id, v); document.querySelectorAll('.stars').forEach((b) => { if (b.dataset.stars === tr.id) paintStars(b, v); }); };
  set(n);
  try { await sendJson('PUT', `/ratings/${tr.id}`, { stars: n }); }
  catch (e) { set(before); if (e instanceof AuthError) loginView(false); else toast(t('error')); }
}

// ---- Cola y reproductor (global: sigue sonando al navegar por la biblioteca) ----

const audio = $('#audio');
let queue = [], original = [], current = -1, shuffled = false;

const shuffleList = (a) => {
  const r = [...a];
  for (let i = r.length - 1; i > 0; i--) { const j = Math.floor(Math.random() * (i + 1)); [r[i], r[j]] = [r[j], r[i]]; }
  return r;
};

function paintShuffle() { const b = $('#shuffle'); b.classList.toggle('on', shuffled); b.setAttribute('aria-pressed', String(shuffled)); }

function setShuffle(on) {
  if (on === shuffled) return;
  shuffled = on;
  const cur = queue[current];
  if (on) { queue = cur ? [cur, ...shuffleList(queue.filter((_, i) => i !== current))] : shuffleList(queue); current = cur ? 0 : -1; }
  else { queue = original; current = cur ? Math.max(0, original.indexOf(cur)) : -1; }
  paintShuffle();
  if (current >= 0) offline.prefetch(queue, current);
  np?.paint();
}

/** Empieza a reproducir una lista (por orden desde <index>, o mezclada). */
function startQueue(tracks, index = 0, shuffle = false) {
  if (!tracks.length) return;
  closeVideo();
  original = queue = tracks;
  current = -1;
  shuffled = false;
  if (shuffle) setShuffle(true);
  paintShuffle();
  playIndex(shuffle ? 0 : index);
}

let blobUrl = null;

/** Pone la fuente de audio: desde la caché del dispositivo si la pista está guardada; si no, desde el servidor. */
async function loadSource(track) {
  const url = offline.supported && offline.has(track.id) ? await offline.urlFor(track.id) : null;
  if (queue[current] !== track) { if (url) URL.revokeObjectURL(url); return; }   // mientras tanto se cambió de pista
  const old = blobUrl;
  blobUrl = url;
  audio.src = url ?? `/api/stream/${track.id}`;
  if (old) URL.revokeObjectURL(old);
  audio.play().catch(() => {});
}

/** Sin conexión, una pista no guardada no suena: se salta a la siguiente que sí lo esté. */
audio.addEventListener('error', () => {
  if (navigator.onLine !== false || !audio.src) return;
  const next = queue.findIndex((x, i) => i > current && offline.has(x.id));
  if (next >= 0) playIndex(next); else toast(t('offlineMiss'));
});

function playIndex(i) {
  if (i < 0 || i >= queue.length) return;
  current = i;
  const track = queue[i];
  loadSource(track);
  offline.prefetch(queue, current);
  np.update();
  footer.removeAttribute('data-mode');
  $('#player').hidden = false;
  $('#now').textContent = `${title(track.title)} — ${track.artist}`;
  const nowStars = $('#nowstars');
  nowStars.replaceChildren(...(track.rating === undefined && !ratings.has(track.id) ? [] : [stars(track)]));
  const nowCover = $('#nowcover');
  // La de la propia pista; si el fichero no la tiene, la del álbum; si tampoco, se oculta.
  delete nowCover.dataset.album;
  nowCover.hidden = !track.albumId;
  nowCover.onerror = () => {
    if (!nowCover.dataset.album && track.albumId) { nowCover.dataset.album = '1'; nowCover.src = `/api/covers/${track.albumId}`; }
    else nowCover.hidden = true;
  };
  if (track.albumId) nowCover.src = `/api/track-covers/${track.id}`;
  document.querySelectorAll('.row[data-track]').forEach((r) => r.classList.toggle('playing', r.dataset.track === track.id));
  if ('mediaSession' in navigator) {
    navigator.mediaSession.metadata = new MediaMetadata({ title: title(track.title), artist: track.artist ?? '', album: track.album ?? '',
      artwork: track.albumId ? [{ src: `/api/covers/${track.albumId}` }] : [] });
  }
}

let repeat = 'off';                                   // 'off' | 'all' | 'one'
const cycleRepeat = () => { repeat = repeat === 'off' ? 'all' : repeat === 'all' ? 'one' : 'off'; };

/** Siguiente pista; al llegar al final, con «repetir todo» vuelve a empezar. */
const nextTrack = () => (current + 1 >= queue.length && repeat === 'all' && queue.length ? playIndex(0) : playIndex(current + 1));
const prevTrack = () => (audio.currentTime > 3 ? (audio.currentTime = 0) : playIndex(current - 1));
audio.addEventListener('ended', () => {
  if (repeat === 'one') { audio.currentTime = 0; audio.play().catch(() => {}); } else nextTrack();
});
const np = createNowPlaying({ audio, h, t, current: () => queue[current],
  prev: () => prevTrack(), next: () => nextTrack(),
  toggleShuffle: () => setShuffle(!shuffled), shuffled: () => shuffled,
  cycleRepeat: () => cycleRepeat(), repeat: () => repeat, stars });
$('#prev').replaceChildren(icon('prev', 20));
$('#next').replaceChildren(icon('next', 20));
$('#shuffle').replaceChildren(icon('shuffle', 20));
$('#expand').replaceChildren(icon('expand', 22));
for (const id of ['expand', 'nowcover', 'now']) $('#' + id).addEventListener('click', () => openPlayer());
$('#expand').title = t('openPlayer');
$('#expand').setAttribute('aria-label', t('openPlayer'));
$('#next').addEventListener('click', nextTrack);
$('#prev').addEventListener('click', prevTrack);
$('#shuffle').addEventListener('click', () => setShuffle(!shuffled));
for (const [id, key] of [['next', 'next'], ['prev', 'prev'], ['shuffle', 'shuffle']]) { $('#' + id).title = t(key); $('#' + id).setAttribute('aria-label', t(key)); }
if ('mediaSession' in navigator) {
  navigator.mediaSession.setActionHandler('previoustrack', prevTrack);
  navigator.mediaSession.setActionHandler('nexttrack', nextTrack);
}

// ---- Vídeo global: una sola reproducción que baja a la barra al cambiar de pantalla ----
// El vídeo solo se ve en la ventana de reproducción (ocupa lo máximo posible): se abre con «Reproducir» en la ficha y con un clic
// en la barra, que es donde queda (miniatura, pausa y ✕) al minimizarla o cambiar de pantalla. Es siempre el mismo elemento
// `<video>`, movido de sitio: mover un elemento dentro del documento no lo para, solo se pausaría si quedara fuera de él.

let vs = null, vmodeOpen = false, vmodePushed = false, vmodeWake = null;
const footer = $('#player');
const canFs = !!(document.fullscreenEnabled || document.webkitFullscreenEnabled);
const pipOk = (v) => !!(document.pictureInPictureEnabled || typeof v.webkitSetPresentationMode === 'function');

/** Ventana flotante del vídeo (Picture-in-Picture): sigue encima de otras aplicaciones, sin aplicación nativa. */
async function togglePip(video, enterOnly = false) {
  try {
    if (document.pictureInPictureElement === video || video.webkitPresentationMode === 'picture-in-picture') {
      if (enterOnly) return;
      if (document.pictureInPictureElement) await document.exitPictureInPicture(); else video.webkitSetPresentationMode('inline');
    } else if (video.requestPictureInPicture) await video.requestPictureInPicture();
    else video.webkitSetPresentationMode('picture-in-picture');
  } catch { if (!enterOnly) toast(t('pipFail')); }
}

/** Datos para el sistema (pantalla de bloqueo, mandos) y, donde el navegador lo permite, ventana flotante automática al cambiar de aplicación. */
function announceVideo(s) {
  if (!('mediaSession' in navigator)) return;
  navigator.mediaSession.metadata = new MediaMetadata({ title: s.info.title ?? '', artwork: s.info.poster ? [{ src: `/api/images/${s.id}/poster` }] : [] });
  try { navigator.mediaSession.setActionHandler('enterpictureinpicture', pipOk(s.video) ? () => togglePip(s.video, true) : null); } catch { /* acción desconocida */ }
}

/** Para y olvida la música (cola incluida): cerrar, no solo pausar. */
function closeAudio() {
  if (!queue.length && !audio.getAttribute('src')) return;
  audio.pause();
  audio.removeAttribute('src');
  audio.load();
  if (blobUrl) { URL.revokeObjectURL(blobUrl); blobUrl = null; }
  queue = []; original = []; current = -1; shuffled = false;
  paintShuffle();
  np.close();
  if (footer.dataset.mode !== 'video') footer.hidden = true;
  document.querySelectorAll('.row.playing').forEach((r) => r.classList.remove('playing'));
  if ('mediaSession' in navigator) navigator.mediaSession.metadata = null;
}

/** Para y olvida el vídeo actual (sea cual sea su sitio: ficha, barra o modo reproducción). */
function closeVideo() {
  if (!vs) return;
  const s = vs;
  vs = null;
  hideVmode();
  if (document.pictureInPictureElement === s.video) document.exitPictureInPicture().catch(() => {});
  s.video.pause();
  s.state.hls?.destroy?.();
  s.video.removeAttribute('src');
  s.video.load();
  s.video.remove();
  vmode.msg.textContent = '';
  if (footer.dataset.mode === 'video') { footer.hidden = true; footer.removeAttribute('data-mode'); }
  if ('mediaSession' in navigator) {
    navigator.mediaSession.metadata = null;
    try { navigator.mediaSession.setActionHandler('enterpictureinpicture', null); } catch { /* acción desconocida */ }
  }
}

/** Pone el vídeo en la barra o en la ventana de reproducción (la única donde se ve en grande). */
function placeVideo(where) {
  if (!vs) return;
  vs.where = where;
  vs.video.controls = where !== 'bar';
  if (where === 'bar') {
    $('#vthumb').append(vs.video);
    footer.dataset.mode = 'video';
    footer.hidden = false;
    paintDock();
  } else vmode.stage.append(vs.video);
}

/** Al cambiar de pantalla: si se había empezado a ver, baja a la barra; si no, se descarta. */
function dockVideo() {
  if (!vs) return;
  hideVmode(true);
  const v = vs.video;
  if ((v.paused && v.currentTime === 0) || v.ended) closeVideo(); else placeVideo('bar');
}

let dockState = '';
function paintDock() {
  if (!vs || footer.dataset.mode !== 'video') return;
  const v = vs.video, playing = !v.paused && !v.ended;
  if ($('#now').textContent !== (vs.info.title ?? '')) $('#now').textContent = vs.info.title ?? '';
  if (dockState !== String(playing)) {
    dockState = String(playing);
    const b = $('#vplay');
    b.replaceChildren(icon(playing ? 'pause' : 'play', 20));
    b.setAttribute('aria-label', t(playing ? 'pause' : 'play'));
    b.title = b.getAttribute('aria-label');
  }
  $('#vprog').style.setProperty('--p', v.duration ? `${(v.currentTime / v.duration) * 100}%` : '0%');
}

const vmode = (() => {
  const btn = (label, ic, onclick) => h('button', { type: 'button', class: 'np-btn top', title: label, 'aria-label': label, onclick }, icon(ic));
  const stage = h('div', { class: 'vm-stage' });
  const name = h('a', { class: 'vm-title' });
  const fsBtn = canFs ? btn(t('fullscreen'), 'fullscreen', () => {
    const on = document.fullscreenElement || document.webkitFullscreenElement;
    ((on ? (document.exitFullscreen ?? document.webkitExitFullscreen) : (root.requestFullscreen ?? root.webkitRequestFullscreen)))?.call(on ? document : root)?.catch?.(() => {});
  }) : null;
  const pipBtn = pipOk(document.createElement('video')) ? btn(t('pip'), 'pip', () => vs && togglePip(vs.video)) : null;
  const top = h('div', { class: 'vm-top' }, btn(t('minimize'), 'down', () => hideVmode()), name, pipBtn, fsBtn, btn(t('stopPlayback'), 'close', () => closeVideo()));
  const msg = h('p', { class: 'vm-msg', role: 'status' });
  const root = h('div', { id: 'vmode', hidden: true, role: 'dialog', 'aria-modal': 'true' }, stage, msg, top);
  document.body.append(root);
  // Los controles se ocultan solos tras unos segundos sin tocar nada.
  let idle = 0;
  const awake = () => { top.classList.remove('idle'); clearTimeout(idle); idle = setTimeout(() => { if (vs && !vs.video.paused) top.classList.add('idle'); }, 3000); };
  for (const ev of ['pointermove', 'pointerdown', 'keydown']) root.addEventListener(ev, awake);
  return { root, stage, name, msg, top, awake };
})();

async function openVmode() {
  if (!vs || vmodeOpen) return;
  vmodeOpen = true;
  vmode.root.hidden = false;
  document.body.classList.add('np-open');
  vmode.name.textContent = vs.info.title ?? '';
  vmode.name.href = vs.info.href ?? '#';
  placeVideo('full');
  vmode.awake();
  history.pushState({ vm: 1 }, '');            // «atrás» cierra el modo reproducción, no la aplicación
  vmodePushed = true;
  try { vmodeWake = (await navigator.wakeLock?.request('screen')) ?? null; } catch { vmodeWake = null; }
}

function hideVmode(fromHistory = false) {
  if (!vmodeOpen) return;
  vmodeOpen = false;
  vmode.root.hidden = true;
  document.body.classList.remove('np-open');
  vmodeWake?.release?.().catch?.(() => {});
  vmodeWake = null;
  if (document.fullscreenElement || document.webkitFullscreenElement) (document.exitFullscreen ?? document.webkitExitFullscreen)?.call(document)?.catch?.(() => {});
  if (vs) placeVideo('bar');
  if (!fromHistory && vmodePushed) history.back();
  vmodePushed = false;
}
window.addEventListener('popstate', () => { if (vmodeOpen) hideVmode(true); });
document.addEventListener('keydown', (e) => { if (vmodeOpen && e.key === 'Escape' && !document.fullscreenElement) hideVmode(); });

function openPlayer() { if (footer.dataset.mode === 'video') openVmode(); else np.open(); }

$('#vplay').addEventListener('click', () => { if (vs) { if (vs.video.paused) vs.video.play().catch(() => {}); else vs.video.pause(); } });
$('#vthumb').addEventListener('click', openVmode);
$('#pclose').addEventListener('click', () => { if (footer.dataset.mode === 'video') closeVideo(); else closeAudio(); });
$('#pclose').replaceChildren(icon('close', 20));
$('#pclose').title = t('stopPlayback');
$('#pclose').setAttribute('aria-label', t('stopPlayback'));

// ---- Playlists: añadir pistas ----

async function addToPlaylist(anchor, tracks) {
  const lists = ((await api('/playlists')) ?? []).filter((p) => p.mine && !p.smart);
  const ids = tracks.map((x) => x.id);
  popup(anchor, (m, close) => {
    m.append(h('b', null, t('addTo')));
    for (const p of lists) m.append(h('button', { class: 'item', onclick: async () => {
      close();
      try { await sendJson('POST', `/playlists/${p.id}/tracks`, { tracks: ids }); toast(`${t('added')} ${p.name}`); }
      catch { toast(t('error')); }
    } }, p.name));
    m.append(h('button', { class: 'item', onclick: async () => {
      close();
      const name = prompt(t('plName'))?.trim();
      if (!name) return;
      try { await sendJson('POST', '/playlists', { name, tracks: ids }); toast(`${t('added')} ${name}`); }
      catch { toast(t('error')); }
    } }, '＋ ' + t('newPlaylist')));
  });
}

/** Fila de pista: carátula propia, número, título, valoración y menú «añadir a playlist». */
function trackRow(tr, list, i, { number, sub, actions = [] } = {}) {
  const add = h('button', { type: 'button', class: 'icon', title: t('addTo'), 'aria-label': t('addTo'),
    onclick: (e) => { e.stopPropagation(); addToPlaylist(add, [tr]); } }, '＋');
  return h('div', { class: 'row', 'data-track': tr.id, onclick: () => startQueue(list, i) },
    trackCover(tr.id, tr.albumId), h('span', { class: 'n' }, number ?? ''), h('span', { class: 'grow' }, title(tr.title)),
    sub ? h('span', { class: 'muted' }, sub) : null,
    offline.supported && offline.has(tr.id) ? h('span', { class: 'cached', title: t('cachedTrack'), 'aria-label': t('cachedTrack') }, icon('downloaded', 16)) : null,
    stars(tr), add, ...actions);
}

async function albumView(id) {
  renderNav(navFor('Music'));
  const al = await api('/albums/' + id);
  if (!al) return show(h('p', null, t('notfound')));
  const tracks = al.tracks.map((tr) => ({ ...tr, albumId: al.id, album: al.title, artist: tr.artist || al.artistName }));
  const rows = tracks.map((tr, i) => trackRow(tr, tracks, i,
    { number: tr.number || '', sub: tr.artist !== al.artistName ? tr.artist : null }));
  show(h('div', { class: 'album-head' }, cover(al.id, 'big'),
      h('div', null, h('p', null, h('a', { href: '#/artist/' + al.artistId }, al.artistName)),
        h('h1', null, withYear(al.title || t('noAlbum'), al.year)),
        h('p', { class: 'muted' }, trackCount(tracks.length)),
        h('div', { class: 'bar' }, h('button', { class: 'primary', onclick: () => startQueue(tracks) }, t('play')),
          h('button', { onclick: () => startQueue(tracks, 0, true) }, t('shuffleAll'))))),
    h('div', { class: 'list' }, rows.length ? rows : [empty()]));
}

async function artistView(id) {
  renderNav(navFor('Music'));
  const a = await api('/artists/' + id);
  if (!a) return show(h('p', null, t('notfound')));
  show(h('h1', null, title(a.name)), albumGrid(a.albums));
}

// ---- Música: artistas y playlists ----

async function playAll(random, lib) {
  const list = await api('/music/tracks?library=' + encodeURIComponent(lib.id));
  if (list?.length) startQueue(list, 0, random);
}

async function musicView(lib, tab = 'artists') {
  const head = [h('h1', null, lib.name),
    h('div', { class: 'bar' }, h('button', { class: 'primary', onclick: () => playAll(false, lib) }, t('playAll')),
      h('button', { onclick: () => playAll(true, lib) }, t('shuffleAll'))),
    h('nav', { class: 'tabs' }, h('a', { href: libHref(lib.id), class: tab === 'artists' ? 'on' : '' }, t('artists')),
      h('a', { href: '#/music/playlists', class: tab === 'playlists' ? 'on' : '' }, t('playlists')))];
  if (tab === 'playlists') return show(head, await playlistsPanel());
  const list = await api('/artists?library=' + encodeURIComponent(lib.id));
  show(head, cards(list ?? [], (a) => '#/artist/' + a.id, (a) => title(a.name), (a) => `${a.albums} ${t('albums').toLowerCase()}`));
}

async function playlistsPanel() {
  const lists = (await api('/playlists')) ?? [];
  const row = (p) => h('a', { class: 'row', href: '#/playlist/' + p.id },
    h('span', { class: 'grow' }, p.name), p.smart ? h('span', { class: 'chip' }, t('smart')) : null,
    p.mine ? (p.sharedWith ? h('span', { class: 'muted' }, `${t('sharedWith')} ${p.sharedWith}`) : null)
      : h('span', { class: 'muted' }, `${t('by')} ${p.owner}`),
    h('span', { class: 'muted' }, trackCount(p.tracks)));
  const create = async (smart) => {
    const name = prompt(t('plName'))?.trim();
    if (!name) return;
    const body = smart ? { name, rules: { match: 'all', rules: [{ field: 'rating', op: 'ge', value: '4' }], sort: 'artist' } } : { name };
    try { const p = await sendJson('POST', '/playlists', body); location.hash = '#/playlist/' + p.id; }
    catch { toast(t('error')); }
  };
  const mine = lists.filter((p) => p.mine), shared = lists.filter((p) => !p.mine);
  return [h('div', { class: 'bar' }, h('button', { onclick: () => create(false) }, '＋ ' + t('newPlaylist')),
      h('button', { onclick: () => create(true) }, '＋ ' + t('newSmart'))),
    mine.length ? h('div', { class: 'list' }, mine.map(row)) : h('p', { class: 'muted' }, t('noPlaylists')),
    shared.length ? [h('h2', null, t('sharedWithMe')), h('div', { class: 'list' }, shared.map(row))] : null].flat();
}

// ---- Playlist ----

const TEXT_FIELDS = ['title', 'artist', 'album', 'genre', 'format'];
const kindOf = (field) => (field === 'rating' ? 'rating' : field === 'year' ? 'num' : 'text');
const OPS = { text: ['contains', 'notcontains', 'equals', 'notequals', 'startswith'], num: ['eq', 'ne', 'gt', 'ge', 'lt', 'le'] };
OPS.rating = OPS.num;
const SYMBOL = { eq: '=', ne: '≠', gt: '>', ge: '≥', lt: '<', le: '≤' };
const SORTS = ['artist', 'title', 'album', 'year', 'rating', 'random'];

function select(options, value, onchange) {
  const s = h('select', null, options.map(([v, label]) => h('option', { value: v, selected: v === value }, label)));
  s.addEventListener('change', () => onchange(s.value));
  return s;
}

/** Editor de reglas de una playlist inteligente. */
function rulesEditor(p) {
  const st = structuredClone(p.rules);
  const box = h('div', { class: 'panel rules' });
  const msg = h('span', { class: 'muted' });
  const valueInput = (r) => {
    const kind = kindOf(r.field);
    if (kind === 'rating') return select([0, 1, 2, 3, 4, 5].map((n) => [String(n), n ? '★'.repeat(n) : t('unrated')]), r.value, (v) => { r.value = v; });
    const i = h('input', { type: kind === 'num' ? 'number' : 'text', value: r.value, maxlength: 200, 'aria-label': t('value') });
    i.addEventListener('input', () => { r.value = i.value; });
    return i;
  };
  const draw = () => box.replaceChildren(...[
    h('div', { class: 'bar' }, t('matchPre'), select([['all', t('all')], ['any', t('any')]], st.match, (v) => { st.match = v; }), t('matchPost')),
    st.rules.map((r, i) => h('div', { class: 'bar rule' },
      select([...TEXT_FIELDS, 'year', 'rating'].map((f) => [f, t('f_' + f)]), r.field, (v) => {
        const old = kindOf(r.field);
        r.field = v;
        if (kindOf(v) !== old) { r.op = OPS[kindOf(v)][0]; r.value = kindOf(v) === 'text' ? '' : kindOf(v) === 'rating' ? '4' : '2000'; }
        else if (!OPS[kindOf(v)].includes(r.op)) r.op = OPS[kindOf(v)][0];
        draw();
      }),
      select(OPS[kindOf(r.field)].map((o) => [o, SYMBOL[o] ?? t('o_' + o)]), r.op, (v) => { r.op = v; }),
      valueInput(r),
      h('button', { type: 'button', class: 'icon', title: t('remove'), 'aria-label': t('remove'), disabled: st.rules.length < 2,
        onclick: () => { st.rules.splice(i, 1); draw(); } }, '✕'))),
    h('div', { class: 'bar' }, h('button', { type: 'button', disabled: st.rules.length >= 20, onclick: () => {
      st.rules.push({ field: 'title', op: 'contains', value: '' }); draw();
    } }, '＋ ' + t('addRule'))),
    h('div', { class: 'bar' }, t('sortBy'), select(SORTS.map((s) => [s, t('s_' + s)]), st.sort, (v) => { st.sort = v; }),
      t('limit'), (() => {
        const l = h('input', { type: 'number', min: 1, max: 20000, value: st.limit ?? '', placeholder: '∞', 'aria-label': t('limit') });
        l.addEventListener('input', () => { st.limit = l.value === '' ? null : Number(l.value); });
        return l;
      })()),
    h('div', { class: 'bar' }, h('button', { type: 'button', class: 'primary', onclick: async () => {
      try { await sendJson('PUT', '/playlists/' + p.id, { rules: st }); toast(t('saved')); playlistView(p.id); }
      catch { msg.textContent = t('badRules'); }
    } }, t('save')), msg)].flat());
  draw();
  return box;
}

/** Con quién se comparte la playlist (solo usuarios que ya han entrado alguna vez). */
async function sharePanel(p) {
  const users = (await api('/users')) ?? [];
  const chosen = new Set(p.sharedWith.map((u) => u.id));
  const box = h('div', { class: 'panel' });
  if (!users.length) { box.append(h('p', { class: 'muted' }, t('noUsers'))); return box; }
  box.append(h('p', { class: 'muted' }, t('shareHelp')),
    ...users.map((u) => h('label', { class: 'check' },
      h('input', { type: 'checkbox', checked: chosen.has(u.id), onchange: (e) => { if (e.target.checked) chosen.add(u.id); else chosen.delete(u.id); } }), u.name)),
    h('div', { class: 'bar' }, h('button', { class: 'primary', onclick: async () => {
      try { await sendJson('PUT', `/playlists/${p.id}/share`, { users: [...chosen] }); toast(t('saved')); playlistView(p.id); }
      catch { toast(t('error')); }
    } }, t('save'))));
  return box;
}

async function playlistView(id) {
  renderNav(navFor('Music'));
  const p = await api('/playlists/' + id);
  if (!p) return show(h('p', null, t('notfound')));
  const tracks = p.tracks.map((tr) => ({ ...tr }));
  const editable = p.mine && !p.smart;
  const save = async (ids) => { try { await sendJson('PUT', `/playlists/${id}/tracks`, { tracks: ids }); playlistView(id); } catch { toast(t('error')); } };
  const move = (i, d) => { const ids = tracks.map((x) => x.id); [ids[i], ids[i + d]] = [ids[i + d], ids[i]]; save(ids); };
  const rows = tracks.map((tr, i) => trackRow(tr, tracks, i, {
    number: i + 1, sub: [tr.artist, tr.album].filter(Boolean).join(' · '),
    actions: editable ? [
      h('button', { type: 'button', class: 'icon', title: t('up'), disabled: i === 0, onclick: (e) => { e.stopPropagation(); move(i, -1); } }, '↑'),
      h('button', { type: 'button', class: 'icon', title: t('down'), disabled: i === tracks.length - 1, onclick: (e) => { e.stopPropagation(); move(i, 1); } }, '↓'),
      h('button', { type: 'button', class: 'icon', title: t('remove'), onclick: (e) => { e.stopPropagation(); save(tracks.filter((_, k) => k !== i).map((x) => x.id)); } }, '✕'),
    ] : [] }));

  const extra = h('div');
  const toggle = async (build) => { extra.firstChild ? extra.replaceChildren() : extra.replaceChildren(await build()); };
  const bar = h('div', { class: 'bar' },
    h('button', { class: 'primary', onclick: () => startQueue(tracks) }, t('play')),
    h('button', { onclick: () => startQueue(tracks, 0, true) }, t('shuffleAll')),
    p.mine ? h('button', { onclick: async () => {
      const name = prompt(t('plName'), p.name)?.trim();
      if (!name) return;
      try { await sendJson('PUT', '/playlists/' + id, { name }); playlistView(id); } catch { toast(t('error')); }
    } }, t('rename')) : null,
    p.mine ? h('button', { onclick: () => toggle(() => sharePanel(p)) }, t('share')) : null,
    h('button', { onclick: async () => {
      if (!confirm(t(p.mine ? 'deleteAsk' : 'leaveAsk'))) return;
      try { await api('/playlists/' + id, { method: 'DELETE' }); location.hash = '#/music/playlists'; } catch { toast(t('error')); }
    } }, t(p.mine ? 'delete' : 'leave')));

  show(h('p', null, h('a', { href: '#/music/playlists' }, '← ' + t('playlists'))),
    h('h1', null, p.name),
    h('p', { class: 'muted' }, [p.smart ? t('smart') : null, p.mine ? null : `${t('by')} ${p.owner}`, trackCount(tracks.length),
      p.sharedWith.length ? `${t('sharedWith')} ${p.sharedWith.map((u) => u.name).join(', ')}` : null].filter(Boolean).join(' · ')),
    bar, extra, p.smart && p.mine ? rulesEditor(p) : null,
    h('div', { class: 'list' }, rows.length ? rows : [h('p', { class: 'muted' }, t(p.smart ? 'noMatches' : 'emptyPlaylist'))]));
}

// ---- Bibliotecas: quién las ve ----

const KIND_LABEL = { Movies: 'movies', Series: 'shows', Music: 'music' };

/** Casillas de usuarios; devuelve el conjunto elegido para leerlo al guardar. */
function userChecks(users, chosen) {
  return [users.length ? users.map((u) => h('label', { class: 'check' },
    h('input', { type: 'checkbox', checked: chosen.has(u.id), onchange: (e) => { if (e.target.checked) chosen.add(u.id); else chosen.delete(u.id); } }), u.name))
    : h('p', { class: 'muted' }, t('noUsers'))];
}

async function accessPanel(lib, me, users, done) {
  const chosen = new Set((lib.sharedWith ?? []).map((u) => u.id));
  const everyone = h('input', { type: 'checkbox', checked: lib.everyone });
  const owner = select([['', t('noOwner')], [me.id, `${me.name} (${t('you')})`], ...users.map((u) => [u.id, u.name])], lib.ownerId ?? '', () => {});
  const people = lib.canManage ? [...users, { id: me.id, name: me.name }] : users;
  const save = async () => {
    try {
      if (lib.canManage) await sendJson('PUT', `/libraries/${lib.id}/access`, { owner: owner.value || null, everyone: everyone.checked, users: [...chosen] });
      else await sendJson('PUT', `/libraries/${lib.id}/share`, { users: [...chosen] });
      toast(t('saved'));
      done();
    } catch { toast(t('error')); }
  };
  return h('div', { class: 'panel' },
    lib.canManage ? [h('div', { class: 'bar' }, t('owner'), owner),
      h('label', { class: 'check' }, everyone, t('openToAll'))] : null,
    h('p', { class: 'muted' }, t(lib.canManage ? 'accessHelpAdmin' : 'accessHelp')),
    userChecks(people.filter((u) => u.id !== (lib.ownerId ?? '')), chosen),
    h('div', { class: 'bar' }, h('button', { class: 'primary', onclick: save }, t('save'))));
}

/** Pestañas de la sección de configuración (cuelga del menú de usuario). */
function settingsTabs(active) {
  return h('nav', { class: 'subnav', 'aria-label': t('settings') },
    [['libraries', 'libraries'], ['offline', 'offline'], ...(authMode === 'local' ? [['accounts', 'accounts']] : []), ...(me?.admin ? [['import', 'importPlex']] : [])].map(([id, key]) =>
      h('a', { href: '#/' + id, class: id === active ? 'on' : '', 'aria-current': id === active ? 'page' : null }, t(key))));
}

async function librariesView() {
  const [libs, me, users] = await Promise.all([api('/libraries'), api('/me'), api('/users')]);
  navLibs = libs ?? [];   // el acceso pudo cambiar: la barra se rehace con lo que ve ahora
  renderNav('');
  const panelBox = h('div');
  const rows = (libs ?? []).map((lib) => {
    const open = async () => panelBox.replaceChildren(h('h2', null, lib.name), await accessPanel(lib, me, users ?? [], librariesView));
    return h('div', { class: 'row' },
      h('span', { class: 'grow' }, lib.name), h('span', { class: 'chip' }, t(KIND_LABEL[lib.kind] ?? 'music')),
      h('span', { class: 'chip' + (lib.everyone ? '' : ' warn') }, t(lib.everyone ? 'open' : 'private')),
      lib.owner ? h('span', { class: 'muted' }, `${t('by')} ${lib.mine ? t('you') : lib.owner}`) : null,
      lib.sharedWith?.length ? h('span', { class: 'muted' }, `${t('sharedWith')} ${lib.sharedWith.map((u) => u.name).join(', ')}`) : null,
      lib.canShare ? h('button', { type: 'button', onclick: open }, t(lib.canManage ? 'manage' : 'share')) : null);
  });
  show(settingsTabs('libraries'), h('h1', null, t('libraries')), h('div', { class: 'list' }, rows.length ? rows : [empty()]), panelBox);
}

/** Cierra la sesión (cuentas locales) y recarga: así no queda nada del usuario anterior en la página. */
async function signOut() {
  closeVideo();
  closeAudio();
  try { await fetch('/api/logout', { method: 'POST', credentials: 'same-origin' }); } catch { /* sin conexión: se intenta de nuevo al recargar */ }
  try { localStorage.removeItem(ME_KEY); } catch { /* nada */ }
  location.hash = '#/';
  location.reload();
}

/** Cuentas locales: cada usuario cambia su contraseña; los administradores crean, borran y reinician las de los demás. */
async function accountsView() {
  renderNav('');
  const status = await getStatus();
  authMode = status?.authMode ?? authMode;
  if (authMode !== 'local') return show(settingsTabs('accounts'), h('p', { class: 'muted' }, t('notfound')));
  const list = await api('/accounts').catch(() => null);            // 403 si no es administrador
  const say = h('p', { class: 'muted', role: 'status' });
  const errorText = async (r) => {
    if (r.status === 429) return t('locked');
    const code = (await r.json().catch(() => null))?.error;
    return code && t('accErr_' + code) !== 'accErr_' + code ? t('accErr_' + code) : t('error');
  };
  const call = (method, path, body) => fetch('/api' + path, { method, credentials: 'same-origin',
    headers: { 'Content-Type': 'application/json' }, body: body === undefined ? undefined : JSON.stringify(body) });
  const act = async (method, path, body, done) => {
    const r = await call(method, path, body);
    if (r.status === 401) return loginView(false);
    if (!r.ok) { say.textContent = await errorText(r); return; }
    say.textContent = t('accSaved');
    await done?.();
  };
  const field = (key, type, auto) => h('input', { type, autocomplete: auto, 'aria-label': t(key), placeholder: t(key), spellcheck: 'false' });

  const cur = field('accCurrent', 'password', 'current-password'), next = field('accNew', 'password', 'new-password');
  const mine = h('form', { class: 'bar' }, cur, next, h('button', { class: 'primary' }, t('accPassword')));
  mine.addEventListener('submit', (ev) => { ev.preventDefault(); act('POST', '/account/password', { current: cur.value, password: next.value }, () => { cur.value = ''; next.value = ''; }); });

  let manage = null;
  if (list) {
    const name = field('accName', 'text', 'off'), pass = field('accNew', 'password', 'new-password');
    const admin = h('input', { type: 'checkbox', id: 'newadmin' });
    const add = h('form', { class: 'bar' }, name, pass, h('label', { for: 'newadmin' }, admin, ' ', t('accAdmin')), h('button', { class: 'primary' }, t('accCreate')));
    add.addEventListener('submit', (ev) => { ev.preventDefault(); act('POST', '/accounts', { name: name.value, password: pass.value, admin: admin.checked }, accountsView); });
    const rows = list.map((a) => h('div', { class: 'row' }, h('span', { class: 'grow' }, a.name), a.admin ? h('span', { class: 'chip' }, t('accAdmin')) : null,
      h('button', { type: 'button', onclick: () => act('PUT', '/accounts/' + a.id, { admin: !a.admin }, accountsView) }, t(a.admin ? 'accRemoveAdmin' : 'accMakeAdmin')),
      h('button', { type: 'button', onclick: () => { const p = prompt(t('accNew')); if (p) act('PUT', '/accounts/' + a.id, { password: p }, accountsView); } }, t('accPassword')),
      h('button', { type: 'button', onclick: () => { if (confirm(`${t('accDeleteAsk')} ${a.name}?`)) act('DELETE', '/accounts/' + a.id, undefined, accountsView); } }, t('accDelete'))));
    manage = [h('div', { class: 'list' }, rows), h('h2', null, t('newAccount')), add];
  }
  show(settingsTabs('accounts'), h('h1', null, t('accounts')), h('p', { class: 'muted' }, t('accountsHelp')), manage, h('h2', null, t('accMine')), mine, say);
}

const IMPORT_STEPS = { sections: 'impStepSections', movies: 'impStepMovies', episodes: 'impStepEpisodes', tracks: 'impStepTracks',
  playlists: 'impStepPlaylists', matching: 'impStepMatching', ids: 'impStepIds' };

/** Importar de Plex lo visto, las notas y las playlists (solo administradores: el servidor hace la petición a la dirección dada). */
async function importView() {
  renderNav('');
  const who = me ?? await api('/me');
  if (!who?.admin) return show(settingsTabs('import'), h('h1', null, t('importPlex')), h('p', { class: 'muted' }, t('adminOnly')));
  const url = h('input', { type: 'url', placeholder: 'http://192.168.0.10:32400', autocomplete: 'off', spellcheck: 'false', 'aria-label': t('plexUrl') });
  const token = h('input', { type: 'password', autocomplete: 'off', spellcheck: 'false', 'aria-label': t('plexToken') });
  const opt = (label, checked = true) => { const c = h('input', { type: 'checkbox', checked }); return [c, h('label', { class: 'opt' }, c, ` ${label}`)]; };
  const [cWatched, lWatched] = opt(t('impWatched')), [cRatings, lRatings] = opt(t('impRatings')), [cLists, lLists] = opt(t('impPlaylists'));
  const go = h('button', { type: 'button', class: 'primary' }, t('impStart'));
  const out = h('div', { class: 'importout' });
  let timer = 0;

  const count = (label, c) => h('li', null, h('b', null, `${label}: `), `${c.applied} ${t('impNew')} · ${c.matched} ${t('impFound')} ${c.total}`);
  const paint = (job) => {
    go.disabled = job.state === 'running';
    if (job.state === 'running') {
      const [kind, name] = (job.step ?? 'sections').split(/:(.*)/s);
      return out.replaceChildren(h('p', { class: 'muted', role: 'status' }, `${t('impRunning')} ${t(IMPORT_STEPS[kind] ?? 'impStepSections')}${name ? ': ' + name : ''}`));
    }
    if (job.state === 'failed') return out.replaceChildren(h('p', { class: 'error', role: 'alert' }, t('impErr_' + (job.error ?? 'other')) ));
    if (job.state !== 'done' || !job.report) return out.replaceChildren();
    const r = job.report;
    const lists = r.playlists.map((p) => h('li', null, h('b', null, p.name + ': '),
      p.mode === 'empty' ? t('impEmpty') : `${t(p.mode === 'smart' ? 'impSmart' : 'impFixed')} · ${p.matched}/${p.items} ${t('tracks')}`));
    out.replaceChildren(h('p', { role: 'status' }, h('b', null, t('impDone'))),
      h('ul', { class: 'report' }, count(t('impMovies'), r.movies), count(t('impEpisodes'), r.episodes), count(t('impRatingsRes'), r.ratings)),
      ...(r.playlists.length ? [h('h2', null, t('impPlaylistsRes')), h('ul', { class: 'report' }, lists)] : []),
      r.unmatched.length ? h('details', null, h('summary', null, `${t('impUnmatched')} (${r.unmatched.length})`), h('ul', { class: 'report' }, r.unmatched.map((u) => h('li', null, u)))) : null);
  };
  const poll = async () => {
    if (!out.isConnected) return;
    try { const job = await api('/import/plex'); paint(job); if (job.state === 'running') timer = setTimeout(poll, 1500); }
    catch (e) { if (e instanceof AuthError) throw e; }
  };
  go.addEventListener('click', async () => {
    out.replaceChildren();
    try {
      await sendJson('POST', '/import/plex', { url: url.value.trim(), token: token.value.trim(),
        watched: cWatched.checked, ratings: cRatings.checked, playlists: cLists.checked });
      token.value = '';   // no se guarda ni se deja en pantalla
      clearTimeout(timer);
      paint({ state: 'running', step: 'sections' });
      timer = setTimeout(poll, 800);
    } catch (e) {
      if (e instanceof AuthError) throw e;
      out.replaceChildren(h('p', { class: 'error', role: 'alert' }, t(e.message === '409' ? 'impBusy' : e.message === '400' ? 'impBad' : 'error')));
      if (e.message === '409') poll();
    }
  });
  show(settingsTabs('import'), h('h1', null, t('importPlex')), h('p', { class: 'muted' }, t('importHelp')),
    h('div', { class: 'form' }, h('label', { class: 'field' }, h('span', { class: 'muted' }, t('plexUrl')), url),
      h('label', { class: 'field' }, h('span', { class: 'muted' }, t('plexToken')), token),
      h('div', { class: 'bar' }, lWatched, lRatings, lLists), h('div', { class: 'bar' }, go)), out);
  poll();
}

/** Ajustes de la caché sin conexión y lista de lo guardado (no necesita al servidor: funciona sin cobertura). */
async function offlineView() {
  renderNav('');
  if (!offline.supported) return show(settingsTabs('offline'), h('h1', null, t('offline')), h('p', { class: 'muted' }, t('offlineNo')));
  const s = offline.settings;
  const num = (key, min, max, label) => h('label', { class: 'opt' }, label,
    h('input', { type: 'number', min, max, value: s[key], onchange: (e) => offline.configure({ [key]: e.target.value }) }));
  const live = h('div');
  const paint = async () => {
    const est = await offline.estimate();
    const st = offline.status();
    const list = offline.entries();
    const tracks = list.map((e) => ({ id: e.id, title: e.title, artist: e.artist, album: e.album, albumId: e.albumId }));
    live.replaceChildren(...[
      h('p', { class: 'muted' }, `${t('offlineUsed')}: ${size(offline.usedBytes())} / ${size(offline.budgetBytes())}`,
        est ? ` · ${size(Math.max(0, est.quota - est.usage))} ${t('offlineFree')}` : '',
        st.downloading ? ` · ${t('offlineDownloading')}: ${st.title}` : ''),
      navigator.onLine === false ? h('p', { class: 'muted' }, t('offlineOffline')) : null,
      h('div', { class: 'bar' },
        tracks.length ? h('button', { class: 'primary', onclick: () => startQueue(tracks) }, t('offlinePlayAll')) : null,
        tracks.length ? h('button', { onclick: () => offline.clear() }, t('offlineClear')) : null),
      h('div', { class: 'list' }, list.length ? list.map((e, i) =>
        h('div', { class: 'row', 'data-track': e.id, onclick: () => startQueue(tracks, i) },
          h('span', { class: 'grow' }, title(e.title)), h('span', { class: 'muted' }, e.artist), h('span', { class: 'muted' }, size(e.size)),
          h('button', { type: 'button', onclick: (ev) => { ev.stopPropagation(); offline.remove(e.id); } }, t('offlineRemove'))))
        : [h('p', { class: 'muted' }, t('offlineEmpty'))])].filter(Boolean));
  };
  const off = offline.onChange(() => { if (!live.isConnected) off(); else paint(); });
  show(settingsTabs('offline'), h('h1', null, t('offline')), h('p', { class: 'muted' }, t('offlineHelp')),
    h('div', { class: 'bar' },
      h('label', { class: 'opt' }, h('input', { type: 'checkbox', checked: s.enabled, onchange: (e) => offline.configure({ enabled: e.target.checked }) }), ` ${t('offlineOn')}`),
      num('budgetMB', 50, 50000, t('offlineBudget')), num('ahead', 1, 200, t('offlineAhead')),
      h('label', { class: 'opt' }, h('input', { type: 'checkbox', checked: s.wifiOnly, onchange: (e) => offline.configure({ wifiOnly: e.target.checked }) }), ` ${t('offlineWifi')}`)),
    live);
  paint();
}

const hitHref = { Movie: '#/movie/', Series: '#/show/', Episode: '#/episode/', Artist: '#/artist/', Album: '#/album/' };

async function searchView(q) {
  renderNav('');
  const hits = q ? await api('/search?q=' + encodeURIComponent(q)) : [];
  const rows = hits.map((x) => x.kind === 'Track'
    ? h('div', { class: 'row', onclick: () => startQueue([{ id: x.id, title: x.title, artist: x.subtitle ?? '' }]) },
        h('span', { class: 'n' }, '♪'), h('span', null, title(x.title)), h('span', { class: 'muted' }, x.subtitle ?? ''))
    : h('a', { class: 'row', href: hitHref[x.kind] + x.id },
        h('span', { class: 'n muted' }, x.kind), h('span', null, title(x.title)), h('span', { class: 'muted' }, x.subtitle ?? '')));
  show(h('h1', null, `${t('results')}: ${q}`), h('div', { class: 'list' }, rows.length ? rows : [empty()]));
}

async function loginView(wrong) {
  renderNav('');
  const st = await fetch('/api/status', { credentials: 'same-origin' }).then((r) => r.json()).catch(() => null);
  if (st?.authMode === 'hub') return show(h('div', { class: 'login' }, h('h1', null, t('login')),
    h('a', { class: 'primary', href: '/login', role: 'button' }, t('hubSignIn'))));
  if (st?.authMode === 'hub-pending') return show(h('div', { class: 'login' }, h('h1', null, t('login')),
    h('p', { class: 'muted' }, t('hubPending'))));
  if (st?.authMode === 'local') {
    const user = h('input', { type: 'text', autocomplete: 'username', autocapitalize: 'none', spellcheck: 'false', 'aria-label': t('user'), placeholder: t('user') });
    const pass = h('input', { type: 'password', autocomplete: 'current-password', 'aria-label': t('password'), placeholder: t('password') });
    const msg = h('p', { class: 'muted', role: 'alert' }, wrong === 'locked' ? t('locked') : wrong ? t('wrongLocal') : '');
    const local = h('form', { class: 'login' }, h('h1', null, t('login')), user, pass, msg, h('button', { class: 'primary' }, t('enter')));
    local.addEventListener('submit', async (ev) => {
      ev.preventDefault();
      const r = await fetch('/api/login', { method: 'POST', credentials: 'same-origin',
        headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ user: user.value, password: pass.value }) });
      if (r.ok) { statusCache = null; route(); } else loginView(r.status === 429 ? 'locked' : true);
    });
    show(local);
    user.focus();
    return;
  }
  const input = h('input', { type: 'password', autocomplete: 'current-password', 'aria-label': t('key') });
  const form = h('form', { class: 'login' }, h('h1', null, t('login')), input,
    wrong ? h('p', { class: 'muted' }, t('wrong')) : null, h('button', { class: 'primary' }, t('enter')));
  form.addEventListener('submit', async (ev) => {
    ev.preventDefault();
    const r = await fetch('/api/login', { method: 'POST', credentials: 'same-origin',
      headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ token: input.value }) });
    if (r.ok) route(); else loginView(true);
  });
  show(form);
  input.focus();
}

// ---- Rutas ----

const routes = [
  [/^#\/?$/, () => kindHome(null)], [/^#\/library\/([^/]+)$/, (id) => libraryView(decodeURIComponent(id))],
  [/^#\/movies$/, () => kindHome('Movies')], [/^#\/shows$/, () => kindHome('Series')], [/^#\/music$/, () => kindHome('Music')],
  [/^#\/movie\/(\w+)$/, movieView], [/^#\/show\/(\w+)$/, showView], [/^#\/episode\/(\w+)$/, episodeView],
  [/^#\/music\/playlists$/, () => libraryView(navFor('Music'), 'playlists')],
  [/^#\/libraries$/, librariesView], [/^#\/accounts$/, accountsView], [/^#\/import$/, importView], [/^#\/offline$/, offlineView], [/^#\/playlist\/(\w+)$/, playlistView], [/^#\/artist\/(\w+)$/, artistView], [/^#\/album\/(\w+)$/, albumView],
  [/^#\/search\/(.*)$/, (q) => searchView(decodeURIComponent(q))],
];

async function route() {
  closeMenu();
  dockVideo();
  if (!meLoaded) loadMe();
  const hash = location.hash || '#/';
  for (const [rx, fn] of routes) {
    const m = rx.exec(hash);
    if (!m) continue;
    try { await loadLibs(); await fn(...m.slice(1)); }
    catch (e) { if (e instanceof AuthError) loginView(false); else show(h('p', null, t('error'))); }
    return;
  }
  show(h('p', null, t('notfound')));
}

// ---- Actualización de la aplicación ----
// El servidor da una «versión web» en /api/status. Si cambia mientras la aplicación está abierta (por ejemplo, instalada
// en el móvil), se recarga sola; si está sonando música espera a que pare y, mientras, ofrece un botón.

let loadedVersion = null, updatePending = false;

async function webVersion() {
  try { return (await (await fetch('/api/status', { cache: 'no-store' })).json()).webVersion ?? null; } catch { return null; }
}

function applyUpdate() {
  if ((!audio.paused && !audio.ended) || (vs && !vs.video.paused && !vs.video.ended)) {
    if (!$('#update')) document.body.append(h('div', { id: 'update', class: 'toast sticky', role: 'status' }, t('updateAvail'), ' ',
      h('button', { class: 'primary', onclick: () => location.reload() }, t('updateNow'))));
    return;
  }
  location.reload();
}

async function checkUpdate() {
  const v = await webVersion();
  if (!v) return;
  if (loadedVersion === null) { loadedVersion = v; return; }
  if (!updatePending && v === loadedVersion) return;
  updatePending = true;
  try { await (await navigator.serviceWorker?.getRegistration())?.update(); } catch { /* sin service worker */ }
  applyUpdate();
}

if ('serviceWorker' in navigator) navigator.serviceWorker.register('sw.js').catch(() => {});

// Caché sin conexión: se cuadra con lo que hay de verdad, y lo guardado por otro usuario de este navegador se borra.
offline.init();
getStatus().then((st) => { if (st) { offline.bindUser(st.user ?? 'local'); authMode = st.authMode; paintUserMenu(); } }).catch(() => {});
checkUpdate();
setInterval(checkUpdate, 5 * 60 * 1000);
document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'visible') checkUpdate(); });
window.addEventListener('online', checkUpdate);

// Safari (iOS e iPadOS) ignora `user-scalable=no`: se corta el gesto de pinza y el doble toque de zoom.
for (const ev of ['gesturestart', 'gesturechange', 'gestureend']) document.addEventListener(ev, (e) => e.preventDefault());
let lastTouchEnd = 0;
document.addEventListener('touchend', (e) => {
  const now = Date.now();
  if (now - lastTouchEnd < 300 && e.target.closest?.('a, button, input, select, textarea, label') === null) e.preventDefault();
  lastTouchEnd = now;
}, { passive: false });
document.addEventListener('touchmove', (e) => { if (e.touches.length > 1) e.preventDefault(); }, { passive: false });

// ---- Menú de usuario: avatar, nombre y opciones. La configuración (bibliotecas, música sin conexión) cuelga de aquí ----

const ME_KEY = 'chibicast.me';
let me = (() => { try { return JSON.parse(localStorage.getItem(ME_KEY)); } catch { return null; } })();
let meLoaded = false, meLoading = false;
const userMenuBox = $('#usermenu');

function closeMenu() {
  const menu = userMenuBox.querySelector('.menu');
  if (!menu || menu.hidden) return;
  menu.hidden = true;
  userMenuBox.querySelector('.userbtn')?.setAttribute('aria-expanded', 'false');
}

function paintUserMenu() {
  if (!me) return userMenuBox.replaceChildren();
  const name = me.name || t('account');
  const menu = h('div', { class: 'menu', role: 'menu', hidden: true },
    h('div', { class: 'who' }, h('b', null, name), h('span', { class: 'muted' }, me.admin ? t('admin') : t('userRole'))),
    h('div', { class: 'label' }, t('settings')),
    h('a', { role: 'menuitem', href: '#/libraries' }, icon('library', 20), t('libraries')),
    h('a', { role: 'menuitem', href: '#/offline' }, icon('download', 20), t('offline')),
    authMode === 'local' ? h('a', { role: 'menuitem', href: '#/accounts' }, icon('account', 20), t('accounts')) : null,
    me.admin ? h('a', { role: 'menuitem', href: '#/import' }, icon('upload', 20), t('importPlex')) : null,
    authMode === 'local' ? h('a', { role: 'menuitem', href: '#', onclick: (e) => { e.preventDefault(); signOut(); } }, icon('close', 20), t('logout')) : null);
  const button = h('button', { type: 'button', class: 'userbtn', 'aria-haspopup': 'menu', 'aria-expanded': 'false',
    'aria-label': `${t('userMenu')}: ${name}`,
    onclick: (e) => { e.stopPropagation(); document.querySelector('body > .menu')?.remove(); menu.hidden = !menu.hidden; button.setAttribute('aria-expanded', String(!menu.hidden)); } },
    h('span', { class: 'uavatar' }, [...name.trim()][0]?.toUpperCase() ?? '?'), h('span', { class: 'uname' }, name), icon('down', 18));
  userMenuBox.replaceChildren(button, menu);
}

async function loadMe() {
  if (meLoading) return;
  meLoading = true;
  try {
    const fresh = await api('/me');
    if (fresh) { me = fresh; meLoaded = true; try { localStorage.setItem(ME_KEY, JSON.stringify(fresh)); } catch { /* nada */ } paintUserMenu(); }
  } catch (e) {
    // Sin sesión: no hay menú. Sin conexión: se deja el último nombre conocido.
    if (e instanceof AuthError) { me = null; meLoaded = false; try { localStorage.removeItem(ME_KEY); } catch { /* nada */ } paintUserMenu(); }
  } finally { meLoading = false; }
}

document.addEventListener('click', (e) => { if (!userMenuBox.contains(e.target)) closeMenu(); });
document.addEventListener('keydown', (e) => { if (e.key === 'Escape') closeMenu(); });
paintUserMenu();

$('#q').placeholder = t('search');
$('#search').addEventListener('submit', (ev) => {
  ev.preventDefault();
  const q = $('#q').value.trim();
  if (q) location.hash = '#/search/' + encodeURIComponent(q);
});
window.addEventListener('hashchange', route);
route();
