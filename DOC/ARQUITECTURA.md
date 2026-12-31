# Arquitectura

## Piezas

```
 ┌──────────────┐    HTTP/JSON + streams     ┌───────────────────────────────┐
 │ Cliente web  │ ─────────────────────────► │ Servidor (ASP.NET Core)       │
 │ (servido por │                            │  · API REST                   │
 │  el servidor)│                            │  · Catálogo + escáner         │
 └──────────────┘                            │  · Streaming / transcodif.    │
 ┌──────────────┐                            │  · Autenticación (proveedores)│
 │ Cliente      │ ─────────────────────────► │  · Cliente web estático       │
 │ Android      │                            └──────────────┬────────────────┘
 └──────────────┘                                           │
                                          carpetas de medios + ffmpeg
```

## Servidor

- ASP.NET Core en .NET 11, *framework-dependent*, en una imagen Docker que incluye ffmpeg y el cliente web.
- **Sin Native AOT.** AOT se reserva para programas de escritorio portables; un servidor web no lo necesita y se
  beneficia de poder usar reflexión y bibliotecas sin soporte AOT.
- Módulos previstos: biblioteca (escáner y metadatos), catálogo (API de consulta), reproducción (directa y HLS),
  usuarios y sesiones, listas y progreso de reproducción.
- Las carpetas de medios se montan como volúmenes de solo lectura; el estado propio (catálogo, caché de imágenes y de
  transcodificación) va en un volumen de datos.

## Cliente web

- HTML/CSS/JS sin framework ni dependencias, como ficheros estáticos del servidor.
- Habla directamente con la API del servidor; es el cliente por defecto de cualquier instalación.

## Cliente Android

- Kotlin, Jetpack Compose para la interfaz y Media3 (ExoPlayer y `MediaSession`) para la reproducción, incluida la
  música en segundo plano y los controles en la pantalla de bloqueo.
- Usa la misma API que el cliente web.

## Contenido

- Vídeo: películas y series (temporadas y episodios).
- Audio: música (artistas, álbumes, pistas, listas) desde el inicio; audiolibros y podcasts, más adelante.

## Fases propuestas

1. Núcleo sin web: modelos, escáner de carpetas, catálogo y pruebas.
2. API y cliente web: navegar y reproducir (directo y HLS) con un usuario único.
3. Usuarios y proveedores de inicio de sesión (ver `AUTENTICACION.md`).
4. Cliente Android.
5. Listas, progreso, búsqueda y metadatos externos opcionales.

## Datos

Sin base de datos externa: un almacén propio **en memoria con persistencia en JSON**, dentro del proceso.

- **Catálogo** (ficheros, películas, series, discos, pistas, vínculos con fuentes externas): se carga en RAM como
  una instantánea inmutable. **No es regenerable**: guarda los identificadores asignados y las correcciones del
  usuario (ver `IDENTIDAD.md`); se guarda en JSON con escritura atómica, copia previa y un único escritor, y entra en
  las copias de seguridad.
- **Datos de usuario** (usuarios, listas, progreso de reproducción, favoritos, ajustes): también en JSON, con las mismas
  garantías, referidos a los identificadores del catálogo.
- Las lecturas no bloquean; los cambios se serializan.
- Los índices de búsqueda (texto, géneros, artistas) se construyen en memoria al cargar.
- A tener en cuenta: el tamaño del catálogo está limitado por la RAM (bien para bibliotecas personales, incluso muy
  grandes, porque solo se guardan metadatos) y el arranque en frío depende de leer el JSON.
