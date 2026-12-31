# Identidad de ficheros, obras y variantes

La biblioteca se puede reorganizar en disco en cualquier momento (a mano, o por el servidor en música), así que **la
ruta no identifica nada**. La identidad la da el contenido y se asigna al ver un fichero por primera vez.

## Consecuencia: el catálogo deja de ser regenerable

Los identificadores se asignan (aleatorios, 16 caracteres hexadecimales) y se guardan en el JSON, junto con los
vínculos con metadatos externos y las correcciones del usuario. **El JSON del catálogo es ahora un dato del usuario**,
no una caché: se guarda con escritura atómica y copia `.bak`, y entra en las copias de seguridad. Perderlo no rompe la
biblioteca (se vuelve a escanear), pero se pierden vínculos, correcciones y los identificadores a los que apuntan listas
y progreso.

## Ficheros (`MediaFile`)

Cada fichero de vídeo o audio tiene un registro con: identificador, biblioteca, ruta relativa, tamaño, fecha de
modificación, **huella rápida** (MD5 del primer 1 MiB; el tamaño se compara aparte), **SHA-1 del fichero completo**
(se calcula en segundo plano, puede estar vacío al principio) y la obra a la que está vinculado.

Al reescanear, cada fichero encontrado se resuelve así:

1. **Misma ruta que un registro conocido:** es el mismo fichero (conserva identificador). Si cambió el tamaño o la
   fecha, se recalcula la huella rápida; si el contenido cambió, se borra el SHA-1 y el fichero se considera «tocado»
   (en música se vuelven a leer sus datos).
2. **Ruta nueva:** se calcula su huella rápida y se busca entre los registros cuyo fichero ya no está en su ruta,
   con el mismo tamaño y huella.
   - Si hay candidatos con SHA-1 conocido, se calcula el SHA-1 del fichero nuevo y se elige el que coincide. Si ninguno
     coincide, es un fichero nuevo.
   - Si el candidato no tiene SHA-1 todavía, se acepta la coincidencia por huella rápida y tamaño (se avisa en la
     documentación: es el único caso sin verificación completa).
   - Si coincide, el fichero **conserva identificador, vínculo y metadatos**: es un movimiento o renombrado.
3. **Sin coincidencia:** fichero nuevo con identificador nuevo.
4. **Registros cuyo fichero no aparece:** quedan como **ausentes** (con fecha) y se ocultan, por si el disco no está
   montado o el fichero vuelve. Se eliminan al pasar el plazo de retención (30 días por omisión).

Las bibliotecas cuya carpeta no existe en el escaneo (disco desmontado) no se tocan: sus registros se conservan tal
cual y se informa del problema. Una biblioteca que se quita de la configuración pierde sus datos.

Dos copias idénticas en rutas distintas son dos ficheros distintos (cada uno con su identificador) que se agrupan
como variantes de la misma obra.

## Obras (películas y episodios) y variantes

- Una **obra** es lo que el usuario quiere ver (una película, un episodio); un **fichero** es una variante de ella.
- Al ver un fichero nuevo se deduce su obra del nombre y la carpeta (título, año, serie, temporada, episodio) y se
  busca una obra existente con la misma **clave de coincidencia**: si la hay, el fichero se une a ella como variante;
  si no, se crea. El vínculo fichero→obra **se guarda**: mover un fichero no lo vuelve a deducir.
- Una película sin año se une a una película con el mismo título si hay una sola.
- Las claves de coincidencia de una obra son una lista: al fusionar dos obras a mano, la absorbida deja sus claves
  como alias, para que sus ficheros futuros se unan a la misma.
- **Variantes:** al reproducir se elige una por defecto (la preferida del usuario si la hay; si no, la de mayor
  resolución, deducida del nombre, y luego la mayor). El usuario puede abrir la sección de variantes y elegir otra, o
  fijar una preferida.
- **Fusionar y separar** obras a mano y **vincular** con fuentes externas (`tvdb`, `tmdb`...) se guardan en la propia
  obra (`External`). La consulta a esas fuentes se hace desde un proveedor (fase de metadatos): aquí solo se guardan los
  identificadores.

## Música

Sin búsqueda de metadatos en servicios externos. Los datos salen de las etiquetas del fichero (ID3, Vorbis, MP4...) y
al editar se escriben en las etiquetas reales. La pista **es** su fichero (mismo identificador). Artista y álbum se
agrupan por nombre (su identificador sale del nombre, así que no cambian si se mueven los ficheros). Ver
`DOC/MUSICA.md`.

Los datos de una pista salen de sus etiquetas (o, si faltan, de la ruta) solo cuando el fichero es nuevo o
cambia su contenido; un fichero movido conserva los que tenía.

## Datos que dependen de los identificadores (y cómo endurecerlo)

Valoraciones de 1 a 5 estrellas, listas de reproducción normales e inteligentes, progreso y favoritos se referirán a
estos identificadores, así que perder o corromper el catálogo tiene un coste real. Ideas para endurecerlo (pendientes,
en orden de valor):

1. **Referenciar también por contenido:** guardar junto a cada referencia el SHA-1 del fichero. Si se pierde el
   catálogo, tras un reescaneo se reenlazan las referencias por SHA-1 (las pistas editadas por el servidor cambian de
   SHA-1; el servidor puede dejar constancia del anterior).
2. **Copias del catálogo y de los datos de usuario:** varias generaciones rotatorias (no solo el `.bak` de la última
   escritura) y un volcado periódico en un formato legible.
3. **Identificador dentro del propio fichero** (música: una etiqueta propia; vídeo: sidecar o etiqueta del
   contenedor), con cuidado: es modificar ficheros del usuario.
4. **Las listas inteligentes son reglas, no listas de identificadores:** no dependen de ellos; solo las listas normales,
   las valoraciones y el progreso.
