# Chibi Cast

<p align="center"><img src="gfx/mascota-512.png" alt="Mascota de Chibi Cast" width="256"></p>

Servidor multimedia personal y autoalojado: películas, series y **música** en una sola biblioteca, con cliente web
incluido y cliente Android. Un ecosistema de tres piezas:

| Pieza | Qué es | Tecnología |
|---|---|---|
| **Servidor** | Cataloga las carpetas de medios, sirve y transcodifica, gestiona usuarios y listas | C# .NET (ASP.NET Core) en Docker |
| **Cliente web** | Cliente por defecto: lo sirve el propio servidor, sin instalar nada | HTML/CSS/JS sin framework |
| **Cliente Android** | Aplicación nativa con reproducción en segundo plano y envío a pantalla | Kotlin, Jetpack Compose, Media3 |

> Nombre provisional del proyecto.

## Estado

Núcleo del catálogo hecho (identificación de ficheros por contenido, variantes, búsqueda y persistencia JSON) con
pruebas. Servidor con API y cliente web básicos; aún sin Android ni escritorio. El detalle está en [DOC/](DOC/).

## Ideas principales

- **Biblioteca unificada**: vídeo (películas y series) y audio (música, y más adelante audiolibros y podcasts).
- **Servidor autónomo en Docker**: una sola imagen con el servidor y el cliente web; el cliente web habla
  directamente con la API del servidor.
- **Inicio de sesión intercambiable**: usuarios locales y proveedores externos (OpenID Connect) como piezas
  enchufables; el primero previsto es un hub OpenID Connect.
- **Transcodificación bajo demanda** con ffmpeg cuando el cliente no puede reproducir el original.

## Compilar y ejecutar

El servidor es una aplicación web: se publica *framework-dependent* y se ejecuta en Docker (no usa Native AOT, que
queda para los programas de escritorio portables).

```
dotnet build        # SDK de .NET 11
dotnet test
dotnet run --project src/ChibiCast.Server
```

El servidor lee su configuración de `config.json` en la carpeta de datos (ver `config.example.json`; la variable
`CHIBICAST_DATA` dice dónde está). Sin hub, el acceso es una clave única o una cuenta técnica (`DOC/SERVIDOR.md`).

**Inicio de sesión con un hub de identidad:** `src/ChibiCast.Hub` es un host aparte que añade el alta y el inicio de sesión
OpenID Connect mediante `Creep.Id`, una biblioteca que vive en otro repositorio. Por eso **no está en la solución**: para
compilarlo hay que tener ese repositorio junto a este (`..\Creep`) y publicar `src/ChibiCast.Hub` directamente. El resto
compila por sí solo. Está previsto un inicio de sesión con varios proveedores intercambiables, también con usuarios y
contraseñas locales para quien no tenga hub (`DOC/AUTENTICACION.md`).

## Licencia

MIT.
