# Autenticación

El inicio de sesión se diseña como una **capa de proveedores intercambiables**, para que el servidor no dependa de un
único origen de identidad.

## Modelo

- El servidor tiene su propia noción de usuario (identificador interno estable, nombre y rol).
- Cada **proveedor** sabe autenticar a una persona y devuelve un identificador externo estable (`proveedor:sujeto`).
- El enlace entre una cuenta del servidor y una identidad externa es **explícito**: nunca se unen cuentas por
  coincidencia de correo.
- Varios proveedores pueden estar activos a la vez; el administrador activa y configura cada uno.

## Proveedores

| Proveedor | Estado |
|---|---|
| OpenID Connect genérico (cualquier emisor; el primero, un hub propio) | Previsto primero |
| Usuarios locales (usuario y contraseña): una lista sencilla, para quien no tenga hub; con hub se usa el hub | **Hecho** (`localLogin`; ver `DOC/SERVIDOR.md`) |
| Otros (por ejemplo, proveedores sociales) | Después, sin cambiar la interfaz interna |

## Sesiones y clientes

- Cliente web: sesión por cookie, la crea el servidor tras el inicio de sesión del proveedor.
- Cliente Android: flujo OpenID Connect con PKCE mediante navegador del sistema, y token propio del servidor para la
  API.

## Por decidir

- Formato y caducidad de los tokens para clientes que no son el navegador.
- Roles y permisos por biblioteca (por ejemplo, quién ve qué colecciones).
