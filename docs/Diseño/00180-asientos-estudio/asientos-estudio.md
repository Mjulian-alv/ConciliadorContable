# TAREA 00180 — Asientos para el estudio contable

Herramienta que lee planillas Excel con asientos armados por el área contable, las valida y genera un TXT con
separador TAB para importar en **Holistor Contable** («Archivo Único de Movimientos», una columna Debe y otra Haber),
listo para enviar al estudio contable.

Hoy ese proceso se hace a mano, con scripts. La herramienta lo vuelve repetible, auditable y capaz de detectar los
errores antes de mandar el archivo.

> **Fuente del pedido:** `docs/PROMPT_HERRAMIENTA_ASIENTOS_ESTUDIO.md` (el pedido textual y el catálogo completo de
> alertas A1–A16 con sus casos reales). Esta guía **no lo repite**: lo ordena en ítems, lo aterriza en este repo y
> fija las decisiones. Si algo de este `.md` y del prompt se contradicen, se pregunta antes de decidir.
> Los números de sección que se citan (§3, §4.1, §6…) son los del prompt.

## Pedido (ítems)

| Ítem | Contenido | Prompt |
|---|---|---|
| 1 | Parser **BANCOS**: una hoja por banco, marcador `MES mm/aaaa`, asientos `ASIENTO n`, exclusión de los informativos | §4.1 |
| 2 | Parser **DEVENGAMIENTOS**: una hoja por mes `MM-AAAA`, el concepto es el texto del encabezado | §4.2 |
| 3 | Parser **VARIOS**: hojas por circuito, varios meses por hoja, dos formatos de mes, notas que se ignoran | §4.3 |
| 4 | **Detección del tipo de planilla** (editable) y **selección de meses** (rango, mes fuera de rango, A9) | §2, §5 |
| 5 | **Validaciones y catálogo de alertas** A1–A16 (con los cambios de la sección siguiente): línea sin cuenta como advertencia, descuadres de centavo que solo se informan, aceptación explícita de bloqueantes, listado exportable | §6 |
| 6 | **Generación del TXT** de Holistor: 11 columnas TAB, numeración, redondeo `decimal`, cp1252 + CRLF, carpeta y nombre de destino | §3 |
| 7 | **Historial y auditoría**: hash del Excel y del TXT, usuario, parámetros, alertas aceptadas, aviso de archivo ya generado (A16) | §7, §8 |
| 8 | **Configuración y robustez**: parámetros del TXT, validación del archivo subido (`.xlsx`, tamaño, sin macros) | §3, §8 |

## Cambios respecto del prompt (decididos por quien hizo el pedido, 12/11/2026)

Después de ver las maquetas se ajustó el alcance. **Estos puntos pisan al prompt:**

1. **No hay mapeo nombre → cuenta.** El prompt lo pedía en A1 y en §8; se saca entero: sin pantalla de mapeo, sin tabla
   `asientos.MapeoCuentas`, sin lista de mapeos en Configuración.
2. **Una línea sin código de cuenta (A1) es una advertencia, no un bloqueante.** Se avisa dónde está (hoja, mes, asiento,
   fila, nombre de la cuenta) y cuántas son, y el TXT sale con el campo cuenta vacío en esas líneas. No hace falta aceptar
   nada para generar. Aparece en la vista previa, en el panel de alertas, en el resumen y en el historial.
3. **No se valida contra ningún plan de cuentas.** Las cuentas locales (`bancos.CuentasContables`) son del Agrupador y
   sirven **sólo para completar tareas del homologador**: esta herramienta no las lee. **A14 queda fuera de esta
   tarea.** El código se toma tal cual del Excel; A2 sólo normaliza el formato (`4,01,05,050` → `4.01.05.050`) y, si
   después de normalizar no tiene forma de código (dígitos separados por puntos), es bloqueante.

### Precisiones que salieron al implementar (13/11/2026)

Al comparar contra los tres Excel reales y los TXT que ya se habían generado a mano, el prompt resultó impreciso en tres puntos. Se resolvieron
así, y los tests de aceptación los fijan:

4. **Los centavos no se arreglan: se informan.** (Decidido por el dueño del pedido el 13/11/2026; reemplaza a lo que dice el prompt en A5 y A6.)
   La herramienta no ajusta ningún centavo, ni sola ni a pedido: cada línea sale como el redondeo half-up de su origen. Un asiento que queda
   descuadrado por **0,01** se informa como *Advertencia* y **no bloquea**: A5 si la suma sin redondear cuadra y el centavo aparece al redondear, A6 si el
   Excel ya viene descuadrado. Una diferencia **mayor a 0,01** sigue siendo un error de verdad: es A6 *Bloqueante* y se resuelve corrigiendo el Excel o
   aceptando la alerta (queda registrado quién). Consecuencia: los totales de Debe y Haber del archivo pueden diferir en centavos. Con los Excel reales:
   BANCOS Debe 44.074.058.175,96 y Haber 44.074.058.175,97 (3 asientos), DEVENGAMIENTOS 6.936.847.173,80 y ,78 (4 asientos), VARIOS 05–08 71.914.422.835,04 y ,05
   y 05–09 74.568.487.094,92 y ,93 (1 asiento). Los totales «Debe = Haber» de §7 eran los del archivo ya ajustado a mano.
5. **A2: son 1 línea y no 3.** El prompt habla de 3 líneas con `4,01,05,050`; en el Excel hay una sola con coma (COMPRAS mayo, fila 70). Las
   otras dos líneas de la cuenta ASSAL (julio y agosto) ya traen puntos.
6. **Se agrega «M1» (asiento sin mes), bloqueante.** El bloque del ejercicio anterior queda antes del primer marcador de mes y no tiene mes, pero no
   se registra. Un asiento a registrar sin mes no tiene fecha para el TXT, así que bloquea.

7. **El TXT coincide con el que ya recibió el estudio, salvo los centavos.** (E5, 19/11/2026) Comparado línea por línea contra los cuatro TXT hechos a mano:
   DEVENGAMIENTOS sale **idéntico byte por byte**; BANCOS difiere solo en las 3 líneas donde el proceso manual ajustó un centavo (líneas 592, 633 y 841 del archivo) y
   VARIOS en 1 (línea 289, DEUDORES POR VENTAS de VENTAS 07/2026), tanto en 05–08 como en 05–09. Todo lo demás —fechas, numeración 0001–0140, conceptos, importes,
   CRLF y Windows-1252— es idéntico. Esas 4 diferencias son consecuencia directa de no arreglar centavos y están fijadas en las pruebas.
   **Verificado también de punta a punta en la web (E7, 03/12/2026):** cargando el BANCOS real, el archivo que genera la aplicación tiene los mismos 63.621 bytes y 965 líneas que el del estudio
   y difiere solo en esas 3 líneas.
8. **A11 y M1 no se pueden aceptar.** (E7) El prompt dice que toda bloqueante se puede aceptar explícitamente. Aceptar A11 (importe sin valor calculado) equivaldría a leer la celda como cero
   en silencio, que es justo lo que la alerta evita; M1 (sin mes) no deja fecha para escribir el asiento. Las dos solo se arreglan corrigiendo el Excel. Las demás bloqueantes
   (A2 sin forma de código, A4, A6 mayor a 0,01) sí admiten «generar igual» y queda registrado quién (`Alerta.Aceptable`).

### Desvíos de la implementación respecto de las maquetas (E7)

Las pantallas siguen las maquetas. Lo que difiere, y por qué:

| Maqueta | Qué se hizo distinto |
|---|---|
| `02-vista-previa-error` | No lleva «Reintentar lectura»: releer el mismo archivo da el mismo resultado. Queda «Cargar otro archivo» (y «Cambiar archivo»). Además muestra lo que tiene escrito cada celda a corregir |
| `03c-descuadre-origen` | El diálogo lo usan también las otras bloqueantes aceptables (A2 inválido, A4): sin Debe/Haber/Diferencia, con la causa de la alerta. Solo A6 muestra los totales |
| `04-resumen-generado`, `05-historial` | Sin «Abrir carpeta» ni «Descargar» desde el historial: la web corre en el servidor y no abre carpetas ni lee archivos del disco a partir de un valor de la base. El TXT está en la carpeta de destino; en el resultado de la generación sí hay «Descargar TXT» |
| `06-configuracion-error` | Se agrega «Descargar sin guardar en la carpeta» en el resumen cuando la carpeta no sirve (la maqueta dice que «la descarga sigue disponible»). Esa generación queda en el historial como `(solo descarga)` |
| `05-historial` | La columna Debe / Haber muestra el Haber debajo solo cuando difieren (los centavos informados) |
| `04-resumen-error` | El aviso A16 y el de «ya existe» se vuelven a comprobar al publicar (revisión 1 de Codex): si apareció otra generación del mismo Excel, o el archivo cambió desde el aviso, se vuelve a pedir la confirmación. Si no se puede consultar A16 no se genera. Mientras se publica no se puede cambiar de paso |
| Todas | Los números de los ejemplos eran ilustrativos: en la web salen de la planilla real (BANCOS: 32, 37, 37 y 34 asientos por mes; 90 alertas: 4 advertencias y 86 informativas) |

Un usuario sin el permiso de una pantalla vuelve al ingreso, como en el resto de los módulos de la web.

Consecuencia en los criterios de aceptación de §7: la versión anterior del Excel de BANCOS sigue dando **15 alertas A1**,
ahora de severidad *Advertencia*, y el TXT se genera igual con esas 15 líneas sin cuenta. Los códigos que figuran en §7
para COMAFI BURSATIL, SANTANDER VALORES, etc. eran los que el contador agregó al Excel; la herramienta no los asigna.

## Dónde vive (decisión D1 — a confirmar)

El repo ya reparte así: los módulos son bibliotecas con la lógica y el acceso a datos, y los dos anfitriones (el shell
WinForms `ConciliadorContable` y `Conciliador.Web`) las usan. Ejemplos: `ArcaCliente.Core` y `AgrupadorConceptos.Core`.

**Propuesta:**

- **Proyecto nuevo `AsientosEstudio.Core`** (net8.0, sin UI): lector de Excel, parsers, validador, generador del TXT y
  acceso a datos (`Data/*Storage.cs`, schema `asientos`). Referencia `Conciliador.Comun` (conexión) y `ClosedXML`,
  ya usado en `ArcaCliente.Core`. Tests en `Tools/AsientosEstudio.Tests`.
- **Anfitrión: la web (`Conciliador.Web`).** Cargar un `.xlsx`, ver un árbol con estados y trabajar un panel de alertas
  es un trabajo de pantalla ancha que la web resuelve mejor que un form de WinForms. Entra al menú con un permiso propio
  (`Asientos.*` en `Security/Permisos.cs`).
- **El escritorio queda fuera de esta tarea**, pero como `Core` no tiene UI se le puede sumar un anfitrión después sin
  tocar nada del núcleo.

Alternativas: sólo escritorio (formularios Telerik) o ambos a la vez. Ambos duplica el trabajo de pantallas.

## Reglas heredadas del prompt (no se repiten acá)

Todo lo que dicen **§3 (formato de salida)**, **§4 (perfiles)**, **§5 (meses)** y **§6 (alertas A1–A16)** rige tal cual, salvo lo de la sección anterior.
Lo que sí se fija acá:

1. **Los importes son `decimal`.** Nunca `double`. Redondeo `MidpointRounding.AwayFromZero` a 2 decimales por línea.
   A5 y A6 se distinguen mirando **la suma sin redondear**: si cuadra, el centavo es un artefacto del redondeo (A5); si no, ya venía del origen (A6). Ninguna ajusta importes.
2. **Los valores salen del valor calculado guardado en el `.xlsx`**, no se recalcula (A11). Se verifica en la etapa 1
   que `ClosedXML` expone ese valor (`CachedValue`) tal como el prompt lo necesita; si no, se lee el XML de la hoja.
3. **Todo importe y fecha se lee sin depender de la cultura de la máquina** (el mismo error que ya costó la TAREA 00083
   y el commit `598464c` de DataPipeline). Los tests corren bajo `es-AR` y bajo `InvariantCulture`.
4. **Las planillas no tienen estructura rígida:** se detecta por patrones de texto, nunca por número de fila.
5. **Ninguna alerta se resuelve en silencio.** Cada decisión (aceptación de una alerta bloqueante) queda en el
   historial con quién la tomó.

## Arquitectura

```
Excel (.xlsx)
   │  LectorLibro            valores calculados, hojas en orden, sin macros
   ▼
IAsientoParser  ← Bancos | Devengamientos | Varios     (una estrategia por tipo, tests propios)
   │  produce un LibroLeido: Hoja → Mes → Asiento → Línea (con hoja y fila de origen en cada línea)
   ▼
Validador                reglas A1–A13 y A15 sobre el LibroLeido → lista de Alertas
   ▼
Resolución               aceptaciones de alertas bloqueantes   (decisiones del usuario)
   ▼
PlanDeSalida             filtra meses, excluye informativos/vacíos, numera sin huecos
   ▼
GeneradorTxt             11 columnas TAB, CRLF, cp1252/UTF-8, half-up
   ▼
Guardado + Historial     carpeta de destino, hash del TXT, alertas aceptadas, A16
```

Agregar un tipo de planilla = una clase nueva que implementa `IAsientoParser` y se registra en la lista del detector.
No toca a los otros.

### Modelo en memoria

| Tipo | Contenido |
|---|---|
| `LibroLeido` | tipo de planilla, hash del Excel, hojas, alertas del parseo |
| `HojaLeida` | nombre, orden, meses |
| `AsientoLeido` | hoja, mes, número de origen, **concepto**, estado (`Registrable` / `InformativoExcluido` / `VacioOmitido` / `NoSeRegistra`), línea de encabezado en el Excel, líneas |
| `LineaLeida` | fila del Excel, código, nombre, debe, haber (sin redondear) |
| `Alerta` | código `A1`…`A16`, severidad (`Bloqueante` / `Advertencia` / `Informativa`), hoja, mes, asiento, fila, cuenta o nombre, causa, acción de resolución, estado (`Abierta` / `Resuelta` / `Aceptada`), quién y cuándo |

## Modelo de datos (SQL Server, base `alvesu`, schema `asientos`)

Creado desde `Data/SqlSchema.cs` del módulo, idempotente, con el comentario de versionado `--` en cada bloque, como el
resto del repo. El módulo se auto-inicializa: abrir cualquier pantalla alcanza.

```sql
asientos.Configuracion (
    Clave  NVARCHAR(60)  PRIMARY KEY,
    Valor  NVARCHAR(400) NOT NULL )
-- CarpetaDestino, Codificacion (cp1252|utf8), FormatoFecha (dd/mm/aaaa|aaaammdd),
-- Numeracion (global|reinicia por fecha), FilaDeTitulos (0|1), TamanoMaximoMB

asientos.Generaciones (                       -- una fila por TXT generado
    Id            INT IDENTITY PRIMARY KEY,
    FechaHora     DATETIME2 NOT NULL,   Usuario NVARCHAR(100) NOT NULL,
    TipoPlanilla  NVARCHAR(20) NOT NULL,
    ArchivoOrigen NVARCHAR(260) NOT NULL,   HashExcel CHAR(64) NOT NULL,
    MesDesde CHAR(7) NOT NULL,   MesHasta CHAR(7) NOT NULL,   -- 'aaaa-mm'
    Parametros    NVARCHAR(MAX) NOT NULL,   -- JSON: meses elegidos, codificación, formato de fecha, numeración
    Asientos INT NOT NULL,  Lineas INT NOT NULL,
    TotalDebe DECIMAL(19,2) NOT NULL,  TotalHaber DECIMAL(19,2) NOT NULL,
    ArchivoTxt NVARCHAR(400) NOT NULL,  HashTxt CHAR(64) NOT NULL )     -- 400 y no 260: se guarda la ruta completa; FechaHora es DATETIME2(0) (al segundo)
-- A16: índice por (HashExcel, Parametros) para detectar «ya se generó»

asientos.GeneracionAlertas (                  -- todas las alertas de esa generación
    Id INT IDENTITY PRIMARY KEY,
    IdGeneracion INT NOT NULL REFERENCES asientos.Generaciones(Id),
    Codigo VARCHAR(4) NOT NULL,  Severidad VARCHAR(12) NOT NULL,
    Hoja NVARCHAR(100) NULL, Mes CHAR(7) NULL, Asiento NVARCHAR(100) NULL, Fila INT NULL,
    Cuenta NVARCHAR(300) NULL, Mensaje NVARCHAR(1000) NOT NULL,
    Resolucion VARCHAR(20) NOT NULL,        -- Ninguna | Normalizada | Ignorada | Aceptada
    Detalle NVARCHAR(500) NULL,             -- p. ej. «Debe 300,00 · Haber 300,01 · diferencia −0,01», «celda D118»
    ResueltaPor NVARCHAR(100) NULL, ResueltaEn DATETIME2 NULL )
```

- **No hay plan de cuentas.** `bancos.CuentasContables` es del Agrupador y sirve sólo al homologador: este módulo no la lee
  (ver la sección «Cambios respecto del prompt»). El código de cuenta se toma del Excel tal cual.
- El **TXT se guarda como archivo** en la carpeta de destino; en la base queda su hash y su ruta, no el contenido.
  Como el resultado es una función del Excel y de los parámetros, se puede regenerar idéntico.
- «Por empresa/ejercicio» (§8): **este repo no tiene el concepto de empresa ni de ejercicio** (una sola base común).
  La configuración queda global. Ver decisión D4.

## Cómo se arman las pantallas (ver `## Maquetas`)

| Pantalla | Qué resuelve | Ítems |
|---|---|---|
| 01 Carga y detección | Arrastrar o elegir el `.xlsx`; se valida extensión y tamaño; muestra el tipo detectado (editable), las hojas y los meses encontrados; selección del rango de meses con los meses fuera de lo habitual resaltados | 4, 8 |
| 02 Vista previa | Árbol Mes → Hoja → Asiento con estado (OK / Advertencia / Error / Omitido), Debe, Haber y diferencia; detalle de las líneas de un asiento | 1-3, 5 |
| 03 Alertas | Lista con filtro por severidad; cada una con ubicación exacta (hoja, mes, asiento, fila, cuenta), causa y acción; las advertencias (incluida A1, línea sin cuenta) no bloquean; exportar a CSV | 5 |
| 03c Descuadre de origen | Diálogo de A6 con diferencia mayor a 0,01: Debe, Haber, diferencia, lado que sobra y las dos salidas (corregir el Excel y recargar / generar aceptando la alerta). Un centavo de diferencia no abre este diálogo: se informa en la lista | 5 |
| 04 Resumen y generación | Cantidad de asientos y líneas, totales, hash; bloqueantes pendientes que impiden generar; confirmación si el archivo ya existe; guardar; y, una vez guardado, el resultado con la ruta, los hash y la descarga | 6 |
| 05 Historial | Quién, cuándo, origen, parámetros, alertas aceptadas, hash del TXT | 7 |
| 06 Configuración | Carpeta, codificación, formato de fecha, numeración, fila de títulos, tamaño máximo | 8 |

Las pantallas llevan su estado **vacío** y su estado de **error** (maquetas siguientes).

## Etapas de implementación

Una etapa = una pasada con tests y un commit chico. Después de cada una, se informa qué funciona ya.

| Etapa | Qué | Ítems | Cierra con |
|---|---|---|---|
| E1 | Proyecto `AsientosEstudio.Core` + `Tools/AsientosEstudio.Tests`; `LectorLibro`; modelo en memoria; parser BANCOS | 1 | BANCOS: 140 asientos, 38 informativos, 965 líneas |
| E2 | Parser DEVENGAMIENTOS | 2 | 44 asientos, 156 líneas, 1 omitido |
| E3 | Parser VARIOS (dos formatos de mes, notas, bloque de ejercicio anterior) | 3 | 05–08: 93/581; 05–09: 98/600 |
| E4 | Validador A1–A13 y A15, descuadres de centavo informados (A5 y A6), detector de tipo y selección de meses | 4, 5 | 3 A5 en BANCOS, 4 A6 de 0,01 en DEVENGAMIENTOS, 15 A1 (advertencias) con la versión vieja |
| E5 | `GeneradorTxt`, numeración, validaciones globales previas | 6 | Totales exactos de §7 y formato byte a byte |
| E6 | Schema `asientos`, configuración, historial, A16; además la validación del archivo subido (`ArchivoSubido`) y el guardado del TXT que no pisa sin confirmar (`GuardadorTxt`) | 6, 7, 8 | Test de persistencia y de «ya generado» con una base LocalDB desechable; archivo con macros, con contraseña, dañado y «zip bomb» rechazados |
| E7 | Pantallas en `Conciliador.Web` + permiso en el menú | 1-8 | Recorrido real con los tres Excel |
| E8 | `docs/asientos-estudio/README.md` (cómo agregar un tipo de planilla, catálogo de alertas, configuración) y exportación del listado de alertas | 5, 8 | — |

### Cómo se prueba

- **Criterios de aceptación de §7 con los tres Excel reales**, y tests unitarios para lo que lista el prompt: meses en
  los dos formatos, encabezado vs. nota, normalización de códigos, redondeo half-up, descuadres de centavo (A5/A6), último día del
  mes (incluido febrero bisiesto), numeración sin huecos y formato exacto de línea (11 columnas, CRLF, cp1252).
- **Los TXT que ya se generaron a mano** (`D:\DESARROLLOS CONTABLE\HOMOLOGADOR\ASIENTO CONTABLE ESTUDIO\*.txt`) sirven
  de **oráculo**: la salida de la herramienta se compara contra ellos, línea a línea, antes de dar una etapa por buena.
- **Los Excel reales no se commitean** (decisión D3): los tests de aceptación los leen de una ruta configurable y se
  saltan, avisando, si no están. Los tests unitarios usan planillas chicas armadas en el propio test.

## Decisiones abiertas

| # | Decisión | Propuesta |
|---|---|---|
| D1 | Dónde vive: web, escritorio o ambos | **Web**, sobre un `Core` sin UI (ver arriba) |
| D2 | Supuestos que el prompt pide dejar configurables y confirmar: formato de fecha, regla de numeración, codificación, fila de títulos | Por defecto lo del prompt: `dd/mm/aaaa`, correlativo global que no se reinicia, cp1252, sin fila de títulos. Los cuatro, configurables |
| D3 | Los tres Excel y los TXT son **datos contables reales** y el repo se versiona en uno público (lo dice `Conciliador.Comun/SqlDb.cs`) | **No commitearlos.** Ruta configurable para los tests de aceptación; fixtures sintéticos para los unitarios |
| D4 | Configuración «por empresa/ejercicio»: el repo no tiene esos conceptos | Global por ahora. Si más adelante aparece el concepto, se agrega una columna de ámbito |
| D5 | El prompt sugiere carpeta de destino `D:\DESARROLLOS CONTABLE\HOMOLOGADOR\ASIENTO CONTABLE ESTUDIO`. Desde la web, el servidor escribe en **su** disco, no en el de quien navega | Guardar en la carpeta configurada del servidor **y** ofrecer la descarga del TXT. A confirmar dónde corre la web |
| D6 | Ruta de la guía: el prompt sugiere `docs/asientos-estudio/`; las reglas del repo y de `~/.claude/CLAUDE.md` dicen `docs/Diseño/NNNNN-<modulo>/` | `docs/Diseño/00180-asientos-estudio/` (esta carpeta); el README final sí va en `docs/asientos-estudio/` (E8) |

## Flujograma

Circuito completo, del disparador al cierre. Imagen: `00-flujograma.png` (fuente: `_fuente/00-flujograma.mmd`).

```mermaid
flowchart TD
    A(["Usuario abre<br/>Asientos para el estudio"]) --> B["1 · Arrastra o elige el .xlsx"]
    B --> C{"¿Es .xlsx, entra en el<br/>tamaño máximo y no tiene<br/>macros ni contraseña?"}
    C -- No --> C1["Rechazo con dónde,<br/>causa y arreglo"]
    C1 --> B
    C -- Sí --> D["Lee el libro: valores calculados<br/>guardados, hojas en orden"]
    D --> E{"¿Alguna celda de importe tiene<br/>fórmula sin valor guardado<br/>o con error? (A11)"}
    E -- Sí --> E1["Bloqueante con la celda exacta:<br/>abrir en Excel, recalcular,<br/>guardar y volver a cargar"]
    E1 --> B
    E -- No --> F["Detecta el tipo de planilla:<br/>Bancos · Devengamientos · Varios"]
    F --> G{"¿El tipo detectado<br/>es el correcto?"}
    G -- No --> G1["El usuario elige<br/>el tipo a mano"]
    G1 --> H
    G -- Sí --> H["Parser del tipo arma el libro leído:<br/>hoja → mes → asiento → línea"]
    H --> I["Lista los meses encontrados"]
    I --> J{"¿Hay meses fuera del<br/>rango habitual? (A9)"}
    J -- Sí --> J1["Aviso informativo:<br/>el usuario incluye o excluye"]
    J1 --> K
    J -- No --> K["2 · Rango de meses elegido"]
    K --> L{"¿Hay asientos registrables<br/>en el rango?"}
    L -- No --> L1["Vista previa vacía:<br/>informativos, vacíos y de<br/>ejercicio anterior listados"]
    L1 --> I
    L -- Sí --> M["Validador: A1 a A13 y A15<br/>sobre cada asiento"]
    M --> N["Vista previa: árbol mes → hoja → asiento<br/>con estado, Debe, Haber y diferencia"]
    N --> O["3 · Panel de alertas<br/>Las advertencias se listan y no bloquean<br/>(A1 línea sin cuenta · un centavo de diferencia, A5 y A6)"]
    O --> P{"¿Quedan alertas<br/>bloqueantes abiertas?"}
    P -- Sí --> Q{"¿Qué alerta?"}
    Q -- "A6 mayor a 0,01" --> Q2{"Salida elegida"}
    Q2 -- "a · corregir el Excel" --> B
    Q2 -- "b · aceptar la alerta" --> Q4["Se registra quién la aceptó"]
    Q -- "A2 · A4 · A11 · otras" --> Q5["Corregir el Excel y recargar,<br/>o aceptar explícitamente<br/>si la alerta lo permite"]
    Q5 --> B
    R["Se vuelve a validar"]
    Q4 --> R
    R --> P
    P -- No --> S["4 · Resumen: asientos, líneas, totales<br/>y cuántas líneas salen sin cuenta"]
    S --> T{"¿Pasan las validaciones globales?<br/>Debe = Haber · 11 columnas ·<br/>fechas válidas · numeración sin huecos"}
    T -- No --> T1["Se bloquea y se muestra<br/>cuál falló"]
    T1 --> N
    T -- Sí --> U{"¿Este Excel con estos<br/>parámetros ya se generó? (A16)"}
    U -- Sí --> U1{"¿Genera de nuevo?"}
    U1 -- No --> Z1(["Cancela"])
    U1 -- Sí --> V
    U -- No --> V{"¿Ya existe el archivo<br/>en la carpeta de destino?"}
    V -- Sí --> V1{"Pisar · guardar con otro<br/>nombre · cancelar"}
    V1 -- Cancelar --> Z1
    V1 -- "Pisar u otro nombre" --> W
    V -- No --> W["Numera sin huecos, redondea half-up,<br/>arma las 11 columnas con TAB<br/>y escribe el TXT (cp1252 · CRLF)"]
    W --> X{"¿Se pudo escribir en<br/>la carpeta?"}
    X -- No --> X1["Error con la ruta y la causa:<br/>revisar Configuración"]
    X1 --> S
    X -- Sí --> Y["Calcula el hash del TXT y registra la generación<br/>y sus alertas en el historial"]
    Y --> Z(["Archivo guardado y descargable,<br/>listo para enviar al estudio"])

    classDef inicio fill:#e6f2f0,stroke:#007e79,color:#153445;
    classDef bloqueo fill:#fde7e3,stroke:#a2392a,color:#5c2118;
    classDef aviso fill:#fff1d7,stroke:#9c6920,color:#4d3410;
    class A,Z inicio;
    class C1,E1,T1,X1 bloqueo;
    class J1,Q4 aviso;
```

## Maquetas

Una por pantalla, con datos de ejemplo realistas (nombres de hojas y cuentas como los de las planillas reales, importes
con miles y dos decimales). Los PNG salen de `_fuente/` (HTML).

| Archivo | Pantalla |
|---|---|
| `00-flujograma.png` | Flujograma del circuito completo |
| `01-carga.png` | Carga y detección: planilla BANCOS detectada, 14 hojas, meses 05–08/2026 marcados |
| `01-carga-vacio.png` | Sin archivo todavía: zona de arrastre |
| `01-carga-error.png` | Archivo rechazado (`.xlsm`, o supera el tamaño máximo) con dónde, causa y arreglo |
| `01-carga-meses.png` | VARIOS con septiembre/2026 fuera del rango habitual resaltado (A9) |
| `02-vista-previa.png` | Árbol Mes → Hoja → Asiento con estados, totales y diferencia |
| `02-vista-previa-detalle.png` | Líneas de un asiento, con el descuadre de un centavo informado (A5) |
| `02-vista-previa-vacio.png` | Ningún asiento registrable en el rango elegido |
| `02-vista-previa-error.png` | No se pudo leer el archivo (fórmula sin valor calculado, A11) |
| `03-alertas.png` | Lista de alertas con filtro por severidad y acciones |
| `03-alertas-vacio.png` | Sin alertas: listo para generar |
| `03-alertas-error.png` | Bloqueantes pendientes que impiden generar |
| `03c-descuadre-origen.png` | Diálogo A6 (diferencia mayor a 0,01): diferencia y las dos salidas |
| `04-resumen.png` | Resumen y generación: asientos, líneas, totales, hash, destino |
| `04-resumen-generado.png` | Resultado: archivo guardado, ruta, tamaño, hash del TXT y del Excel, descarga |
| `04-resumen-error.png` | El archivo ya existe / ya se generó antes (A16): confirmar antes de pisar |
| `05-historial.png` | Historial de generaciones con alertas aceptadas |
| `05-historial-vacio.png` | Sin generaciones |
| `06-configuracion.png` | Carpeta, codificación, formato de fecha, numeración, fila de títulos, tamaño máximo |
| `06-configuracion-error.png` | Carpeta inexistente o sin permiso de escritura |
