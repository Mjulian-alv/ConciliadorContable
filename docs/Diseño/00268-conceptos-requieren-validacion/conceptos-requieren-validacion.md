# TAREA 00268 — Conceptos estándar que requieren validación

Módulo: `AgrupadorConceptos` (schema `bancos`), con sus dos anfitriones: el escritorio (`GestionConceptosEstandarForm`,
`ProcesadorForm`, `ConciliacionExternForm`) y la web (`Conciliador.Web`: `ConceptosEstandar.razor`, `Procesador.razor`,
`ConciliacionExterna.razor`).

Spec de origen, aprobado: `docs/superpowers/specs/2026-12-09-conceptos-requieren-validacion-design.md`. Este documento es la
guía de diseño previo; ante una contradicción con las maquetas se pregunta antes de decidir.

## Qué es

Algunos conceptos estándar son homologaciones de **revisión posterior**: ponerles la cuenta final automáticamente confunde.
Se los marca como «requiere validación» y el sistema deja de completarles `CuentaFinal`. La cuenta recién se pone cuando una persona,
en la conciliación con archivo externo, cambia el concepto final del movimiento a uno definitivo.

## Pedido (ítems)

1. **Marca en conceptos estándar.** Agregar «requiere validación» en la tabla `ConceptosEstandar`.
2. **Importar y homologar sin cuenta.** Controlar que al importar, o al seleccionar un concepto para homologar, no se ponga la cuenta
   automáticamente si el concepto está marcado.
3. **Cambiar el concepto final en la conciliación externa.** Poder elegir un ítem del extracto y cambiarle el concepto final; ahí sí se
   le pone la cuenta.

Transversal: todo deja rastro en el historial.

## Decisiones acordadas

| Tema | Decisión |
|---|---|
| Aplicaciones | Web y escritorio. Lógica compartida en `Services/` y `Data/`; la UI se hace en las dos. |
| Quién se edita en la externa | Sólo movimientos pendientes: sin par, no conciliados, sesión `EnProceso`. Los apareados siguen bloqueados (TAREA 00162). |
| Cuenta previa | La cuenta del concepto nuevo **reemplaza** a la anterior. Si el nuevo no tiene cuenta, o también requiere validación, `CuentaFinal` queda vacía (`""`). |
| Concepto a elegir | Lista de conceptos estándar existentes; no texto libre. |
| Rastro de la marca | Tabla `bancos.ConceptosEstandarHistorial` con trigger (marca y cuenta). |
| Movimientos ya importados | Marcar o desmarcar un concepto **no** los modifica. |
| Punto de control | `HomologacionStorage.ObtenerCuentasPorConcepto()` devuelve `""` para los conceptos marcados; cubre importación, homologación, re-homologación, baja y reapuntado. |

## Modelo de datos

| Objeto | Cambio |
|---|---|
| `bancos.ConceptosEstandar` | `RequiereValidacion BIT NOT NULL DEFAULT 0` |
| `bancos.ConceptosEstandarHistorial` | Nueva: `Id`, `IdConcepto`, `Campo` (`RequiereValidacion` / `CuentaContable`, esta última con el código de cuenta), `ValorAnterior`, `ValorNuevo`, `Origen`, `Usuario`, `Fecha` |
| `TR_ConceptosEstandar_Historial` | Nuevo trigger `AFTER UPDATE`: una fila por campo auditado que cambió |
| `TR_MovimientosArchivo_Historial` | Audita también `CuentaFinal`; se reemplaza con `CREATE OR ALTER` al abrir el módulo sólo si el instalado no nombra `CuentaFinal` |
| `AuditoriaContexto` | Origen nuevo `Concepto estándar` |
| Versión | 1.2.0, con `docs/sql/Actualizacion_1.2.0.sql` idempotente |

## Reglas

1. Un concepto marcado se escribe como siempre en `ConceptoEstandar` y `ConceptoFinal`; `CuentaFinal` queda vacía.
2. La insignia «Validar» se muestra cuando el estándar del movimiento es un concepto marcado **y** su `CuentaFinal` está vacía. No hay campo nuevo en el movimiento.
3. «Cambiar concepto…» actúa sobre los movimientos elegidos de las pestañas «Con concepto» y «Resto»; valida en una transacción: sesión `EnProceso`, movimientos de los archivos de la sesión, ninguno apareado ni conciliado, archivos activos.
4. Se escribe `ConceptoFinal` = concepto elegido y `CuentaFinal` = su cuenta (o vacía si no tiene o está marcado). `ConceptoEstandar` no se toca.
5. El cambio corre con origen «Conciliación externa» y el usuario real; el historial de movimientos lo registra, incluido `CuentaFinal`.
6. Si el concepto nuevo no está entre los conceptos de la sesión, el movimiento sale de «Con concepto seleccionado» y queda en «Resto»; el mensaje de confirmación lo avisa.
7. Permisos: marca y cuenta del concepto con `AgrCuentasContables`; cambio en la externa con `AgrConciliacion`.

## Orden de implementación

1. Esquema: columna, tabla e historial de conceptos, triggers, `Actualizacion_1.2.0.sql`, reemplazo del trigger viejo al iniciar. (Líneas 1 y 3)
2. Modelo y `HomologacionStorage`: `RequiereValidacion`, `ActualizarRequiereValidacion`, filtro en `ObtenerCuentasPorConcepto`. (Líneas 1 y 2)
3. Pantalla de conceptos estándar, web y escritorio. (Línea 1)
4. Insignia «Validar» en el Procesador y en las listas de la externa. (Línea 2)
5. `CambiarConceptoFinal` en `ConciliacionExternStorage` y `ConciliacionExternService`. (Línea 3)
6. UI «Cambiar concepto…» en la externa, web y escritorio. (Línea 3)
7. Pruebas en `Tools/AgrupadorWeb.Tests`. (Líneas 1 a 3)

Antes de editar `GestionConceptosEstandarForm` y `ConciliacionExternForm` se chequea `file <archivo>`: varios `.cs` del escritorio no son UTF-8.

## Fuera de alcance

Pantalla de consulta del historial de conceptos; edición de apareados; texto libre como concepto; re-evaluar movimientos ya importados;
cambio de concepto desde la conciliación interna.

## Flujograma

```mermaid
%%{init: {"theme":"base","themeVariables":{"fontFamily":"Segoe UI, Arial","primaryColor":"#eef8f7","primaryBorderColor":"#589b94","primaryTextColor":"#193747","lineColor":"#52717e","clusterBkg":"#f7fafb","clusterBorder":"#d0dfe5"},"flowchart":{"htmlLabels":true,"wrappingWidth":265,"nodeSpacing":24,"rankSpacing":26}}}%%
flowchart TD
    IN(["Un concepto estándar necesita revisión posterior"])
    subgraph MARCA["1 · Configurar el concepto estándar · web o escritorio"]
        A{"¿Permiso AgrCuentasContables?"}
        M["Marcar o desmarcar · también se puede asignar o quitar la cuenta"]
        G{"¿Guardado correcto?"}
        H["Historial de conceptos estándar<br/>Una fila por cambio de RequiereValidacion o IdCuentaContable<br/>Anterior, nuevo, usuario, fecha y origen Concepto estándar"]
        S["Si no cambió ningún campo auditado, no se agrega una fila"]
        N["Conservar los movimientos ya importados"]
        IN --> A
        A -->|Sí| M --> G
        G -->|Sí, con cambios| H --> N
        G -->|Sí, sin cambios| S --> N
        A -->|No| R1["Rechazar por falta de permiso"]
        G -->|No| R2["Mostrar el error de guardado"]
        R1 & R2 --> FIN1(["Cerrar la edición sin cambios ni historial nuevo"])
    end

    subgraph AUTO["2 · Resolver el concepto y la cuenta"]
        OP["Importar · homologar · re-homologar<br/>Dar de baja una regla · reapuntar una regla"]
        LOOK["ObtenerCuentasPorConcepto()"]
        Q{"¿Concepto marcado?"}
        V["Devolver cuenta vacía"]
        C{"¿Tiene cuenta asignada?"}
        CC["Devolver la cuenta asignada"]
        W["Escribir ConceptoEstandar y ConceptoFinal según la homologación<br/>Completar CuentaFinal sólo cuando corresponde"]
        BADGE{"¿Estándar marcado y CuentaFinal vacía?"}
        Y["Mostrar Validar en Procesador y conciliación externa"]
        NO["Mostrar la fila sin insignia"]
        OP --> LOOK --> Q
        Q -->|Sí| V --> W
        Q -->|No| C
        C -->|No| V
        C -->|Sí| CC --> W
        W --> BADGE
        BADGE -->|Sí| Y
        BADGE -->|No| NO
    end
    N -->|Operación posterior| OP
    Y & NO --> EXT

    subgraph EXTSEC["3 · Cambiar el concepto final · conciliación externa"]
        EXT["Abrir o retomar sesión y revisar Con concepto o Resto"]
        P{"¿Hay pendientes seleccionables?"}
        ACT["Seleccionar uno o varios y abrir Cambiar concepto…"]
        LIST{"¿Hay conceptos estándar disponibles?"}
        PICK["Elegir un estándar existente y revisar el efecto en la cuenta"]
        CONF{"¿Confirmar?"}
        EXT --> P
        P -->|Sí| ACT --> LIST
        LIST -->|Sí| PICK --> CONF
        P -->|No| D0["Mostrar lista vacía y deshabilitar la acción"]
        LIST -->|No| D1["Mostrar catálogo vacío y deshabilitar Aplicar"]
        CONF -->|Cancelar| D2["Cerrar diálogo"]
        D0 & D1 & D2 --> FIN2(["Seguir en la sesión sin modificar movimientos"])
    end

    subgraph TX["4 · Validar y guardar el lote"]
        PERM{"¿Permiso AgrConciliacion?"}
        CHECK{"Bajo bloqueo y en una transacción<br/>¿Pasa todas las validaciones?"}
        ACCOUNT{"¿Elegido sin cuenta o marcado?"}
        EMPTY["Dejar CuentaFinal vacía"]
        SET["Reemplazar CuentaFinal con la cuenta del elegido"]
        UPDATE["Escribir ConceptoFinal y CuentaFinal<br/>Conservar ConceptoEstandar"]
        HM["Historial de movimientos<br/>Una fila por campo cambiado: ConceptoFinal y CuentaFinal<br/>Anterior, nuevo, usuario real, fecha y origen Conciliación externa"]
        COMMIT["Confirmar transacción y refrescar listas e insignia"]
        PERM -->|Sí| CHECK
        CHECK -->|Sí| ACCOUNT
        ACCOUNT -->|Sí| EMPTY --> UPDATE
        ACCOUNT -->|No| SET --> UPDATE
        UPDATE --> HM --> COMMIT
        PERM -->|No| DEN["Rechazar por falta de permiso"]
        CHECK -->|No| RB["Rechazar el lote y revertir la transacción<br/>Sesión inexistente o fuera de EnProceso · movimiento ajeno a la sesión<br/>Apareado aquí o en otra sesión · conciliado · archivo dado de baja"]
        DEN & RB --> ERR(["Informar el motivo · sin cambios ni historial nuevo"])
    end
    CONF -->|Sí| PERM
    COMMIT --> WHERE{"¿Nuevo concepto incluido en la sesión?"}
    WHERE -->|Sí| CON["Mostrar en Con concepto"]
    WHERE -->|No| REST["Mostrar en Resto y avisar en la confirmación"]
    CON & REST --> CLOSE(["Continuar conciliando o finalizar la sesión<br/>Al finalizar queda de sólo lectura; se permite exportar"])

    classDef rechazo fill:#fff1ed,stroke:#ce8e7e,color:#763e32
    classDef historial fill:#eaf1fa,stroke:#7d9bb8,color:#254765
    class R1,R2,DEN,RB,ERR rechazo
    class H,HM historial
```

## Maquetas

Datos de ejemplo realistas; cada archivo incluye su estado vacío y de error donde corresponde. Los HTML van en `_fuente/`.

| Archivo | Pantalla | Qué muestra |
|---|---|---|
| `00-flujograma.png` | Circuito | Del marcado del concepto a la cuenta puesta en la externa, con las ramas de salida |
| `01-conceptos-estandar-web.png` | Web · Conceptos estándar | Columna «Requiere validación» con check junto a la cuenta; conceptos marcados y sin marcar |
| `01-conceptos-estandar-web-vacio.png` | ídem | Sin conceptos estándar |
| `01-conceptos-estandar-web-error.png` | ídem | Falla al guardar la marca / sin permiso |
| `02-conceptos-estandar-escritorio.png` | Escritorio · Gestión de conceptos estándar | La misma columna y el check en la grilla Telerik |
| `02-conceptos-estandar-escritorio-error.png` | ídem | Falla al guardar |
| `03-procesador-validar.png` | Web · Procesador | Insignia «Validar» en movimientos de conceptos marcados, con `CuentaFinal` vacía |
| `03-procesador-validar-vacio.png` | ídem | Sin movimientos para validar |
| `04-externa-cambiar-concepto.png` | Web · Conciliación externa | Pestañas «Con concepto» y «Resto» con la acción «Cambiar concepto…» y la insignia |
| `04-externa-cambiar-concepto-dialogo.png` | ídem | Diálogo con la lista de conceptos estándar y el efecto sobre la cuenta (se reemplaza / queda vacía) |
| `04-externa-cambiar-concepto-vacio.png` | ídem | No hay movimientos pendientes / no hay conceptos estándar |
| `04-externa-cambiar-concepto-error.png` | ídem | Movimiento apareado o conciliado mientras tanto, sesión finalizada |
| `05-externa-escritorio.png` | Escritorio · Conciliación externa | Grillas «Pendiente» y «Resto» con «Cambiar concepto…» |
| `05-externa-escritorio-dialogo.png` | ídem | Diálogo de elegir concepto |
| `05-externa-escritorio-error.png` | ídem | Rechazo por apareado o conciliado |
| `06-historial-movimiento.png` | Web · Historial del movimiento | Filas de `CuentaFinal` y `ConceptoFinal` con origen «Conciliación externa» y usuario |
| `06-historial-movimiento-vacio.png` | ídem | Movimiento sin cambios registrados |

## Ajustes durante la implementación

Decisiones que ni el spec ni las maquetas cubrían, o que se corrigieron al construir. Rigen sobre lo anterior.

1. **Archivo blindado: se rechaza** (decisión del usuario). Cambiar el concepto en la externa exige archivo activo **y no blindado**, igual que toda edición manual de concepto o cuenta.
2. **Trigger de movimientos:** no se hace `CREATE OR ALTER` en cada arranque (el usuario SQL de la aplicación puede no tener `ALTER` y el módulo dejaría de abrir). Se reemplaza sólo si falta o si su definición no nombra `CuentaFinal`. El de conceptos se crea si falta.
3. **Historial de conceptos:** el campo de la cuenta se llama `CuentaContable` y guarda el **código** de cuenta, no el `Id`.
4. **Escritorio, conciliación externa:** el botón «Cambiar concepto…» está en la barra de acciones y no sobre la grilla (maqueta `05-externa-escritorio`); los botones pasan de 155 a 130 de ancho para que entre. La insignia «Validar» es el texto « · Validar» junto al concepto estándar.
5. **Procesador:** la insignia y el filtro «Todos / Validar (N)» están sólo en la **web** (única maqueta, `03-procesador-validar`); el Procesador de escritorio no cambia.
6. **Origen «Manual» para la cuenta final:** `MovimientoStorage.ActualizarCuentaFinal` fija el origen `Manual`; sin eso, la edición manual de la cuenta, que ahora se audita, habría quedado como «Desconocido».
7. **Versión:** el script `Actualizacion_1.2.0.sql` está escrito, pero `Directory.Build.props` sigue en 1.1.1: el número sube al publicar.
