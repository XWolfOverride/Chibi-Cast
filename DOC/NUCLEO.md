# Núcleo del catálogo

`src/ChibiCast.Core` no depende de la web ni de ninguna biblioteca externa.

## Piezas

| Fichero | Qué hace |
|---|---|
| `Model.cs` | Registros: `Library`, `MediaFile`, `Movie`, `Series`, `Episode`, `Artist`, `Album`, `Track`, `CatalogData` (todo serializable) |
| `FileHasher.cs` | Huella rápida (MD5 del primer MiB) y SHA-1 completo |
| `NameParser.cs` | Deduce título, año, temporada, episodio, disco y número de pista a partir de nombres de ficheros y carpetas |
| `LibraryScanner.cs` | Recorre las bibliotecas y las reconcilia con el catálogo anterior: reconoce ficheros movidos, vincula los nuevos a una obra y deduce los datos de las pistas |
| `Snapshot.cs` | Catálogo inmutable en memoria: búsqueda por id, hijos ordenados, variantes, `Search` y `ResolvePath` |
| `CatalogEdits.cs` | Cambios del usuario como funciones puras: fusionar obras, variante preferida, vínculos externos |
| `CatalogStore.cs` | Guarda y lee el JSON: escritura atómica, copia `.bak`, rechazo de otras versiones |
| `CatalogEngine.cs` | Punto de entrada: instantánea vigente sin bloqueos, reescaneo, ediciones y huellas completas, todo en serie |
| `Tags.cs` | Etiquetas de audio (`ITagStore`, implementación con ATL.NET): lectura y escritura reales |
| `MusicTemplate.cs` | Plantilla de organización de música (variables, `unknown`/`xxxx`, saneado de nombres) |
| `Companions.cs` | Acompañantes de la música (carátulas, letras, CUE, listas) |
| `MusicOrganizer.cs` | Plan de movimientos, aplicación con zona de paso y diario, recuperación tras un corte |
| `Text.cs` | `TextFold` (sin acentos ni mayúsculas), `Ids` y `VideoQuality` (resolución deducida del nombre) |

La identidad de ficheros, obras y variantes está en [IDENTIDAD.md](IDENTIDAD.md).

## Estructuras de carpetas reconocidas

Solo se usan para **ficheros nuevos**; después manda el vínculo guardado, así que reorganizar no cambia nada.

- **Películas:** cualquier vídeo, a cualquier nivel: `Título (Año).ext`. Si el nombre no trae año, se mira el de la carpeta.
- **Series:** cada carpeta del primer nivel es una serie: `Serie (Año)/Season NN/… SNNENN título.ext`. También
  `1x02`, o solo el número con la temporada tomada de la carpeta («Season», «Temporada», «S»); «Specials» es la 0.
- **Música:** `Artista/Álbum (Año)/NN - Título.ext`, también `2005 - Álbum`, `CD1`/`Disc 2` dentro del álbum y
  `1-02 - Título`. Las pistas directamente bajo el artista van a un álbum de título vacío.
- Se ignoran nombres que empiezan por `.`, `@` o `$`, y los ficheros ocultos o de sistema.

## Decisiones

- **Los identificadores se asignan, no se derivan** (salvo artistas y álbumes, que se derivan del nombre). El JSON es
  un dato del usuario.
- **Seguridad de rutas:** `ResolvePath` solo devuelve rutas dentro de la carpeta de la biblioteca y de ficheros presentes.
- **Búsqueda:** todas las palabras deben aparecer, sin acentos ni mayúsculas; primero los títulos que empiezan por la
  primera palabra.
- **Biblioteca no disponible** (disco desmontado, carpeta que falta): se informa y se conservan sus datos tal cual.
- **Música:** los datos salen de las etiquetas del fichero (ATL.NET) y, si faltan, de la ruta; solo para ficheros
  nuevos o cuyo contenido cambió. Ver [MUSICA.md](MUSICA.md).

## Límites conocidos

- Un fichero movido cuyo registro aún no tiene SHA-1 se reconoce solo por tamaño y huella rápida (sin verificación completa).
- Reescaneo completo de la carpeta cada vez (se aprovecha tamaño y fecha para no releer ficheros que no cambiaron).
- Sin episodios dobles ni numeración absoluta (anime).
- Las películas con varias partes (`CD1`, `CD2`) aparecen como películas separadas.
- Los datos de usuario (usuarios, listas, progreso) llegan con la fase de usuarios.
