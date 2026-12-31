# Chibi Cast — AGENTS.md

Servidor multimedia personal (vídeo y música) con cliente web y cliente Android. Alternativa propia, a medida, a los
servidores multimedia conocidos. **Nombre provisional** (comprobado: libre en GitHub, npm, Docker Hub y Google Play;
dominios `chibicast.com/.app/.dev` sin registrar a 2026-12-27).

## Estado

**Fase 1 (núcleo sin web) hecha y reorientada a identidad por contenido:** `src/ChibiCast.Core` y 130 pruebas
(`dotnet test`). Ficheros con identificador propio que sobrevive a mover o renombrar (huella rápida + SHA-1), obras
(película, episodio) con variantes, vínculos con fuentes externas guardados, etiquetas de música (ATL.NET) con edición
en el propio fichero, organización por plantilla con acompañantes y diario de recuperación, instantánea inmutable con
búsqueda y persistencia JSON atómica. **Fase 2 hecha:** `src/ChibiCast.Server` (API, acceso por clave única, reproducción con rangos) y
`clients/web` (34 pruebas más); ver `DOC/SERVIDOR.md`. Sin Android ni escritorio todavía. **Transcodificación HLS con ffmpeg** hecha (argumentos probados con
ffmpeg real; las pruebas automáticas usan uno simulado). **Reorganización automática de la música desactivada por ahora**
(`organizeMusic: false` en la configuración; el código sigue). **Cuenta técnica** (activable en caliente desde el JSON) y host
`ChibiCast.Hub` (alta e inicio de sesión con el hub de identidad vía `Creep.Id`, referencia externa) hechos y desplegados
en Docker, con nombre público y alta en el hub. **Metadatos (TMDB) hechos** (fichas, carátulas, sinopsis, títulos de
episodio; probado con una clave real: 255 de 269 obras con ficha fiable) y **corrección de fichas** (buscador de
TMDB y ficha a mano con carátula y fondo, solo administradores; películas con la misma ficha unidas como versiones): la
interfaz muestra metadatos, nunca nombres de fichero (`DOC/SERVIDOR.md`).
Biblioteca de **música** activa en el servidor (carátulas de álbum desde la carpeta o las etiquetas). **Siguiente (por
acordar):** edición de etiquetas desde la interfaz, unir también series con la misma ficha, caché sin conexión en
Android. Hecho también: la aplicación se actualiza sola (`webVersion` + service worker), reparto y equipo en las
fichas, música sin conexión en el cliente web, iconos y pantallas de arranque de iPad (`gfx/make-ios-assets.ps1`),
menú de usuario con la configuración y pantalla «Reproduciendo» a pantalla completa (`DOC/SERVIDOR.md`). **Bibliotecas
como grupos** (una entrada de la configuración = una biblioteca con todas sus carpetas; la barra muestra las dadas de alta,
agrupadas en un desplegable si no caben), **visto / no visto** por usuario con esquina iluminada, sin zoom con los dedos e
**importación desde Plex** (visto, notas de música, playlists y playlists inteligentes; solo administradores; solo añade),
**cuentas locales** (usuario y contraseña con hash, sin hub; `localLogin`, `user add` por línea de comandos) y **vídeo en la barra**
(sigue al cambiar de pantalla, modo reproducción, ✕ para cerrar, ventana flotante) con **zoom de carátulas**.

## Compilar y probar

`dotnet build` y `dotnet test` (SDK de .NET 11). El código está en `src/ChibiCast.Core` y las pruebas en
`tests/ChibiCast.Core.Tests`. Detalle del núcleo en `DOC/NUCLEO.md`.

## Decisiones tomadas

- **Backend:** C# / ASP.NET Core, .NET 11, *framework-dependent* y en Docker. **Sin Native AOT**: AOT es para
  programas de escritorio portables; un servidor web puede usar reflexión y bibliotecas sin soporte AOT, y en Docker
  se elige lo que rinda más (valorar ReadyToRun si mejora el arranque).
- **Cliente web por defecto:** HTML/CSS/JS sin framework compartido, servido por el propio servidor desde su
  imagen y conectado directamente a su API. Si necesita una base común (componentes, rutas), será propia del
  proyecto.
- **Cliente Android:** **una única aplicación** (como los servidores conocidos): Kotlin, Compose y Media3. Interfaz
  de móvil en vertical; interfaz grande para TV, Google TV, Chromecast con Google TV y tableta en horizontal (la
  misma); Android Auto lo aporta la aplicación del móvil (solo audio); Chromecast antiguo por envío (receptor
  web). Incluye descargas sin conexión, widgets y servidor DLNA/UPnP (solo servir medios). Wear OS descartado hasta
  nuevo aviso. Ver `DOC/CLIENTES.md`.
- **Cliente de escritorio:** WolfGlue (ventana nativa con el webview del sistema, reutilizando el cliente web).
- **Contenido:** películas, series y **música** desde el principio (no es solo vídeo).
- **Datos:** base de datos propia y embebida, en memoria (RAM) con persistencia en JSON; sin servidor de base de
  datos ni SQLite. **El JSON del catálogo es un dato del usuario**, no una caché: guarda los identificadores, los
  vínculos con fuentes externas y las correcciones (ver `DOC/IDENTIDAD.md`). Usuarios, listas, progreso y favoritos
  irán en JSON propio y se referirán a esos identificadores.
- **Identidad por contenido:** la biblioteca se puede reorganizar en disco y nada se identifica por la ruta. Cada
  fichero recibe un identificador al verse por primera vez; un fichero movido se reconoce por tamaño + MD5 del primer
  MiB y se confirma con el SHA-1 del fichero entero (calculado en segundo plano). Ver `DOC/IDENTIDAD.md`.
- **Variantes:** varios ficheros de la misma película o episodio (mismo título y año, o fusionados a mano) son
  variantes de una obra; se reproduce la preferida o la de mayor resolución salvo que el usuario elija otra.
- **La interfaz muestra metadatos, nunca nombres de fichero** (decisión del autor): el nombre de fichero o carpeta solo
  sirve para localizar el fichero y adivinar sus metadatos; sin ficha se muestra el título deducido y limpio
  (`NameGuess`) y el episodio sin ficha, «Episodio N». Vale para todas las bibliotecas, la música incluida.
- **Metadatos:** películas y series se vinculan a fuentes externas mediante un proveedor (`IMetadataProvider`; TMDB
  hecho, TVDB por si hace falta); la ficha va en `metadatos.json`, aparte del catálogo (y guarda también las correcciones y fichas a mano del
  administrador, que no se pueden volver a traer: entra en las copias de seguridad). **Música:** sin búsqueda externa; se leen las
  etiquetas del fichero con ATL.NET (MIT) y al editar se escriben las etiquetas reales. Se usa biblioteca, no
  escritura propia: manipular ID3, FLAC o MP4 a mano es una fuente de ficheros dañados.
- **Formatos tracker** (MOD, S3M, XM, IT): se catalogan como música; reproducirlos exige renderizarlos a audio
  (libopenmpt u otra), en la fase de reproducción.
- **Organización de música:** opcional por biblioteca, con plantilla (`${decada}-${genero}/${album}/${titulo}`);
  desconocido = `unknown` (década `xxxx`); duplicados con `-<n>` antes de la extensión; se reorganiza todo al cambiar
  la plantilla, añadir ficheros o editar etiquetas. Los **acompañantes** (carátulas, letras, CUE...) viajan con las
  pistas. Sin vista previa para el usuario, pero sí **seguridad del procedimiento**: zona de paso, diario y nada se
  sobrescribe. Ver `DOC/MUSICA.md`.
- **Valoraciones y listas (hechas):** valoración de 1 a 5 estrellas por usuario, playlists normales e inteligentes
  (reglas, calculadas con las notas de quien mira), compartir playlists con otros usuarios y «reproducir toda la
  biblioteca». Van por identificador de pista en `usuarios.json` (`DOC/SERVIDOR.md`). **Bibliotecas por usuario:**
  dueño y usuarios con acceso por biblioteca (`bibliotecas.json`), filtro total en el servidor; sin ficha = de todos.
  **Música sin conexión (cliente web):** presupuesto en MB y descarga de las siguientes de la cola, reproduce desde
  Cache Storage (`clients/web/offline.js`).
- **Autenticación:** capa de proveedores intercambiables (`DOC/AUTENTICACION.md`). Primero OpenID Connect genérico
  (el hub propio); después usuarios locales y otros proveedores.
- **Licencia y autor:** MIT, XWolfOverride.

## Por decidir

- Origen de metadatos y carátulas (etiquetas de los ficheros, NFO, servicios externos opcionales).
- Protocolo de streaming (HLS bajo demanda con ffmpeg, más reproducción directa del original cuando sea posible).
- Estructura del repositorio (`src/`, `clients/web`, `clients/android`, `tests/`).

## Convenciones

- Saltos de línea CRLF (los `.sh` en LF), textos de usuario en español e inglés.
- Pruebas xUnit en `tests/<Proyecto>.Tests`.
- Documentación técnica en `DOC/`.
- Git lo gestiona el autor: no hacer commits ni `push`.
