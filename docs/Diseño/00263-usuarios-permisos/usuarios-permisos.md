# TAREA 00263 — Usuarios y permisos en Conciliador.Web

Pantalla de administración de usuarios y permisos **dentro de la web** (la que se entra por AppHub), para que
un administrador pueda dar y quitar permisos sin abrir el escritorio.

## Por qué

Hoy la web sólo **lee** los permisos. El circuito de AppHub (TAREA 00140) da de alta al que entra con su cuenta
de Microsoft con `Rol='Usuario'` y `PermisosJson='[]'`: **entra bien y no ve nada**, y desde la web no hay forma
de habilitarlo. La única manera es abrir el escritorio (`FormAdminUsuarios`, visible sólo con rol Admin) apuntando
al mismo `conciliador.db`, o editar el SQLite a mano. Para una web que se usa desde el portal eso no sirve.

**RecursosHumanos ya resolvió esto y el Conciliador se alinea.** En RRHH el rol de administrador viene en el token
de AppHub (claim `role`) y se reaplica en cada ingreso, así que quien administra AppHub administra RRHH, y su
pantalla de usuarios asigna las «funciones». El Conciliador hoy no lee ese claim: resuelve el rol con una lista
local de correos (`AppHub:AdministradoresIniciales`) y **sólo al crear el usuario**, de modo que a alguien que ya
entró una vez como `Usuario` hay que destrabarlo desde el escritorio. El ítem 10 cierra esa diferencia.

## Pedido (ítems)

Pedido del 07/12/2026, numerado y confirmado por quien lo hizo.

| Ítem | Contenido |
|---|---|
| 1 | Pantalla «Usuarios» en Conciliador.Web, con listado: nombre, usuario, correo, rol, estado y cantidad de permisos. Marca visible para los que entraron por Microsoft y todavía no tienen permisos |
| 2 | Filtro del listado: por texto (nombre, usuario o correo) y un tilde «sólo los que no tienen permisos» |
| 3 | Editar un usuario: nombre visible y rol (Usuario / Admin) |
| 4 | Tildar permisos por módulo, con el catálogo de `Permisos.cs`. Con rol Admin los permisos quedan implícitos y el panel se deshabilita, igual que en el escritorio |
| 5 | Activar / desactivar un usuario |
| 6 | Alta de usuario local, con usuario y contraseña (para los que no entran por AppHub) |
| 7 | Blanquear la contraseña de un usuario local |
| 8 | Acceso desde el menú lateral y tarjeta de inicio, con el permiso que lo habilita |
| 9 | Registro de quién cambió rol o permisos, cuándo y qué cambió |
| 10 | El rol de administrador lo trae AppHub en el token (claim `role`) y se sincroniza en cada ingreso, como en RecursosHumanos. Agregado el 07/12/2026, después de comparar con RRHH |

## Dónde vive

| Qué | Dónde |
|---|---|
| Acceso a datos (listar, guardar, crear, contraseña, auditoría) | `Conciliador.Web/Data/AdministracionUsuarios.cs` (nuevo) |
| Lectura para login y AppHub | `Conciliador.Web/Data/UserStorage.cs` (existente, **no se toca** salvo lo mínimo) |
| Claim `role` del token (ítem 10) | `Conciliador.Web/Security/TokenAppHub.cs` (existente) |
| Sincronizar el rol al ingresar (ítem 10) | `Conciliador.Web/Security/IdentidadAppHub.cs` y `UserStorage.IngresarMicrosoftAsync` (existentes) |
| Política y catálogo | `Conciliador.Web/Security/Permisos.cs` (existente) |
| Revocar sesiones de un usuario | `Conciliador.Web/Security/SessionRegistry.cs` (existente) |
| Pantallas | `Conciliador.Web/Components/Pages/Usuarios/` (nuevo) |
| Menú y tarjeta | `Conciliador.Web/Services/MenuPrincipal.cs` (existente) |
| Pruebas | `Tools/AgrupadorWeb.Tests/UsuariosAdminTests.cs` (nuevo), registrado en `Program.cs` |

El acceso a datos de administración va **aparte** de `UserStorage`: el camino de login se mantiene chico y fácil
de auditar, y las escrituras nuevas no se mezclan con la validación de credenciales.

## Modelo de datos

Todo vive en el **SQLite** `conciliador.db` (el del escritorio, el que la web resuelve por
`Web:UsersDatabasePath`). No se usa SQL Server: los usuarios nunca estuvieron ahí.

### `Usuarios` — existente, sin cambios de esquema

| Columna | Tipo | Nota |
|---|---|---|
| `Id` | INTEGER PK | |
| `Username` | TEXT UNIQUE NOCASE | |
| `PasswordHash` | TEXT | SHA-256 hex minúscula, **sin salt**. `'!'` = usuario de Microsoft, nunca coincide |
| `Nombre` | TEXT | Nombre visible |
| `Activo` | INTEGER | 0 = desactivado; `UserStorage` filtra `Activo=1` |
| `Rol` | TEXT | `Usuario` o `Admin` |
| `PermisosJson` | TEXT | Array JSON de permisos |
| `Correo` | TEXT NULL | De AppHub (TAREA 00140) |
| `OidMicrosoft` | TEXT NULL | Id de Microsoft (TAREA 00140) |

### `UsuariosAuditoria` — nueva (ítem 9)

La crea la web con `CREATE TABLE IF NOT EXISTS`, igual que `EnsureColumns` de `UserStorage`, **antes de la
primera escritura, no al abrir la pantalla** (precisión del 07/12/2026, al maquetar). Así el historial se puede
**leer** con la base en sólo lectura: si la tabla todavía no existe, la consulta no falla y la pantalla muestra el
estado vacío de `05-historial-vacio` («todavía no se registró ningún cambio»), que es la verdad. Crearla exige
escritura, y escribir una fila de auditoría también, así que las dos cosas van juntas.

| Columna | Tipo | Nota |
|---|---|---|
| `Id` | INTEGER PK | |
| `Fecha` | TEXT | ISO-8601 UTC |
| `Quien` | TEXT | `Username` del administrador que hizo el cambio, o `AppHub` si lo cambió la sincronización del rol (ítem 10) |
| `Destino` | TEXT | `Username` del usuario afectado |
| `Accion` | TEXT | `Alta`, `Rol`, `Permisos`, `Activo`, `Nombre`, `Contrasena`, `RolAppHub` |
| `Detalle` | TEXT | Antes → después, en texto. **Nunca una contraseña ni un hash** |

Un guardado que cambia varias cosas a la vez escribe **una fila por acción**, en la misma transacción que el
`UPDATE`: o queda todo o no queda nada.

## Reglas

### El rol lo manda AppHub (ítem 10)

1. **El claim `role` del token es la fuente del rol.** `TokenAppHub.Validar` pasa a leer `role` (`admin` o `user`,
   como en RRHH) y `IdentidadToken` suma `Administrador`. En **cada** ingreso por AppHub se sincroniza la columna
   `Rol`: `admin` → `Admin`, `user` → `Usuario`. Así, quien administra AppHub administra el Conciliador, sin
   depender del escritorio ni de una lista local. Es el mismo criterio de RRHH: «AppHub identifica a la persona,
   la aplicación administra sus permisos».
2. **La sincronización toca `Rol` y nada más.** Nunca `Activo` (un usuario desactivado acá sigue desactivado,
   aunque sea admin en AppHub), nunca `PermisosJson`, nunca la contraseña.
3. **Si el token no trae `role`, no se cambia nada.** Pasa cuando en AppHub la app todavía no tiene
   `IdentidadIncluirRol: true`. En ese caso vale lo de antes: `AppHub:AdministradoresIniciales` al crear el
   usuario, y el rol que ya tenga en la base. **No se degrada a nadie por la falta del claim**: bajar de rol a
   todos los administradores por un cambio de configuración en AppHub es peor que no sincronizar.
4. **A un usuario de AppHub no se le edita el rol desde la pantalla.** Acá choca el ítem 3 con el ítem 10: si el
   rol se sincroniza en cada ingreso, editarlo a mano duraría hasta el próximo pedido y sería una mentira en
   pantalla. Entonces: para un usuario con `OidMicrosoft` o `Correo` el rol se **muestra como de sólo lectura**,
   con la leyenda de que se cambia en AppHub. El ítem 3 queda vigente para el **nombre visible** de cualquiera y
   para el **rol de los usuarios locales** (los del ítem 6), que AppHub no conoce.
5. **Los permisos (ítem 4) son siempre locales.** AppHub dice quién es la persona y si administra; qué módulos del
   Conciliador puede usar lo decide esta pantalla. AppHub no sabe de `ArcaOffline` ni de `AsientosGenerar`.

### Quién administra y qué se protege

6. **Quién entra a la pantalla.** Sólo `Rol='Admin'`. No se crea un permiso nuevo en el catálogo: el escritorio no
   lo conoce y un permiso que sólo existe en la web se vuelve invisible desde el otro lugar donde se administra.
   Se agrega la constante `Permisos.SoloAdmin` con su política; `Permisos.Tiene` y `WebUser.Allows` la tratan como
   «rol Admin», no como un permiso tildable.
7. **Autoprotección.** Un administrador **no puede** quitarse a sí mismo el rol ni desactivarse, y la pantalla
   **no deja el sistema sin ningún Admin activo**: el último queda bloqueado para bajar de rol y para
   desactivarse, con el motivo en pantalla. La comprobación se hace **dentro de la transacción**, no sólo en la
   UI, porque dos administradores pueden guardar a la vez. La regla sigue valiendo con el ítem 10: limita lo que
   esta pantalla puede cambiar, no lo que decide AppHub.
   **Dos momentos distintos, y los dos se muestran** (precisión del 07/12/2026, al maquetar): en la ficha del
   último Admin el selector de rol y el tilde de activo ya salen **bloqueados**, con el motivo
   (`02-ficha-admin`); el **mensaje de error** aparece cuando el guardado se rechaza al revalidar, que es el caso
   de carrera — otro administrador bajó de rol al otro Admin mientras esta pantalla estaba abierta
   (`02-ficha-error`). Bloquear el control no reemplaza la validación: la de la transacción es la que manda.
8. **Rol Admin implica todos los permisos.** Como en el escritorio y como en RRHH: con rol Admin el panel de
   permisos se deshabilita y avisa que tiene todo. Los permisos tildados **se conservan** en `PermisosJson`, para
   que si vuelve a `Usuario` recupere lo que tenía.
9. **Efecto inmediato.** Al cambiar rol, permisos o estado se revocan las sesiones abiertas de ese usuario
   (`SessionRegistry.RevokeUser`). Hace falta porque el menú y el inicio se arman con los claims de la cookie:
   sin revocar, el usuario seguiría viendo las entradas viejas (aunque `AccessGuard` ya le cortaría cada acción,
   que relee la base). Para una sesión de AppHub es transparente: el pedido siguiente vuelve a pasar por el
   middleware, que relee la base y firma de nuevo. A un usuario local le aparece «La sesión venció. Volvé a
   ingresar.».
10. **Acceso pendiente.** El que entra por AppHub sin permisos y sin rol Admin ve una pantalla que lo explica
    («Tu acceso al Conciliador está pendiente: un administrador tiene que asignarte los permisos»), con el
    enlace para volver al menú de AppHub, en lugar de un inicio con todas las tarjetas en gris. Tomado de
    `AccesoPendiente.razor` de RRHH.

### Usuarios locales y contraseñas

11. **Usuarios de Microsoft no tienen contraseña.** Si el usuario tiene `OidMicrosoft` o `PasswordHash='!'`, los
    ítems 6 y 7 no aplican: la ficha no ofrece contraseña y explica que entra por AppHub. Ponerle contraseña
    abriría una segunda puerta de entrada que el circuito de AppHub justamente evita.
    **El criterio de esta regla y el de la regla 4 son distintos a propósito** (precisión del 07/12/2026, al
    maquetar), y no hay que «unificarlos»: el rol se bloquea con `OidMicrosoft` **o** `Correo`, porque son los dos
    datos con los que `IngresarMicrosoftAsync` reconoce a la persona y por lo tanto le va a sincronizar el rol;
    la contraseña se bloquea con `OidMicrosoft` **o** `PasswordHash='!'`, que es lo que dice que esa cuenta no
    tiene contraseña usable. Hay un caso real donde difieren: un usuario local con contraseña a quien AppHub
    adopta por correo. A ese se le bloquea el rol (lo maneja AppHub) y se le sigue administrando la contraseña
    (la tiene y le sirve para el escritorio). Cada condición se comprueba por separado.
12. **Alta local (ítem 6).** `Username` obligatorio, único (NOCASE), de 3 a 32 caracteres, sólo letras, números,
    punto, guion y guion bajo. Contraseña de 8 caracteres como mínimo, pedida dos veces. Nace con `Activo=1`, el
    rol y los permisos que se tilden. `Correo` y `OidMicrosoft` quedan nulos. El hash es **SHA-256 hex
    minúscula**, el mismo de `AuthService.HashPassword` del escritorio y de `UserStorage.ValidateAsync`: si no,
    el usuario no podría entrar al escritorio.
13. **Contraseña (ítem 7).** La escribe el administrador, dos veces, con las mismas reglas del alta. No se genera
    ni se muestra ninguna contraseña en pantalla, y la auditoría registra `Contrasena` **sin el valor**.
14. **Nombre.** Obligatorio, hasta 80 caracteres.

### Entorno

15. **Modo demostración.** La pantalla **no aparece**: no hay base de usuarios y el usuario demo es un Admin
    ficticio. El acceso se declara `RequiereBase = true`, que ya es lo que filtra `MenuPrincipal.Lateral`.
16. **Base de sólo lectura.** Si el `conciliador.db` no se puede escribir, el listado se muestra igual y las
    acciones quedan deshabilitadas con el motivo arriba (maqueta `01-usuarios-error`). No se intenta y falla a
    mitad de camino.
17. **El historial sólo registra lo que se cambia desde la web.** El escritorio sigue escribiendo `Usuarios` sin
    auditar, así que un cambio hecho ahí no aparece. La sincronización del rol desde AppHub **sí** se registra,
    con `Quien = 'AppHub'`, porque cambia permisos efectivos sin que nadie lo haya tocado en pantalla. La
    pantalla aclara el alcance en una línea, para que nadie lea el historial como si fuera completo. Auditar
    también el escritorio queda **fuera de esta tarea**.

## Lo que esta tarea NO hace

- **No cambia el hash de contraseñas.** Es SHA-256 sin salt, que es débil, pero el escritorio valida con el mismo
  algoritmo: cambiarlo acá dejaría a los usuarios sin poder entrar al escritorio. Se deja anotado como deuda.
- **No toca el usuario semilla `admin`/`admin123`** que crea `DatabaseHelper.InitializeDatabase`. Esa contraseña
  está en el código de un repo público. Es un problema real, pero es del escritorio y de otra tarea.
- **No agrega permisos nuevos al catálogo** ni toca `Usuario.TodosLosModulos` del escritorio.
- **No administra usuarios en SQL Server** ni mueve la base de usuarios.
- **No toca AppHub.** El ítem 10 necesita `IdentidadIncluirRol: true` en la configuración de AppHub, que es un
  cambio de servidor, no de este repo.
- **No copia el modelo de datos de RRHH.** De RRHH se toman dos decisiones (el rol viene del token y la pantalla
  de acceso pendiente), no su esquema: acá los usuarios viven en el SQLite compartido con el escritorio.

## Flujograma

```mermaid
%% Fecha: 07/12/2026 - TAREA: 00263 - Linea: 1 - El ingreso de AppHub y la edición web tienen alcances distintos.
flowchart TD
    Inicio(["Ingreso al Conciliador"]) --> Via{"¿Ingreso por AppHub?"}
    Via -- Sí --> Token["Validar token e identificar a la persona"]
    Token --> Valido{"¿Token válido?"}
    Valido -- No --> Denegado(["Ingreso rechazado"])
    Valido -- Sí --> Claim{"¿Trae role?"}
    Claim -- "admin / user" --> Candidato["Rol del token: admin → Admin; user → Usuario"]
    Candidato --> Cambio{"¿Usuario existente con cambio de rol?"}
    Cambio -- Sí --> Sync["Actualizar sólo Rol y auditar RolAppHub<br/>Quien = AppHub, antes → después"]
    Cambio -- No --> AltaHub["Si es nuevo, darlo de alta con el rol del token<br/>y sin permisos asignados"]
    Claim -- No --> Respaldo["Conservar el rol existente<br/>Si es nuevo, aplicar AdministradoresIniciales"]
    Sync --> Activo
    AltaHub --> Activo
    Respaldo --> Activo
    Activo{"¿Usuario activo?<br/>La sincronización conserva Activo"} -- No --> Inactivo(["Ingreso bloqueado · sigue desactivado"])
    Activo -- Sí --> Pendiente{"¿Sin rol Admin y sin permisos?"}
    Pendiente -- Sí --> Portal(["Acceso pendiente · volver al menú de AppHub"])
    Pendiente -- No --> Home["Inicio y menú lateral según rol y permisos"]
    Via -- No --> Local["Ingreso local con credenciales"]
    Local -- "Credenciales válidas y usuario activo" --> Home
    Local -- "Ingreso rechazado" --> Denegado
    Home --> Demo{"¿Modo demostración?"}
    Demo -- Sí --> SinBase(["Usuarios no disponible"])
    Demo -- No --> Admin{"¿Rol Admin?"}
    Admin -- No --> SinAdmin(["Sin acceso a Usuarios ni a su historial"])
    Admin -- Sí --> Pantalla["Abrir Usuarios desde el menú o la tarjeta<br/>Listar y filtrar usuarios activos e inactivos"]
    Pantalla --> Escritura{"¿Base de usuarios escribible?"}
    Escritura -- Sí --> Accion{"¿Qué querés hacer?"}
    Escritura -- No --> Lectura["Mostrar listado y motivo<br/>Deshabilitar acciones de escritura"]
    Lectura --> Historia
    Lectura --> Fin
    Accion -- "Ver historial" --> Historia(["Leer historial web y AppHub<br/>Mostrar estado vacío si corresponde"])
    Accion -- Salir --> Fin(["Cerrar administración de usuarios"])
    Accion -- "Elegir usuario o dar de alta" --> Operacion{"¿Alta local o ficha existente?"}
    Operacion -- Alta --> Alta["Nombre, usuario, contraseña dos veces,<br/>rol y permisos · nace activo y sin correo ni Oid"]
    Operacion -- Ficha --> Ficha["Elegir usuario · editar nombre y estado"]
    Ficha --> Rol{"¿Tiene OidMicrosoft o Correo?"}
    Rol -- Sí --> Fijo["Rol de sólo lectura · se cambia en AppHub"]
    Rol -- No --> Editable["Rol editable con las protecciones del Admin"]
    Fijo --> Permisos
    Editable --> Permisos
    Permisos{"¿Rol Admin?"} -- Sí --> Implicitos["Todos los permisos implícitos<br/>Panel deshabilitado · conservar permisos guardados"]
    Permisos -- No --> Catalogo["Tildar permisos locales por módulo"]
    Implicitos --> Intento
    Catalogo --> Intento
    Intento{"¿Editar ficha o blanquear contraseña?"} -- Ficha --> Validar
    Intento -- Contraseña --> Microsoft{"¿Tiene OidMicrosoft o hash igual a !?"}
    Microsoft -- Sí --> SinClave["Sin acción de contraseña · ingresa por AppHub"]
    SinClave --> Intento
    Microsoft -- No --> Clave["Ingresar la nueva contraseña dos veces"]
    Alta --> Validar
    Clave --> Validar
    Validar{"¿Cancelar, guardar o corregir?"} -- Cancelar --> Pantalla
    Validar -- "Campos inválidos" --> Error["Mostrar errores y permitir corregir"]
    Error --> Validar
    Validar -- Guardar --> Tx["Abrir transacción y comprobar el estado actual"]
    Tx --> Propio{"¿El Admin intenta bajarse el rol<br/>o desactivarse?"}
    Propio -- Sí --> Auto["Bloquear · autoprotección"]
    Propio -- No --> Ultimo{"¿Quedaría sin Admin activo?"}
    Ultimo -- Sí --> Bloqueo["Bloquear · último Admin activo<br/>También si otro Admin guardó primero"]
    Ultimo -- No --> Persistir["Escribir cambios y una fila de auditoría<br/>por acción · sin contraseñas ni hashes"]
    Persistir --> Commit{"¿Se confirmó la transacción?"}
    Commit -- No --> Revertir["Revertir cambios y auditoría<br/>Mostrar el motivo"]
    Auto --> Revertir
    Bloqueo --> Revertir
    Revertir --> Pantalla
    Commit -- Sí --> Revocar{"¿Cambió rol, permisos o estado?"}
    Revocar -- Sí --> Sesion["Revocar sesiones abiertas del usuario"]
    Sesion -- "Sesión de AppHub" --> Hub["Próximo pedido · releer la base y volver a firmar"]
    Sesion -- "Sesión local" --> Vencio["La sesión venció. Volvé a ingresar."]
    Sesion --> Cierre["Guardado confirmado"]
    Revocar -- No --> Cierre
    Cierre --> Pantalla
    classDef bloqueo fill:#fde7e3,stroke:#a2392a,color:#5c2118;
    classDef aviso fill:#fff1d7,stroke:#9c6920,color:#4d3410;
    class Denegado,Inactivo,SinAdmin,Auto,Bloqueo,Revertir bloqueo;
    class Portal,Lectura,SinClave,Error aviso;
```

## Maquetas

| Archivo | Qué muestra |
|---|---|
| `00-flujograma.png` | Circuito completo: entrar a la pantalla, elegir usuario, guardar, revocar sesión, auditar, y las ramas de salida (sin permiso, base de sólo lectura, último Admin, conflicto entre dos administradores) |
| `01-usuarios.png` | Listado con filtro y la ficha de un usuario común, con permisos tildados |
| `01-usuarios-vacio.png` | El filtro no devuelve ningún usuario |
| `01-usuarios-error.png` | La base de usuarios no se puede escribir: acciones deshabilitadas |
| `02-ficha-admin.png` | Ficha con rol Admin: panel de permisos deshabilitado y aviso de que es el último Admin activo |
| `02-ficha-error.png` | Errores de validación en la ficha (nombre vacío, bajar de rol al último Admin) |
| `02-ficha-microsoft.png` | Usuario de AppHub recién creado: sin permisos, rol de sólo lectura con la leyenda «se cambia en AppHub» y sin acciones de contraseña |
| `03-nuevo.png` | Alta de usuario local |
| `03-nuevo-error.png` | Usuario repetido y contraseña que no cumple |
| `04-contrasena.png` | Blanqueo de contraseña de un usuario local |
| `04-contrasena-error.png` | Las dos contraseñas no coinciden |
| `05-historial.png` | Historial de cambios, con filas hechas por un administrador y una fila de sincronización de rol con `Quien = AppHub`, y la leyenda de alcance |
| `05-historial-vacio.png` | Todavía no hay cambios registrados |
| `06-acceso-pendiente.png` | Lo que ve quien entra por AppHub y todavía no tiene permisos (regla 10) |

## Pantallas y rutas

| Ruta | Qué | Ítems |
|---|---|---|
| `/usuarios` | Listado con filtro + ficha del usuario elegido, en la misma pantalla (como el formulario del escritorio). Los diálogos de alta y de contraseña salen de acá | 1–7 |
| `/usuarios/historial` | Historial de cambios | 9 |
| (sin ruta propia) | Pantalla de «acceso pendiente»: la muestra el inicio cuando el usuario no tiene ningún permiso ni rol Admin | 10 |

## Orden de implementación

| Etapa | Qué |
|---|---|
| E1 | `AdministracionUsuarios`: listar (sin filtrar por `Activo`), leer uno, guardar, crear, contraseña, tabla de auditoría y sus escrituras. Transacción por guardado y regla del último Admin dentro de ella. Pruebas en `UsuariosAdminTests` |
| E2 | `Permisos.SoloAdmin` con su política, `Permisos.Tiene`, `WebUser.Allows` y `SessionRegistry.RevokeUser` (hace falta guardar el usuario de cada sesión). Pruebas |
| E2b | **Ítem 10:** claim `role` en `TokenAppHub`, `IdentidadToken.Administrador`, sincronización del rol en `IngresarMicrosoftAsync` (sólo `Rol`, sólo si el token trae `role`) y su fila de auditoría. Pruebas: con `role=admin`, con `role=user`, sin claim (no cambia nada), y que un usuario desactivado siga desactivado |
| E3 | `/usuarios`: listado y filtro (ítems 1, 2) |
| E4 | Ficha: nombre, rol, permisos, activar/desactivar (ítems 3, 4, 5) |
| E5 | Alta local y contraseña (ítems 6, 7) |
| E6 | Menú lateral y tarjeta de inicio (ítem 8) |
| E7 | `/usuarios/historial` (ítem 9) |
| E7b | Pantalla de «acceso pendiente» (ítem 10, regla 10) |
| E8 | Corregir `docs/ArcaWeb.md`: `Web__UsersDatabasePath` necesita **escritura** (ya la necesitaba desde la 00140, la doc dice «modo lectura»). Nota en `docs/Versiones.md` |

## Consecuencias de despliegue

- La web necesita **permiso de escritura** sobre `conciliador.db` y su carpeta (WAL escribe `-wal` y `-shm`).
  Ya hacía falta desde la TAREA 00140 para crear los usuarios de AppHub; esta tarea lo vuelve evidente.
- La tabla `UsuariosAuditoria` la crea la web al arrancar la pantalla. **No hace falta script de base**, pero
  la versión sube a MENOR por ser funcionalidad nueva.
- **En AppHub hay que poner `IdentidadIncluirRol: true` para la app `conciliador`.** Sin eso el token no trae
  `role`, el ítem 10 no hace nada (regla 3) y el primer administrador sigue dependiendo de
  `AppHub:AdministradoresIniciales` o del escritorio. La configuración real de AppHub vive en el servidor: en el
  ejemplo del repo (`AppHub/appsettings.Produccion.ejemplo.json`) la app está registrada con ruta `/conciliador`
  y **sin** esa marca.
- Con el ítem 10 activo, **ya no hace falta el escritorio para destrabar al primer administrador**: quien
  administra AppHub entra como Admin y administra los permisos desde la web.
- `AppHub:AdministradoresIniciales` queda como respaldo: para el modo autónomo (sin AppHub) y para cuando el
  token no trae `role`.
