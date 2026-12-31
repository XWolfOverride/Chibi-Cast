# Clientes por dispositivo

Una sola API y, en Android, **una única aplicación** que se adapta al dispositivo. Lo común (modelos, cliente de la
API, reproducción, autenticación, descargas) se comparte; la interfaz cambia según el tipo de pantalla.

| Cliente | Dispositivo | Tecnología | Notas |
|---|---|---|---|
| Web | Navegador de cualquier equipo | HTML/CSS/JS sin framework | Lo sirve el servidor |
| Escritorio | Windows, Linux, macOS | WolfGlue (webview del sistema) | Reutiliza el cliente web |
| Aplicación Android | Móvil, tableta, TV, Google TV, Chromecast con Google TV, Android Auto | Kotlin, Compose, Media3 | Una sola aplicación, interfaces distintas (abajo) |
| Chromecast antiguo | Se envía desde el móvil o la web | Receptor web de Cast | No ejecuta aplicaciones propias |
| DLNA/UPnP | Televisores, altavoces y otros | Servidor UPnP en el servidor | Solo servir medios; sin instalar nada en el destino |

## Interfaces de la aplicación Android

La interfaz se elige por tamaño de ventana y tipo de dispositivo, no por aplicación distinta:

- **Móvil (vertical):** navegación inferior, pantallas de una columna.
- **Pantalla grande o apaisada, incluida la tableta en horizontal y la TV:** una interfaz propia pensada para
  distancia y mando (foco, filas, tarjetas grandes). La tableta en horizontal usa **la misma** que la TV.
- **TV y Chromecast con Google TV:** la misma aplicación con la interfaz grande; entrada por mando a distancia.
- **Android Auto:** lo pone la aplicación del móvil (servicio de biblioteca de medios), solo audio y listas.

## Funciones transversales

- **Descarga sin conexión:** descargas de vídeo y música para ver o escuchar sin red (Media3), con gestión de espacio.
- **Widgets:** reproducción actual y atajo de «continuar viendo» en la pantalla de inicio.
- **DLNA/UPnP:** el servidor se anuncia como servidor de medios y los reproductores UPnP de la red navegan y
  reproducen su contenido. Por ahora solo servir medios (sin controlar reproductores desde la aplicación).
- **Envío a Chromecast:** SDK de Cast desde el móvil y la web hacia el receptor.

## Estructura prevista del código Android

- `core`: modelos, cliente de la API, autenticación, repositorios y descargas (sin interfaz).
- `player`: reproducción con Media3, sesión de medios, Cast y servicio para Android Auto.
- `app`: la aplicación única, con las interfaces por tamaño y la detección de TV.


## Pendiente de verificar

- Requisitos actuales de Google Play para aplicaciones con interfaz de TV y de Android Auto en una misma ficha.
- Qué ofrece Cast hoy para reproducir en el Chromecast antiguo (receptor propio frente al receptor por defecto).

## Descartado por ahora

- Wear OS (reloj), hasta nuevo aviso.
- Controlar reproductores UPnP desde la aplicación (el servidor UPnP solo sirve medios).
