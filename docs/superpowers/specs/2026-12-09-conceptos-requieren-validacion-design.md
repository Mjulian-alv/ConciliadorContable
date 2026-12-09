# Conceptos estándar que requieren validación — diseño

TAREA 00268 · 09/12/2026 · Agrupador de conceptos (escritorio y web)

## Pedido (numerado)

El usuario necesita marcar algunas homologaciones estándar como «requieren validación»: el sistema no
debe ponerles la cuenta final, porque confunde y son de revisión posterior.

1. Agregar una marca «requiere validación» en la tabla de conceptos estándar.
2. Controlar que al importar, o al seleccionar un concepto para homologar, no se ponga la cuenta automáticamente.
3. En la conciliación con archivo externo, poder elegir un ítem del extracto y cambiarle el concepto final; ahí sí se le pone la cuenta.

Todo debe dejar rastro en el historial.

## Decisiones acordadas

| Tema | Decisión |
|---|---|
| Aplicaciones | Web y escritorio. La lógica va en `Services/` y `Data/` compartidos; la UI se hace en las dos. |
| Qué movimientos se editan en la externa | Sólo los pendientes: sin par y no conciliados, en una sesión `EnProceso`. Los apareados siguen bloqueados (TAREA 00162). |
| Cuenta previa al cambiar el concepto | La cuenta del concepto nuevo **reemplaza** a la anterior. Si el nuevo no tiene cuenta, o también requiere validación, `CuentaFinal` queda vacía. |
| Rastro de la marca | Tabla de historial de conceptos estándar (marca y cuenta), con trigger. |
| Movimientos ya importados | Marcar o desmarcar un concepto **no** los modifica («de ahora en más»). |
| Enfoque | La marca se aplica en un único punto: `HomologacionStorage.ObtenerCuentasPorConcepto()`. |

## Hallazgos del código que condicionan el diseño

- Todas las rutas que completan la cuenta usan el diccionario de `ObtenerCuentasPorConcepto()`: importación
  (`ImportacionService`), re-homologación (`SesionMovimientosService`), baja y reapuntado de reglas
  (`HomologacionAdminService`) y el `UPDATE` de `MovimientoStorage.UpdateConceptos`. Un diccionario con cuenta
  vacía para los conceptos marcados las cubre a todas, porque `HomologacionMatcher.EscribirCuenta` y el `UPDATE`
  ya tratan «vacía» como «no se completa».
- El trigger `TR_MovimientosArchivo_Historial` audita `ConceptoEstandar`, `ConceptoFinal`, `Conciliado` y
  `ConciliadoFecha`, **no `CuentaFinal`**. Hoy una cuenta cambiada no deja rastro.
- `DatabaseHelper.InitializeDatabase` crea ese trigger sólo si no existe, así que una base ya instalada no
  recibiría una versión corregida.
- `ConciliacionExternStorage.MarcarFinalizada` no toca `CuentaFinal` (la externa hoy no asigna cuenta).
- Los conceptos estándar se crean al homologar; la pantalla de conceptos sólo asigna cuenta y esa asignación no
  deja rastro.

## 1. Datos y marca (ítem 1)

- `bancos.ConceptosEstandar.RequiereValidacion BIT NOT NULL DEFAULT 0`. Se agrega en `Data/SqlSchema.cs`
  (`IF COL_LENGTH(...) IS NULL ALTER TABLE ...`) y en `docs/sql/Actualizacion_1.2.0.sql`, idempotente, que
  termina registrando la versión en `dbo.VersionSistema`.
- Modelo: `ConceptoEstandar` y `ConceptoEstandarListado` ganan `RequiereValidacion`.
- `HomologacionStorage`: `ObtenerListadoConceptosEstandar` la devuelve y un método nuevo
  `ActualizarRequiereValidacion(int idConcepto, bool valor)` la escribe.
- Pantalla de conceptos estándar: columna «Requiere validación» con un check.
  - Web: `ConceptosEstandar.razor`; el check guarda con la política `AgrCuentasContables`, la misma de asignar cuenta.
  - Escritorio: `GestionConceptosEstandarForm`.
- **Historial de conceptos**: tabla `bancos.ConceptosEstandarHistorial`
  (`Id`, `IdConcepto`, `Campo`, `ValorAnterior`, `ValorNuevo`, `Origen`, `Usuario`, `Fecha`) y un trigger
  `TR_ConceptosEstandar_Historial` `AFTER UPDATE` que registra una fila por campo auditado que cambió
  (`RequiereValidacion`, `IdCuentaContable`). Misma mecánica que el trigger de movimientos: usuario y origen
  desde `SESSION_CONTEXT`, `EXCEPT` para comparar con `NULL`. Origen nuevo en `AuditoriaContexto`:
  `Concepto estándar`.
- Visualización del historial de conceptos: fuera de alcance de esta tarea. El dato queda registrado y se consulta
  por SQL; una pantalla se evalúa aparte si hace falta.

## 2. Importar y homologar sin cuenta (ítem 2)

- `ObtenerCuentasPorConcepto()` devuelve `""` como cuenta de los conceptos con `RequiereValidacion = 1`
  (hoy devuelve `""` para los que no tienen cuenta; el comportamiento es el mismo).
- Resultado: para un concepto marcado, `ConceptoEstandar` y `ConceptoFinal` se escriben como siempre y
  `CuentaFinal` queda vacía en importación, homologación desde el diálogo, re-homologación, baja y reapuntado
  de reglas.
- Los movimientos que quedan así se reconocen porque su estándar es un concepto marcado y su cuenta está vacía.
  Se agrega una insignia «Validar» en la grilla del Procesador y en las listas de la conciliación externa, para
  la revisión posterior. La insignia depende de un dato, no de un campo nuevo en el movimiento: se calcula con la
  lista de conceptos marcados.
- **No se agrega ningún campo al movimiento.** La marca es del concepto estándar; el movimiento no recuerda si el
  concepto estaba marcado cuando se importó.

## 3. Cambiar el concepto final en la externa (ítem 3)

- **UI** (pestañas «Con concepto seleccionado» y «Resto» de `ConciliacionExterna.razor` y de
  `ConciliacionExternForm`): acción «Cambiar concepto…» sobre los movimientos elegidos. Abre un diálogo con la
  lista de **conceptos estándar existentes** (no texto libre, para poder resolver la cuenta).
- **Servicio**: `ConciliacionExternService.CambiarConceptoFinal(idSesion, idsMovimientos, idConcepto)`.
  `ConciliacionExternStorage` ejecuta todo en una transacción con el bloqueo `ConciliacionMutationStorage.Bloquear`:
  1. la sesión existe y está `EnProceso`;
  2. los movimientos pertenecen a los archivos de la sesión (`LeerArchivos`);
  3. ninguno está apareado en esa sesión ni en otra, ni conciliado (`ParesMovimientoStorage`,
     `MovimientoConciliadoException`, `MovimientoApareadoException`);
  4. los archivos no están dados de baja (`BlindajeStorage.ExigirActivos`);
  5. escribe `ConceptoFinal = Nombre del concepto` y `CuentaFinal` = cuenta del concepto, o vacía (`""`, como el resto del sistema) si el concepto
     no tiene cuenta o `RequiereValidacion = 1`.
- `ConceptoEstandar` no se modifica: sigue siendo lo que resolvió la homologación.
- Si el concepto nuevo no figura entre los conceptos de la sesión (`ConceptosJson`), el movimiento sale de la pestaña
  «Con concepto seleccionado» y queda visible en «Resto». Es esperado y se avisa en el mensaje de confirmación.
- El cambio corre bajo `AuditoriaContexto.Usar(AuditoriaContexto.ConciliacionExterna, usuario)`. Permiso: política
  `AgrConciliacion`, la misma de las demás acciones de la pantalla.

## 4. Rastro en el historial de movimientos (transversal)

- El trigger de `MovimientosArchivo` pasa a auditar también `CuentaFinal` (`UPDATE(CuentaFinal)` en la guarda y una fila
  más en el `CROSS APPLY`). `Campo` es `NVARCHAR(30)`: `CuentaFinal` entra.
- `DatabaseHelper.InitializeDatabase` deja de «crear si no existe» y pasa a `CREATE OR ALTER TRIGGER`, para que las bases
  ya instaladas reciban el trigger corregido sin un paso manual. El mismo `CREATE OR ALTER` va en
  `Actualizacion_1.2.0.sql`.
- `HistorialMovimientoDialog` debería mostrar el campo nuevo sin cambios; se verifica al implementar.
- **Efecto a tener presente**: desde que se despliega, las ediciones manuales de `CuentaFinal` en el Procesador y las
  cuentas escritas por el cierre de la conciliación interna también quedan en el historial. Antes no dejaban rastro.
  Es deseado y se avisa en las notas de la versión.

## 5. Pruebas (`Tools/AgrupadorWeb.Tests`)

- Importación con concepto marcado: `ConceptoEstandar` y `ConceptoFinal` escritos, `CuentaFinal` vacía.
- Re-homologación, baja y reapuntado de reglas con concepto marcado: no completan cuenta.
- Desmarcar un concepto no modifica movimientos existentes; marcarlo, tampoco.
- `CambiarConceptoFinal`: cuenta reemplazada; cuenta vacía si el concepto no tiene cuenta o es marcado;
  rechazo sobre apareado, conciliado, sesión finalizada, movimiento ajeno a la sesión y archivo dado de baja.
- Trigger de movimientos: fila de historial por `CuentaFinal`, con origen «Conciliación externa» y el usuario.
- Trigger de conceptos: filas por cambio de marca y de cuenta; sin filas si no cambió nada.
- Una base con el trigger viejo recibe el nuevo al abrir el módulo.

## Versión y publicación

Cambio con script de base ⇒ versión MENOR: **1.2.0**, con `Actualizacion_1.2.0.sql` (columna, tabla e historial de
conceptos, trigger de conceptos, trigger de movimientos con `CuentaFinal`). El número sube al publicar, no al compilar
(convención general). Se anota la fila en `docs/Versiones.md`.

## Numeración de los comentarios de código

| Ítem | Bloques |
|---|---|
| Línea 1 | Columna `RequiereValidacion`, modelo, `ActualizarRequiereValidacion`, pantallas de conceptos, tabla y trigger de historial de conceptos |
| Línea 2 | Filtro en `ObtenerCuentasPorConcepto`, insignia «Validar» |
| Línea 3 | `CambiarConceptoFinal` y su UI en la externa, `CuentaFinal` en el trigger de movimientos, `CREATE OR ALTER TRIGGER` |

## Fuera de alcance

- Pantalla para consultar el historial de conceptos estándar.
- Edición en la externa de movimientos ya apareados.
- Texto libre como concepto en la externa.
- Re-evaluar movimientos ya importados al cambiar la marca de un concepto.
- Cambiar el concepto final de movimientos desde la conciliación interna.

## Notas de encoding

Varios `.cs` del escritorio son ISO-8859/Windows-1252 (ver memoria del repo). Antes de editar
`GestionConceptosEstandarForm` y `ConciliacionExternForm` hay que chequear `file <archivo>` y editar con herramientas
que preserven los acentos.

## Ajustes durante la implementación

Ver «Ajustes durante la implementación» en `docs/Diseño/00268-conceptos-requieren-validacion/conceptos-requieren-validacion.md`. En particular, respecto de lo escrito arriba: un archivo
blindado **rechaza** el cambio de concepto; el trigger de movimientos se reemplaza sólo si el instalado no nombra `CuentaFinal` (no `CREATE OR ALTER` en cada arranque); el historial de
conceptos guarda el código de cuenta bajo el campo `CuentaContable`.
