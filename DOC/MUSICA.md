# Música: etiquetas y organización en disco

## Etiquetas

- Se leen del propio fichero según su formato (ID3 en MP3, Vorbis/FLAC, MP4 en M4A, WAV, etc.) con **ATL.NET**
  (MIT): título, artista, artista del álbum, álbum, número de pista y disco, año y género. Lo que el fichero no tenga
  se deduce de la ruta (`Artista/Álbum/NN - Título`).
- **Formatos tracker** (`.mod`, `.s3m`, `.xm`, `.it`): se catalogan como música y se leen sus datos con la misma
  biblioteca. Reproducirlos exige renderizarlos a audio en el servidor (por ejemplo con libopenmpt); queda para la
  fase de reproducción.
- No se buscan metadatos de música en servicios externos.
- **Editar** la información de una pista (`CatalogEngine.EditTrackTagsAsync`) **escribe las etiquetas reales del
  fichero** y refleja el cambio en el catálogo; no hay una copia paralela que pueda discrepar. Al escribir, cambian los
  bytes: el servidor actualiza tamaño, fecha y huellas del fichero sin tocar su identificador.
- Los datos se leen cuando el fichero es nuevo o cambia su contenido; un fichero movido conserva los que tenía.

## Organización automática (opcional por biblioteca)

Una biblioteca de música puede declarar una **plantilla** (`Library.Template`). Sin plantilla, el servidor no mueve
nada.

Variables: `${genero}`, `${autor}`, `${año}` (también `${ano}`), `${decada}`, `${titulo}`, `${album}`. Todo lo que
no es una variable es texto literal; `/` separa carpetas y cualquier otro carácter (por ejemplo `-`) va tal cual.

Ejemplo: `${decada}-${genero}/${album}/${titulo}` crea una carpeta `1990-Rock` con la del álbum dentro y el fichero
`titulo.ext` dentro de ésta.

Reglas:
- La extensión del fichero se conserva siempre.
- **Campos desconocidos:** `unknown`; la década desconocida es `xxxx`. La década siempre con cuatro cifras
  (`1990`, `2000`, `0980`).
- **Coincidencias:** si dos ficheros tendrían la misma ruta, el segundo lleva `-<n>` antes de la extensión
  (`titulo-2.mp3`). Quien ya está en una ruta válida (la base o una numerada) se queda: añadir un fichero nuevo no
  reparte los números de nuevo.
- Los valores de las variables nunca crean carpetas (su `/` se sustituye) y los caracteres no válidos en nombres de
  fichero, los nombres reservados y los puntos o espacios finales se sanean.
- Se reorganiza **todo** cuando cambia la plantilla (la biblioteca llega con otra en el siguiente reescaneo), aparece
  un fichero nuevo o se modifican las etiquetas de una pista (`EditTrackTagsAsync`). Es idempotente: sin cambios, no
  se mueve nada.
- Las carpetas que quedan vacías se borran (sin salir de la biblioteca).
- Una plantilla no válida no mueve nada y se informa como problema del escaneo.

### Acompañantes de la música

Los ficheros que no son música ni vídeo y están junto a las pistas se tratan como **acompañantes** y viajan con ellas
(`Companions`, con su tipo: carátula, letra, hoja CUE, lista de reproducción, otro):

- **De pista:** comparten el nombre con una pista (`01 - Canción.lrc`); toman el nombre nuevo de su pista y
  conservan lo que sigue al nombre (`.lrc`, `.es.lrc`).
- **De álbum:** el resto (`cover.jpg`, `.cue`, `.log`, `.m3u`, `.nfo`...); van a la carpeta de la primera pista (por
  disco y número) de la carpeta donde estaban, con su nombre. Si hay coincidencia, `-<n>` antes de la extensión.
- Se ignoran los ocultos (nombres que empiezan por `.`, `@` o `$`). Si algo queda en la carpeta de origen, ésta no se
  borra.
- No están en el catálogo (no tienen identificador): se descubren al planificar. Solo se miran las carpetas que
  contienen pistas directamente (una carátula en la carpeta del álbum con las pistas en `CD1`/`CD2` no se mueve).

### Seguridad del procedimiento

- Cada fichero pasa primero a una zona de paso (`.chibicast/stage/` dentro de la biblioteca) y de ahí a su destino, así
  que no importa el orden ni los intercambios, ni los cambios solo de mayúsculas.
- Antes de mover se escribe un **diario** (`.chibicast/journal.json`). Si el proceso se interrumpe, al reescanear (o
  con `MusicOrganizer.Recover`) se termina lo pendiente.
- **Nunca se sobrescribe nada:** si el destino ya existe, el fichero se queda a salvo en la zona de paso, se informa del
  problema y el diario se conserva.
- Los movimientos son renombrados dentro de la propia biblioteca. No hay vista previa para el usuario: el plan se
  puede calcular sin tocar el disco (`MusicOrganizer.Plan`) para pruebas y diagnóstico.
- Gracias a la identidad por contenido, reorganizar no rompe listas, valoraciones ni progreso.

## Pendiente

- Biblioteca de solo lectura: la organización queda desactivada (hoy fallaría al mover y se informaría).
- Reproducción de los formatos tracker (renderizado a audio).
- Carátulas incrustadas en las etiquetas (lectura y escritura).
