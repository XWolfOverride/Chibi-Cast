# Servidor y cliente web

`src/ChibiCast.Server` es un ASP.NET Core en contenedor (sin Native AOT) que sirve la API y, desde la misma imagen, el
cliente web de `clients/web` (JavaScript sin framework ni dependencias).

## Configuración

Todo va en `config.json`, dentro de la carpeta de datos (ver `config.example.json`). La única variable de entorno propia
es `CHIBICAST_DATA`, que dice dónde está esa carpeta (en la imagen, `/data`). Allí se guardan también `catalogo.json`
(datos de usuario, no una caché) y su copia `.bak`.

- `libraries`: id estable, nombre, tipo (`Movies`, `Series`, `Music`), ruta y, en música, la plantilla de organización.
  Una biblioteca con varias carpetas usa además `paths` (lista de carpetas extra): cada una se escanea como biblioteca
  interna `<id>-2`, `<id>-3`... pero todas forman **un grupo con el id de la entrada**. Para el usuario, el acceso, la
  barra de navegación y `?library=` existe una biblioteca por entrada de la configuración, con todas sus carpetas. Dos
  entradas separadas, aunque sean del mismo tipo, siguen siendo dos bibliotecas.
- `accessToken`: clave única de acceso (fase 2). Vacía = API abierta, solo para redes de confianza (se avisa al arrancar).
- `localLogin` (por defecto `false`): inicio de sesión con **cuentas locales** (usuario y contraseña) en lugar de la clave
  única; ver «Inicio de sesión con cuentas locales». Si hay un hub configurado, manda el hub.
- `scanIntervalMinutes`: cada cuánto se reescanean las bibliotecas (0 = solo al arrancar y con `POST /api/scan`).
- `ffmpegPath` (por defecto `ffmpeg`) y `maxTranscodes` (2): transcodificación a HLS, ver más abajo.
- `organizeMusic` (por defecto `false`): **la reorganización automática de la música en disco está desactivada**. Mientras
  no sea `true`, las plantillas (`template`) de las bibliotecas se ignoran y no se mueve ningún fichero. El código
  (`DOC/MUSICA.md`) y sus pruebas siguen ahí; se activará cuando se decida.

- `technicalUser`: cuenta técnica para accesos no interactivos (scripts, pruebas, tareas), ver más abajo.
- `hub`: integración con un hub de identidad; solo la usa el host `ChibiCast.Hub`.

## Metadatos

**La interfaz muestra metadatos, nunca nombres de fichero.** El nombre de fichero (y el de la carpeta) solo sirve para
localizar el fichero y para adivinar de qué obra se trata. Lo que se ve de cada película o serie es la ficha de una
fuente externa (título, año, sinopsis, géneros, nota, duración, carátula y fondo; de los episodios, título y sinopsis).
Mientras no haya ficha se muestra el título deducido y limpio del nombre (sin etiquetas de release, calidad, idioma ni
dominios) y el episodio sin ficha se llama «Episodio N». En música mandan siempre las etiquetas del fichero.

- Fuente: TMDB. En `config.json`, `metadata.tmdbKey` (clave de API v3 o token de acceso de lectura v4; las dos
  valen) y `metadata.language` (por omisión `es-ES`; si falta la sinopsis en ese idioma se completa con la inglesa).
  Sin clave no se traen fichas. Se lee al arrancar.
- Un servicio de fondo busca cada película y serie sin ficha por el título deducido y el año, elige el resultado que más
  se parece y guarda la ficha en `metadatos.json` (de la carpeta de datos). Si ninguno se parece se acepta el primero
  marcado como poco fiable (`confidence: low`) para poder revisarlo. Lo que no se encuentra se reintenta a los 7 días.
- Las carátulas y fondos se descargan una vez a `cache/img` y se sirven desde `/api/images/{id}/poster|backdrop`; solo
  se aceptan rutas con la forma de las de TMDB.
- El catálogo (`catalogo.json`) no cambia: la ficha se guarda aparte. Las fichas automáticas se pueden volver a traer,
  pero **`metadatos.json` también guarda las correcciones del administrador** (`confidence: manual`) y las fichas
  escritas a mano: hay que incluirlo en las copias de seguridad, junto a `manual/`.
- **Cómo se busca.** TMDB recibe una sola cadena (`query`, y `year` si se conoce) y la compara con los títulos de cada
  obra (original, traducido y alternativos). No hay etiquetas que mandar aparte, así que `NameGuess.Queries` prepara
  versiones cada vez más limpias del nombre y se prueban en orden hasta dar con una coincidencia fiable: sin
  etiquetas de release, calidad pegada al título (`ToyStory3M1080`), números de lista o de año delante, `cd1`/`cd2`,
  dominios, corchetes de grupos, con las palabras separadas, con el numeral alternativo (`Alien 3` / `Alien III` /
  `Alien³`), el trozo de cada lado de un guion, lo que va entre paréntesis o comillas, y por fin quitando palabras del
  final. Si el título buscado no se parece a ninguno, entre los del mismo año se elige el más votado.
- **Corregir ficha** (solo administradores, botón en la ficha de cada película o serie): buscar otra en TMDB con
  un buscador libre y elegirla (`GET /api/meta/{id}/search`, `PUT /api/meta/{id}/tmdb`), o **escribirla a mano**
  (`PUT /api/meta/{id}/manual`, `multipart/form-data`: título, título original, año, duración, géneros, descripción y,
  opcionales, `poster` y `backdrop` como JPEG, PNG o WebP de hasta 8 MiB, validados por su cabecera, en `<datos>/manual`).
  Una ficha corregida no se vuelve a tocar. `DELETE /api/meta/{id}` la descarta y la detección automática la repite.
  Las fichas dudosas (`confidence: low`) salen marcadas para los administradores, con «Es correcta»
  (`POST /api/meta/{id}/confirm`) para darlas por buenas.
- **Versiones unidas.** Las películas que apuntan a la misma ficha de TMDB (por ejemplo, «Evangelion 2.0» y
  «Evangelion 2.22») se muestran como una sola con todas sus versiones (`MetaView.Groups`). No se unen las partes de una
  misma película (`cd1`, `cd2`, `part 1`…): son trozos, no versiones. Con las series no se hace todavía.

## Carátulas de álbum

`GET /api/covers/{álbum}` sirve la carátula de un álbum: primero una imagen suelta en la carpeta de la pista (`cover`,
`folder`, `front`, `album`, `albumart`, `artwork`, con extensión jpg, jpeg, png o webp, sin distinguir mayúsculas) y, si no
la hay, la incrustada en las etiquetas (ATL.NET). Se mira en las cuatro primeras pistas y solo se admiten JPEG, PNG y
WebP reconocidos por su cabecera y de hasta 8 MiB. El resultado, incluido «no tiene», se guarda en `cache/cover` con
una huella de la primera pista, así que no se abren los ficheros en cada petición y, si la pista cambia, se vuelve a
buscar. Sin carátula la ruta responde 404 y el cliente pone la mascota.

Cada pista, además, muestra **su propia imagen**, la incrustada en el ID3 (o etiquetas equivalentes) de su fichero:
`GET /api/track-covers/{pista}` redirige a `GET /api/cover-blobs/{huella}`, donde la huella es el SHA-1 del contenido. Las
imágenes se guardan una sola vez por contenido (`cache/cover/blob`), de modo que las pistas de un álbum que llevan la
misma imagen la comparten y el navegador la baja una vez (se sirve como inmutable). Si el fichero no tiene imagen, el
cliente usa la del álbum y, si tampoco hay, deja el hueco vacío.

## Usuarios, valoraciones y playlists

Cada usuario tiene un identificador **estable** (`IAccess.UserId`): con el hub de identidad es el *sujeto* que este
da (`hub:<sujeto>`; si no llegara, el nombre), con clave única o sin acceso es `local` y la cuenta técnica es `tecnico`.
Los datos de usuario van en `usuarios.json` (aparte del catálogo; **es un dato del usuario y entra en las copias de
seguridad**): nombre visto por última vez, valoraciones y playlists, siempre por identificador de pista (el del fichero:
sobrevive a mover o renombrar). Un usuario queda registrado la primera vez que usa la API de música.

- **Valoración:** de 1 a 5 estrellas por usuario y pista (`PUT /api/ratings/{pista}` con `{ "stars": 0..5 }`; 0 la
  quita). Las pistas de `/api/albums/{id}` y de las colas llevan la nota de quien pregunta. En el cliente, pulsar la
  nota actual la quita.
- **Playlists:** del usuario que las crea; solo el dueño las cambia. Pueden repetir pistas. Si una pista desaparece
  (fichero ausente) se salta al reproducir, pero sigue en la lista por si vuelve; al reordenar o quitar desde el
  cliente se guarda solo lo visible, así que esas pistas ausentes se pierden.
- **Playlists inteligentes:** guardan reglas y se calculan al abrirlas, **con las valoraciones de quien mira**.
  `match` = `all` o `any`; condiciones `campo operador valor` (máximo 20): texto (`title`, `artist`, `album`, `genre`,
  `format`, `library`) con `contains`, `notcontains`, `equals`, `notequals`, `startswith` (sin distinguir mayúsculas ni
  acentos) y números (`year`, `rating`, esta de 0 = sin valorar a 5) con `eq`, `ne`, `gt`, `ge`, `lt`, `le`; orden
  `artist`, `title`, `album`, `year`, `rating` o `random`; límite opcional (hasta 20 000). Una pista sin año solo cumple
  «año distinto de». Las reglas se validan por lista blanca en el servidor.
- **Compartir:** el dueño comparte una playlist (también inteligente) con usuarios ya conocidos; ellos la ven y la
  reproducen, pero no la cambian, y pueden dejar de verla sin afectar a la del dueño. Solo el dueño ve con quién se comparte.
- **Reproducir toda la biblioteca:** `GET /api/music/tracks` devuelve todas las pistas en orden de biblioteca; el
  cliente las mezcla si se pide.

| Ruta | Descripción |
|---|---|
| `GET /me`, `GET /users` | Usuario actual; otros usuarios conocidos (para compartir) |
| `GET /libraries`, `PUT /libraries/{id}/access`, `PUT /libraries/{id}/share` | Bibliotecas visibles; reparto (administrador); compartir (dueño) |
| `GET /people/{fichero}` | Foto de reparto o equipo |
| `PUT /ratings/{pista}` | Valoración propia |
| `GET /music/tracks?order=random&limit=` | Toda la música como cola |
| `GET/POST /playlists`, `GET/PUT/DELETE /playlists/{id}` | Lista (propias y compartidas), crear (`name`, `tracks` o `rules`), detalle con pistas, renombrar o cambiar reglas, borrar (si no eres el dueño, solo dejas de verla) |
| `PUT/POST /playlists/{id}/tracks` | Reemplazar (orden, quitar) o añadir pistas; no en las inteligentes |
| `PUT /playlists/{id}/share` | `{ "users": ["id", …] }` |

Límites: 500 playlists por usuario, 20 000 pistas por playlist, nombres de hasta 100 caracteres, 50 usuarios al compartir.
El reproductor del cliente tiene anterior, siguiente y mezcla, y publica la pista en la sesión multimedia del sistema
(botones del auricular o del coche).

## Bibliotecas por usuario

Cada biblioteca (una carpeta del servidor que define el administrador en `config.json`) puede repartirse entre
usuarios. El reparto va en `bibliotecas.json` (dato del usuario, entra en las copias de seguridad):

- **Sin ficha, la biblioteca es de todos** (así sigue todo igual hasta que el administrador la reparta).
- **Con ficha:** la ven el **dueño**, los usuarios con quienes la comparte y, si está marcada como *abierta*, todos. El
  administrador las ve siempre.
- El **administrador** decide dueño y «abierta» (`PUT /api/libraries/{id}/access` con `{ "owner", "everyone", "users" }`).
  El **dueño** (o el administrador) la comparte con usuarios ya conocidos (`PUT /api/libraries/{id}/share` con
  `{ "users": [...] }`); no puede cambiar el dueño ni abrirla. Si el administrador comparte una biblioteca que aún no
  tiene ficha, se la queda como dueño y la deja visible solo para esos usuarios. Los usuarios no eligen rutas del disco.
- `GET /api/libraries` devuelve solo las visibles, con dueño, si es abierta y, a quien puede compartirla, con quién.

El filtro es **del servidor y total**: cada petición trabaja con una instantánea del catálogo limitada a las
bibliotecas permitidas (`UserCatalog`, `CatalogEngine.View`), de modo que lo ajeno no existe para el usuario ni en
listas, búsquedas, identificadores, carátulas, fichas, reproducción o transcodificación (404). Las playlists
compartidas y las inteligentes se calculan también sobre lo que ve quien las abre: no filtran pistas de bibliotecas
que no puede ver, y no se pueden meter pistas ajenas en una playlist propia. Los usuarios quedan registrados la primera
vez que hacen una petición autenticada (salvo la cuenta técnica), y solo con ellos se puede compartir.

## Reparto y equipo

La ficha de películas y series lleva, además, **reparto** (hasta 30), **dirección**, **producción** (productor,
productor ejecutivo, coproductor) y, en series, **creadores**, con foto cuando la fuente la tiene. Se piden a TMDB en
una sola petición (`append_to_response=credits`). Las fichas ya guardadas sin reparto se rellenan solas en la siguiente
pasada de metadatos (una petición por obra, sin tocar nada más y solo si la ficha no ha cambiado entretanto); lo que la
fuente no conoce no se vuelve a pedir hasta pasado el plazo de reintento, y las fichas hechas a mano no se tocan.
Las fotos se sirven con `GET /api/people/{fichero}` (solo nombres con la forma de la fuente; se descargan una vez a
`cache/img`). El cliente muestra las líneas de dirección y producción y una tira con foto y personaje.

## Actualización de la aplicación

El cliente es instalable (`manifest.webmanifest`, `sw.js`) y se actualiza solo. Los ficheros de la aplicación se sirven
con `Cache-Control: no-cache` (siempre se revalidan) y el service worker los pide a la red y guarda la última copia, así
que una versión nueva llega en cuanto se recarga y, sin conexión, se abre la última. `GET /api/status` (abierta) incluye
`webVersion`, un resumen del contenido de la carpeta `web`. La aplicación abierta compara esa versión con la que tenía al
cargar al volver a primer plano, al recuperar la conexión y cada 5 minutos: si cambia, se **recarga sola**; si está
sonando música, espera a que pare y mientras ofrece un botón «Actualizar». No hay que reinstalar nada.

### Grupos de carpetas y `?library=`

El reparto (`bibliotecas.json`, `PUT /api/libraries/{id}/access|share`, `GET /api/libraries`) trabaja siempre con el id del
**grupo** (la entrada de la configuración); las carpetas internas `<id>-2`… no se ven ni se pueden repartir por separado.
`/movies`, `/shows`, `/artists` y `/music/tracks` aceptan `?library=<id del grupo>` y devuelven solo lo de esa biblioteca
(siempre dentro de lo que el usuario ya puede ver; un grupo ajeno o inexistente da una lista vacía).

## Visto y no visto

Por usuario, en `usuarios.json` (`watched`: id de película o episodio → fecha). `PUT /api/watched` con
`{ "ids": [...], "watched": true|false }` (máximo 5000; 400 si algún id no es una película o episodio visible). Marcar una
película marca todas sus versiones unidas. Las listas y fichas llevan `watched` (película, episodio) o `unwatched` (serie:
episodios sin ver). El cliente pinta una **esquina iluminada** en la película sin ver y el número de episodios sin ver en la
serie; se marca a mano (ficha, episodio, temporada, serie entera) y solo, al llegar al 90 % o al final del vídeo.

## Importar de Plex

Solo **administradores** (el servidor hace la petición a la dirección indicada), en Configuración → Importar de Plex.
`POST /api/import/plex` con `{ url, token, watched, ratings, playlists }` arranca una tarea en segundo plano (409 si ya hay
una; 400 si la dirección no es http/https o lleva usuario) y `GET /api/import/plex` da `{ state, step, report, error }`. Los
datos van a la cuenta de quien importa. Notas de diseño:

- **Solo lee de Plex y solo añade aquí:** nunca quita lo visto ni pisa una nota que ya exista; repetir la importación no
  duplica nada. El token viaja en una cabecera, no se guarda ni se registra. **El token es opcional:** si el servidor
  Plex permite sin autenticación la red desde la que llega Chibi Cast (ajuste «redes permitidas» de Plex, por ejemplo la
  red propia del contenedor), se deja vacío. Esa red entra con los permisos del propietario: conviene que sea solo la
  del contenedor.
- **Respuestas con bytes que no son UTF-8** (etiquetas antiguas en Latin-1): se leen como texto y solo se sustituye el
  carácter dañado; antes tumbaban la importación entera.
- **Emparejado**, por este orden: (1) por tamaño y nombre de fichero (vale con rutas de Windows y de Linux); si hay varios
  iguales (la misma canción en dos carpetas) gana el que comparte más carpetas, contando desde el final; (2) por
  **identificadores externos** (TMDB, TVDB, IMDb), en películas y en series (el episodio se busca por la serie más temporada
  y número); (3) por título: película por título y año, episodio por serie, temporada y número, pista por artista, álbum y
  título (solo si es único). Los identificadores de Plex se piden con `includeGuids=1` (lista `Guid` y, con el agente
  antiguo, el propio `guid`; los de la serie se leen de la serie y se unen a cada episodio por `grandparentRatingKey`).
  Las fichas solo guardan el de TMDB: los de TVDB e IMDb se piden a TMDB (`external_ids`) al empezar, solo si Plex trae
  alguno de esos, y se recuerdan hasta reiniciar. Con los mismos ficheros en ambos lados casi todo entra por fichero; sin
  ellos, los identificadores salvan gran parte de lo que el título pierde (anime con otro título o numeración).
- **Qué entra:** visto de películas y episodios (con su fecha), notas de las pistas de música (0-10 de Plex → 1-5
  estrellas) y playlists de audio. No hay notas de película o episodio porque la interfaz aún no las usa; las playlists de
  vídeo se omiten.
- **Inteligentes:** las reglas no vienen en la lista de playlists, solo al pedir cada una por separado (`/playlists/{id}`,
  campo `content`, con la forma `library://x/directory/<todo codificado>` y los operadores codificados otra vez). Se convierten
  a reglas (`userRating`/`track.userRating`, `year`, `title`, `artist.title`, `album.title`; `=`, `!=`, `>>`, `<<`; `sort`;
  «todas las pistas» sin filtros) y se quedan inteligentes **solo si las reglas dan exactamente las mismas pistas que Plex**; si
  no (agrupaciones, fechas relativas como «último mes», `limit`), se importan como lista fija. Las notas de Plex van de 1 a 10
  (medias estrellas; -1 = sin nota) y aquí de 1 a 5: la nota x vale `ceil(x/2)` estrellas. Se actualizan al repetir
  (`Playlist.Source` = `plex:<clave>`) sin tocar las del usuario.
- El informe da cuántos se marcaron, cuántos se encontraron aquí y hasta 25 ejemplos sin emparejar.

## Menú de usuario y configuración (cliente web)

A la derecha de la cabecera hay un menú con avatar (inicial del nombre), nombre y desplegable. El nombre sale de
`GET /api/me` (se recuerda el último para que el menú siga disponible sin conexión). De él cuelga la sección
**Configuración**, con las pestañas **Bibliotecas** (`#/libraries`), **Sin conexión** (`#/offline`), **Cuentas**
(`#/accounts`, solo con cuentas locales) e **Importar de Plex** (`#/import`, solo administradores); no están en la barra
principal. Con cuentas locales el menú trae también **Cerrar sesión**. Cierra al pulsar fuera, con Escape o al navegar.

### Barra de bibliotecas y pantallas estrechas

La barra principal tiene **una entrada por biblioteca dada de alta** que ve el usuario (`GET /api/libraries`, en el orden de
la configuración), no por tipo: `#/library/<id>` abre la cuadrícula de películas, la de series o la música (artistas y
`playlists`, que son del usuario y no de una biblioteca) según su tipo. `#/`, `#/movies`, `#/shows` y `#/music` llevan a la
primera biblioteca. Las fichas resaltan la última biblioteca vista de su tipo. La cabecera es de **una sola fila**: si las
bibliotecas no caben, se agrupan en un desplegable con la actual como etiqueta (`fitNav`, al cambiar el tamaño); por debajo
de 34 rem se oculta también el nombre de la marca. **Zoom con los dedos desactivado** (`viewport` con `user-scalable=no`,
`touch-action` y bloqueo de los gestos en JS, porque iOS ignora `user-scalable`).

## Vídeo en la barra, modo reproducción y carátulas (cliente web)

- **El vídeo solo se ve en una ventana de reproducción** (`vmode` en `app.js`), que ocupa lo máximo posible de la ventana
  (`object-fit: contain`). La ficha de una película o episodio **no lleva el vídeo incrustado**: tiene un botón **Reproducir**
  (más la calidad y la versión) que abre esa ventana y empieza a reproducir. Pulsar la barra inferior abre **la misma ventana**.
  Arriba lleva los controles (minimizar, ventana flotante, pantalla completa, cerrar), que se ocultan solos; «atrás» o Escape
  minimizan.
- **Una sola reproducción de vídeo** en toda la aplicación (`vs`): se crea al pulsar «Reproducir» (mirar otras fichas no
  interrumpe la que suena) y, si ya es la de esa obra, solo se abre la ventana sin reiniciar nada. Al minimizar o cambiar de
  pantalla baja a la **barra inferior**: miniatura, título, pausa, línea de progreso y **✕**. Es siempre el mismo elemento
  `<video>` movido de sitio (sigue sonando sin cortes). Si no se había empezado o ya terminó, se descarta. Solo suena una cosa a
  la vez: empezar música cierra el vídeo y al revés. La **✕** cierra la reproducción (en música, vacía también la cola); no solo pausa.
- **Ventana flotante (Picture-in-Picture):** botón en la ventana de reproducción (API estándar del navegador; en
  Safari, `webkitSetPresentationMode`). Donde el navegador lo permite (Chrome 134 o posterior) se pide además la entrada
  automática al cambiar de pestaña o aplicación mientras suena el vídeo (`enterpictureinpicture` de Media Session).
- **Carátulas:** pulsar la carátula de una ficha (película o serie) o de la cabecera de un álbum la muestra a tamaño
  completo, con un zoom desde la miniatura; se cierra pulsando, con Escape o al navegar.

## Pantalla «Reproduciendo» (cliente web)

`clients/web/nowplaying.js` es una capa sobre la aplicación (no una ruta: la música no se corta al abrirla o cerrarla),
pensada para ponerla a pantalla completa en tableta o televisión. Se abre con el botón de expandir, la carátula o el
título del reproductor pequeño; «atrás» (también el del mando de la tele) y Escape la cierran.

- **Carátula cuadrada de 80vmin** (el 80 % del alto o del ancho, lo que llegue antes); en horizontal los datos van a la
  derecha, en vertical debajo. Fondo con la propia carátula desenfocada. Sin carátula, la mascota.
- **Datos:** título, artista, álbum y valoración (las estrellas se pueden puntuar). **Controles:** barajar, anterior,
  reproducir/pausa, siguiente y repetir (no / todo / una), barra de progreso con tiempos y **volumen** (se recuerda).
  Los controles se dimensionan según el ancho disponible (container queries) con tope por el lado menor de la pantalla.
- **Pantalla completa** con el botón de arriba a la derecha (donde el navegador lo permite) y pantalla encendida mientras
  está abierta (Wake Lock). En iPhone y iPad el sistema gobierna el volumen: la página no puede cambiarlo, y por eso
  el deslizador **no se muestra** allí (se usan los botones físicos).
- **Iconos:** todos son SVG en línea (`icons.js`, rejilla de 24, color del texto): sin emojis ni caracteres de fuente.
  Las estrellas de valoración y las marcas del reproductor pequeño también.

## Música sin conexión (cliente web)

`clients/web/offline.js` guarda canciones enteras en el dispositivo (Cache Storage, `chibicast-audio`) y las reproduce
desde allí con una URL de `blob:`, así que **no depende del service worker**. Todo es del cliente; el servidor solo
sirve `GET /api/stream/{id}` como siempre (una petición sin `Range` devuelve el fichero entero).

- **Presupuesto en MB** (500 por defecto, de 50 a 50 000). Al llenarse se expulsan las canciones usadas hace más tiempo,
  salvo la que suena y las que están a punto de sonar; si una canción no cabe, no se guarda ni se expulsa nada por ella.
- **Descarga por adelantado:** mientras suena la cola (o al barajarla) se bajan las siguientes (30 por defecto), de una
  en una, y se para al llenarse el espacio, al perder la conexión o, si se marca, con datos móviles. Al volver la
  conexión continúa. La que suena no se descarga: se oye del servidor.
- **Sin conexión:** si una pista falla, salta a la siguiente guardada. La pantalla «Sin conexión» muestra el uso, el
  espacio libre del dispositivo, los ajustes y la lista de lo guardado (se puede reproducir y quitar sin servidor).
- **Privacidad:** el índice está en `localStorage`; si en el mismo navegador entra otro usuario, lo guardado por el
  anterior se borra. Se pide al navegador almacenamiento persistente para que no lo limpie por su cuenta.
- Las carátulas y la lista de la biblioteca no se guardan: sin conexión solo funciona la pantalla «Sin conexión».

## iPad y iPhone (pantalla de inicio)

Al añadir la aplicación a la pantalla de inicio, iOS usa `ios/touch-icon-*.png` (iconos opacos de 120 a 180 px, sin
transparencia: iOS rellena de negro lo transparente) y, al arrancar, la imagen `ios/splash-<ancho>x<alto>[-landscape].jpg`
que corresponde al modelo de iPad (`apple-touch-startup-image` con consulta por tamaño en puntos y factor 2, vertical y
horizontal; iPad Pro 12,9", Pro 11", Air, 10,2", mini). La imagen es la mascota centrada sobre el color de fondo, con los
bordes difuminados. Se generan con `gfx/make-ios-assets.ps1` (PowerShell y System.Drawing) a partir de
`gfx/mascota-512.png`. Un iPad nuevo con otro tamaño necesita su pareja de tamaños en `index.html`; sin ella, iOS
muestra pantalla en blanco al arrancar, pero la aplicación funciona.

## Cuenta técnica

Entra con `Authorization: Bearer <clave>` (nunca por cookie), tanto con la clave única como con el hub. Se configura en
`technicalUser` (`enabled`, `token`, `admin`) y **su estado se lee del `config.json` cada vez que se usa** (se mira la
fecha del fichero como mucho una vez por segundo): activarla, desactivarla o cambiar la clave no exige reiniciar. Reglas:
- Desactivada por defecto, y una clave de menos de 24 caracteres no se admite nunca.
- Solo lee, salvo `admin: true` (reescanear).
- Si el fichero queda a medias o con un error, se conserva la última configuración válida.

## Inicio de sesión con un hub de identidad

`ChibiCast.Hub` es un host aparte que añade a `ChibiCast.Server` el alta delegada y el inicio de sesión OpenID Connect
mediante `Creep.Id` (proyecto externo; por eso el servidor sin hub sigue compilando por sí solo). Sin sección `hub` en
`config.json` se comporta como el servidor normal.

- Al arrancar pide el alta al hub (la dirección `appUrl` debe ser pública, HTTPS y alcanzable por el hub); un
  administrador la aprueba y elige los grupos que pueden entrar. Las credenciales quedan en `hub.json`, en la carpeta de datos.
- Entra quien el hub deje; es administrador (puede reescanear) quien llegue con el grupo `admin`.
- Mientras no esté dada de alta, la API responde 401 y `/api/status` dice `"authMode": "hub-pending"`.
- Detrás de un proxy inverso en la misma máquina: publicar el contenedor solo en `127.0.0.1` (el host confía en
  `X-Forwarded-*`) y dejar pasar `/.well-known/id-app/`.

## Inicio de sesión con cuentas locales

Para quien no tiene un hub de identidad: `"localLogin": true` en `config.json` (y sin sección `hub`). Las cuentas van en
`cuentas.json` de la carpeta de datos (**entra en las copias de seguridad**, y en Linux se crea con permisos 600):
- Cada cuenta tiene un nombre (letras, números y `. _ @ -`, hasta 32, único sin distinguir mayúsculas), un rol (administrador
  o no) y la contraseña **solo como resumen** (PBKDF2-SHA256, 310 000 iteraciones y sal propia); mínimo 8 caracteres.
- La sesión es una cookie cifrada con las claves de `keys/` (`HttpOnly`, `SameSite=Strict`, 30 días con renovación) que lleva
  el identificador de la cuenta y una marca de su contraseña: **al cambiar o reiniciar la contraseña se cierran las demás
  sesiones de esa cuenta**; al borrar la cuenta, también. Cada cuenta es un usuario distinto (`local:<id>`) para lo visto,
  las notas, las playlists y el reparto de bibliotecas.
- **Límite de intentos:** 5 fallos seguidos con un nombre lo bloquean 5 minutos (`429` con `Retry-After`), y si fallan 60 en
  10 minutos se frena todo el acceso un minuto. No se mira la dirección del cliente (detrás de un proxy sería la del proxy).
- **La primera cuenta** se crea con la línea de comandos, en la misma carpeta de datos que el servidor (en Docker, dentro del
  contenedor; la contraseña se pide dos veces sin mostrarla, o se lee de la entrada estándar si viene redirigida):
  `dotnet ChibiCast.Server.dll user add <nombre> --admin`, y también `user list`, `user passwd <nombre>` y `user remove <nombre>`
  (el último administrador no se puede borrar). Sin ninguna cuenta nadie entra, y se avisa al arrancar.
- Los administradores crean, borran y reinician cuentas desde **Configuración → Cuentas**; cada usuario cambia la suya
  (con la actual) y cierra sesión desde el menú. La cuenta técnica sigue entrando por `Authorization: Bearer`, pero **no**
  puede gestionar cuentas.
- Convive con el hub: el host `ChibiCast.Hub` con sección `hub` usa el hub y deja `localLogin` sin efecto.
- Detrás de un proxy inverso la cookie solo lleva `Secure` si el servidor ve HTTPS: el host `ChibiCast.Hub` confía en
  `X-Forwarded-*`; el servidor suelto no, así que allí conviene terminar TLS en el propio servidor o usar el host Hub.

## API (`/api`)

| Ruta | Descripción |
|---|---|
| `GET /status` | Estado, modo de acceso (`none`, `token`, `local`, `hub`, `hub-pending`), usuario y si es administrador (abierta) |
| `POST /login` | `{ "token": "…" }` con clave única; `{ "user": "…", "password": "…" }` con cuentas locales (`401`, o `429` si está bloqueado). Fija una cookie `HttpOnly`, `SameSite=Strict` |
| `POST /logout` | Cierra la sesión (solo cuentas locales) |
| `GET/POST /accounts`, `PUT/DELETE /accounts/{id}` | Gestión de cuentas locales, solo administradores (`409` `exists`/`lastAdmin`, `400` `name`/`password`/`self`); nunca devuelven el resumen de la contraseña |
| `POST /account/password` | `{ "current", "password" }`: cambia la contraseña propia y mantiene la sesión |
| `GET /libraries`, `POST /scan`, `GET /search?q=` | Bibliotecas (una por entrada de la configuración), reescaneo, búsqueda |
| `GET /movies?library=`, `/movies/{id}` | Películas; el detalle incluye las variantes (la mejor primero) y si están vistas |
| `GET /shows?library=`, `/shows/{id}`, `/episodes/{id}` | Series, episodios, variantes, vistos |
| `GET /artists?library=`, `/artists/{id}`, `/albums/{id}` | Música |
| `PUT /watched` | Marca o desmarca como vistas películas y episodios |
| `POST /import/plex`, `GET /import/plex` | Importación desde Plex (administradores) |
| `GET /stream/{id}?variant=` | Fichero original con rangos de bytes; sin `variant`, la variante por defecto |
| `POST /hls/{id}?variant=&height=` | Inicia (o reutiliza) una transcodificación y devuelve `{ "url": "/api/hls/<sesión>/index.m3u8" }`; `height` 0 u omitido = la del original; 501 sin ffmpeg, 502 si no llega a producir nada |
| `GET /hls/{sesión}/{fichero}` | Lista y segmentos de esa sesión (nombres validados estrictamente) |

Las respuestas nunca llevan rutas del servidor. La clave también se acepta como `Authorization: Bearer`, y el cliente web
usa la cookie porque `<video>` y `<audio>` no pueden enviar cabeceras.

## Transcodificación HLS

- ffmpeg convierte a H.264 + AAC estéreo, segmentos MPEG-TS de 6 s, a la altura pedida (nunca ampliando). La imagen de
  Docker lo incluye; fuera de Docker hace falta tenerlo instalado (si no está, `GET /status` dice `"hls": false` y el
  servidor avisa al arrancar).
- Una sesión por (fichero, altura), identificada por un código aleatorio: el cliente nunca ve rutas. Se reutiliza si se
  vuelve a pedir; se para y se borra tras 5 minutos sin peticiones; `maxTranscodes` limita las simultáneas (expulsa la
  más antigua). Los restos se borran al arrancar. Cache en `<datos>/cache/hls`.
- El cliente web reproduce el original por defecto y ofrece «HLS 1080p/720p/480p»; si el navegador no puede con el
  original, lo reintenta solo por HLS. Safari y los navegadores de Android lo reproducen de serie; en los demás hace
  falta `clients/web/vendor/hls.min.js` (hls.js, no incluido: se descarga aparte y se deja ahí).

## Límites actuales

- Con clave única todos son el mismo usuario (`local`) y administrador; con el hub hay un usuario por persona y el
  reparto de bibliotecas tiene sentido. La música sin conexión es solo del cliente web (ver «Música sin conexión»); falta en
  Android.
- La lista HLS es de tipo «evento» (crece mientras ffmpeg avanza): se puede ver desde el principio, pero adelantar
  más allá de lo ya convertido no es posible hasta que llegue. Sin subtítulos ni elección de pista de audio todavía.
- Sin aceleración por hardware (solo libx264 en CPU). Los trackers siguen sin reproducirse (renderizado a audio).
- Las pruebas automáticas usan un ffmpeg simulado. Los argumentos se han probado con un ffmpeg real (5.1) sobre un vídeo
  con audio AC-3 5.1: salen H.264 y AAC estéreo, con lista y segmentos correctos. Falta una prueba de extremo a extremo
  (servidor y navegador) con ffmpeg real.
- Sin HTTPS propio: se espera detrás de un proxy inverso (la cookie se marca `Secure` si la petición es HTTPS).
