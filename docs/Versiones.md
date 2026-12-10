# Versiones de Conciliador Contable

Número de versión `MAYOR.MENOR.PARCHE`, con **una sola fuente**: `Directory.Build.props` (la comparten el escritorio, la web y las librerías).
Se ve en la pantalla de ingreso de la web y del escritorio, en el pie de la web y en `GET api/version` (anónimo; informa también la versión de la base).
La versión de la base está en `dbo.VersionSistema`; la aplicación la registra al arrancar, y avisa si la base está más nueva que el programa o si no pudo escribirla.

**Reglas** (convención general):

- El número **sólo sube al publicar, y sólo si hubo cambios** desde la última versión publicada. Compilar, commitear o mergear no lo cambia; si se pide publicar sin cambios nuevos, se vuelve a publicar la misma versión.
- PARCHE = correcciones · MENOR = funcionalidad nueva o cualquier cambio que necesite un script de base · MAYOR = incompatible.
- Si la versión necesita scripts de base, se arma un `Actualizacion_X.Y.Z.sql` idempotente que termina registrando la versión (están en `docs/sql/` y se entregan junto a lo publicado).
- Al publicar: commit con la versión y tag `vX.Y.Z`; `docs/Historial.md` anota qué versión quedó publicada.

| Versión | Fecha | TAREAS | Script de base | Qué incluye |
|---|---|---|---|---|
| 1.3.0 | 10/12/2026 | 00268 líneas 4-9 (funcionalidad) · 00270 (publicación) | `docs/sql/Actualizacion_1.3.0.sql` (columna `ConciliacionItemsExternos.Usuario`; requiere la 1.2.0) | Conciliación externa web más práctica (pendientes a la izquierda, selección fuerte y con teclado, candidatos por importe arriba, pestañas Pendientes/Conciliados), CSV con codificación y usuario del archivo externo guardado y exportado. |
| 1.2.0 | 09/12/2026 | 00268 (funcionalidad) · 00269 (publicación) | `docs/sql/Actualizacion_1.2.0.sql` (cambia el esquema: columna `RequiereValidacion`, tabla e historial de conceptos, trigger de movimientos con `CuentaFinal`) | Conceptos estándar que requieren validación: la marca, importar/homologar sin completar la cuenta, «Cambiar concepto…» en la conciliación externa y `CuentaFinal` auditada. |
| 1.1.1 | 08/12/2026 | 00265 (corrección) · 00267 (publicación) | `docs/sql/Actualizacion_1.1.1.sql` (no cambia el esquema: sólo registra la versión) | Corrección de la homologación automática en la **importación**: resolvía contra la columna de descripción del perfil mientras el resto del sistema resuelve contra el concepto, y el match de texto libre pegaba por adentro de una palabra (la regla «Iva» entró en «COOPERATIVA»). Afecta a los perfiles con las dos columnas distintas: BBVA, GALICIA, COMAFI y BICA cc. **Al instalar:** nada especial. La corrección es de código: los movimientos ya importados con el concepto equivocado no se arreglan solos (ver la consulta comentada al pie del script). |
| 1.1.0 | 07/12/2026 | 00263 (funcionalidad) · 00264 (publicación) | `docs/sql/Actualizacion_1.1.0.sql` (no cambia el esquema: sólo registra la versión) | Administración de usuarios y permisos **dentro de Conciliador.Web** (pantalla «Usuarios», filtro, permisos por módulo, alta local, blanqueo de contraseña e historial de cambios), y el rol de administrador que llega en el claim `role` del token de AppHub y se sincroniza en cada ingreso. **Al instalar:** `IdentidadIncluirRol: true` para la app `conciliador` en AppHub, y permiso de **escritura** para el servicio de la web sobre `conciliador.db` y su carpeta. |
| 1.0.0 | 03/12/2026 | 00252 (y todo lo anterior: primera versión numerada) | `docs/sql/Actualizacion_1.0.0.sql` | Primera versión numerada. Incluye el módulo «Asientos para el estudio contable» (00180, sólo web), la baja de movimientos que sólo frena un par conciliado (00181) y las máscaras de comprobante de PyR (00192). El esquema de las tres schemas (`bancos`, `arca`, `asientos`) lo crea la aplicación al arrancar; el script sólo crea `dbo.VersionSistema` y registra la versión. |
