# Historial de tareas — ConciliadorContable

Bitácora de este repo: qué se pidió y qué se ejecutó, tarea por tarea. El correlativo es
**general a todos los proyectos** y vive en `~/.claude/TAREAS.md`; acá queda la mitad
versionada en git.

El formato de los comentarios en el código y las reglas de la convención están en la sección
"Versionado de cambios" de `CLAUDE.md`.

**El compromiso es de las dos partes**: un cambio hecho a mano, sin pasar por Claude, también
se anota acá y en el registro global. Si no, el correlativo miente.

---

## TAREA 00003 — 28/08/2026

### Lo que se pidió

> 1. Al dar de baja una homologación, preguntar qué hacer con los ítems ya homologados:
>    dejarlos pendientes o cambiarlos a otro concepto.
> 2. Alta y edición de homologaciones desde la misma pantalla.
> 3. Que agrupe bien por perfil.
> 4. Que al invocarla filtre por el perfil desde el cual se la llama.
> 5. En el diálogo de baja, detallar cómo afecta a los archivos importados para poder medir
>    el impacto.
> 6. Analizar el `HomologarForm` que se abre con el doble click: si también afecta a todo,
>    debe tener un tratamiento similar al de la gestión.

Diseño en `docs/superpowers/specs/2026-08-28-gestion-homologaciones-design.md`,
plan en `docs/superpowers/plans/2026-08-28-gestion-homologaciones.md`.

### El problema de fondo

El concepto homologado no vive sólo en la regla: al importar se escribe **como texto** en
`MovimientosArchivo.ConceptoEstandar` y `ConceptoFinal`. La baja era un `DELETE` seco, así que
los movimientos ya homologados quedaban con el concepto viejo sin ninguna regla que lo
respaldara — ni pendientes ni reasignados, y nadie los volvía a mirar porque
`RehomologarPendientes` sólo toca los que están en `Pendiente Homologar`.

Y como en los perfiles de texto libre el match es por substring, dos reglas distintas pueden
producir el mismo concepto. Decidir el impacto comparando textos habría despegado movimientos
que otra regla sigue cubriendo.

### Lo que se ejecutó

**Línea 1 · Baja con impacto real**

- `Services/HomologacionMatcher.cs` — `ResolverClave` devuelve qué regla gana, no sólo el
  concepto; `Resolver` pasa a implementarse sobre ella, así hay una sola definición de "cuál
  gana" y el impacto no puede discrepar de lo que hizo la importación.
- `Models/ImpactoHomologacion.cs`, `Services/HomologacionAdminService.cs` (nuevos) — calculan
  qué movimientos pierden cobertura al borrar una regla y cuáles sigue tomando otra, y propagan
  la decisión sobre **todos los archivos del perfil**, no sólo el que esté abierto.
- `BajaHomologacionDialog.cs` (nuevo) — el diálogo con el resumen del impacto y las dos
  salidas: dejarlos pendientes o reasignarlos a otro concepto.
- `Data/HomologacionStorage.cs` — `EliminarYActualizarMovimientos`: la regla y sus movimientos
  en una sola transacción. Se borra `Eliminar`, que quedó sin llamadores.
- `Data/MovimientoStorage.cs` — `ObtenerPorPerfil` y la sobrecarga de `ActualizarConceptos` que
  escribe dentro de una transacción ajena.

`ConceptoFinal` editado a mano nunca se pisa: sólo se actualiza si estaba pendiente o si venía
igual al `ConceptoEstandar` viejo.

**Línea 2 · Alta y edición**

- `HomologarForm.cs` — `BloquearValorOriginal` y `SoloSeleccionar` para el modo edición, y
  validación del valor del banco (con el botón "Nueva" el form abre en blanco, y un valor
  vacío haría match por substring con todo).
- `Data/HomologacionStorage.cs` — `ReapuntarYActualizarMovimientos` hace `UPDATE` en vez del
  `DELETE`+`INSERT` de `Guardar`, así el `Id` de la regla sobrevive a la edición;
  `ObtenerOCrearConcepto` extraído para reusarlo entre ambos.

La edición no permite cambiar el `ValorOriginal`: `Guardar` pisa la homologación previa
borrando por `(IdPerfilBanco, ValorOriginal)`, así que cambiar la clave dejaría viva la regla
vieja. Para eso, eliminar y dar de alta.

**Línea 3 · Agrupación por perfil**

- `Models/HomologacionListado.cs` — suma `IdPerfilBanco`, `IdConceptoEstandar` y `Movimientos`.
- `Data/HomologacionStorage.cs` — `ObtenerListado` con filtro opcional y orden
  `ValorOriginal DESC`, el mismo del diccionario del matcher: la grilla se lee como la
  directiva de precedencia que efectivamente rige.
- `GestionHomologacionesForm` — agrupación por banco cuando no hay perfil elegido, y columna
  con cuántos movimientos resuelve cada regla.

**Línea 4 · Filtro por el perfil que la invoca**

- `GestionHomologacionesForm` — combo de perfil precargado, centinela `(Todos los perfiles)`,
  y `HuboCambios` para avisarle al llamador.
- `ProcesadorForm.cs` — pasa `_perfilEnGrilla` (o el del combo si no hay sesión cargada) y
  refresca al volver.
- `Services/SesionMovimientosService.cs` — `RefrescarDesdeBase` copia los conceptos sobre las
  instancias ya bindeadas, sin rebindear, para no mover al usuario de la fila donde estaba.

**De paso:** los `.Designer.cs` reescritos pasan a UTF-8 con BOM. Estaban en cp1252 sin BOM y
compilaban bien sólo porque Roslyn, ante bytes que no son UTF-8 válido, cae al codepage ANSI
del sistema — que en esta máquina es cp1252. Funcionaba por coincidencia del equipo; ahora no
depende de eso.

**Línea 5 · Desglose del impacto por archivo**

- `Models/ImpactoHomologacion.cs` — `ImpactoPorArchivo`: por archivo importado, cuántos quedan
  sin regla, cuántos toma otra, y los débitos y créditos de los que efectivamente cambian.
- `Services/HomologacionAdminService.cs` — `DesglosarPorArchivo` reparte un impacto ya
  calculado entre los archivos del perfil. No vuelve a leer movimientos: agrupa por
  `IdArchivo` lo que el cálculo del impacto ya trajo.
- `BajaHomologacionDialog` — grilla con ese desglose arriba de la pregunta.

El total suelto no alcanzaba para decidir: 28 movimientos del mes en curso no es lo mismo que
28 repartidos sobre tres cierres ya conciliados. Los importes son sólo los de los movimientos
sin regla, que son los únicos que la baja cambia.

**Línea 6 · La re-homologación desde la grilla**

El análisis mostró que el doble click **no** afectaba a todo: la regla que guarda es del
perfil, pero la propagación tocaba sólo el archivo abierto. Se decidió **dejar ese alcance
como estaba** — es la intención buscada, "reclasificar de acá en adelante y arreglar el
archivo que tengo abierto" — y corregir dos bugs que ocurrían dentro de ese archivo:

- El despegue hacía `ConceptoFinal = Pendiente Homologar` sin mirar, y después el matcher lo
  reescribía: una corrección hecha a mano en la grilla se perdía en silencio.
- El despegue filtraba por texto del concepto (`mov.ConceptoEstandar != conceptoADespegar`),
  así que alcanzaba también a movimientos de otras reglas que apuntan al mismo concepto.

Qué se tocó:

- `Services/HomologacionMatcher.cs` — `EscribirConcepto`: la regla de "cómo se escribe un
  concepto en un movimiento" pasa a estar en un solo lugar. Estaba duplicada en `AplicarA` y
  en el despegue, con criterios distintos. `AplicarA` y `HomologacionAdminService` la usan.
- `Services/SesionMovimientosService.cs` — se elimina el parámetro `conceptoADespegar` y su
  bloque. En su lugar, `MovimientosDeLaMismaRegla` (atribución por regla ganadora) y
  `ReaplicarHomologacion`, que escribe el concepto directo sin pasar por un estado pendiente
  intermedio donde la edición manual se perdería.
- `ProcesadorForm.cs` — el conjunto a re-resolver se calcula **después** de guardar, con el
  diccionario ya actualizado. Así entran también los movimientos que arrastraban un concepto
  huérfano de una regla borrada, que el despegue por texto sí recuperaba. Sólo corre en el
  caso re-homologación, el que el usuario confirma: en el alta sobre un pendiente alcanza con
  el barrido de pendientes, para no tocar por sorpresa movimientos ya resueltos.

### Riesgo anotado, no resuelto

`bancos.ConciliacionSesiones.ConceptosJson` guarda los `ConceptoFinal` elegidos al armar una
conciliación. Una baja que cambie el `ConceptoFinal` de movimientos que participan de una
sesión guardada puede dejar esa sesión filtrando por un concepto que ya no existe en los datos.

### Verificación

Sin proyecto de tests (decisión explícita): se verificó con `dotnet build` limpio en cada paso.

---

## TAREA 00022 — 05/09/2026

**Nota de numeración**: todos los comentarios de versionado en el código de esta tarea dicen
`TAREA: 00021` — es el número que indicaba `~/.claude/TAREAS.md` al arrancar, pero una sesión
concurrente en otro repo (ConsultasGenericas) ya lo había tomado antes de que se registrara acá.
Mismo criterio que ya usó este registro para la misma situación en las TAREA 00015/00019: se
documenta con el número real de esta fila (00022) sin reescribir los ~30 commits ya hechos con
`00021`. Si buscás esta tarea en el código, buscá `TAREA: 00021`, no `00022`.

### Lo que se pidió

> 1. Importar cuentas contables de sistema legacy, sería cuenta y descripción y centro de costo.
> 2. Asignar cuenta contable a perfil.
> 3. Asignar cuenta contable a concepto standard. Acá vamos a tener que crear una ventana para
>    esto ya que no hay un mantenimiento del concepto standard. Al momento de homologar ahora
>    solo pide una descripción y ahora tiene que pedir la cuenta. La misma puede estar vacía.
> 4. Crear una columna de cuenta final así como está la de concepto final. Por defecto lleva
>    la del concepto standard.
> 5. Creación de ventana para conciliación interna de un concepto entre extractos, las
>    mediciones son por fecha + importe automáticos y manual. Copiar el formato de
>    conciliación con archivo externo.

Diseño en
`docs/superpowers/specs/2026-09-05-cuentas-contables-perfil-concepto-conciliacion-interna-design.md`,
con mockups previos evaluados con el usuario antes de planificar. Dos planes de implementación,
ejecutados en orden porque el segundo depende de piezas del primero:
`docs/superpowers/plans/2026-09-05-cuentas-contables.md` (ítems 1-4, 9 tareas) y
`docs/superpowers/plans/2026-09-05-conciliacion-interna.md` (ítem 5, 7 tareas). Ejecutados con
`superpowers:subagent-driven-development`: un subagente implementador por tarea, review de spec
+ calidad por tarea, y fix cuando el review encontraba algo — el detalle de cada hallazgo está
en el historial de revisión de cada tarea, acá va el resumen que le sirve a alguien que lea esto
después.

**Líneas 1-2 · Catálogo de cuentas contables y cuenta en el perfil**

- `bancos.CuentasContables` (Cuenta, Descripción, CentroCosto), con upsert por la clave natural
  `(Cuenta, CentroCosto)` para poder reimportar el export del legacy sin duplicar.
- Pantalla nueva `CuentasContablesForm`: listado + panel de import inline (Excel/CSV con mapeo
  de columnas), mismo patrón que ya usa el importador de extractos.
- `PerfilesBanco.IdCuentaContable`: **solo informativo**. Decisión explícita del usuario: no
  alimenta ningún cálculo de `CuentaFinal` — esa cuenta sale únicamente del concepto estándar
  (ítem 4). El combo vive en `MainForm` (alta/edición de perfil).

**Línea 3 · Cuenta en el concepto estándar, con ventana de mantenimiento nueva**

`bancos.ConceptosEstandar` no tenía pantalla propia — se creaba al vuelo tipeando un nombre
nuevo en `HomologarForm`. Se agregó `IdCuentaContable` a la tabla y dos entradas para asignarla:

- Ventana nueva `GestionConceptosEstandarForm` (accesible desde "Gestión de Homologaciones"):
  grid de conceptos con su cuenta asignada (o vacía) y un diálogo chico para cambiarla. Es el
  mantenimiento masivo que no existía; renombrar/borrar un concepto sigue fuera de alcance,
  como ya estaba decidido en la TAREA 00003.
- `HomologarForm` suma un combo de cuenta junto al de concepto estándar, opcional.

**Línea 4 · Columna "Cuenta Final"**

Mismo mecanismo que `ConceptoFinal`: columna física (`MovimientosArchivo.CuentaFinal`),
editable inline en la grilla del Procesador, autocompletada desde la cuenta del concepto
estándar en los mismos puntos donde ya se resuelve el concepto (import, re-homologación, baja y
reapuntado de una regla). La regla de "no pisar lo editado a mano" es más simple que la de
`ConceptoFinal`: como no hay una `CuentaEstandar` que trackee el último valor resuelto por el
sistema, `CuentaFinal` se autocompleta **solo mientras está vacía** — una vez que tiene
contenido, sólo cambia si el usuario la edita.

**Línea 5 · Conciliación interna entre extractos propios**

Ventana nueva `ConciliacionInternaForm` para el caso de una transferencia entre cuentas propias
(débito en un extracto, crédito en el otro, mismo importe). Copia el formato de la conciliación
con archivo externo (sesiones, pestañas Pendientes/Conciliados, resaltado de candidatos,
auto-conciliar en dos pasadas), en tablas nuevas y paralelas
(`ConciliacionInternaSesiones`/`ConciliacionInternaPares`) que no tocan el código de la
conciliación externa ya en producción. Dos decisiones que surgieron después de armar el primer
plan, agregadas antes de implementar:

- Cada lado de la sesión se elige por **perfil + rango de fechas**, no tildando archivos
  importados puntuales.
- Al **finalizar** una sesión, cada movimiento conciliado recibe como `CuentaFinal` la cuenta
  contable del **perfil del otro lado** (la contrapartida de la transferencia), pisando incluso
  una edición manual — es la única excepción a la regla de la Línea 4, porque acá el disparador
  es una acción explícita de cierre, no un autocompletado pasivo. Si algún perfil no tiene
  cuenta asignada, se bloquea el cierre completo. Mientras un movimiento está conciliado en una
  sesión todavía en proceso, su `CuentaFinal` no se puede editar a mano en el Procesador (se
  avisa y se cancela la edición) — se libera al desconciliar o al finalizar.

### Bugs reales encontrados en el proceso de revisión

Ninguno llegó a la rama sin corregir, pero quedan anotados porque son la clase de error que
`dotnet build` no detecta:

- **`//` como comentario dentro de SQL**: el DDL de `SqlSchema.cs` es texto T-SQL embebido en un
  string de C#; `//` no es un comentario válido ahí (T-SQL usa `--`) y como `DatabaseHelper`
  ejecuta todo `SqlSchema.Ddl` como un solo batch, un error de sintaxis ahí rompía la
  inicialización de **todo** el schema `bancos` en una base nueva, no solo la tabla nueva.
  Corregido apenas apareció (Tarea 1 del primer plan) y evitado en el resto de las tareas.
- **Índice único sobre una expresión inválida**: `CREATE UNIQUE INDEX ... (Cuenta,
  ISNULL(CentroCosto, N''))` no es sintaxis válida de SQL Server (la lista de columnas de un
  índice no acepta expresiones). Mismo riesgo que el bug anterior (rompía todo el batch).
  Corregido a un índice compuesto simple `(Cuenta, CentroCosto)` — SQL Server ya trata dos
  `CentroCosto` NULL como iguales a los fines de unicidad, así que el efecto práctico es el
  mismo.
- **La cuenta se descartaba en silencio al editar sin renombrar el concepto**: en
  `GestionHomologacionesForm.btnEditar_Click`, un early-return pre-existente cortaba antes de
  persistir la cuenta cuando el usuario dejaba el mismo nombre de concepto — exactamente el
  caso de uso principal ("solo quiero fijar la cuenta"). Corregido para persistir la cuenta
  siempre, reapuntando la regla solo si el nombre del concepto realmente cambió.
- **`RefrescarDesdeBase` no sincronizaba `CuentaFinal`**: después de una baja/reapuntado desde
  la gestión de homologaciones, una grilla ya abierta en el Procesador no reflejaba la cuenta
  recién resuelta hasta reabrir el archivo (el dato en la base sí quedaba correcto). Encontrado
  por el propio implementador antes de que llegara a review. Fix de una línea.
- **Botones de la ventana de conciliación interna clippeables al achicar la ventana**: un primer
  intento de arreglo infló `MinimumSize`, pero el cálculo olvidaba el chrome no-cliente de la
  ventana (barra de título + bordes) y seguía clippeando ~19px. Solución definitiva: anclar los
  botones al borde inferior real del panel (`Anchor = Bottom | Right`) en vez de calcular a ojo
  un tamaño mínimo que los evite.

### Corrección post-merge (05/09/2026): la Línea 5 quedó mal diseñada, no solo con un bug visual

Ya mergeado y pusheado a `main`, el usuario probó `ConciliacionInternaForm` corriendo de verdad
y reportó (con captura) dos problemas, uno de implementación y uno de diseño:

- **Bug real de z-order**: `pnlConfigNueva` se agregaba último a `Controls`, y en WinForms el
  último control agregado queda **atrás** del z-order de pintado (al revés de lo intuitivo). Al
  mostrarse, el panel de alta se dibujaba detrás de la lista de sesiones y de los botones en vez
  de taparlos, superponiendo todo. Ninguna revisión (todas basadas en `dotnet build` + lectura de
  código) lo iba a detectar porque nadie corrió la ventana. Fix: `pnlConfigNueva.BringToFront()`.
- **El diseño de "perfil + rango por lado" (línea 226 más arriba) estaba mal**: el usuario aclaró
  que fue un error de redacción suyo en el pedido original. El diseño correcto, que reemplaza al
  anterior:
  - La sesión se crea con **un solo rango de fechas**, sin elegir perfil ni extracto.
  - Los dos paneles de la pestaña Pendientes son **Débitos** y **Créditos globales** — de
    cualquier extracto/perfil que caiga en el rango y los conceptos elegidos — no "Extracto A" /
    "Extracto B" atados a un perfil puntual.
  - La auto-conciliación **no empareja dos movimientos del mismo extracto** (`IdArchivo` igual):
    se excluye explícitamente en las dos pasadas del matching.
  - Como una sesión ya no tiene un perfil fijo por lado, `Finalizar` resuelve el perfil (y su
    cuenta contable) **por par**, a través del `IdArchivo` de cada uno de los dos movimientos
    conciliados — antes lo resolvía una sola vez para toda la sesión.

Se reescribieron `ConciliacionInternaSesion` (ya no guarda `IdPerfilA/B` ni rangos por lado, solo
`FechaDesde`/`FechaHasta`), `ConciliacionInternaPar` (recupera `IdArchivoA/B`, necesarios para
`Finalizar`), `ConciliacionInternaService` completo (`CrearSesion`, el armado de los pools de
pendientes, `AutoConciliar`, `ObtenerPares`, `Finalizar`) y las dos mitades de
`ConciliacionInternaForm` (panel de alta con un rango único, paneles "Débitos"/"Créditos" en vez
de "Extracto A"/"Extracto B"). Se agregó `MovimientoStorage.ObtenerTodos()` porque los pools ya
no se arman por perfil. La tabla `ConciliacionInternaSesiones` se recreó (no había datos reales
todavía) en vez de migrar columna por columna.

### Segunda ronda de correcciones tras pruebas en vivo (07–11/09/2026)

Con el diseño corregido ya funcionando, el usuario siguió probando la ventana real contra un
servidor real y aparecieron tres ajustes más, más una duda todavía sin resolver:

- **Columna "Extracto" en los paneles y en el desempate manual**: como Débitos/Créditos ahora
  mezclan cualquier banco, dos candidatos con la misma fecha e importe eran indistinguibles a
  simple vista (el usuario lo reportó con una captura del diálogo de desempate). Se agregó una
  columna "Extracto" (banco — archivo) en `dgvDebitos`/`dgvCreditos` (vía un wrapper
  `MovimientoConciliable` liviano, ya que `RadGridView` genera las columnas por reflexión) y en
  `SeleccionCandidatoInternoDialog`, más el nombre del extracto de origen en su texto de
  cabecera. Nuevo `ConciliacionInternaService.ObtenerNombresExtracto()`.

- **Bug real: un mismo movimiento quedaba conciliado dos veces en la misma sesión** — encontrado
  por el usuario en producción (dos pares con el mismo `IdMovimientoB`, visto directo en una
  consulta SQL). Causa: `ConciliarPar` sólo chequeaba conflictos contra *otras* sesiones
  `EnProceso` (a propósito, para no bloquearse a sí misma), pero nada impedía repetir el mismo
  movimiento dentro de la propia sesión; y el loop de desempate de Auto-conciliar
  (`btnAutoConciliar_Click`) resolvía cada duplicado contra una lista de candidatos ya vieja, sin
  descontar lo que un desempate anterior del mismo click ya había asignado. Fix en dos capas:
  - Capa de datos (la garantía dura): dos índices únicos nuevos,
    `UX_ConciliacionInternaPares_MovimientoA/B` sobre `(IdSesion, IdMovimientoA)` y
    `(IdSesion, IdMovimientoB)`, con un *dedupe* previo en el mismo `SqlSchema.cs` (conserva el
    par más viejo de cada duplicado) para no romper la inicialización sobre una base que ya tenía
    el duplicado real. `ConciliarPar` atrapa la violación (SQL 2601/2627) y la devuelve como
    mensaje legible en vez de reventar.
  - Capa de UI: `btnAutoConciliar_Click` lleva un `HashSet<int>` de créditos ya asignados durante
    el mismo click, filtra los candidatos de cada desempate contra él antes de abrir el diálogo,
    y cuenta como "pendiente" al que se quedó sin candidatos válidos.

- **Se perdió el "ocultar todo" al crear una sesión nueva**: un edit a mano (fuera de esta sesión
  de Claude) había agregado `.Hide()` de algunos controles en `btnNuevaSesion_Click`, pero sin el
  `.Show()` de vuelta en Confirmar/Cancelar, y sin cubrir la pestaña Pendientes/Conciliados ni la
  barra de botones inferior (que el panel de alta nunca tapó geométricamente, en ninguna
  versión — ni siquiera la original). Se reemplazó por `MostrarPanelNuevaSesion(bool)`,
  simétrico, que oculta/muestra explícitamente todo lo que no es el panel de alta.

- **Duda del usuario, todavía sin acción de código**: reportó que "cada vez que pone una versión
  nueva" se pierde la tabla `Usuarios`. Diagnóstico: no es una migración de SQLite a SQL (ese
  módulo, `ConciliadorContable`, nunca migró; `Auth/DatabaseHelper.InitializeDatabase()` es
  no-destructivo, sólo `CREATE TABLE IF NOT EXISTS`/`INSERT OR IGNORE`). Causa más probable:
  `conciliador.db` vive en `AppContext.BaseDirectory` — dentro de la misma carpeta que el build —
  así que cualquier deploy que limpie esa carpeta antes de copiar el build nuevo se lo lleva
  puesto (`LiquidacionesAuditar` tiene el mismo patrón). Propuesta — moverlo a
  `%ProgramData%\ConciliadorContable\`, migrando el archivo existente una sola vez — **todavía no
  implementada**: el usuario va a probar primero si su proceso de deploy realmente toca el
  archivo antes de decidir.

### Verificación

Sin proyecto de tests (decisión explícita): cada tarea se verificó con `dotnet build` limpio y
un review de spec + calidad; esta entrada resume los hallazgos reales, no repite el detalle
tarea por tarea. Las dos rondas de correcciones post-merge muestran el límite real de ese
proceso: ni una sola de las revisiones automatizadas corrió la ventana — todos los hallazgos de
ambas rondas salieron de pruebas en vivo del usuario contra un servidor real. **Pendiente**:
seguir probando `ConciliacionInternaForm` (en particular el fix del doble-conciliado y el de
ocultar/mostrar al crear sesión) antes de darlo por cerrado.

## TAREA 00039 — 14/09/2026

### Lo que se pidió

> 1. Verificar el error que daba al importar los archivos del banco hipotecario.

### Lo que se hizo
**Línea 1** : se verifico que dentro de la configuracion falta el separador del archivo. 
se incorpora una configuracion en la linea del csvreader para fijar el separador en punto y coma
### Pendiente 
Hay que hacer una configuracion para que no sea fija. por ahora esta funcionando. 
-
## TAREA 00041 — 16/09/2026 (líneas 2 a 7: 21/09/2026)

### Lo que se pidió

> 1. Poder Conciliar con archivos de ARCA sacados de los sistemas de retenciones y percepciones.
>    Para hacer esto vamos a hacer una copia del sistema de conciliación de ARCA OffLine con
>    directivas y archivos xlsx, xls como fuente de datos y archivo CSV de PRESEA.
> 2. Tenemos que colocar en el perfil qué cuenta significa percepción y cuál retención.
> 3. Hacer como con ARCA una carpeta donde vamos a tomar todo el contenido como base de datos.
> 4. Levantar los archivos que van a contener las percepciones y las retenciones del sistema. A
>    diferencia de ARCA, acá viene el tipo de comprobante y el documento en la misma casilla de
>    concepto, una columna de debe y otra de haber.
> 5. Que deje tomar dos archivos de PRESEA, uno por cada cuenta configurada.
> 6. Directivas de conciliación.
> 7. Conciliación. "Solo debe conciliar contra las cuentas subidas en el archivo de PRESEA. Por
>    ejemplo en mi ejemplo solo tenemos percepciones."

Diseño previo en `docs/Diseño/00041-conciliacion-pyr/`: guía, dos flujogramas y 14 maquetas.

### Lo que se hizo

**Línea 1** (hecha a mano por el usuario, antes de esta sesión): copia inicial de los modelos de
ARCA Offline en `Models/Conciliacion PyR/`. Al implementar se reemplazó por `Models/PyR/`: se
borró `PerfilFiscalPyR` (era el perfil online, con clave fiscal y API, que acá no se usa) y se
sacó del `.csproj` una carpeta `<Folder>` que apuntaba a un directorio inexistente.

**Línea 2** — `PerfilOfflinePyR` con una lista de `CuentaPyR` (código, nombre, percepción o
retención, e impuesto IVA/IIBB/Ganancias), en la tabla nueva `arca.ArcaPerfilesPyR` (cuentas y
directivas en JSON, como `ArcaPerfilesOffline`). Pantallas: lista de perfiles, detalle con la
grilla de cuentas y diálogo de cuenta. El perfil quedó más chico que la copia: PRESEA exporta el
mayor siempre en Excel, así que se sacaron tipo de archivo, separador, encoding y las posiciones
`Pos*`; sin cabecera, las mismas casillas de columna se cargan con el número de columna.

**Línea 3** — `ArcaPyRImporter` lee toda la carpeta de ARCA. **El formato se detecta por
contenido, no por extensión**, porque los dos archivos vienen como `.xls` pero sólo uno lo es: el
de IVA es un Excel binario (BIFF, que ClosedXML no abre — se agregó ExcelDataReader 3.8.0) y el de
IIBB es una tabla HTML en UTF-8 sin BOM ni charset declarado (si se adivina el encoding se lee
"RetenciÃ³n" y la operación deja de reconocerse). El número se normaliza igual de los dos lados
(sólo dígitos, sin ceros a la izquierda). Un archivo no reconocido no corta la carga.

**Línea 4** — `PreseaPyRImporter` levanta un mayor por cuenta, elegida al agregar el archivo. El
concepto se separa con `^(SEGUN|POR ANULACION)\s+(tipo)\s+(número)(?:\s+de\s+(proveedor))?$`:
la parte del proveedor es opcional porque **las anulaciones no la traen** (22 en julio), y con el
patrón original habrían quedado como filas sin comprobante. Lo que no respeta el patrón (17
minutas financieras en julio) se carga marcado y resaltado, no se descarta.

**Línea 5** (pedida por el usuario después de probarlo) — el diálogo de elegir cuenta arranca en
la primera cuenta **sin mayor cargado** y marca las que ya tienen archivo. Antes arrancaba siempre
en la primera y el segundo archivo pedía reemplazar al primero.

**Línea 6** — `DirectivaPyR` con cinco campos propios de PyR (número, número últimos 8 dígitos,
importe, fecha, proveedor): el mayor de PRESEA no tiene CUIT ni punto de venta, así que las
directivas de Offline no servían. Tres por defecto: número completo (fija), últimos 8 dígitos más
importe, e importe más fecha más proveedor. La de los últimos 8 dígitos existe porque AFIP no
siempre escribe el número como PRESEA (DREAMCO `166000442096` contra `16600442096`; ALIMENTOS
SARANDI `315520`, sin punto de venta, contra `10200315520`). Se editan desde Perfiles PyR y desde
la propia pantalla de conciliación.

**Línea 7** — `ConciliacionPyRService`: alcance por las cuentas con mayor cargado (lo pedido: las
392 retenciones de IIBB de ARCA quedan fuera y sólo se informan), exclusión de las filas de ARCA
con importe 0 (6 notas de crédito de IIBB que PRESEA no registra; decisión del usuario),
neutralización de las anulaciones que suman cero con su factura, y las directivas en orden con
comparación de importe exacta al centavo. El resultado va en una pestaña nueva con resumen por
cuenta, aviso de lo excluido, filtro por estado y colores; caduca solo si cambia la carpeta, un
mayor, las directivas o el perfil. Exportación a Excel con hojas Detalle y Resumen.

Entrada en el menú principal del shell (`FormMenuPrincipal`), no en el `FormMenu` de ArcaCliente,
que no se instancia en ningún lado: dos botones ("Percepciones y Retenciones" y "Perfiles PyR")
con el permiso nuevo `ArcaPyR`, que nadie tiene hasta que se lo otorguen.

### Verificación

Sin proyecto de tests (decisión del repo). Se verificó así:

- **Importadores y servicio** contra los cuatro archivos reales de julio 2026, con una consola
  descartable: ARCA 3851 registros; PRESEA IVA 2056 filas (17 sin comprobante, 22 anulaciones);
  los números coinciden entre los dos lados en 1750 de 2039 filas de IVA y 901 de 984 de IIBB.
- **Conciliación** contra `_fuente/simulacion-julio.py`, una simulación en Python de las reglas de
  la guía escrita antes del código: **los números dieron idénticos** — IVA 1827 conciliados / 24
  diferencias / 718 sólo ARCA / 161 sólo PRESEA / 44 anuladas; IIBB 838 / 20 / 26 / 118 / 8; por
  directiva 2530, 91 y 88. Además, cada fila de ARCA y de PRESEA aparece exactamente una vez.
- **Pantallas**, con capturas contra una base LocalDB descartable comparadas con las maquetas:
  guardar y releer el perfil, estados vacío y de error, conciliar, filtrar, exportar (se abrió el
  Excel generado) y la caducidad del resultado al quitar un mayor.
- El servidor compartido (`192.168.7.51`) no se tocó en ningún momento.

**Pendiente de prueba real**: los botones que abren diálogos (elegir archivo, guardar el Excel) y
el uso completo en la aplicación, que el usuario ya probó por su cuenta antes del cierre.

### Decisiones y desvíos

- **Revisión de Codex salteada por decisión del usuario** ("podemos saltear la revisión porque es
  lo que acabo de hacer"). La convención pide hasta 2 rondas; no se hizo ninguna y no hay archivos
  en `docs/Revisiones/`. Queda anotado para que no parezca un paso olvidado.
- **Flujograma y maquetas los hizo Claude, no Codex**, que estuvo sin cuota hasta el 23/09.
- **Archivos repetidos en la carpeta de ARCA**: se saltean por contenido idéntico. El portal baja
  el reporte como `Listado - <fecha>.xls`; bajarlo dos veces duplicaba en silencio todos los
  importes de IIBB (pasó con la carpeta de ejemplo).
- El combo de perfil de la pantalla permite cambiarlo y descarta lo cargado, con confirmación.
- Una directiva sin campos se rechaza en su propio diálogo, no al aceptar la lista como mostraba
  la maqueta `05-directivas-pyr-error`.

### Pendiente

- Al primer uso se crea la tabla `arca.ArcaPerfilesPyR` en el servidor compartido.
- IIBB dejó 118 filas "Sólo PRESEA" de proveedores que no están en la consulta de Santa Fe
  (MASTELLONE, PONDESUR): puede ser que esa cuenta incluya percepciones de otras provincias.
- El separador fijo del CSV de la TAREA 00039 sigue sin ser configurable (no es de esta tarea).

## TAREA 00046 — 23/09/2026

### Lo que se pidió

> 1. Estaba haciendo unos cambios en la importación para agregar un campo operador, ya tengo todo
>    hecho. También agregué campo nuevo en la tabla de perfiles.
> 2. Tengo que cambiar el archivo y no me lee los encabezados
>    (`presea\iibb202607.XLSX`; en la tabla el perfil está ajustado a lo que viene en el archivo).
> 3. Se me desconfiguró la pantalla cuando entré en FormConciliacionPyR.

Sin diseño previo: son ajustes sobre pantallas que ya existen, sin cambio de circuito.

### Lo que se hizo

**Línea 1** — El campo operador lo agregó el usuario a mano (modelo, perfil, grilla, storage y
columna en el `CREATE TABLE`). Acá se completó con dos correcciones que impedían que funcionara:

- `PreseaPyRImporter.LeerFila` buscaba la columna como `Valor("Operador")`, pero la clave del
  diccionario es `"operador"`: lanzaba `KeyNotFoundException` en la primera fila, y ese tipo de
  excepción no lo atrapa la pantalla, así que el error salía como cuelgue y no como aviso.
- Faltaba el `ALTER TABLE`. El DDL del módulo crea las tablas sólo `IF OBJECT_ID(...) IS NULL`,
  así que en una base donde el módulo ya se usó (la de producción, desde la TAREA 00041) la
  columna `ColOperador` nunca se creaba y la lectura del perfil fallaba. Se agregó un `ALTER`
  idempotente con `IF COL_LENGTH(...) IS NULL`.

Por decisión del usuario el operador es **obligatorio**: si el perfil no lo mapea o el archivo no
lo trae, el mayor se rechaza por columnas faltantes.

**Línea 2** — El export nuevo de PRESEA tiene otro encabezado: `codigo, nombre, fecha, concepto,
concepto_1, concepto_2, centro, debe, haber, fecha_comp, operador`. Dos diferencias que rompían la
lectura: **no trae `asiento`**, que era obligatorio, y **`concepto` pasó a ser el nombre de la
cuenta** ("PERCEPCIONES IIBB SANTA FE") mientras el concepto real, con tipo, número y proveedor,
quedó en `concepto_1`. El asiento pasa a ser opcional (si el perfil lo deja vacío, el mayor se lee
y la columna queda en blanco) y el resto se resuelve mapeando el perfil, sin tocar código. De
paso, el archivo nuevo trae el **nombre completo del proveedor**, no cortado a 16 caracteres.

**Línea 3** — La pantalla no se desconfiguró sola: al abrir `FormConciliacionPyR` en el diseñador
de Visual Studio, el diseñador reescribió `FormConciliacionPyR.Designer.cs` y
`FormPerfilPyRDetalle.Designer.cs` enteros y creó tres `.resx`. Lo concreto: el cuadro de la
carpeta pasó de 426 a 1026 px y tapaba los botones, y la grilla de mayores de 544 a 600. Se
restauraron los dos designer commiteados (los verificados contra las maquetas) y se repuso a mano
el control del operador que el usuario había agregado desde el diseñador, en la misma posición.

### Verificación

- `iibb202607.XLSX` con el perfil ajustado: 984 filas, 0 sin comprobante, 4 anulaciones, operador
  cargado en todas (OLOPEZ, CBONINO, JVALLEJO…), y la conciliación contra ARCA da los mismos
  números que con el archivo viejo: 838 conciliados / 20 diferencias / 26 sólo ARCA / 118 sólo
  PRESEA / 8 anuladas.
- Capturas de las dos pantallas restauradas, con la columna y el campo Operador a la vista.
- Los cinco casos de error de encabezados quedaron reproducidos en la consola de prueba (ver la
  respuesta al usuario en el chat): con el mapeo viejo contra el archivo nuevo da "Faltan las
  columnas asiento", y apuntando a `concepto` en vez de `concepto_1` se lee todo como filas sin
  comprobante.

### Pendiente

- **Un perfil mapea las columnas de todos sus mayores.** Si el export de IVA sigue con el formato
  viejo y el de IIBB pasa al nuevo, un mismo perfil no puede leer los dos: hoy hay que usar un
  perfil por formato. Si los dos exports pasan al formato nuevo, el tema desaparece.
- Los archivos del formato viejo ya no se pueden leer, porque el operador es obligatorio.
- El archivo nuevo trae `codigo` y `nombre` de la cuenta: se podría preseleccionar sola la cuenta
  al agregar el mayor, en vez de la primera libre. Quedó anotado, no implementado.



<!-- Fecha: 05/10/2026 - TAREA: 00063 - Linea: 1 - Se registra el análisis del filtro por lista de CUIT sin implementar cambios. -->
<!-- Fecha: 05/10/2026 - TAREA: 00063 - Linea: 2 - Se registra el diseño de importación de proveedor y se distinguen los acuerdos de las propuestas para revisión. -->
## TAREA 00063 — 05/10/2026

### Pedido

1. Analizar conciliación contra ARCA con filtro por lista de CUIT asociado al perfil.
2. Analizar conciliación contra comprobantes pendientes de un proveedor, con formato de archivo
   guardado por CUIT. El usuario pidió actuar como analista y no modificar código.
3. Reservar el número de tarea y registrar el resultado en el historial.
4. Preparar un archivo resumido para enviar al cliente por correo.
5. Diseñar las pantallas como propuesta visual.

### Documentación elaborada

Especificación: [Conciliación ARCA por CUIT y proveedor](superpowers/specs/2026-10-05-conciliacion-arca-cuits-proveedor-design.md).

Consolida 21 decisiones del taller: modalidades excluyentes en el perfil, reemplazo de la
lista CUIT, formato único por proveedor, CUIT agregado desde el contexto, importe sin
interpretación de deuda, previsualización de solo lectura, equivalencias al catálogo existente
con confirmación inicial, bloqueo total por errores y exportación de resultados sin PRESEA
en modalidad proveedor. Mantiene directivas y fechas actuales.

Incluye circuitos, modelo de información propuesto, impacto localizado y 33 criterios de
aceptación futuros. Las propuestas P01–P04, P06 y P08–P09 se distinguen de las decisiones confirmadas;
los signos P07 y las exclusiones P05 fueron confirmados como D20/D21. Estado: **para revisión**, no aprobado
para implementación. No se creó un plan de implementación.

<!-- Fecha: 05/10/2026 - TAREA: 00063 - Linea: 2 - Se registra la confirmación puntual de signos sin extenderla al resto de las propuestas. -->
Actualización del taller: el usuario confirmó comparar la magnitud del importe y asignar el
signo del resumen por tipo (FC/ND positivo, NC negativo), conservando el valor original en
la previsualización. Se actualizó la especificación y el criterio A27; no se modificó código.

<!-- Fecha: 05/10/2026 - TAREA: 00063 - Linea: 2 - Se registra la exclusión por tipo confirmada sin permitir que se omitan errores fiscales individuales. -->
El usuario confirmó excluir pagos, recibos y movimientos ajenos al alcance mediante una
clasificación por tipo y CUIT. La previsualización los identifica y cuenta; las decisiones
confirmadas se reutilizan. Un tipo desconocido sigue bloqueando hasta clasificarlo.

<!-- Fecha: 05/10/2026 - TAREA: 00063 - Linea: 4 - El archivo para correo resume el alcance sin incluir propuestas técnicas todavía no confirmadas. -->
**Resumen para cliente:** [PDF de una página](../output/pdf/TAREA-00063-resumen-cliente.pdf),
con [texto editable](Diseno/00063-conciliaciones/resumen-cliente.md). Preparado para adjuntar;
no se envió ningún correo.

<!-- Fecha: 05/10/2026 - TAREA: 00063 - Linea: 5 - Las maquetas permiten revisar estados e interacciones sin modificar formularios de producción. -->
**Diseño:** [maqueta navegable](Diseno/00063-conciliaciones/pantallas.html) y
[guía de pantallas](Diseno/00063-conciliaciones/guia-pantallas.md). Siete pantallas de escritorio:
perfil, lista CUIT, selección de proveedor, archivo/formato, tipos/exclusiones,
previsualización y resultado. Incluye ejemplos de bloqueo y carga válida, sin acceso a SQL.

### Verificación y límites

Revisión de código y coherencia documental únicamente. Se identificaron el filtro de fechas
previo al motor, el tratamiento actual de signos, la normalización de tipos del modo offline,
las etiquetas ARCA en los exportadores y el riesgo del guardado de perfiles mediante borrado
completo al incorporar relaciones hijas. No se modificó ninguno de esos comportamientos.
No se consultó la base, no se ejecutaron pruebas funcionales de la aplicación ni se procesaron archivos reales.
Los cambios de código que ya estaban presentes en el directorio quedaron fuera de esta tarea.

Se verificó el PDF mediante render y revisión visual de su única página. Se recorrieron las
siete maquetas en navegador: modalidad, clasificación y exclusiones, bloqueo por tipo o fecha,
corrección del formato, carga válida, filtro del resultado y reemplazo de la lista. Sin errores
de ejecución ni desbordes horizontales de página en 768, 850, 1280 y 1536 píxeles.

### Correlativo

`~/.codex/TAREAS.md` no existía. El registro histórico `~/.claude/TAREAS.md` llegaba a 00062;
se registró 00063 allí y en la ruta requerida por AGENTS.md, dejando documentada la continuidad.

## TAREA 00064 — 05/10/2026 — ArcaCliente web

### Pedido

1. Trabajar en un worktree separado mientras se modifica el homologador.
2. Reemplazar los formularios por una interfaz web basada en la maqueta, usando el mismo backend.
3. Primera entrega limitada a conciliación ARCA y proveedores según TAREA 00063.

### Implementación

- `ArcaCliente.Core` compila las fuentes de servicios/modelos existentes. WinForms lo referencia.
- `Conciliador.Web` y solución independiente: perfiles, lista CUIT reemplazable, CUIT contextual,
  configuración automática por proveedor, equivalencias/exclusiones, vista previa estricta,
  directivas, cuatro estados, resumen por CUIT y exportación del resultado a Excel.
- Configuración SQL por entidad con control de versiones; autenticación con los usuarios SQLite
  actuales y permisos por acción. Archivos/resultados privados por circuito.
- Demostración local explícita con datos sintéticos; sin acceso a la base productiva.
- 23 pruebas automatizadas, integración con SQL Server LocalDB y recorrido de navegador.
- Revisión independiente corregida: fechas ISO, período original, tiques FC/NC/ND,
  guardados fallidos y equivalencias ambiguas o con distinta capitalización.
- Documentación de ejecución, límites, coexistencia y pruebas en `docs/ArcaWeb.md`.
- Sin cambios en AgrupadorConceptos ni en el directorio de trabajo original.

Rama `codex/arca-web`, base `30e6924`; pendiente de revisión e integración por el usuario.
No se desplegó en producción. PyR, conexión online y exportación fiscal PRESEA fuera de alcance.

## TAREA 00065 — 05/10/2026 — Web con el perfil PRESEA existente

1. Conectar la web a la misma configuración del escritorio y verificar la importación real.
2. Excluir los dos registros con código AFIP 0, confirmados como no fiscales por el usuario.

Se retiró el intento de detector de layout: la causa inicial era que la web estaba en Demo.
Se verificó la aplicación activa en `Y:\ConciliadorContable`, su SQL Server y el perfil
PRESEA en `arca.ArcaPerfilesOffline`. El lanzador `Tools/Start-ArcaWeb.ps1` reutiliza esa
configuración y los usuarios SQLite actuales, sin copiar credenciales ni modificar el escritorio.
Instancia local HTTPS en localhost:5085; se inicializaron las tablas web y rowversion.

Además se reprodujo una diferencia de lectura: el perfil dice UTF-8, pero el archivo PRESEA
contiene Latin-1. Adaptador del sistema con aviso visible y sin cambiar el perfil; conserva
los campos fiscales/importes de WinForms. Se mantiene validación estricta para proveedores.
Exclusión explícita `000` guardada sólo en `arca.WebPerfiles` del perfil PRESEA.
Se comprobó que el registro base del perfil quedó idéntico tras guardar la exclusión.

24 pruebas correctas. Archivos de septiembre verificados íntegramente: PRESEA 3.364 filas,
3.362 válidas/2 excluidas; ARCA 4.448 filas, 4.412 válidas/36 excluidas. Con sus directivas:
3.216 conciliados, 49 diferencias, 1.147 sólo ARCA y 43 sólo sistema.
Login HTTPS verificado en navegador; ingreso con credenciales reales pendiente del usuario.
Sin cambios en homologador ni en el checkout original. Sin archivos comerciales versionados.

Corrección de arranque dentro de 00065: la instancia `dotnet run` en Production no servía
Blazor, CSS aislado ni el módulo de reconexión (HTTP 500). El lanzador ahora publica Release
en `bin/LocalHost` y ejecuta ese contenido completo. Login y cinco recursos verificados con
HTTP 200; formulario de ingreso abierto y revisado visualmente. Conexión y perfil conservados.

## TAREA 00066 — 05–06/10/2026 — Colores y exportación compatibles con WinForms

1. Aplicar los cuatro colores de estado del escritorio a tarjetas y filas de la web.
2. Conservar exactamente la planilla de conciliación exportada por WinForms.

La pantalla consulta `EstadoConciliacionColores.Rgb`: conciliados verde (170,240,209),
diferencias amarillo (254,240,186), sólo ARCA/proveedor rosado (255,205,210), sólo sistema
lavanda (206,212,237). Texto oscuro y selección diferenciada con borde.

El adaptador web reutiliza `ConciliacionExcelExporter.Exportar`, con un temporal independiente
por descarga que se elimina al finalizar. Se recuperan la hoja original, sus 14 columnas,
nombre del proveedor, descripción fiscal, intentos de directivas, título, resumen final,
colores, bordes, anchos y encabezado congelado. El circuito proveedor cambia sólo las
etiquetas de la fuente. Nombre de descarga igual al escritorio: Conciliacion_yyyyMMdd_HHmm.xlsx.
El exportador original del escritorio no fue modificado.

26 pruebas correctas. Regresión comparada celda por celda contra el exportador original,
incluyendo tipos, estilos y estructura; variante de proveedor verificada. Colores CSS
comprobados en navegador. Captura de ejemplo en `docs/Diseno/00066-colores-exportacion/colores.jpg`.
La automatización del navegador no recibió el evento de descarga de Blob; no hubo errores
de aplicación ni consola. El contenido Excel está verificado por las pruebas de servicios.

Salida Release publicada localmente. El 06/10 hubo una interrupción temporal de acceso a Y;
tras recuperarse se inició la instancia con la configuración real del escritorio.
Login HTTPS abierto en navegador y recursos web con HTTP 200 en https://localhost:5085.
Se conservaron el lanzador, el perfil y los usuarios existentes. Checkout original sin cambios.

## TAREA 00067 — 06/10/2026 — Carpeta ARCA completa y rango desde sistema

1. Recuperar la lectura de todos los CSV de la carpeta ARCA, como en WinForms.
2. Obtener el rango inicial de la fecha mínima y máxima del archivo del sistema.

La web usa la carpeta del perfil, con respaldo configurable en el lanzador. Reúne CSV
sin subcarpetas; proveedor y sistema mantienen un único archivo. No limita el histórico
completo a diez archivos o 50.000 filas agregadas. Cada CSV conserva sus límites de lectura.
El período queda vacío hasta una importación válida del sistema, se recalcula si cambia
el archivo/formato y conserva ajustes manuales al actualizar ARCA. Cargas fallidas invalidan
entradas y resultados anteriores.

Los históricos reales contienen columnas vacías y dos filas con una columna sobrante por
la representación de moneda «&euro;». Se conserva el mapeo por posición del escritorio,
con aviso en filas discrepantes y acceso a la fila original; no se cambian sus valores.
Se mantienen las validaciones fiscales y la lectura estricta del proveedor/sistema.

29 pruebas correctas. Carpeta real: 8 CSV y 75.595 filas. PRESEA determina 04/05/2026 a
30/09/2026 y deja 53.744 ARCA fuera del filtro. Verificación en memoria sin escrituras SQL.
Navegador: control de carpeta y rango 05/09 a 26/09 derivado del ejemplo comprobados.
Captura: docs/Diseno/00067-carpeta-arca/ejemplo.jpg. Checkout original sin cambios.

Salida Release actualizada e iniciada con configuración real del escritorio. Login HTTPS
y recursos web HTTP 200; formulario abierto en navegador en https://localhost:5085/account/login.

## TAREA 00068 — 06/10/2026 — Traslado del worktree ArcaCliente a C:\Codex

1. Trasladar el trabajo web aislado a C:\Codex y conservar rama e historial.

El worktree Git está en C:\Codex\arca-web\ConciliadorContable, rama codex/arca-web,
commit 5b46918. El worktree anterior se archivó después de verificar que no tenía
cambios pendientes. El original C:\Sistemas\ConciliadorContable conserva su rama y
checkout. Se restauraron las dependencias y se reinició el host web desde D:, con login
HTTPS 200 en https://localhost:5085/account/login.

La opción projectlessWorkspaceRoot de la configuración de Codex determina espacios sin
proyecto; no cambió la ubicación del worktree Git ya creado. La app no admite registrar
el checkout trasladado como worktree administrado mediante attach_worktree, aunque Git
lo reconoce correctamente. Los próximos comandos de este trabajo deben usar la ruta D:.

## TAREA 00069 — 06/10/2026 — Continuidad del perfil de proveedor

1. Conservar el perfil editado al pasar de Perfiles a Conciliación.

El enlace «Continuar con este perfil» transmite su identificador y la pantalla de
conciliación lo presenta seleccionado. En proveedor, el CUIT contextual se solicita
allí, con regla visible de 11 dígitos, aviso junto al campo y botón Continuar
habilitado sólo cuando es válido. La validación del servidor se mantiene. El texto
de Perfiles indica correctamente que el CUIT se completa en el siguiente paso.

Causa observada: el enlace anterior abría la conciliación con el selector vacío.
El registro del intento del usuario muestra además una validación fallida de CUIT,
que antes sólo aparecía después de pulsar Continuar. Recorrido reproducido en
navegador desde nuevo perfil hasta la carga de archivos, con CUIT de ejemplo.
28 pruebas de servicios correctas y compilación web sin errores. Captura de la
validación: docs/Diseno/00069-perfil-proveedor/cuit-requerido.jpg.

Salida Release actualizada en C:\Codex. Login HTTPS 200 en https://localhost:5085/account/login.

## TAREA 00072 — 06-07/10/2026 — Percepciones y retenciones en la web

1. Permitir el acceso con permiso ArcaPyR y administrar los perfiles PyR existentes.
2. Leer la carpeta ARCA y los mayores Excel por cuenta con los importadores del escritorio.
3. Conciliar con las directivas originales y mostrar cinco estados, resumen y Excel compartido.
4. Verificar compatibilidad, documentar y preparar una entrega piloto aislada.

Se agregaron las pantallas de perfiles y conciliación PyR al host web. El perfil
conserva cuentas, formato del mayor, carpeta y directivas de la tabla SQL existente.
La web guarda por perfil y comprueba WebVersion para evitar sobrescribir una edición
concurrente. Los usuarios con ArcaPyR pueden ingresar sin requerir ArcaOffline.

La carpeta ARCA usa el importador original y informa duplicados/no reconocidos.
Cada mayor XLS/XLSX se asocia a una cuenta y conserva Operador, Asiento opcional,
conceptos sin comprobante y anulaciones. Las fuentes se previsualizan sin editar;
los cambios de perfil, carpeta, mayor o directivas invalidan resultados anteriores.
El motor y exportador de la TAREA 00041 producen el resultado y sus dos hojas Excel.
No se incorporó la exportación fiscal a PRESEA, reservada para un motor compartido.

Verificación del 07/10: compilación Release web y escritorio sin advertencias ni
errores; 35 pruebas correctas con SQL LocalDB desechable. En navegador, el ejemplo
recorrió selección, carga, cinco estados (1/1/1/2/2), exclusiones, resumen por
cuenta y guardado/continuación de un perfil actualizado. La paridad de las celdas
y estilos Excel se verificó por prueba automatizada. Captura:
docs/Diseno/00072-pyr-web/resultados.jpg. Falta validar archivos PyR comerciales
en la instalación del cliente antes de habilitarla a otros usuarios.

## TAREA 00073 — 07/10/2026 — Consulta de movimientos del homologador WinForms

1. Completar la ventana ConceptosListado iniciada por el usuario y abrirla desde el
   quinto botón de Gestión de Homologaciones, después de Conceptos Estándar.
2. Consultar por fecha del movimiento (desde/hasta inclusivos) y uno o varios conceptos
   finales, de todos los perfiles, únicamente al presionar Consultar.
3. Exportar a Excel las filas consultadas, con fechas e importes tipados y formato uniforme.

La selección con casillas sigue el manejo de la conciliación interna. Se muestran las
nueve columnas funcionales: Fecha, Concepto original, Descripción original, Débitos,
Créditos, Concepto estándar, Concepto final, Cuenta final y Perfil. Id e IdArchivo no
se exponen. Se conservan importes nulos y las cuentas como texto (incluidos ceros iniciales).
La grilla usa dd/MM/yyyy y cultura es-AR con miles y dos decimales; Excel conserva
fechas reales dd/mm/yyyy y números con formato #,##0.00 mediante TablaExcelExporter.

El catálogo carga al abrir, sin traer movimientos. La consulta y la exportación corren
fuera del hilo de interfaz. Cambiar cualquier filtro limpia los resultados y deshabilita
la exportación hasta volver a consultar. La consulta SQL parametrizada usa la fecha
histórica de texto: prioriza día/mes, admite ISO y horas; valores vacíos o inválidos
quedan fuera del rango (aviso visible). No se alteró el almacenamiento ni la conciliación
interna, que tenían cambios locales previos. Se agregaron storage, modelo y servicio
específicos para preservar nulos y evitar que IDs aparezcan por autogeneración de columnas.

Verificación: build Debug del shell WinForms correcto, cero errores y siete advertencias
preexistentes en inicialización del módulo, nulabilidad y DPI. Ocho pruebas ejecutables
correctas contra una base SQL LocalDB temporal: auto-inicialización, validación, extremos,
fechas mixtas, varios perfiles/conceptos, apóstrofes parametrizados, Excel, disparo manual,
invalidez de resultados y posición del quinto botón. La instancia automática MSSQLLocalDB
no inicia en este equipo; se utilizó ArcaWeb00064 y se eliminó sólo la base temporal creada
para las pruebas. No se consultaron movimientos de la base productiva.

Pruebas: `dotnet run --project Tools/Homologador.Tests/Homologador.Tests.csproj`.
Ejecutable actualizado: `ConciliadorContable/bin/Debug/net10.0-windows/ConciliadorContable.exe`.

## TAREA 00074 — 07/10/2026 — Débitos y créditos absolutos en la consulta

1. Aplicar valor absoluto a ambas columnas de la consulta de movimientos.

ConsultaMovimientosService normaliza Débitos y Créditos después de leerlos, conservando
los nulos. Grilla, totales y Excel reciben los mismos valores absolutos. La base mantiene
los signos originales. Se ajustaron las pruebas de SQL y Excel para comprobar negativos,
positivos, cero, nulos y preservación de los valores almacenados.

Verificación: compilación Debug del shell correcta, sin advertencias ni errores en la
compilación incremental. Ocho pruebas correctas contra SQL LocalDB temporal. Dos intentos
previos agotaron la espera de 20 segundos de la segunda consulta en la prueba de ventana;
el recorrido completo pasó al repetir con diagnóstico adicional, sin modificar la lógica
ni aumentar el límite. Queda registrado ese comportamiento intermitente del ensayo UI.
Ejecutable Debug actualizado.

## TAREA 00075 — 07/10/2026 — Diferencia entre débitos y créditos en el pie

1. Agregar la diferencia Débitos − Créditos junto a los totales de la consulta.

El pie de ConceptosListado incluye «Diferencia (D − C)» calculada con los mismos
importes absolutos que alimentan los totales visibles. La diferencia conserva su signo
y usa cultura es-AR con separadores de miles y dos decimales.

Verificación: compilación Debug del shell correcta, cero errores y la advertencia
preexistente CA2255 del inicializador del módulo. Ejecutable Debug actualizado.

## TAREA 00076 — 07/10/2026 — Borrado protegido y mejoras de conciliación externa

1. Borrar filas de movimientos desde ProcesadorForm, impidiendo borrar movimientos
   tomados para conciliaciones internas o externas en curso o finalizadas.
2. Conciliar un registro externo contra varios movimientos de extracto: el usuario
   confirmó que la suma de los importes debe coincidir exactamente.
3. Homogeneizar fechas e importes de la conciliación externa y su exportación.
4. Ampliar la selección de extractos y sugerirlos por rango editable, inicialmente
   obtenido de las fechas del archivo externo.

Estado: diseño y plan preparados con Astra, razonamiento medio, y aprobados por
el usuario el 07/10/2026. Implementación en curso con Sol 6, razonamiento medio.
Los cambios locales anteriores se preservan; la verificación usa datos de prueba.

Documentos: docs/superpowers/specs/2026-10-07-conciliacion-segura-design.md y
docs/superpowers/plans/2026-10-07-conciliacion-segura.md.

La propuesta protege también pendientes dentro del alcance guardado de sesiones,
rechaza completo un lote con movimientos bloqueados, exige suma decimal exacta,
desconcilia grupos completos y evita duplicar importes externos en Excel. El selector
amplio usa fechas originales de movimientos y conserva las selecciones al filtrar.
No se ejecutaron pruebas ni compilaciones en esta etapa documental.

## TAREA 00082 — 09/10/2026 — Conciliación externa editable desde el Designer

1. Trasladar a `ConciliacionExternForm.Designer.cs` los controles y la configuración
   visual incorporados por código: fechas, Mostrar todos, estado y aviso del rango,
   panel y divisor de extractos/conceptos, grilla y columnas del selector, resumen
   inferior, selección múltiple, tamaños, posiciones y texto del botón de conciliación.

Los controles se declaran como campos y se inicializan en `InitializeComponent`, con
los ciclos BeginInit/EndInit de Telerik y SplitContainer. Los eventos se conectan a
métodos del `.cs`, que conserva la carga de datos, la selección persistente, el resumen
y el formato dependiente de los registros. Se elimina la lista de archivos oculta
reemplazada por la grilla y los helpers visuales sin uso. Se preservan los demás cambios
locales que ya estaban pendientes.

Verificación: build Debug del shell correcto, cero errores y cuatro advertencias
preexistentes (CA2255, dos CS8632 y WFO0003). Las 13 pruebas existentes seleccionadas con
`CONCILIACION_SEGURA_ONLY=1` pasan, incluida la construcción del formulario, carga de
extractos, selección de casillas, conservación fuera del rango y recuperación al mostrar
todos. Datos en una base SQL LocalDB temporal; captura del formulario revisada visualmente.
`git diff --check` correcto para los dos archivos del formulario. No se abrió el diseñador
de Visual Studio en esta sesión.

## TAREA 00083 — 09/10/2026 — Fechas tipadas y migración con Fecha2

1. Adaptar importación, modelos y consumidores para que la fecha operativa sea un
   valor tipado y se persista como SQL `date`, validándola al entrar.
2. Acomodar la base existente usando la columna `fecha2` que creó el usuario como
   intermedia y conservando el texto original.

Decisiones expresas: rechazar el archivo completo si alguna fecha importable falta
u ofrece un valor inválido, informando filas; utilizar `fecha2` para evitar perder
el dato anterior. El orden día/mes se propone por coherencia con los datos actuales;
no hubo confirmación expresa de ese criterio para todas las fuentes futuras.

Diagnóstico sólo lectura sobre la base configurada, sin ejecutar el inicializador:
64.875 movimientos, ninguno vacío ni no convertible por las conversiones SQL
consultadas. 20.892 fechas con barras admiten también una interpretación mes/día
con otro resultado. `fecha2` es `smalldatetime NULL`: 45.992 valores coinciden con
la conversión día/mes, ninguno difiere ni tiene hora distinta de cero; 18.883 están
vacíos. No hay ítems ni sesiones externas; existen tres sesiones internas.

Propuesta: `Fecha date NOT NULL` en movimientos e ítems externos, fechas .NET
tipadas, parser de entrada determinista, consultas sin reparsing y migración
transaccional con diagnóstico previo. Completar sólo faltantes de `fecha2`, verificar
las conversiones y conservar la columna textual como `FechaTextoOriginal` antes
del cambio de nombres. Ensayar antes en una base aislada y coordinar el corte.

Diseño: `docs/superpowers/specs/2026-10-09-fechas-tipadas-design.md`.
Estado: diseño preparado para revisión. Sin cambios de código ni escrituras en
la base operativa para esta tarea; implementación, pruebas y migración pendientes.

Aprobación del 09/10/2026: el usuario confirmó el diseño con «esta ok», incluyendo
la interpretación día/mes/año. Se actualizó el spec y se preparó el plan
`docs/superpowers/plans/2026-10-09-fechas-tipadas.md`: parser compartido, migrador
independiente, contrato tipado e importación atómica, presentación/SQLite y ensayo
con corte coordinado. Plan revisado contra el spec; recomendada ejecución nativa
con revisión independiente final. Pendientes revisión del plan y elección del
método. Esta etapa sólo modifica documentación; no se ejecutó la migración.

### Ejecución y cierre — 13/10/2026

Se agrega el ítem 3 a pedido del usuario durante la verificación, antes de cerrar:

3. Corregir las ventanas que no muestran los acentos «por un tema de codificación»
   y retirar el texto «Los registros sin fecha válida quedan fuera del rango» de la
   ventana de consulta de conceptos, que dejó de corresponder al contrato nuevo.

**Ítem 1 — fechas tipadas.** Parser común (`FechaBancariaParser`) independiente de
cultura y zona horaria. La importación acumula las incidencias (archivo, hoja, fila,
valor, motivo) y rechaza el archivo completo antes de crear cabecera o movimientos;
cabecera y lote comparten una transacción, probada con un fallo SQL provocado. Modelos,
consultas, comparadores, selector, diálogos, grillas y Excel usan fecha real
(`dd/MM/yyyy` en pantalla; fechas con formato en Excel). `MigradorDataBanks` valida la
fecha antes de copiar desde SQLite. El inicializador del módulo detecta el esquema
anterior y se detiene con un mensaje que pide ejecutar la migración; no convierte solo.

**Ítem 2 — base existente.** Herramienta `Tools/MigradorFechasBancos` con
`diagnosticar` y `aplicar --respaldo`. Transaccional e idempotente: completa sólo los
`fecha2` vacíos, se detiene ante cualquier diferencia o fecha inválida, conserva el texto
como `FechaTextoOriginal` y deja `Fecha date NOT NULL`. Se aplica también a
`ConciliacionItemsExternos`, que hoy tiene datos (1.992 ítems y 4 sesiones; el
diagnóstico del 09/10 decía que no había).

**Ítem 3 — acentos.** Causa: 71 signos de reemplazo (U+FFFD) guardados literalmente en
7 archivos, por ediciones hechas leyendo como UTF-8 archivos que estaban en ANSI. Tres
(`PreseaExportador.cs`, `MainForm.Designer.cs`, `HomologarForm.Designer.cs`) se
recuperaron exactos del commit inicial; los otros cuatro (`FormPerfilOfflineDetalle.Designer.cs`,
`ConfigPresea.cs`, `FormConfigPresea.cs`, `AppServices.cs`) ya nacieron dañados y se
repusieron por contexto: «Nº», «después», «Condición», etc., y la raya larga (—), que es
la que más usa el código original. Comprobado en las DLL compiladas: 0 cadenas con
U+FFFD (antes 34 en ArcaCliente y 9 en AgrupadorConceptos). Los 47 archivos ANSI
restantes compilan bien con el compilador actual y no se tocaron (una conversión de
prueba no cambió el resultado y se revirtió byte a byte). Queda como riesgo latente:
mientras sigan en ANSI, otra edición que los lea como UTF-8 volverá a dañarlos.

**Ensayo.** Primero con una copia local (`EnsayoReal`); la copia por `SqlBulkCopy` se
colgaba por falta de memoria de la LocalDB (pedía 9 MB de concesión contra un objetivo de
4 MB) y se cambió por `INSERT` parametrizados. Después en `alvesu_pruebas`, creada en el
servidor a pedido del usuario como copia de `alvesu` (misma intercalación y nivel de
compatibilidad): 74.703 filas, 0 incidencias, `Fecha date NOT NULL`, texto original
idéntico en las 72.711 filas de movimientos, 51.476 de 51.476 fechas con barras
coinciden con la conversión día/mes, segunda ejecución sin cambios. `alvesu` no se
modificó. El usuario probó la app contra esa base con su login y la dio por buena; un
arnés automático repitió consulta, selector, conciliación interna y Excel.

**Pruebas.** `FechasBancarias.Tests` por grupo (parser, migración, importación,
presentación): correctas. `Homologador.Tests`: 14 de 14 con
`CONCILIACION_SKIP_LEGACY_UI=1`. Las dos baterías aceptan ahora una instancia por
variable de entorno (`FECHAS_TEST_SQL`, `FECHAS_TEST_DIR`, `HOMOLOGADOR_TEST_SQL`). El
smoke de la ventana de consulta (`ProbarVentana`) es inestable —pasó una vez, falló otra
por recuento y otra por tiempo— y se saltó; sospecha de una carrera del arnés al tildar
conceptos antes de que termine de cargar la lista, no probada. La corrida conjunta de
`FechasBancarias.Tests` puede fallar por memoria de LocalDB (quedaban unos 370 MB de RAM
libre); por grupo pasa.

**Revisión de Codex: omitida.** Codex no tenía saldo y el usuario decidió saltearla. No
hay archivos `Docs/Revisiones/00083-review-*.md`.

**Pendiente.** La migración real sobre `alvesu` no se ejecutó. Requiere respaldo
identificado, ejecutables cerrados, un diagnóstico nuevo justo antes del corte (la base
sigue recibiendo importaciones) y desplegar la versión nueva a la vez: los ejecutables
anteriores no funcionan contra el esquema migrado. `alvesu_pruebas` queda en el servidor.

**Script SQL para el corte.** `Tools/MigradorFechasBancos/migrar-fechas-bancos.sql` hace en
T-SQL lo mismo que la herramienta, para correr en SSMS: con `@Aplicar = 0` sólo
diagnostica; con `@Aplicar = 1` migra en una transacción y revierte ante cualquier
diferencia. Probado en LocalDB con filas que cubren todos los formatos reales (también
hora tardía, bisiesto y zona ISO) y con datos malos (fecha inexistente, `fecha2` que no
coincide, texto vacío, mes/día invertido): aborta sin cambiar nada; segunda ejecución sin
efecto. En la `alvesu` real corrió sólo en modo diagnóstico: 72.711 movimientos y 1.992
ítems, 0 incidencias, mismo resultado que el migrador. La verificación final tenía un
error (un `FULL JOIN` con el filtro por tabla en el `ON`) que el propio script detectó
revirtiendo todo; ya está corregido. No se creó ninguna otra base en el servidor.

**Integración (13/10/2026).** La rama `feature/00046-pyr-operador-formato` se mergeó a
`main` con un commit de merge (`df41bc5`; antes, `f5d823c` con el trabajo y `773b82d` con
el script SQL) y se subió a `origin/main`. `main` compiló sin errores antes del push. El
avance directo era de 5 commits, pero `main` local tenía además 17 sin subir de otras
tareas (00046, 00063 a 00066, 00069 y 00072: ARCA web), que salieron en el mismo push;
antes se revisó que ninguno de los 22 commits contuviera credenciales. La rama se dejó sin
borrar. `codex/arca-web` (otro worktree, en `6226c55`, ya contenido en `main`) no se tocó.
`alvesu_pruebas` queda en el servidor a pedido del usuario; la app y la carpeta de prueba
con credenciales se borraron.

**Primer intento de corte en `alvesu` (13/10/2026): falló y se revirtió.** El usuario corrió el
script con `@Aplicar = 1` y terminó con `Msg 468` (conflicto de intercalación entre
`Modern_Spanish_CI_AS`, la de `tempdb`, y `SQL_Latin1_General_CP1_CI_AS`, la de `alvesu`) en la
verificación final, que compara `FechaTextoOriginal` con el texto guardado en la tabla temporal
`#F`. Por `XACT_ABORT` se revirtió todo: verificado en la base real, `Fecha` seguía `nvarchar`,
`fecha2` seguía presente, 72.711 movimientos y 1.992 ítems, sin transacciones abiertas ni
bloqueos. Causa: error mío; en LocalDB `tempdb` y la base compartían intercalación y la prueba
no podía mostrarlo. Corrección: `Texto` de `#F` lleva `COLLATE DATABASE_DEFAULT`. Reproducido
a propósito en LocalDB con intercalaciones distintas (mismo `Msg 468`) y probado el arreglo
con ambas combinaciones. El corte queda pendiente de repetirse con el script corregido.

**Segundo intento: `Msg 207` por reejecutar en la misma ventana.** Al repetir el script en la
misma ventana de SSMS dio `Msg 207` («FechaTextoOriginal no es válido», líneas 247 y 249) sin
imprimir nada. Causa: el primer intento falló antes del `DROP` final y dejó vivas en la sesión
`#F`, `#Tablas` y `#Dependencias`; al recompilar, SQL Server las encuentra ya creadas, no
difiere la resolución de nombres y busca `FechaTextoOriginal` antes de que exista (además
conservaban la intercalación vieja). `alvesu` seguía intacta, sin transacciones abiertas.
Corrección: un lote propio, antes del principal, con `DROP TABLE IF EXISTS #F, #Tablas,
#Dependencias`. Reproducido en una sola sesión de LocalDB (corrida 1 falla, 2 y 3 daban
`Msg 207`) y comprobado el arreglo: la corrida 2 llega otra vez al aviso de datos
inválidos y la 3, con datos corregidos, migra. Aun así conviene ejecutar el script en una
ventana de consulta nueva.

**Corte en `alvesu` aplicado (13/10/2026).** Tercer intento con el script corregido: confirmado
(`MIGRACIÓN CONFIRMADA`). Verificado en solo lectura: `Fecha` es `date NOT NULL` y
`FechaTextoOriginal` `nvarchar(max) NULL` en `MovimientosArchivo` y `ConciliacionItemsExternos`,
sin `fecha2`; 72.711 movimientos y 1.992 ítems, ninguna fecha nula, ninguno sin texto original,
rangos 02/02–30/09/2026 y 04/05–31/08/2026. Contrastado con `alvesu_pruebas` (migrada por la
herramienta C#, otro camino de código): las 72.711 fechas y textos, y los 1.992 ítems, son
idénticos; no hay filas nuevas ni faltantes entre ambas. Relaciones sin cambios (80 archivos,
4 sesiones externas con 2.076 pares, 3 internas con 347 pares, 15 perfiles), sin claves
foráneas no confiables ni transacciones abiertas. Queda desplegar la versión nueva de los
ejecutables en todos los puestos: los anteriores no funcionan contra el esquema migrado.

## TAREA 00084 — 09/10/2026 — Perfil en las grillas del extracto externo

1. Mostrar el nombre del perfil en la grilla del extracto de Conciliación Externa,
   antes de continuar con la tarea 00083 de fechas tipadas.

`MovimientoStorage.ObtenerPorArchivos` completa `MovimientoProcesado.NombreBanco`
mediante el archivo importado y su perfil, con joins izquierdos para conservar el
conjunto de movimientos. Las dos grillas del extracto (Con concepto seleccionado
 y Resto del extracto) declaran en el Designer una columna de sólo lectura titulada
`Perfil`, vinculada a ese nombre. Se conservan los cambios locales del usuario.

Verificación: compilación Debug del shell correcta, cero errores y siete advertencias
preexistentes. El primer intento de pruebas coincidió con el build y falló por bloqueo
de una DLL (CS2012); se reinició después de terminar la compilación.
La corrida siguiente detectó que el smoke UI buscaba los nombres anteriores al
último guardado del Designer. Se actualizaron únicamente esas referencias para
respetar los nombres actuales con prefijo. Resultado final: 13 pruebas existentes
correctas sobre SQL LocalDB temporal, incluida la construcción del formulario.

## TAREA 00085 — 09/10/2026 — Recuperar columnas del extracto junto al perfil

1. Corregir la regresión introducida por la tarea 00084: al declarar únicamente la
   columna Perfil en el Designer, las grillas Telerik no generaban las demás.

Se reprodujo el error antes de corregirlo: al enlazar un MovimientoProcesado, la
grilla de pendientes contenía sólo NombreBanco y faltaba Fecha. Las 13 pruebas
anteriores no cubrían columnas/valores en esas grillas enlazadas y no detectaron
la regresión.

Ambas grillas del extracto ahora definen el conjunto completo en el Designer:
Fecha, Concepto original, Descripción, Concepto estándar, Débitos, Créditos,
Concepto final, Cuenta final y Perfil. La generación automática queda deshabilitada
para ese conjunto explícito. Se conserva el vínculo de Perfil con NombreBanco.

Verificación: nueva regresión de UI, sin conexión SQL, comprobada primero fallando
por la columna Fecha ausente y luego pasando. Verifica las nueve columnas visibles,
sus valores, un único Perfil y la conservación después de volver a enlazar datos,
en ambas pestañas. Corrida final: 14 pruebas correctas con
`CONCILIACION_SEGURA_ONLY=1`; las pruebas SQL existentes usan LocalDB temporal.
Build incremental Debug del shell correcto, cero errores y cero advertencias;
el build previo de las pruebas mostró la advertencia preexistente CA2255.
Ejecutable Debug actualizado. No se modificó la base operativa.

## TAREA 00096 — 13/10/2026 — Baja de archivo sin lista de IDs

Pedido del usuario (textual): «cuando quiero borrar un archivo da error porque dice que tiene
muchos parametros y el mensaje en pantalla es que esta conciliado. ambos son errores. tenemos
que cambiar el algoritmo de busqueda de items conciliados. con un query se puede hacer. no es
necesario tener todos los ids y hay que chequear en dos archivos por ahora.
conciliacioninternapares, idmovimientoa y b, y en conciliacionpares con el campo
IdMovimientoPROCESADO». Numeración confirmada por el usuario:

1. Reemplazar la lista de IDs por una consulta SQL por archivo, sobre las dos tablas de pares.
2. Que el mensaje de pantalla deje de decir «conciliado» ante cualquier error de base de datos.
3. Aplicar lo mismo a la baja de una selección de movimientos, que tenía el mismo límite.

**Causa.** `EliminarArchivo` cargaba todas las filas del archivo y las pasaba como lista a
`WHERE ... IN @Ids`. SQL Server admite 2.100 parámetros y un archivo real tiene miles de
movimientos (error 8003, `EliminacionMovimientosStorage.ValidarLibres`). Además,
`ProcesadorForm` capturaba cualquier `SqlException` y respondía «el archivo tiene sesiones de
conciliación asociadas», de modo que un error técnico parecía un archivo conciliado.

**Ítem 1.** La validación recibe un filtro de movimientos (todo el archivo, o una selección
dentro de él) y pregunta con tres `EXISTS`: `ConciliacionPares.IdMovimientoProcesado`,
`ConciliacionInternaPares.IdMovimientoA` y `IdMovimientoB`, unidos a `MovimientosArchivo`. Ya no
se cargan los movimientos: el alcance de las sesiones internas (conceptos y rango de fechas) se
evalúa también en SQL, sobre `Fecha date`, con los conceptos de la sesión pasados como JSON.
Las reglas y los mensajes de bloqueo no cambian: los pares siguen protegiendo aunque falte la
sesión, y las sesiones externas e internas en proceso o finalizadas siguen bloqueando.

**Ítem 2.** Un `SqlException` al borrar un archivo muestra «No se pudo borrar el archivo por un
error de la base de datos» con el motivo real. La conciliación se informa por
`InvalidOperationException`, con su mensaje específico. Se corrige además el comentario de
`ArchivoImportadoStorage.Eliminar`, que atribuía el bloqueo a una FK.

**Ítem 3.** La baja de una selección envía los IDs como un único parámetro JSON
(`OPENJSON`), tanto para contar, validar y borrar, sin tope de cantidad. Mantiene el rechazo
atómico: si un solo movimiento está tomado, no se borra ninguno.

**Prueba.** Nueva `BajaGrande` en `Homologador.Tests`, escrita antes del arreglo y fallando con
el error 8003 en `ValidarLibres`: archivo libre de 2.500 movimientos (se borra), par externo
sobre el último movimiento, par interno por el lado A y por el lado B (se rechaza con motivo
de pares y sin borrar nada), archivo ya sin pares (se borra), y selección de 2.500 IDs con y
sin un movimiento tomado. Resultado: 15 de 15 con `CONCILIACION_SKIP_LEGACY_UI=1`, incluidas
las pruebas previas de protección de bajas. Los límites de este arreglo: probado sobre una
base LocalDB, no sobre `alvesu`; el comportamiento en pantalla no se probó con la interfaz.

**Revisión de Codex: omitida** por decisión del usuario (Codex sin saldo). Sin archivos en
`Docs/Revisiones/`.

**Integración (13/10/2026).** Mergeada a `main` con un commit de merge (`d013af5`) y subida a
`origin/main`. Antes de subir, `main` compiló sin errores y `Homologador.Tests` dio 15 de 15. La rama
`feature/00096-baja-archivo-consulta` se conserva. Pendiente: desplegar la versión nueva del ejecutable
en los puestos para que el borrado de archivos grandes funcione.

**Verificación en producción (14/10/2026).** El usuario intentó borrar el archivo 121
(`09-2026 .xlsx`, perfil 8, 7.840 movimientos) y creyó que estaba tomado por una conciliación.
No lo estaba: la validación nueva, ejecutada en una transacción revertida sobre `alvesu` y sobre
`alvesu_pruebas`, dio libre (sin pares, sin sesiones externas que lo incluyan, sin sesiones
internas que alcancen sus fechas, sin claves foráneas ni triggers que lo frenen). Causa: corría el
Release de `bin/Release`, compilado el 13/10 a las 15:40, 16 minutos antes del commit del arreglo,
que conservaba el mensaje viejo (un error de 2.100 parámetros disfrazado de «sesiones de
conciliación asociadas»). Se recompiló el Release (14/10 10:54), con `conciliador.db` y
`secrets.config` intactos (comparados por hash), y el usuario borró el archivo sin problemas.
Pendiente: copiar esa carpeta `bin/Release` a los demás puestos, sin pisar su `conciliador.db` ni
su `secrets.config`. La rama `feature/00096-baja-archivo-consulta` se borró el 13/10.

## TAREA 00097 — 14/10/2026 — Menú principal y Agrupador de Conceptos en la web

Pedido del usuario (textual): «En la web (Conciliador.Web) solo se hizo ArcaCliente. Completar el
trabajo: crear el menú principal de ConciliadorContable en la web y pasar el Agrupador de
Conceptos con todas sus ventanas y funcionalidades. Ya hay VPN para verificar el SQL.» Al aprobar
la guía agregó: «y ya que esta agrega que todos los importes deben tener separador de miles y
decimales y estar en absoluto en su columna correspondiente». Numeración definida con el usuario:

1. Menú principal de ConciliadorContable en la web (y biblioteca común `AgrupadorConceptos.Core`).
2. Procesador de movimientos: perfiles de banco, importar extracto, grilla, homologación
   individual y masiva, consolidado y detalle a Excel, bajas.
3. Gestión de homologaciones (con baja con impacto) y consulta de movimientos por conceptos.
4. Conciliación externa.
5. Conciliación interna.
6. Cuentas contables (con importación) y conceptos estándar.
7. Importes con separador de miles y dos decimales, en valor absoluto y en la columna que
   corresponde (la diferencia C − D conserva el signo; el cero se muestra `0,00` en gris; el
   dato nulo queda en blanco).

**Diseño previo.** Guía, flujogramas (Mermaid + PNG) y 37 maquetas en
`docs/Diseño/00097-web-agrupador/`. Las maquetas las hizo Claude (Codex sin saldo) y el usuario
las aprobó («apruebo flujogramas y maquetas, seguí con el código»). Los desvíos respecto de las
maquetas, línea por línea y con su motivo, están en «Ajustes al implementar» de la guía.

**Lo que se hizo (commits en `feature/00097-web-agrupador`).**

- `2229831` / `c0cdf02` (líneas 1 y 7): `AgrupadorConceptos.Core` compila por vínculo los modelos,
  datos y servicios de `AgrupadorConceptos` (misma receta que `ArcaCliente.Core`, TAREA 00064);
  el WinForms los excluye y referencia el Core. Menú principal por módulo y permisos
  (`MenuPrincipal`, estados Disponible / Sin permiso / Próximamente / Requiere base), catálogo
  `Permisos`, `FormatoImporte` (un único formateador `es-AR` fijo).
- `8e4781e` (línea 6): cuentas contables, importación desde Excel con vista previa, conceptos
  estándar y asignación de cuenta.
- `d28862f` (línea 3): homologaciones (alta, edición, baja con impacto por archivo) y consulta de
  movimientos con exportación.
- `53da1c0` (línea 2): Procesador (`Procesador.razor` y su código, `PerfilBancoEditor`, diálogos de
  aviso, pendientes agrupados y consolidado, `AgrupadorWorkspace`). Importa desde un flujo
  (`ImportacionService.ImportarArchivo`), con avance por pasos y rechazo del archivo completo ante
  una fecha inválida.
- `5f503c6` (línea 5): conciliación interna (`ConciliacionInterna.razor`, desempate de candidatos,
  `ConciliacionInternaExcelExporter`, que ahora usa también el escritorio).
- `f589319` (línea 4): conciliación externa (`ConciliacionExterna.razor`,
  `ArchivoExternoReader.Leer(Stream…)`, `ConciliacionExcelExporter.ExportarBytes`).
- Las mutaciones de la web piden `AccessGuard.Require(permiso)` y reutilizan el bloqueo
  `bancos.Conciliacion.Mutacion` de los almacenes, así que web y escritorio pueden convivir. Los
  formularios WinForms de las conciliaciones, `ConciliacionExcelExporter` y el resto del código
  del escritorio siguen funcionando igual salvo lo anotado abajo.

**Cambios que alcanzan al escritorio.** `ConciliacionExcelExporter` y el Excel de la conciliación
interna ahora escriben todos los importes en valor absoluto (línea 7), también los movimientos
que se guardaron con signo; `ConciliacionInternaForm.btnExportar_Click` usa el exportador común.
No se tocó `ConciliacionInternaForm.Designer.cs`: en el árbol de trabajo queda una modificación
ajena a esta tarea (el diseñador de Visual Studio lo reescribió) que no se commiteó; falta que el
usuario diga si se restaura.

**Pruebas.** `Tools/AgrupadorWeb.Tests` (consola, net10): 38 de 38 — formato de importes, menú y
permisos, login, cuentas, Excel, importación desde flujo, conciliación interna (auto-conciliar
entre extractos distintos con desempate, manual, desconciliar, finalizar con la cuenta del banco
contrario, Excel) y conciliación externa (lector del archivo externo en Excel y CSV, fechas
inválidas, auto-conciliar, grupo 1:N de suma exacta, desconciliar el grupo, finalizar, Excel).
Regresión: `ArcaWeb.Tests` 34/34, `Homologador.Tests` 15/15 (`CONCILIACION_SKIP_LEGACY_UI=1`),
`FechasBancarias.Tests` grupo importación correcto (migración no se volvió a correr en esta tarea). **No se pudo correr el grupo
«presentacion»** de `FechasBancarias.Tests`: la instancia LocalDB agota el tiempo en el bulk copy
(falta de memoria de la máquina); no toca lo cambiado. Ambas soluciones compilan sin errores.

**Verificación en el navegador** contra `alvesu_pruebas`, con un usuario y una clave descartables:
todas las pantallas de las líneas 1 a 6 con datos reales, incluidos los estados vacío y de error.
Se importó el extracto real `BNA 09-2026 A MANO MERI.xlsx` (7.840 movimientos; 330 homologados y
7.510 pendientes; débitos 253.073.251,55, créditos 255.024.569,21), se filtró, ordenó y exportó, y
se borró el archivo. En la conciliación interna se creó una sesión sobre julio, se auto-concilió
(el desempate abrió y un par se rechazó por estar tomado por otra sesión en proceso, con su aviso),
se desconcilió, se exportó y se eliminó. En la externa se probó un archivo con fechas inválidas
(2 incidencias, no se crea nada) y uno válido (rango sugerido, resaltado, suma exacta, conciliar,
auto-conciliar, desconciliar, finalizar cancelado, exportar, eliminar). Todos los datos de prueba
se borraron; la base conserva sus sesiones reales. Se encontró y corrigió un desborde horizontal de
las dos columnas de la conciliación externa; esa corrección de CSS quedó sin reverificar a ojo.
Límite: no se probó una conciliación 1:N desde la pantalla (sí en la prueba automática).

**Revisión de Codex: omitida** por decisión del usuario (Codex sin saldo). Sin archivos en
`Docs/Revisiones/`.

**Pendiente.** La rama no se mergeó ni se subió: decide el usuario. Quedan abiertas las decisiones
5 y 6 de la guía (importe único con signo y cero en la columna opuesta), que se dieron por aceptadas
al aprobar las maquetas. Falta desplegar la web y, para el escritorio, copiar `bin/Release` a los
puestos si se quiere el Excel con importes en absoluto.

## TAREA 00098 — 15/10/2026 — Nombre de cuenta en movimientos y columna NombreBanco oculta

**Pedido (cambios hechos a mano por el usuario, registrados después):**
1. En el modelo de movimientos y en el select del servicio, traer el nombre de la cuenta.
2. En `ProcesadorForm`, ocultar una columna.

**Ejecutado.**
1. `MovimientoStorage.SelectPorArchivo` hace LEFT JOIN con `bancos.CuentasContables` por
   `CuentaFinal` y trae `descripcion` como `nombrecuenta`; `MovimientoProcesado` suma `NombreCuenta`.
2. `ProcesadorForm` oculta la columna `NombreBanco` de la grilla.

Aparte, el Designer de `ConciliacionInternaForm` había perdido por accidente las suscripciones a
`FechasPresentacion.AlEnlazar` (TAREA 00083); se restauró con `git checkout` y no forma parte de esta tarea.

Sin pruebas nuevas. Revisión de Codex: no corrida (cambio chico, a pedido). Rama
`feature/00097-web-agrupador`, sin mergear.

## TAREA 00112 — 19/10/2026 — PyR: ARCA se concilia sólo dentro del rango de fechas de los mayores

**Pedido:**
1. En la conciliación PyR, el rango de fechas con el que se filtran los comprobantes del archivo de
   ARCA debe ser el rango máximo (fecha mínima a fecha máxima) de los archivos del sistema asignados
   a la cuenta.

**Ejecutado.**
1. `ConciliacionPyRService.Conciliar` calcula, por grupo (impuesto, tipo), la fecha más vieja y la más
   nueva de las filas de sus mayores, y deja afuera los registros de ARCA con fecha fuera de ese
   rango (bordes incluidos). Antes todo ARCA entraba y lo anterior o posterior al período del mayor
   salía como "Sólo ARCA". Se calcula por grupo y no por cuenta porque ARCA se reparte por
   (impuesto, tipo): con dos cuentas en un grupo el rango es la unión de ambas. Un registro de ARCA
   sin fecha y un grupo cuyo mayor no tiene ninguna fecha no se recortan. El servicio lo usan
   WinForms y la web, así que el cambio rige en las dos.
   `ResultadoConciliacionPyR` suma `FueraDeRango`, `RangoFechas` y `AvisosFueraDeRango()`; el aviso se
   muestra en la pestaña Conciliación de WinForms, en `PyRResults.razor` y en el Excel exportado.
   Sin diseño previo: una sola pantalla existente, sin cambio de flujo.

Prueba nueva en `Tools/ArcaWeb.Tests/PyRWebTests.cs` (bordes, antes, después, sin fecha, grupo sin
rango): 35 correctas. `ArcaCliente` y `Conciliador.Web` compilan. No se probó a ojo en la pantalla.
Rama `feature/00112-pyr-rango-fechas`, sin mergear.

**Revisión de Codex: omitida** por decisión del usuario. Sin archivos en `Docs/Revisiones/`.


## TAREA 00125 — 23/10/2026 — Conciliado / FinalizacionFecha y marcado manual de movimientos

**Pedido** (el usuario lo numeró al planificar; los cambios previos se habían hecho a mano, sin tarea):
1. Identificar y regularizar lo ya hecho a mano: `MovimientosArchivo.Conciliado`, `MovimientosArchivo.ConciliadoFecha`
   y `ConciliacionInternaSesiones.FinalizacionFecha`, escritos al finalizar la conciliación interna.
2. Hacer lo mismo con la conciliación con archivo externo (la cuenta no es requisito, como sí lo es en la interna).
3. Poder marcar movimientos como conciliados a mano en `ProcesadorForm`: toma lo visible si la grilla está filtrada, y
   no marca ítems que estén en otras conciliaciones (en proceso o finalizadas, internas o externas). Los marcados a
   mano quedan excluidos de las demás conciliaciones.
4. Lo mismo en el Procesador de Conciliador.Web (paridad con WinForms; pedido el 23/10/2026).

**Ejecutado.**
1. `Data/SqlSchema.cs` crea las tres columnas con el patrón `IF COL_LENGTH ... ALTER` (antes sólo existían en las bases
   tocadas a mano; una base nueva fallaba al finalizar). `ConciliacionInternaMutationStorage.Finalizar` pasa a
   `CAST(GETDATE() AS date)` y lleva los comentarios; `MovimientoProcesado` renombra `ConciliadoManual` a `Conciliado`
   (para que `mov.*` lo mapee) y `ConciliadoFecha` pasa a `DateTime?`. Commit aparte `2157e9d`.
2. `bancos.ConciliacionSesiones` suma `FinalizacionFecha`. `ConciliacionExternStorage.MarcarFinalizada` guarda la fecha
   y marca `Conciliado=1` en los movimientos con par de esa sesión, en la misma transacción. No toca `CuentaFinal`;
   los movimientos sin par quedan sin conciliar.
3. `MovimientoStorage.MarcarConciliados` (bajo el lock de mutaciones): omite y devuelve con motivo los que ya están
   conciliados o en cualquier par interno/externo, sin mirar el estado de la sesión; marca el resto.
   `ConciliacionManualService` lo expone. En `ProcesadorForm` el botón «Marcar como conciliados» actúa sobre la
   selección si la hay, o sobre todas las filas que deja pasar el filtro; informa cuántas marcó y cuántas omitió y
   por qué. Un movimiento conciliado no se edita en la grilla. Exclusión: `ObtenerTodos` (candidatos de la interna)
   filtra `Conciliado=0`, la externa descarta los conciliados al listar y `ConciliarSeleccion`/`ConciliarPar` los
   rechazan dentro de la transacción.
   Sin diseño previo: pantallas existentes, sin flujo nuevo.

4. `Procesador.razor(.cs)`: botón «Marcar conciliados (n)» que actúa sobre las casillas marcadas visibles o, sin ninguna, sobre
   todo lo que deja pasar el filtro (`vista`), con confirmación y `ConciliacionManualService.MarcarConciliados` (mismo criterio que
   WinForms: omite lo que está en cualquier par y lo informa). Columna «Conciliado» con la fecha, y «Concepto final»/«Cuenta final»
   deshabilitados y con guarda en el handler si el movimiento está conciliado. Los ítems 1-2 y la exclusión ya regían en la web
   porque comparte `AgrupadorConceptos.Core`. Sin diseño previo: una pantalla existente, sin flujo nuevo.

**Verificación:** el shell `ConciliadorContable` compila en Release sin errores (incluye `ProcesadorForm`); `Conciliador.Web` compila en Release (ítem 4). No se probó contra una base ni a ojo en la pantalla.
**Límite conocido:** las sesiones externas finalizadas antes de esta tarea no dejaron `Conciliado=1` en sus
movimientos; el marcado manual igual las respeta porque mira los pares, pero siguen apareciendo como candidatos
en otras conciliaciones hasta que se las marque.

**Revisión de Codex:** pendiente, no se hizo. Sin archivos en `Docs/Revisiones/`.


## TAREA 00126 — 23/10/2026 — Hoja «Asiento» en el Excel del consolidado

**Pedido** (el usuario lo escribió sin numerar; se tomó como un solo ítem, confirmado):
1. Parados en un archivo, generar un resumen tipo asiento: una hoja más en «Exportar consolidado» con los saldos finales de
   cada `CuentaFinal`; si un concepto final no tiene cuenta, se exporta sin cuenta y con el concepto como descripción.

**Ejecutado.**
1. `ConsolidadoExporter.CalcularAsiento` arma las líneas sobre los mismos movimientos que el consolidado (sin los pendientes):
   una por `CuentaFinal` (descripción = nombre de la cuenta) y, aparte, una por concepto final para lo que no tiene cuenta
   (cuenta vacía, descripción = concepto). Saldo = créditos − |débitos|: positivo al Haber, negativo al Debe, en positivo; saldo cero se omite.
   El Excel ahora lleva dos hojas, «Consolidado» (igual que antes) y «Asiento» (Cuenta, Descripción, Debe, Haber, más filas Total y
   Diferencia Haber − Debe). **Sin línea de contrapartida del banco**: el asiento no cierra a cero, la diferencia es el neto del extracto
   (decisión del usuario para probar así primero). `TablaExcelExporter.AgregarHoja` permite varias hojas sin cambiar el formato de las demás
   exportaciones. WinForms (`ProcesadorForm`, `ConsolidadoPreviewForm`) y web (`Procesador.razor.cs`) pasan el asiento al exportar; la vista
   previa en pantalla no cambia. `ExportarAExcel` y `ExportarBytes` cambian de firma (reciben el asiento).
   Sin diseño previo: una hoja más de un Excel existente, sin pantalla ni flujo nuevo.

Pruebas nuevas en `Tools/AgrupadorWeb.Tests/AsientoTests.cs` (cuentas, sin cuenta, Debe/Haber, neto igual al del consolidado, dos hojas con
totales, vacío): 42 correctas en total. Release de `ConciliadorContable` y `Conciliador.Web` compilan. No se abrió el Excel a ojo.

**Revisión de Codex:** pendiente, no se hizo. Sin archivos en `Docs/Revisiones/`.


## TAREA 00127 — 23/10/2026 — Orden de la hoja «Asiento»: primero el Debe, después el Haber

**Pedido:**
1. Ordenar las cuentas del asiento por su columna y luego por su cuenta o descripción: primero las del Debe y después las del Haber.

**Ejecutado.**
1. `ConsolidadoExporter.CalcularAsiento` parte las líneas en dos grupos, Debe y Haber (orden estable). Dentro de cada grupo se mantiene el
   orden de la 00126: las que tienen cuenta por cuenta y después las que no la tienen, por descripción (concepto). Se interpretó «cuenta o
   descripción» como ese orden; si se prefiere mezclar con y sin cuenta en una sola secuencia, es un cambio de una línea.
   Pruebas de `AsientoTests` ajustadas al nuevo orden. Sin diseño previo: cambia sólo el orden de filas de un Excel.

**Revisión de Codex:** pendiente, no se hizo. Sin archivos en `Docs/Revisiones/`.

## TAREA 00125 — 24/10/2026 — Conciliador web bajo una subruta del Concentrador (Línea 4)

**Pedido (ítem 4 del pedido «Concentrador», repo `C:\Sistemas\Concentrador`):**
4. Adaptar cada app para funcionar bajo subruta y aceptar la sesión del gateway. En este repo se hace sólo la parte de **subruta**, y sólo en
   `Conciliador.Web`; aceptar la sesión del gateway es Fase 2.

**Ejecutado.**
1. `PathBase` opcional en `appsettings` (vacío por defecto: la app anda igual que antes). Con valor, `Program.cs` aplica `UsePathBase` y
   pone `UseRouting` explícito a continuación (con `WebApplication` el implícito iría antes y emparejaría la ruta con el prefijo puesto).
   `App.razor` toma el `<base href>` de esa misma clave.
2. Rutas absolutas pasadas a relativas al `<base>`: menú lateral y tarjetas de Inicio (la ruta del catálogo `MenuPrincipal` sigue siendo
   absoluta porque es la identidad de la sección; se usa `TrimStart('/')` al armar el enlace), enlaces de `Cuentas`, `Homologaciones`,
   `ImportarCuentas`, `PerfilBancoEditor`, `Procesador`, `Profiles`, `PyRProfiles`, `PyRReconcile`, `Reconcile`, `Error`, `NotFound`,
   `Routes`, `MainLayout` y las dos `NavigateTo`. `Profiles` usa `./?perfil=` porque `?perfil=` solo se quedaría en la página actual.
3. Razor Pages de ingreso y salida: `~/app.css` y `LocalRedirect("~/...")`, que sí llevan el PathBase.
   Los `@page` no se tocan: el router los resuelve contra el `<base>`.

**Verificado** a mano, en modo demostración y detrás del gateway de prueba (`/conciliador`): login, Inicio, menú lateral, «Percepciones y
retenciones» y sus perfiles, circuito de Blazor por WebSocket y «Cerrar sesión» sin salir del prefijo; ningún enlace apunta fuera de
`/conciliador`. Sin `PathBase`, los 12 enlaces de Inicio resuelven a las mismas rutas de siempre. **No se probó** con la base de datos real,
con el IIS de producción ni con el Agrupador (requiere la base configurada).

**Pendiente para desplegar detrás del Concentrador:** la app corre hoy con `UseHttpsRedirection` y `UseHsts`; detrás del gateway por `http`
en localhost hay que resolver cómo conservar el esquema (`X-Forwarded-Proto`) o apagar esa redirección. No se tocó en esta tarea.

**Revisión de Codex:** pendiente, no se hizo (la cuenta de Codex no admite el modelo configurado). Sin archivos en `Docs/Revisiones/`.


## TAREA 00133 — 26/10/2026 — Versiones de paquetes de AgrupadorConceptos alineadas con el Core

**Pedido:**
1. «No puedo compilar el proyecto»: Visual Studio informaba NU1605 (degradación de paquete) en `AgrupadorConceptos` y `ConciliadorContable`.

**Ejecutado.**
1. La causa: `AgrupadorConceptos.Core.csproj` (cambio sin commitear de otra línea de trabajo, junto con `NuGet.Config`) subió Dapper a 2.1.89,
   ExcelDataReader y ExcelDataReader.DataSet a 3.9.0, ClosedXML a 0.105.1 y `System.Text.Encoding.CodePages` a 10.0.14, mientras
   `AgrupadorConceptos.csproj` seguía pidiendo las versiones anteriores; NuGet trata esa degradación como error. Se subieron en
   `AgrupadorConceptos.csproj` a las mismas versiones. Sólo se commitea ese archivo: el Core y `NuGet.Config` no son de esta tarea.
   Restore con el `NuGet.Config` del repo sin errores y Release de `ConciliadorContable` compila (0 errores).
   Sin diseño previo: corrección de bug.

**Anotación:** las ramas con commits «TAREA 00125 – Línea 4/11» (PathBase de Conciliador.Web) reutilizan el número 00125, que ya era la
tarea de las columnas Conciliado; el correlativo global está en 00133 y esas líneas tendrían que renumerarse.

**Revisión de Codex:** no se hizo (corrección de dependencias).

## TAREA 00134 — 26/10/2026 — Paquetes del Core y mapeo de NuGet

**Pedido:**
1. «Hacé commit y merge de esa rama»: el cambio sin commitear de `AgrupadorConceptos.Core.csproj` y `NuGet.Config` que la 00133 había dejado afuera.

**Ejecutado.**
1. Se commitea el cambio: el Core sube Dapper a 2.1.89, ExcelDataReader y .DataSet a 3.9.0, ClosedXML a 0.105.1 y CodePages a 10.0.14, y suma
   `System.Security.Cryptography.Pkcs` 10.0.14; `NuGet.Config` mapea esos paquetes (más `System.Formats.Asn1`) a nuget.org. Con la 00133 las
   versiones de `AgrupadorConceptos` y del Core quedan iguales. La rama `feature/00125-pathbase` ya estaba mergeada a `main`; este commit se mergea con `--no-ff`.
   Build del Core sin errores. Sin diseño previo: dependencias.

**Revisión de Codex:** no se hizo (cambio de dependencias).

## TAREA 00135 — 26/10/2026 — Concepto final protegido, historial de movimientos y blindaje de archivo

**Pedido:**
1. Chequear dónde se modifica el concepto final: el usuario lo edita y en algunos casos vuelve a quedar igual al estándar. Sólo se puede modificar a mano, o por un proceso automático únicamente si es igual al estándar. (Ahí se agregó: el borrado de un archivo con modificaciones avisa antes y el archivo queda inactivo, con sus movimientos archivados en un JSON dentro de la tabla de archivos.)
2. Tabla de historial de cambios de `MovimientosArchivo`: concepto estándar, concepto final, conciliado y fecha de conciliado.
3. Blindaje del archivo (cierre de homologación): cerrado sólo se modifica si alguien lo desblinda con una clave maestra distinta de la de los usuarios; con el archivo blindado sólo se puede conciliar o usarlo en conciliaciones externas; y conciliar exige que el archivo esté blindado.

**Ejecutado.**
1. La causa: el `UPDATE` de `MovimientoStorage` escribía `ConceptoFinal` desde la copia en memoria, y una copia vieja (otra sesión, diálogo de baja calculado antes de la edición) lo dejaba otra vez igual al estándar. Ahora `UpdateConceptos` evalúa la condición contra la base en el mismo `UPDATE` y relee la fila para dejar la copia en memoria igual; `RehomologarEnMemoria` ya no reescribe los pendientes sin match. La baja de archivo cuenta modificaciones, avisa (web y escritorio) y desactiva el archivo (`Activo = 0`) archivando los movimientos en `MovimientosJson` (gzip, con sus `Id`).
2. `bancos.MovimientosArchivoHistorial` (sin FK, una fila por campo) llenada por el trigger `TR_MovimientosArchivo_Historial`; origen y usuario viajan por `SESSION_CONTEXT` desde `DatabaseHelper.Open` (`AuditoriaContexto`). Consulta por movimiento en ambas pantallas.
3. `ArchivosImportados.Blindado` + `BlindajeLog` + `ClaveMaestra` (PBKDF2, bloqueo de 5 minutos tras 5 intentos, verificación serializada con un bloqueo de aplicación). Guardias en un solo lugar (`BlindajeStorage`) dentro de las transacciones de cada método de escritura; las reglas del perfil saltean los archivos blindados e informan cuántos movimientos no se tocaron. Permiso nuevo `AgrClaveMaestra`. No se desblinda un archivo alcanzado por una sesión de conciliación en proceso.
   Diseño previo (flujograma y 16 maquetas hechos por Codex) en `docs/Diseño/00135-blindaje-historial/`; la guía se actualizó con los desvíos de la revisión.

**Pruebas:** `Tools/AgrupadorWeb.Tests/BlindajeTests.cs` (19 pruebas contra SQL Server local) y adaptación de las existentes, que ahora blindan antes de conciliar. Web 60 correctas y 1 con error previo (Login, ya fallaba antes de esta tarea); `Homologador.Tests` 15 correctas. `FechasBancarias.Tests` no se pudo correr (no conecta a su instancia). Las pantallas no se probaron a mano.

**Revisión de Codex:** ronda 1 en `docs/Revisiones/00135-review-1.md` (4 hallazgos, corregidos). No hubo ronda 2.

**Ajuste posterior (a pedido):** la clave maestra se define y cambia desde el ABM de usuarios del escritorio (botón «Clave maestra del blindaje», permiso `AgrClaveMaestra`) y no desde el procesador de archivos; la web y el procesador sólo blindan y desblindan.

**Anotación:** el cambio suelto del Core y de `NuGet.Config` que había en el árbol de trabajo se registró aparte como TAREA 00134.

## TAREA 00136 — 27/10/2026 — CUITs excluidos de la conciliación PyR (cambios hechos a mano)

**Pedido:** «numerame con el siguiente en la lista de tareas las modificaciones que hice en el proyecto y ponele un numero de linea a cada modificacion». Numeración propuesta por Claude a partir del diff y aceptada:
1. Clase nueva `CUITSExcluidos` con la lista fija de 14 CUITs a excluir de PyR.
2. Campo `Cuit` en el registro de PRESEA y lectura de la columna `cuit` del mayor.
3. El importador de PRESEA no carga las filas cuyo CUIT está excluido.
4. El importador de ARCA salta las filas excluidas, contadas como `FilasNoReconocidas`.
5. En «Pendientes» del Excel de conciliación, la columna 4 muestra `DescripcionOriginal` en vez de `ConceptoFinal`.

**Ejecutado (código escrito a mano por el usuario; Claude sólo agregó los comentarios de versionado y registró).**
1. `ArcaCliente.Core/Web/Models/CUITSExcluidos.cs`. Va en `Core/Web` y no en `Models`/`Services` del Core porque esas carpetas son vínculos de solo lectura a `ArcaCliente` (TAREA 00064); así la ven escritorio y web.
2. `RegistrosPyR.cs` (`Cuit`) y `PreseaPyRImporter.LeerFila`.
3. `PreseaPyRImporter.Importar`: omite la fila si `excluidos.CUITS.Contains(fila.Cuit)`.
4. `ArcaPyRImporter.LeerExcelAfip`: compara contra `TextParsingUtils.SoloDigitos(cuit)`.
5. `AgrupadorConceptos/Services/ConciliacionExcelExporter.cs`.

Sin diseño previo (no cambia pantallas ni circuito) y sin revisión de Codex. Compilan `ArcaCliente` y `AgrupadorConceptos` (Debug, 0 errores); sin probar con archivos reales.

**Aclaración (27/10/2026):** PRESEA entrega el CUIT como número, sin guiones ni espacios, así que comparar el valor tal cual alcanza y no hace falta `SoloDigitos` (que sí usa ARCA). La lista sigue fija en el código.

**Anotación:** la rama `feature/00135-blindaje-historial` se mergeó a `main` (merge `24c158f`, sin push) y se borró antes de abrir esta.

## TAREA 00140 — 28/10/2026 — Identidad de AppHub en el Conciliador (piloto)

**Pedido (numerado, confirmado en el chat):**
1. AppHub manda a cada app activada un token firmado y de vida corta con la identidad del usuario.
2. Conciliador web acepta ese token, crea o vincula al usuario por correo y abre su sesión propia; el login propio sigue.
3. Primer ingreso: el usuario se crea sin permisos; `AdministradoresIniciales` por configuración.
4. Vinculación de usuarios que ya existen, por correo, desde el formulario de usuarios del escritorio.
5. Contrato de integración con AppHub y checklist para apps nuevas.
6. (Después del piloto) Ofertas y luego Portal y Admin: fuera de esta tarea.

Diseño aprobado en el chat: `Docs/Diseño/00140-identidad-apps/` del repo de AppHub (`C:\Sistemas\Concentrador`), con guía, contrato, flujograma y maquetas. Decisión: la web del Conciliador deja de ser solo lectura
sobre la base de usuarios (revierte lo decidido en la 00064) y solo puede crear usuarios de Microsoft y guardar su id; los permisos se asignan en el formulario de usuarios del escritorio.

**Ejecutado (rama `feature/00140-identidad-apphub`):**
- Web: `Security/TokenAppHub.cs` (validación del JWT HS256: firma en tiempo constante, `alg`, `iss`, `aud`, vencimiento con tolerancia y correo), `Security/IdentidadAppHub.cs` (middleware antes de la
  autenticación: abre la sesión con las mismas claims del login más `via=apphub` y `correo`, reemplaza la sesión de otro usuario y deja un aviso si el token no vale o el usuario está desactivado),
  `UserStorage.IngresarMicrosoftAsync` (busca por oid y luego por correo solo si el usuario no tiene oid; crea administrador solo para la lista inicial, si no usuario sin permisos y con contraseña «!»;
  agrega las columnas si faltan), sección `AppHub` en `appsettings.json` (clave vacía = modo autónomo; una clave de menos de 32 caracteres no arranca), avisos en el login y sin «Cerrar sesión» cuando
  la sesión vino de AppHub.
- Escritorio: columnas `Correo` y `OidMicrosoft` con índices únicos en `DatabaseHelper`, campo «Correo de Microsoft» y avisos en `FormAdminUsuarios` (contraseña opcional si hay correo, lista con la marca
  «Microsoft · sin permisos»), `Usuario` con `Correo`, `OidMicrosoft` y `SinClave`.
- Pruebas: `Tools/AgrupadorWeb.Tests/IdentidadAppHubTests.cs`, 15 pruebas (token, configuración, usuarios, middleware y un pipeline real con cookie). Total del proyecto: 77 correctas, 0 con error;
  `Tools/ArcaWeb.Tests`: 35 correctas. Además se corrigieron dos pruebas viejas (`LoginTests` y `PyRWebTests`) que esperaban que el login redirigiera a `/` y desde la 00125 redirige a `~/`.

**No probado:** el formulario de usuarios del escritorio en pantalla (compila, pero no se vio el diseño), la web contra una base de usuarios real compartida con el escritorio abierto, y el recorrido completo
con AppHub y el Conciliador publicados (la web solo arranca con SQL Server o en modo demostración, y el modo demostración no usa esta identidad).
**Sin revisión de Codex** (su cuenta falla).

## TAREA 00142 — 29/10/2026 — Excel del proveedor con tabla dinámica y letra del comprobante

**Pedido (numerado, confirmado en el chat):**
1. No se puede leer el xlsx del proveedor (`ECC 26-10-26.xlsx`) en la conciliación web: el lector debe ignorar las tablas dinámicas y leer la hoja elegida, con prueba que use ese caso.
2. Agregar la columna «Letra» del comprobante al formato del proveedor en el Conciliador web.

**Diagnóstico (línea 1):** el libro trae una tabla dinámica (hoja «TD ECC») cuyo caché declara 18 campos y registros de 16; ClosedXML 0.105 lanza `PartStructureException` en `PivotTableCacheDefinitionPartReader.ReadRecords` y se rechazaba el libro entero con el mensaje genérico. La hoja «ECC» estaba bien.

**Sin diseño previo:** una corrección de bug y un campo en una sola pantalla existente, sin cambio de flujo.

**Ejecutado (rama `tarea-00142-xlsx-pivote-letra`):**
- Línea 1: `TabularReader.WithoutPivots` reescribe el .xlsx en memoria sin las partes `xl/pivot*`, su referencia en `workbook.xml`, las relaciones y los `Override` de `[Content_Types].xml`; sólo actúa si el libro tiene pivotes.
- Línea 2: `FileFormat.Letter` (opcional, se guarda en el JSON del formato del proveedor), campo «Letra del comprobante (opcional)» en `FormatEditor` sólo para el proveedor, y `ProviderImporter` une tipo y letra en un solo valor («FC A»), de modo que cada combinación se homologa por separado (FC A → 001, FC B → 006). Una columna de letra inexistente se informa como error. Si ya había homologaciones guardadas con sólo «FC», al configurar la letra hay que homologar de nuevo.
- Pruebas (`Tools/ArcaWeb.Tests/ImportTests.cs`): libro con caché de pivote inconsistente (ClosedXML solo falla, el lector no) y letra opcional. 37 correctas. Con el archivo real y el formato Tipo CPT / Letra CPT / Prefijo / Nro CPT / Fecha CPT / Monto: 37 filas válidas.
- Revisión de Codex: `docs/Revisiones/00142-review-1.md` (1 hallazgo, corregido). La primera corrida no pudo leer el repo y no cuenta como ronda; queda 1 ronda disponible.

**No probado:** la pantalla en el navegador (el campo se agregó en el editor pero no se lo vio renderizado).

## TAREA 00150 — 30/10/2026 — Listado SAP (.htm) y comprobante con la letra en un solo campo

**Pedido (numerado, confirmado en el chat):**
1. Leer el listado SAP «Lista de partidas individuales de deudores» (.htm) en el formato del proveedor. Los PDF de «CC Antoniazzi» y «pendientes» se descartaron por no tener formato de tabla.
2. Comprobante con punto de venta, letra y número en un solo campo, con varias combinaciones.

**Sin diseño previo:** opciones nuevas en el editor de formato y un formato de archivo más, sobre una pantalla existente; la descripción en el chat hizo de acuerdo.

**Ejecutado (rama `tarea-00150-sap-htm-letra-combinada`):**
- Línea 1: `SapListReader` (nuevo) convierte la salida HTML de SAP en una tabla: lee el id de cada celda (`l{fila}{columna}`), toma los títulos de la fila «Referencia / Fecha doc. / Importe», descarta cabeceras repetidas, subtotales (`*`) y totales, pasa las fechas a `dd/MM/yyyy` y el importe «31 255,75-» a «-31255,75». `TabularReader` lo usa para `.htm`/`.html`. Al cargar un listado SAP en un proveedor, `Workspace.UploadExternal` precarga y guarda el formato (Clase, Referencia, Fecha doc., Importe, por posiciones con 4 dígitos de punto de venta y orden Punto · Letra · Número). Sugerencias de homologación nuevas: DI A/B/C = factura, DG A/B/C = nota de crédito, DZ = excluir (el usuario las confirma).
- Línea 2: `FileFormat.NumberOrder` (Punto · Número, Punto · Letra · Número, Letra · Punto · Número, Número · Letra) para los modos combinados, con o sin separador; la letra se separa antes de homologar y se une al tipo («FC A»); debe ser una sola letra A–Z o la fila queda con error. «Número · Letra» toma el punto de venta de su columna. Campo «Partes del comprobante» en el editor del proveedor.
- Pruebas (`Tools/ArcaWeb.Tests/ImportTests.cs`): 43 correctas. Con el listado real: 92 partidas, 91 comprobantes y 1 pago excluido.
- Revisión de Codex: `docs/Revisiones/00150-review-1.md` (2 hallazgos de HTML dañado, corregidos con tiempo máximo y tope de celdas). Queda 1 ronda disponible.

**No probado:** las pantallas en el navegador (editor con el campo nuevo y la carga del .htm). «DG = nota de crédito» es una suposición por el signo negativo: queda como sugerencia a confirmar.

## TAREA 00151 — 30/10/2026 — Proveedor sin columna de tipo: los negativos son notas de crédito

**Pedido (confirmado en el chat, un solo ítem):**
1. Puede que el archivo del proveedor no tenga columna de tipo; si es así, los importes negativos se toman como notas de crédito.

**Sin diseño previo:** una opción en el formato de una pantalla existente.

**Ejecutado (rama `tarea-00151-sin-tipo-negativos`):**
- Línea 1: con la columna «Tipo de comprobante» vacía (sólo en el formato del proveedor), `ProviderImporter` asigna el tipo «NC» si el importe es negativo (signo adelante o paréntesis) y «FC» si no, y le suma la letra: «NC A», «FC A». Siguen la homologación de siempre, con las sugerencias ya existentes (FC A = 001, NC A = 003). En el editor, la etiqueta pasa a «Tipo de comprobante (opcional)» con la pista «Vacío: negativo = nota de crédito». El sistema sigue exigiendo el tipo.
- Prueba nueva en `Tools/ArcaWeb.Tests/ImportTests.cs` (44 correctas). Con `koandina.xlsx` (hoja `Hoja1`, referencia `4552A00059731`, orden Punto · Letra · Número, 4 dígitos): 73 filas, 55 facturas A y 16 notas de crédito A; las 2 filas restantes son renglones de resumen del Excel («VTOS SEMANA», «PROX VTOS»), sin referencia, y hay que excluirlas en la pantalla de tipos («FC» → Excluir). Ese archivo también trae una tabla dinámica y se lee gracias a la 00142.
- Revisión de Codex: `docs/Revisiones/00151-review-1.md` (sin hallazgos). Queda 1 ronda disponible.

**No probado:** las pantallas en el navegador.

## TAREA 00162 — 05/11/2026 — Conciliar sin blindar y movimientos apareados intocables

**Pedido (textual, numerado en el chat):** «en la tarea del blindado vamos a hacer un cambio: el usuario quiere poder conciliar sin blindar los archivos. Vamos a hacerlo, pero que continúe con la restricción de que no se
pueden tocar ítems, en ProcesarForm y en web, que estén en apareados aunque no estén cerradas las conciliaciones.»
1. Conciliar sin exigir el blindaje del archivo.
2. No se pueden tocar los movimientos apareados (par interno o externo, en cualquier estado de la sesión), en `ProcesadorForm` y en la web.
Decisiones acordadas: el blindaje sigue igual salvo el requisito de conciliar; se bloquea editar concepto y cuenta final, eliminar, marcar a mano y homologar; «apareado» es estar en un par de cualquier sesión.

**Diseño previo:** `docs/Diseño/00162-conciliar-sin-blindaje/` (guía, dos flujogramas y siete maquetas). El flujograma y las maquetas los hizo Claude y no Codex: Codex no pudo escribir en este entorno
(un hook de RTK le rechaza los comandos de lectura por shell y su sandbox quedó en sólo lectura), y el usuario pidió que las hiciera Claude. La revisión sí fue de Codex.

**Ejecutado (rama `feature/00162-conciliar-sin-blindaje`):**
- Línea 1: se quita la exigencia de archivo blindado en las tres vías de conciliar (`MarcarConciliados`, alta/par/cierre de la externa, par/cierre de la interna); `ExigirBlindados*` y `ArchivoSinBlindarException` pasan a
  `ExigirActivos*` y `ArchivoInactivoException`, porque la guardia vieja también rechazaba archivos dados de baja. La elección de extractos de la externa ofrece todos los del rango, con el blindaje como dato (columna «Blindaje»,
  `ExtractoCandidato.Blindado`); los botones y avisos del procesador (escritorio y web) ya no hablan de blindar para conciliar.
- Línea 2: `Data/ParesMovimientoStorage.cs` (nuevo) decide en un solo lugar si un movimiento está apareado (`ConciliacionPares`, `ConciliacionInternaPares`; cualquier sesión y estado). `ExigirSinPar` rechaza editar concepto y cuenta
  final bajo el lock; `UpdateConceptos` saltea apareados en SQL; las reglas del perfil (baja, reapuntar, masiva, grupos) los saltean y los cuentan (`EnMovimientosApareados`, `HomologacionAdminService.AvisoNoModificados`).
  Eliminar y marcar a mano ya los rechazaban/omitían. Las pantallas marcan la fila (`Apareado`, `ApareadoEn`, `MensajeApareado`, columna «Apareado en»), deshabilitan las celdas y muestran el mensaje.
  Tres índices por movimiento en `SqlSchema.cs` (`IX_ConciliacionPares_IdMovimiento`, `IX_ConciliacionInternaPares_MovA` / `MovB`); se crean solos al arrancar, no hay migración manual.
- Revisión de Codex: `docs/Revisiones/00162-review-1.md` (10 hallazgos: 8 corregidos, 2 aceptados con justificación). Salió de la revisión, y se corrigió, que «un movimiento conciliado no se edita» sólo lo aplicaba la pantalla
  (ahora también el storage, `MovimientoConciliadoException`), que el marcado manual informaba éxito sobre movimientos archivados por una baja concurrente, y que los conteos de apareados se calculaban antes de la transacción
  y no con lo que ella escribió. Queda una ronda disponible.
- Pruebas: `Tools/AgrupadorWeb.Tests/BlindajeTests.cs` reescribe el bloque «Conciliar exige blindaje» y suma las pruebas de apareados contra LocalDB real (conciliar sin blindar en las tres vías, archivo dado de baja, apareado en sesión interna en proceso,
  finalizada y externa, grilla, reglas automáticas, baja, reapuntar y carrera, masiva, eliminar, marcar a mano). Se quitó el rodeo de blindar y desblindar de `ConciliacionExternaTests`, `ConciliacionInternaTests` y
  `Homologador.Tests/ConciliacionSeguraTests`. Total `AgrupadorWeb.Tests`: 90 correctas, 0 con error.
- Release: `output/publish-winforms/` y `output/publish-winforms.rar` (shell WinForms en Release, sin `secrets.config`).

**No probado:** las pantallas en pantalla (escritorio y web), sólo compilan; el escritorio no tiene el aviso «todos los visibles están apareados» (ver la guía). `Tools/Homologador.Tests` falla en `ProbarVentana`
(esperaba 7 filas y obtiene 6) **también en `main`**: es previo y no se tocó; el resto de ese proyecto pasa. `FechasBancarias.Tests` pasa. Con una base de producción real no se corrió.

---

## TAREA 00181 — 12/11/2026 — Eliminar movimientos: sólo lo frenan los pares

### Lo que se pidió

> Arreglo rápido: cuando se vaya a eliminar un movimiento que ahora está bloqueando porque el archivo está en una conciliación abierta, que controle solamente que no esté en un par
> conciliado, sin importar si está finalizado o no.

Un solo ítem (línea 1). Sin diseño previo: es un cambio de regla de un circuito existente, sin pantallas nuevas ni flujo nuevo.
Se hizo en la rama `hotfix/00181-baja-movimientos-solo-pares` (worktree aparte, desde `main`) con acuerdo explícito del usuario, porque la 00180 sigue abierta en otra rama.

### Lo que se ejecutó

- `AgrupadorConceptos/Data/EliminacionMovimientosStorage.cs`: el control de pares (externo, interno lado A, interno lado B) se extrae a `ValidarSinPares`. `EliminarMovimientos` llama sólo a ése,
  con el lock de mutaciones ya tomado y dentro de la transacción; ya no la frena una sesión externa o interna, en proceso o finalizada. `EliminarArchivo` sigue usando `ValidarLibres`
  (pares + sesiones): **la baja de un archivo entero no cambió.**
- Web: `Procesador.razor.cs` y `Procesador.razor` — el aviso del diálogo y la nota del bloqueo al eliminar movimientos hablan sólo de pares (`NotaBajaMovimientos`). El escritorio muestra el mensaje del storage tal cual.
- Pruebas (`Tools/Homologador.Tests/ConciliacionSeguraTests.cs`): `BajasYGrupos`, `PendientesInternos` y `CarreraCreacionBaja` esperaban el bloqueo por sesión; ahora prueban que un par protege (sesión en proceso y finalizada)
  y que sin par, con la sesión abierta, el movimiento se elimina; la carrera revalida el par insertado mientras la baja esperaba el lock. `EliminarArchivo` sigue probado como rechazado con sesión abierta.
- Revisión de Codex: ronda 1, sin hallazgos (`docs/Revisiones/00181-review-1.md`).

### Verificación

`Tools/Homologador.Tests` con `CONCILIACION_SEGURA_ONLY=1`: 15 pruebas correctas. `Tools/AgrupadorWeb.Tests`: 90 correctas, 0 con error. `Conciliador.Web` compila.
**No probado:** las pantallas a mano, ni contra una base de producción. El escritorio no se compiló por separado (no se tocó su código).

## TAREA 00191 — 16/11/2026 — Cambios a mano en la consulta de movimientos (anotación)

**Pedido:** cambios hechos a mano por el usuario, sin pasar por Claude, que estaban sin commitear en `main`. Se anotan acá y en el registro global para que el correlativo no mienta.

**Ejecutado:**
- `AgrupadorConceptos/Services/TablaExcelExporter.cs`: las columnas cuyo encabezado contiene «débito» se exportan en negativo (línea 1). Se le agregó el comentario de versionado.
- `AgrupadorConceptos/ConceptosListado.cs`, `.Designer.cs` y `.resx`: reformateo del diseñador y de las columnas de la grilla (un asignación por línea), sin cambio de comportamiento que se haya podido ver en el código.
- Verificado: `AgrupadorConceptos` compila (0 errores).

**No probado:** la pantalla de consulta de movimientos ni la exportación a Excel a mano.

## TAREA 00192 — 16/11/2026 — Máscara del comprobante, sólo errores por defecto, color y filtro por directiva

**Pedido (numerado, confirmado en el chat):**
1. Considerar que la letra del comprobante puede estar en el mismo campo que el punto de venta; una máscara escrita a mano (p = dígito del punto de venta, l = letra, n = dígito del número) que se suma a las opciones existentes.
2. Al tomar los archivos, que «Mostrar sólo errores» venga tildado por defecto para que la lista no sea interminable.
3. Un campo para asignarle un color a las directivas, que se respete en pantalla y al exportar a Excel.
4. (Surgió en el chat) Al elegir «Conciliados», mostrar las directivas y permitir filtrarlas en pantalla.

**Sin diseño previo:** campos nuevos en pantallas existentes, sin flujo nuevo; la descripción del chat hizo de acuerdo.

**Ejecutado (rama `tarea-00192-mascara-errores-colores-directivas`):**
- Línea 1: `NumberMode.Mask` y `FileFormat.NumberMask`. `ProviderImporter.SplitMask` exige el largo de la máscara, dígitos en `p` y `n`, una letra en `l` y literales iguales; sin `p` se conserva el punto de venta de su columna. `ValidateMask` (al guardar el formato): `n` de 1 a 8, `p` hasta 5, una sola `l`, hasta 40 caracteres. La máscara es una opción más del editor del proveedor: los modos con separador y por posiciones, con su orden, siguen igual. El formato precargado del listado SAP pasa a `pppplnnnnnnnn`; un formato SAP guardado con la 00150 se reconoce como ya aplicado.
- Línea 2: `PreviewTable` arranca con «sólo errores» tildado si el archivo tiene filas con error; si no tiene ninguno muestra todo.
- Línea 3: `DirectivaConciliacion.Color` («#RRGGBB», opcional; el archivo es ANSI y se tocó por bytes). Selector en el perfil, validación y normalización a mayúsculas al guardar (`ConfigurationValidator`); `DirectiveColors` valida también al usar el valor. La grilla de resultados pinta las filas de la directiva con ese color (y ajusta el color del texto según el fondo) y `ResultExporter` hace lo mismo en el Excel; sin color vale el del estado. El formulario de escritorio no lo edita.
- Línea 4: `ResultFilter` (nuevo). Con «Conciliado» o «Diferencia de importe» seleccionado se muestran botones «Todas» y una por directiva con su color y cantidad, de selección múltiple.
- Pruebas (`Tools/ArcaWeb.Tests/ImportTests.cs`): 50 correctas (6 nuevas: máscara válida, inválida y validación, color, Excel con color y filtro por directiva). `ArcaCliente` y `Conciliador.Web` compilan.
- Verificado en pantalla en modo demostración: selector de color en el perfil, filas conciliadas pintadas con el color elegido y barra de filtro «Directiva: Todas · 1 · Principal (4)».
- Revisión de Codex: `docs/Revisiones/00192-review-1.md` (2 hallazgos, corregidos; revisó sólo una parte del diff). Queda 1 ronda disponible.

**No probado:** «sólo errores» por defecto con un archivo con errores (no hay un caso en la demostración), el editor de la máscara en pantalla, el Excel abierto en Excel (sólo leído con ClosedXML) y el filtro con más de una directiva.

## TAREA 00180 — 03/12/2026 — Asientos para el estudio contable (Excel → TXT para Holistor Contable)

**Pedido (textual):** «Necesito crear una herramienta para exportar unos excel y convertirlos en el formato que pide el estudio contable. en docs\PROMPT_HERRAMIENTA_ASIENTOS_ESTUDIO.md te dejo todo lo que tenes que saber».
1. Leer la planilla BANCOS. 2. Leer DEVENGAMIENTOS. 3. Leer VARIOS. 4. Detectar el tipo y elegir los meses. 5. Validaciones y catálogo de alertas (A1–A16). 6. Generar el TXT (11 columnas, TAB, CRLF, Windows-1252).
7. Historial y auditoría. 8. Configuración y robustez.
Decisiones del pedido: sin mapeo nombre→cuenta (la línea sin cuenta es una advertencia y el TXT sale con la cuenta vacía); las cuentas locales (`bancos.CuentasContables`) son sólo del homologador y no se leen;
**no se arreglan centavos, sólo se informan** (A5; A6 de 0,01 advierte y no bloquea; A6 mayor bloquea y se puede aceptar). Agregadas por mí y documentadas: A11 (importe sin valor calculado) y M1 (asiento sin mes) no se pueden aceptar.

**Diseño previo:** `docs/Diseño/00180-asientos-estudio/` (guía, flujograma y 20 maquetas). El flujograma y las maquetas los hizo Claude y no Codex: Codex no pudo escribir en este entorno y el usuario pidió que las hiciera Claude.
Los desvíos de las pantallas respecto de las maquetas están en la guía («Desvíos de la implementación respecto de las maquetas (E7)»). La revisión sí fue de Codex.

**Ejecutado (rama `feature/00180-asientos-estudio`, worktree `C:\Sistemas\ConciliadorContable-00180`):**
- Líneas 1–3: `AsientosEstudio.Core` (nuevo, sin UI): lector del libro por valores guardados de las fórmulas, parsers por texto y contexto (no por número de fila) y modelo de líneas con `decimal`.
- Línea 4: `DetectorTipo` y selección de meses; con el nombre del archivo se anuncia el rango (A9 para los meses de afuera).
- Línea 5: `Validador` con el catálogo de alertas, aceptación explícita de bloqueantes (con quién y cuándo) y listado exportable a CSV.
- Línea 6: plan de salida (numeración sin huecos, fechas), `GeneradorTxt` y `GuardadorTxt` (atómico, no pisa sin confirmar, pisar vale sólo para la versión vista del archivo).
- Línea 7: schema `asientos` (`Generaciones`, `GeneracionAlertas`, `Configuracion`), A16 por hash del Excel + parámetros canónicos, y `RegistrarPublicando` (publicar y auditar en una transacción bajo candado de SQL).
- Línea 8: configuración, validación del archivo subido (extensión, tamaño, macros, contraseña, «zip bomb» a 150 MB reales) y límite de 2 cargas simultáneas.
- Web (`Conciliador.Web`): asistente de 4 pasos, historial y configuración; permisos `AsientosGenerar` y `AsientosConfig` (también en `Usuario.TodosLosModulos` del escritorio); `README` en `docs/asientos-estudio/`.
- Contra los Excel reales: DEVENGAMIENTOS sale idéntico byte por byte; BANCOS difiere sólo en 3 líneas y VARIOS en 1, las de los centavos que el proceso manual ajustaba.
- Revisión de Codex: `docs/Revisiones/00180-review-1.md` (8 hallazgos, 7 corregidos y 1 parcial) y `docs/Revisiones/00180-review-2.md` (7 hallazgos, 4 corregidos, 3 en parte). Las dos rondas están usadas.
- Pruebas: `Tools/AsientosEstudio.Tests` 193 correctas en `es-AR` y `en-US` con `ASIENTOS_MUESTRAS`; `Tools/AgrupadorWeb.Tests` 90 correctas.

**Abierto tras la ronda 2 (lo decide quien hizo el pedido):** sin exclusión entre procesos al pisar el archivo (la versión es tamaño + fecha); la compensación y el borrado del archivo nuevo no se serializan por destino; si el `COMMIT` queda incierto el archivo se conserva y se concilia a mano
(no hay «operación pendiente» persistida); el cupo de carga se mantiene mientras sube el archivo y no hay tope de celdas ni presupuesto de memoria.

**No probado:** descarga de TXT/CSV desde el navegador (identidad de bytes), celular, base productiva `alvesu`, circuitos concurrentes reales, revocación de permiso en un circuito abierto, `COMMIT` perdido, y Excel de complejidad o memoria mayores. No se mergeó ni se pusheó; la publicación (release) no se generó.

---

## TAREA 00252 — 03/12/2026 — Publicación 1.0.0 y fuera las referencias al disco D:

### Lo que se pidió

> Generá la publicación y saca toda referencia al disco D que no esta mas

Dos ítems: **1** generar la publicación (incluye ponerle número de versión, que el repo no tenía) y **2** sacar toda referencia al disco D:. Sin diseño previo: no hay circuito nuevo; la versión sólo agrega un texto a pantallas existentes.
Rama `feature/00252-publicacion-y-sin-disco-d`, desde `main` (`c91f525`).

### Lo que se ejecutó

- Línea 1: número de versión `1.0.0` (primera versión numerada) con **una sola fuente**, `Directory.Build.props`. `Conciliador.Comun/VersionSistema.cs` expone la versión del programa y registra la de la base en `dbo.VersionSistema` (mayor/menor/parche aparte para ordenar bien: `1.10.0` > `1.9.0`);
  si la base ya está en una versión más nueva no la baja y avisa que el programa quedó viejo; si no puede escribir, avisa con el script a correr y no impide el arranque. Se ve en la pantalla de ingreso de la web (con el aviso) y del escritorio (reemplaza el «v1.0» fijo del diseñador),
  en el pie de la web y en `GET api/version` (anónimo: sistema, versión, versión de la base, `alDia`, aviso). La web y el escritorio registran la versión al arrancar, después de inicializar el esquema.
  `docs/Versiones.md` (tabla de versiones y reglas), `docs/sql/Actualizacion_1.0.0.sql` (idempotente: crea `dbo.VersionSistema` y registra la 1.0.0; el resto del esquema lo crea la aplicación sola).
  `NuGet.Config`: mapeo de `System.Security.Permissions`, `System.Windows.Extensions` y `System.Drawing.Common` (LiquidacionesAuditar no restauraba con la caché vacía, NU1100) — sin eso no se podía publicar el escritorio desde una máquina limpia.
- Línea 1 — publicación (`output/`, fuera de git): `publish-web/` y `publish-winforms/` en Release, `ConciliadorContable-1.0.0-escritorio.rar` (68,8 MB), `ConciliadorContable-1.0.0-web.rar` (28,9 MB) y `Actualizacion_1.0.0.sql`.
  El escritorio se publicó **sin `secrets.config`** (el `publish` lo copiaba del equipo; se sacó y se comprobó que ni la carpeta ni el `.rar` lo llevan; las contraseñas de los `.config` quedan en `DEFINIR`). Prueba de humo de la web publicada: login 200, `app.css` 200, `api/version` 1.0.0.
- Línea 2: 38 referencias a rutas de la unidad D en 27 archivos del repo pasaron a la unidad C (`Sistemas` y `DESARROLLOS CONTABLE`, que existe en esta máquina en C, y el perfil temporal de los scripts de maquetas en `C:/Temp`), incluidas las entradas viejas de este `Historial.md` (la 00068 hablaba del worktree de `Codex`, que ya no existe: se lee en C, regla global del 20/11/2026) y `.claude/settings.local.json` (local, fuera de git). Se regeneraron con sus scripts las 11 maquetas PNG que mostraban la ruta dibujada (5 de la 00180 y 6 de la 00041; las demás maquetas no cambiaron). `git worktree prune` quitó el registro del worktree de la unidad D. La prueba «Listado SAP real del proveedor» ahora encuentra su archivo en C y corre (antes se saltaba).
- Pruebas: `Tools/AsientosEstudio.Tests` 199 correctas con `ASIENTOS_MUESTRAS` (193 + 6 nuevas de versión, `VersionTests.cs`, contra LocalDB); `Tools/ArcaWeb.Tests` 50 correctas; `Tools/AgrupadorWeb.Tests` 89 correctas y 1 con error, **previo y ajeno** (export Excel de la 00191, falla igual en `main`).
- Sin revisión de Codex: el cambio no tiene circuito ni pantallas nuevas (un número en pantallas existentes, una tabla de una fila y rutas en texto).

**No probado:** la versión contra la base productiva `alvesu` (sólo LocalDB), el escritorio abierto (compila y publica; no se corrió la ventana de ingreso), ni la instalación de los `.rar` en un equipo limpio.
Quedan sin cambiar a propósito los `D:` que aparecen en esta misma entrada para describir la tarea.

---

## TAREA 00263 — 07/12/2026 — Usuarios y permisos en Conciliador.Web

### Lo que se pidió

> en el conciliador contable no tengo para asignar los permisos a los usuarios
>
> perdon me falto. en el web conectado por apphub

Y después, al comparar con las otras apps del portal:

> va a funcionar como ofertas y recursoshumanos que trae el usuario de apphub no?

Numerado y confirmado en 10 ítems (el 10 se agregó después de esa comparación):

> 1. Pantalla «Usuarios» en Conciliador.Web, con listado: nombre, usuario, correo, rol, estado y cantidad de permisos. Marca visible para los que entraron por Microsoft y todavía no tienen permisos.
> 2. Filtro del listado: por texto (nombre, usuario o correo) y un tilde «sólo los que no tienen permisos».
> 3. Editar un usuario: nombre visible y rol (Usuario / Admin).
> 4. Tildar permisos por módulo, con el catálogo de `Permisos.cs`. Con rol Admin los permisos quedan implícitos y el panel se deshabilita, igual que en el escritorio.
> 5. Activar / desactivar un usuario.
> 6. Alta de usuario local, con usuario y contraseña (para los que no entran por AppHub).
> 7. Blanquear la contraseña de un usuario local.
> 8. Acceso desde el menú lateral y tarjeta de inicio, con el permiso que lo habilita.
> 9. Registro de quién cambió rol o permisos, cuándo y qué cambió.
> 10. El rol de administrador lo trae AppHub en el token (claim `role`) y se sincroniza en cada ingreso, como en RecursosHumanos.

Diseño previo en `docs/Diseño/00263-usuarios-permisos/` (guía `usuarios-permisos.md` con 17 reglas, flujograma y 14 maquetas).
Rama `feature/00263`, desde `main` (`2a29874`).

### El problema de fondo

La web sólo **leía** los permisos. El circuito de AppHub (TAREA 00140) daba de alta al que entraba con su cuenta de
Microsoft con `Rol='Usuario'` y `PermisosJson='[]'`: **entraba bien y no veía nada**, y desde la web no había forma de
habilitarlo. La única salida era abrir el escritorio (`FormAdminUsuarios`) apuntando al mismo `conciliador.db`, o editar
el SQLite a mano — inservible para una web que se usa desde el portal. Y el rol se resolvía con una lista local de
correos (`AppHub:AdministradoresIniciales`) **sólo al crear el usuario**, así que a quien ya había entrado una vez como
`Usuario` había que destrabarlo desde el escritorio. El ítem 10 cierra esa diferencia con RecursosHumanos.

### Lo que se ejecutó

- **Ítems 1–7 · `Conciliador.Web/Data/AdministracionUsuarios.cs` (nuevo)**: listar (incluidos los desactivados, distinguiendo
  AppHub de locales), guardar nombre/rol/activo/permisos, alta local y cambio de contraseña, todo en transacciones
  explícitas y parametrizado. Hash SHA-256 **igual al del escritorio** (`AuthService.HashPassword`): cambiarlo dejaría a
  los usuarios sin poder entrar al escritorio. Permisos validados contra `Permisos.Todos` (lo que llega del navegador no
  se cree). `MotivoSoloLectura()` detecta la base no escribible con `BEGIN IMMEDIATE` y la pantalla deshabilita las
  acciones en vez de fallar al guardar.
- **Ítems 1–7 · `Components/Pages/Usuarios/Usuarios.razor` (nueva)**: listado con filtro de texto y tilde «sólo los que no
  tienen permisos», ficha al lado, permisos tildables por módulo (deshabilitados con rol Admin, que los tiene todos), y
  diálogos de alta y de blanqueo. Autoprotección: nadie se quita a sí mismo el rol ni se desactiva, y el único
  administrador activo no puede quedar sin rol.
- **Ítem 9 · historial**: tabla `UsuariosAuditoria` (la asegura el propio camino de escritura, no la pantalla) con una fila
  por cosa que cambió, y `Components/Pages/Usuarios/HistorialUsuarios.razor` para leerla. Las filas que deja la
  sincronización de AppHub quedan con `Quien = AppHub`.
- **Ítem 10 · el rol lo manda AppHub**: `TokenAppHub` lee el claim `role` (`admin`/`user`; un valor raro se trata como
  ausente y **no** rechaza el token), `IdentidadAppHub` lo pasa a `UserStorage.IngresarMicrosoftAsync` y ahí se sincroniza
  **sólo el rol** en cada ingreso — nunca `Activo`, nunca los permisos, nunca la contraseña. Sin el claim no se cambia
  nada y sigue valiendo la lista local. El alta automática desde AppHub toma el rol del token y queda en el historial.
- **Ítem 10 · acceso pendiente**: `Inicio.razor` explica a quien entró por AppHub y no tiene permisos que el acceso está
  pendiente, con el botón para volver al menú de AppHub, en vez de dejarlo mirando un inicio vacío.
- **Ítem 8 · menú y tarjeta**: módulo `ADMINISTRACIÓN` en `MenuPrincipal`, visible en el menú lateral y en el inicio sólo
  con rol Admin. El permiso que lo habilita es `Permisos.SoloAdmin`, que **no es tildable**: `Permisos.Tiene` exige el rol,
  así que tener ese texto en `PermisosJson` (editable desde el escritorio o a mano en el SQLite) no alcanza.
- **Cambios de acceso cortan sesiones**: `SessionRegistry.RevocarUsuario` (el menú y el inicio se arman con los claims de
  la cookie, así que sin esto el afectado seguiría viendo lo de antes). Nunca la del propio actor. Una sesión de AppHub se
  rehace sola en el pedido siguiente, con los permisos nuevos.
- **Revisión de Codex ronda 1** (`docs/Revisiones/00263-review-1.md`): 5 hallazgos, **3 de control de acceso de severidad
  alta**, los 5 corregidos. (1) Una cookie de AppHub válida conservaba el rol Admin hasta ocho horas: ahora el rol de la
  cookie se compara con el del token y la sesión se rehace. (2) Un guardado sobre una ficha vieja devolvía permisos ya
  revocados: `UsuarioAdmin.Version` se compara **dentro** de la transacción y la revocación la decide la transacción, no la
  pantalla. (3) La regla del rol de sólo lectura se decidía con la ficha: ahora con la base. (4) La autorización del actor
  podía envejecer entre autorizar y escribir: `ValidarActor` dentro de toda transacción de escritura. (5) La pantalla rompía
  en una base anterior a las columnas de AppHub: el `SELECT` se arma según el esquema. Sin ronda 2: no quedaron hallazgos
  de bug ni de seguridad pendientes.
- **Documentación de despliegue** (`docs/ArcaWeb.md`): `Web__UsersDatabasePath` necesita **permiso de escritura** sobre el
  archivo y su carpeta (WAL escribe `-wal` y `-shm`) — antes decía «accesible en modo lectura», que ya no alcanza —, y el
  ítem 10 necesita `IdentidadIncluirRol: true` para la app `conciliador` en la configuración de AppHub.
- Pruebas: `Tools/AgrupadorWeb.Tests` **108 correctas y 1 con error**, la de export Excel de la 00191, **previa y ajena**
  (falla igual en un worktree de `main` limpio). 18 pruebas nuevas, 4 de ellas de regresión de los hallazgos de Codex.

### Para desplegar

1. **En AppHub**: `IdentidadIncluirRol: true` para la app `conciliador`. Sin eso el ítem 10 no funciona y el rol sigue
   resolviéndose con `AppHub:AdministradoresIniciales`.
2. **En el servidor de la web**: permiso de escritura para el usuario del servicio sobre `conciliador.db` **y su carpeta**.

### Fuera de alcance, a propósito

El hash de contraseñas sigue siendo SHA-256 sin salt (lo comparte el escritorio; cambiarlo lo rompería — queda anotado
como deuda); el usuario semilla `admin`/`admin123` de `DatabaseHelper.InitializeDatabase`, cuya contraseña está en el
código de un repo público, es del escritorio y de otra tarea; no se agregan permisos al catálogo ni se toca
`Usuario.TodosLosModulos`; no se administran usuarios en SQL Server; y no se toca AppHub (el punto 1 de arriba es
configuración de servidor, no de este repo).

**No probado:** nada contra AppHub real ni contra un token con `role` emitido por AppHub (las pruebas firman el token con
la misma clave, que es lo que valida la web); la pantalla no se abrió en el navegador; base de usuarios productiva; dos
administradores reales guardando a la vez (el conflicto está probado por código, no con dos navegadores).

**Mergeada a `main` el 07/12/2026** (merge `5523b3f`, `--no-ff`), con las 108 pruebas corriendo de nuevo sobre `main` después
del merge (misma 1 con error preexistente). **Pusheada a `origin/main` el 07/12/2026** (`e39f42e`), después de revisar que lo
que se subía no llevara secretos: el repo es público. Rama `feature/00263` borrada, y también `codex/arca-web`, que ya estaba
mergeada desde hacía tiempo. **Sin publicar** (no se generó el paquete de `output/`, y la versión sigue siendo la 1.0.0: hay que
subirla a 1.1.0 cuando se publique, porque esto es funcionalidad nueva).

---

## TAREA 00264 — 07/12/2026 — Publicación 1.1.0

### Lo que se pidió

> Sí, publicá

Un solo ítem: publicar lo que entró con la 00263. Sin diseño previo: no hay circuito ni pantalla nueva.
Rama `feature/00264`, desde `main` (`8b1e9cf`).

### Lo que se ejecutó

- Línea 1 — **versión 1.1.0** en `Directory.Build.props`, la única fuente. MENOR y no PARCHE porque la 00263 agrega
  funcionalidad. Los cinco ensamblados publicados (web, escritorio, `Conciliador.Comun`, `ArcaCliente`, `AgrupadorConceptos`)
  dicen 1.1.0. Tabla de versiones actualizada en `docs/Versiones.md`.
- Línea 1 — **`docs/sql/Actualizacion_1.1.0.sql`**, idempotente. La 1.1.0 **no cambia el esquema de SQL Server**: lo que agrega
  vive en el SQLite de usuarios y su tabla `UsuariosAuditoria` la crea la propia web al escribir, así que el script sólo registra
  la versión (hace falta nada más si el usuario SQL no puede escribir en `dbo`). **Probado en LocalDB en tres escenarios**: tres
  corridas seguidas dejan una sola fila; sobre una base en 1.0.0 agrega la 1.1.0; sobre una base ya en 1.2.0 no la baja.
  No lleva `:ON ERROR EXIT` a propósito, para que corra también en SSMS: si el `CREATE TABLE` fallara, el `INSERT` falla igual
  porque la tabla no existiría, así que no puede quedar una versión registrada sin la tabla.
- Línea 1 — **cerrada la trampa del `secrets.config`**: en la 1.0.0 (TAREA 00252) el `publish` del escritorio copiaba el
  `secrets.config` de esta máquina y hubo que sacarlo a mano del paquete. Ahora el `csproj` lo marca `CopyToPublishDirectory="Never"`
  (al compilar sí se copia, que hace falta para trabajar). Verificado: el archivo existe en esta máquina, **no** está en lo publicado
  ni en los `.rar`, y los `.config` del paquete vienen con `Password=DEFINIR`.
- Línea 1 — **paquetes en `output/`** (fuera de git): `ConciliadorContable-1.1.0-web.rar` (27,6 MB) y
  `ConciliadorContable-1.1.0-escritorio.rar` (65,7 MB), cada uno con `LEEME-1.1.0.txt` y `Actualizacion_1.1.0.sql` adentro.
  El LEEME dice lo que hay que hacer al instalar y cómo verificar que quedó la 1.1.0; el original versionado está en
  `docs/publicacion/LEEME-1.1.0.txt` y se copia a `output/` al armar los paquetes, igual que el script de base.
- Línea 1 — **prueba de humo sobre lo publicado**, con la web publicada corriendo en Production contra una base descartable de
  LocalDB: `api/version` devuelve `{"version":"1.1.0","base":"1.1.0","alDia":true}` (o sea que además creó el esquema y registró la
  versión sola), `app.css` 200, la pantalla de ingreso 200 y con «Versión 1.1.0», y `/usuarios` anónimo redirige al login. La base
  y la carpeta de la prueba se borraron después.
- Línea 1 — **dos pruebas que estaban en rojo desde la 00191, corregidas**: `Tools/AgrupadorWeb.Tests/ExcelTests.cs` y
  `Tools/Homologador.Tests/Program.cs` esperaban el débito en positivo. La 00191 cambió **a mano** `TablaExcelExporter` para
  exportar las columnas de débito en negativo (así débitos y créditos se restan al sumar en Excel) y no actualizó las pruebas.
  El exportador hace lo que se pidió; las viejas eran las pruebas. No es un bug de esta publicación: se corrige el signo esperado
  para que un rojo futuro signifique algo. **Esto explica la falla que las entradas de la 00252 y la 00263 anotaban como
  «previa y ajena»**: era esto.
- Pruebas: `Tools/AgrupadorWeb.Tests` **109 correctas, 0 con error**; `Tools/ArcaWeb.Tests` **50 correctas**;
  `Tools/AsientosEstudio.Tests` **170 correctas, 0 con error y 29 saltadas** (necesitan `ASIENTOS_MUESTRAS`, la carpeta con los
  Excel contables reales, que no está registrada en ningún lado de este repo); `Tools/FechasBancarias.Tests` **todas correctas**;
  `Tools/Homologador.Tests` **15 correctas** con `CONCILIACION_SKIP_LEGACY_UI=1`. Las dos últimas suites necesitan instancias de
  LocalDB propias (`FechasBancarias00083` y `ArcaWeb00064`) que en esta máquina no existían y se crearon con `sqllocaldb create`.

**Queda rojo, ajeno y anterior:** el smoke de la ventana vieja del Homologador («Ventana consulta sólo por botón e invalida
resultados al cambiar filtros») espera 7 filas en la grilla y la consulta devuelve 6. Es el «smoke legado que cuelga» que la 00076
separó del resto; no se había podido ver nunca porque la prueba del signo del débito abortaba la corrida antes. No se tocó: nada
que ver con esta publicación.

**Mergeada a `main` y pusheada el 07/12/2026** (merge `caca2df`), con el tag **`v1.1.0`** en el commit de la versión (`a9bf134`),
igual criterio que `v1.0.0`. Rama `feature/00264` borrada. Revisión de secretos antes del push: el repo es público.

**No probado:** la 1.1.0 contra la base productiva `alvesu` (sólo LocalDB descartable), contra AppHub real, el escritorio abierto
(compila y publica; no se corrió la ventana), y la instalación de los `.rar` en un equipo limpio.

## TAREA 00265 — 08/12/2026 — La importación homologaba contra la descripción, y una clave de tres letras pegaba por adentro de una palabra

**Pedido (textual):** «tengo un tema con una homologacion automatica. te paso las imagenes de la historia y de la tabla de
movimientos. porque justamente falta ese unico registro en la historia» → tras el diagnóstico: «ok ahora si entendi es un tema de
la importacion del archivo y no del homologador. corregilo».

Numeración acordada en el chat (el pedido vino sin numerar): **1** la importación homologa por `ConceptoOriginal`, **2** el match
de texto libre exige límite de palabra, **3** corregir el dato del movimiento 167016.

Sin diseño previo: es corrección de bug, no cambia ninguna pantalla ni el circuito (ver «Cuándo no aplica» del CLAUDE.md global).

### El síntoma y el diagnóstico

El movimiento **167016** del archivo 151 (GALICIA, `11-2026.xlsx`) era el único de su bloque **sin ninguna fila en
`bancos.MovimientosArchivoHistorial`**, y además tenía el concepto equivocado: «Transf. A Proveedores / COOPERATIVA AGRICOLA
MIXTA DE» con `ConceptoEstandar = IVA 21` y cuenta `2.01.04.005`, mientras sus vecinos idénticos quedaban en PROVEEDORES.

Son dos cosas encadenadas:

1. `ImportacionService.Parsear` resolvía con `perfil.EsCodigo ? concepto : descripcion`, o sea **contra la descripción** en los
   perfiles de texto libre, mientras `HomologacionMatcher.AplicarA`, `ReaplicarHomologacion` y `MovimientosDeLaMismaRegla`
   resuelven contra **`ConceptoOriginal`**. En GALICIA las dos columnas apuntan a campos distintos («Descripción» y «Leyendas
   Adicionales 1»), así que la importación homologaba contra la razón social.
2. El match de texto libre era un `IndexOf` suelto, así que la regla **«Iva»** (tres letras, perfil GALICIA → IVA 21) pegó dentro
   de «COOPERAT**IVA**».

El movimiento salió del INSERT ya no pendiente, y la re-homologación sólo mira los pendientes: nunca lo volvió a tocar. Y como el
historial se escribe con un trigger **AFTER UPDATE**, lo que se resuelve en la importación no deja rastro. De ahí el registro
faltante. El vecino 167017 zafó por casualidad: «DANONE ARGENTINA SA» no tenía ninguna clave adentro, quedó pendiente, y lo
resolvió bien la pasada posterior.

**Alcance medido sobre la base:** de los 633 movimientos del archivo 151, **624** los resolvió la pasada automática, **8** siguen
pendientes con el final escrito a mano, y **1** —el 167016— lo resolvió la importación. En toda la base hay **4 perfiles
expuestos** (los que tienen las dos columnas distintas: BBVA, GALICIA, COMAFI, BICA cc, 36 archivos); los otros 11 perfiles de
texto libre venían tapando el bug porque tienen las dos columnas apuntando al mismo campo. **Un único dato quedó mal.**

### Lo ejecutado

- **Ítem 1 — `AgrupadorConceptos/Services/ImportacionService.cs`:** la importación arma el movimiento como pendiente y llama a
  `HomologacionMatcher.AplicarA`, en vez de repetir las reglas de escritura con otro campo de búsqueda. Una sola implementación
  del algoritmo, que es lo que el matcher dice ser en su propio comentario.
- **Ítem 2 — `AgrupadorConceptos/Services/HomologacionMatcher.cs`:** `ContieneClave` reemplaza al `IndexOf` suelto. La clave tiene
  que **arrancar donde arranca una palabra**. Dos decisiones que no son obvias y que se tomaron mirando los datos:
  - **El borde se exige sólo al principio.** Hay claves que son prefijo deliberado de lo que trae el banco: SANTANDER tiene
    «Antoniaz», que resuelve «ANTONIAZZI». Exigir borde también al final la rompía.
  - **El borde es un cambio de clase, no «un carácter no alfanumérico».** SANTANDER pega la razón social justo después del número
    de operación («…260428078american express arge…», 599 movimientos): un dígito antes de una clave que arranca con letra sigue
    siendo borde válido.
  Verificado con una consulta sobre toda la base: **ningún movimiento existente pierde el match** que tiene hoy.
- **Ítem 3 — `docs/sql/Correccion_00265_Movimiento_167016.sql`:** script idempotente para el único dato que quedó mal. Exige el
  estado errado completo, respeta blindaje y apareamientos igual que el UPDATE de la aplicación, y fija el `SESSION_CONTEXT` para
  que la corrección quede en el historial con `Origen = 'Corrección 00265'`. **No se corrió todavía.**

### Pruebas

`Tools/AgrupadorWeb.Tests/HomologacionMatcherTests.cs` (nuevo, 8 pruebas, sin base) y una prueba nueva en `ImportacionTests.cs`
que reproduce el perfil GALICIA con las dos columnas distintas y comprueba que «COOPERATIVA» no homologa como IVA 21, que «Iva»
sí, y que una clave que aparece sólo en la leyenda ya no homologa.

**AgrupadorWeb 118 correctas / 0 con error** (9 nuevas), Homologador 15 con `CONCILIACION_SKIP_LEGACY_UI=1`, ArcaWeb 50,
FechasBancarias todas. Solución completa: 10 proyectos, 0 errores. Sin cambio de esquema.

### Revisión de Codex

Una sola ronda, en `docs/Revisiones/00265-review-1.md`: veredicto `needs-attention` con tres hallazgos, **los tres corregidos**.
El script podía pisar una edición manual y chequeaba fuera de la transacción (alta); al unificar la importación con el matcher se
perdía la guarda contra una regla que apunte al sentinela «Pendiente Homologar» (media, la guarda quedó en `AplicarA`, así vale
también para la re-homologación); y el borde miraba un solo carácter atrás, así que un acento combinante volvía a abrir el agujero
(media). Sin hallazgos pendientes: no hubo ronda 2.

### Queda anotado, fuera de alcance

La precedencia entre reglas es `ORDER BY ValorOriginal DESC`, **alfabética, no por especificidad** (anotado en detalle en `docs/homologacion-precedencia.md`, TAREA 00267: incluye un caso vivo en MACRO). Hoy «Percep. Iva» le gana a
«Iva» sólo porque la P va antes que la I; una regla que se llamara «Alic. Iva» perdería y toda la percepción se registraría como
IVA 21. No se tocó: no estaba en el pedido y cambia el resultado de reglas existentes.

**No probado:** la importación real de un extracto de GALICIA por la pantalla (las pruebas usan Excel armados en memoria contra
LocalDB), y el escritorio abierto.

**Mergeada a `main` el 08/12/2026** (merge `d9d3c68`), con revisión de secretos antes del merge: el repo es público. Pruebas
corridas de nuevo sobre `main`: AgrupadorWeb 118/0, Homologador 15, ArcaWeb 50. **Pusheada el 08/12/2026** junto con la 00267 (`main` en `4f49f19`); rama `feature/00265` borrada.

**El script se corrió sobre `alvesu` el 08/12/2026, 10:44.** El movimiento 167016 quedó en `PROVEEDORES` / `2.01.01.001`, igual
que sus vecinos, y dejó sus dos filas de historial (`11096` y `11097`) con `Origen = 'Corrección 00265'`. Comprobado después:
el archivo 151 ya **no tiene ningún movimiento sin historial**.

## TAREA 00267 — 08/12/2026 — Anotar el caso de precedencia entre reglas, y publicación 1.1.1

> Esta tarea se **renumeró de 00266 a 00267**: mientras estaba en curso, otra sesión tomó el 00266 para Concentrador (AppHub).
> El correlativo de `~/.claude/TAREAS.md` es compartido entre proyectos y se lee al empezar, no se reserva.

**Pedido (textual):** «dejalo anotado para cuando suceda nuevamente. ahora lo dejamos asi. no quiero seguir complejizando el
proceso. deja anotado el caso exacto y la solucion propuesta. publica winforms y web».

Numeración: **1** anotar el caso de precedencia, **2** publicar. Sin diseño previo (una nota y una publicación, sin cambio de
comportamiento).

### Ítem 1 — El caso de precedencia, anotado y **vivo**

`docs/homologacion-precedencia.md` (nuevo): de dónde sale el orden (`ORDER BY ValorOriginal DESC`, commit `14c8ce0` del
28/08/2026, TAREA 00003), por qué cumple la intención sólo cuando las claves comparten prefijo, el caso exacto, una consulta para
detectarlo, la solución propuesta (`ORDER BY LEN(h.ValorOriginal) DESC, h.ValorOriginal DESC` en **los dos** lugares:
`ObtenerDiccionario` y `ObtenerListado`, que repite el orden a propósito para que la grilla se lea igual que resuelve el matcher)
y qué medir antes de aplicarla. **No se arregló**, por decisión explícita.

**Al escribir la consulta de detección y correrla contra `alvesu` apareció que el caso ya está pasando.** Perfil **MACRO** (Id 4):
la clave `CIRC.CERRADO` → CLIENTES le gana a `CCERR ANTONIAZZI  30554188989 CIRC.CERRADO` → TRANSF ANTONIAZZI, porque `CI` ordena
después que `CC`. Tres movimientos (160832 del archivo 136, y 121449 y 121406 del archivo 91) tienen el **estándar en CLIENTES** y
el **final corregido a mano** en TRANSF ANTONIAZZI: alguien lo venía tapando movimiento por movimiento. El mismo texto en el perfil
14 (MACRO FACE 640) resuelve bien, porque ahí la regla no tiene el sufijo y no compite con ninguna `CIRC.CERRADO`. **No se tocó**:
queda para su propia tarea, con la medición de impacto y la decisión sobre los ya resueltos.

### Ítem 2 — Publicación 1.1.1

**PARCHE**, porque la 00265 es corrección. Versión en `Directory.Build.props` (única fuente); los cinco ensamblados publicados
dicen **1.1.1**. `docs/sql/Actualizacion_1.1.1.sql` idempotente: **no cambia el esquema**, sólo registra la versión; al pie lleva
comentada la consulta que lista los movimientos que la importación vieja pudo haber homologado contra la descripción, para una
base distinta de `alvesu` (en `alvesu` ya se barrió: había uno solo, el 167016, corregido el 08/12/2026).

**Humo sobre lo publicado** (no sobre el build): la web en `Production` contra una base descartable de LocalDB devolvió
`api/version` = `{"version":"1.1.1","base":"1.1.1","alDia":true}` —creó el esquema y registró la versión sola—, la pantalla de
ingreso muestra **1.1.1**, y `/usuarios` anónimo redirige al login con `ReturnUrl`.

**Paquetes en `output/`** (fuera de git): `ConciliadorContable-1.1.1-web.rar` (28 MB) y
`ConciliadorContable-1.1.1-escritorio.rar` (66 MB), cada uno con `LEEME-1.1.1.txt`, `Actualizacion_1.1.1.sql` y
`Correccion_00265_Movimiento_167016.sql` adentro. **Revisión de secretos:** ningún `secrets.config` en las carpetas publicadas ni
en los `.rar`, y los `.config` del paquete con `Password=DEFINIR`.

Tabla de versiones en `docs/Versiones.md`. Commit de la versión y tag **`v1.1.1`**.

**Anotado, no tocado:** los `.config` versionados (`ConciliadorContable/App.config`) llevan el servidor `192.168.7.51`, las bases y
los usuarios SQL en claro —sin contraseñas—, y el repo es público. Viene de antes de la 1.0.0; no se cambió acá.

**No probado:** la 1.1.1 contra la base productiva `alvesu` (sólo LocalDB descartable), contra AppHub real, el escritorio abierto
(compila y publica; no se corrió la ventana) y la instalación de los `.rar` en un equipo limpio. **Pusheado el 08/12/2026**: `main` en `4f49f19` y el tag `v1.1.1`, con revisión de secretos antes del push (el repo es público). Rama `feature/00265` borrada; `origin` tiene los tags `v1.0.0`, `v1.1.0` y `v1.1.1`.

## TAREA 00268 — 09/12/2026

**Pedido (textual):** «el usuario quiere que podamos marcar algunas homologaciones estandard como que requieren validacion para que no le ponga la cuenta final sino confunde y son de revision posterior. para esto vamos a hacer lo siguiente 1. Agregar una marca de requiere validacion en la tabla de conceptosestandar 2. controlar al importar o seleccionar un concepto para homologar no ponga la cuenta automaticamente 3. en conciliacion con archivo externo deberia poder elegir un item del extracto y cambiarle el conceptofinal y ahi si le debe poner la cuenta. todo esto debe tener el rastro de la historia.»

**Ejecutado (rama `feature/00268`, sin mergear ni pushear):**
- Línea 1: columna `bancos.ConceptosEstandar.RequiereValidacion`, tabla `ConceptosEstandarHistorial` y su trigger; columna de marca en Conceptos Estándar (web y escritorio, ésta con permiso `AgrCuentasContables`).
- Línea 2: `ObtenerCuentasPorConcepto` devuelve vacío para los marcados y las escrituras de `MovimientoStorage` comprueban la marca al escribir; insignia «Validar» y filtro en el Procesador web.
- Línea 3: `CambiarConceptoFinal` en la conciliación externa (web y escritorio), con rechazo de apareados, conciliados, sesión finalizada y archivo blindado; `CuentaFinal` pasa a auditarse en el historial de movimientos.
- Script `docs/sql/Actualizacion_1.2.0.sql` escrito; **la versión 1.2.0 no está subida** (`Directory.Build.props` sigue en 1.1.1): sube al publicar.
- Diseño: `docs/Diseño/00268-conceptos-requieren-validacion/` y spec en `docs/superpowers/specs/`.
- Revisión de Codex: `docs/Revisiones/00268-review-1.md` (8 hallazgos, 7 corregidos y 1 justificado). Sin ronda 2.
- Pruebas: `AgrupadorWeb.Tests` 136/136. `Homologador.Tests` falla en `ProbarVentana` igual que en `main`.

**No probado:** las pantallas de escritorio y web en ejecución, y la migración contra la base productiva.

## TAREA 00269 — 09/12/2026

**Pedido:** «publicala asi la pruebo» (publicar la 00268).

**Ejecutado:** versión **1.2.0** (MENOR: la 00268 cambia el esquema) en `Directory.Build.props`; fila en `docs/Versiones.md`. Paquetes en `output/` (fuera de git): `ConciliadorContable-1.2.0-web.rar` (29 MB) y `ConciliadorContable-1.2.0-escritorio.rar` (69 MB), con `LEEME-1.2.0.txt` y `Actualizacion_1.2.0.sql` adentro. Ensamblados publicados: 1.2.0. Sin `secrets.config` en las carpetas ni en los `.rar`. Tag local `v1.2.0` sobre la rama `feature/00268` (**sin mergear a `main` ni pushear**).

### TAREA 00268 — líneas agregadas el 10/12/2026 (misma rama `feature/00268`)

**Pedido (textual):** «estoy comparando las ventanas de conciliacion externa y veo que no son lo practico en el web como en el winforms. ya que el sistema en winforms te lo separa por tabs y cuando seleccionas te sugiere por importe y lo resalta cosa que en el disponible de la izquierda no veo que quede resaltado lo seleccionado. podes revisarlo bien» y, tras el análisis, «1 al 5, hacelo todo. adicionalmente en el archivo esta viniendo el usuario. podes chequear que cuando se exporte el resultado se exporte tambien el usuario». Se agregan como líneas de la 00268, por indicación del usuario.

**Líneas:** 4 la lista de externos de la web muestra sólo pendientes (tilde para ver los conciliados) · 5 el externo elegido se ve fuerte y se elige con el teclado · 6 con un externo elegido, los candidatos por importe suben al principio, con colores más marcados y su cantidad · 7 pestañas principales «Pendientes / Conciliados» como el escritorio · 8 el lector de CSV detecta la codificación (UTF-8 o Windows-1252; antes rompía eñes y acentos) · 9 la columna opcional «Usuario» del archivo externo se guarda (`bancos.ConciliacionItemsExternos.Usuario`), se ve en las grillas y sale en las dos hojas del Excel (en «Conciliados» después del Detalle: las columnas de la derecha se corren una).

**Notas:** las sesiones ya creadas quedan con Usuario vacío (hay que volver a crearlas con el archivo para tenerlo). El esquema cambió después de armar los paquetes 1.2.0: hay que publicar una versión nueva (1.2.1/1.3.0) para llevarlo. Pruebas: `AgrupadorWeb.Tests` 139/139; `FechasBancarias.Tests` OK; `Homologador.Tests` sigue fallando en `ProbarVentana` como en `main`. No se vio la web en ejecución.

## TAREA 00270 — 10/12/2026

**Pedido:** «Sí, publicá» (publicar las líneas 4 a 9 de la 00268).

**Ejecutado:** versión **1.3.0** (MENOR: columna nueva `ConciliacionItemsExternos.Usuario`) en `Directory.Build.props`; fila en `docs/Versiones.md`; `docs/sql/Actualizacion_1.3.0.sql` (requiere la 1.2.0; el script 1.2.0 quedó como se publicó). Paquetes en `output/` (fuera de git): `ConciliadorContable-1.3.0-web.rar` (29 MB) y `ConciliadorContable-1.3.0-escritorio.rar` (69 MB), con `LEEME-1.3.0.txt` y el script. Ensamblados publicados: 1.3.0. Sin `secrets.config` en las carpetas ni en los `.rar`. Tag local `v1.3.0` sobre `feature/00268` (**sin mergear a `main` ni pushear**). No se probó lo publicado contra una base real.

**Merge (10/12/2026):** `feature/00268` mergeada a `main` (commit `04168a5`), **sin pushear**. La rama no se borró y **la TAREA 00268 sigue abierta**: el usuario puede sumar más líneas después de probar la 1.3.0.

### TAREA 00268 — líneas agregadas el 10/12/2026 (10 a 12, rama `feature/00268`)

**Pedido (textual):** «las grillas cambialas por los controles de syncfusion y que los encabezados queden sticky en el frame que le corresponde. y el archivo seleccionado la ventana. y la barra del menu que sea colapsable»

**Líneas:** 10 las tres grillas de la conciliación externa web (externos pendientes, movimientos Concepto/Resto, conciliados) pasan a `SfGrid` de Syncfusion 34.2.2 con alto fijo, así el encabezado queda fijo dentro de su marco · 11 la franja de la sesión con los archivos y sus botones queda fija arriba al bajar por la página · 12 el menú lateral se contrae a íconos con un botón ☰ en la barra superior y recuerda la elección en el navegador.

**Ejecutado:** paquetes `Syncfusion.Blazor.Grid`/`Themes` 34.2.2 (mapeo `Syncfusion.*` en `NuGet.Config`), registro de licencia desde la clave `SyncfusionLicenseKey`, tema y script en `App.razor`. **La clave NO está en el repo (es público):** va en el `appsettings` del servidor o en la variable de entorno `SyncfusionLicenseKey`; sin ella la web muestra el aviso de versión de prueba de Syncfusion. Selección por teclado y por casillas, candidatos por importe resaltados y columna Usuario se conservan. Verificado en el navegador con datos de prueba (3.018 movimientos): encabezados fijos, franja fija, selección, candidatos y colapso del menú. `AgrupadorWeb.Tests` 139/139. Sin cambios de base: no está publicado (haría falta una versión nueva).

## TAREA 00271 — 10/12/2026

**Pedido:** «publicala asi la pruebo» (publicar las líneas 10 a 12 de la 00268).

**Ejecutado:** versión **1.4.0** (MENOR: funcionalidad nueva; no cambia el esquema) en `Directory.Build.props`; fila en `docs/Versiones.md`; `docs/sql/Actualizacion_1.4.0.sql` (sólo registra la versión). Paquetes `output/ConciliadorContable-1.4.0-{web,escritorio}.rar` y `output/LEEME-1.4.0.txt`. Tag `v1.4.0`. No se pushea ni se mergea; la 00268 sigue abierta.

## TAREA 00275 — 11/12/2026

**Pedido:** «Controlas por favor en la conciliacion de P y R que se exporte el operador cuando se exporta el resultado» (Línea 1).

**Ejecutado:** el Excel de la conciliación PyR (`ConciliacionPyRExcelExporter`, compartido por escritorio y web) omitía el Operador aunque la pantalla lo mostraba. Se agregó la columna «Operador» en la hoja Detalle, después de Proveedor, y una verificación en `PyRWebTests`. 50 pruebas correctas.

## TAREA 00276 — 11/12/2026

**Pedido:** «hace merge y push. y genera el web solamente sin el appsettings».

**Ejecutado:** merge de `feature/00268` a `main` (--no-ff) y push de `main`. Versión **1.4.1** (PARCHE: corrección 00275) en `Directory.Build.props`; fila en `docs/Versiones.md`; `docs/sql/Actualizacion_1.4.1.sql`. Paquete sólo web `output/ConciliadorContable-1.4.1-web.rar`, sin los `appsettings*.json`. Tag `v1.4.1`.

## TAREA 00300 — 17/12/2026

### Lo que se pidió

> Adaptar el parser BANCOS de AsientosEstudio.Core al formato nuevo de «ASIENTOS BANCOS 09-2026.xlsx» (el que preparan los usuarios de Contable).
> 1. Parser del formato nuevo (una hoja por banco, un asiento sin «ASIENTO n», títulos Cuenta | Descripción | Debe | Haber, cierre «Total» + «Diferencia (Haber - Debe)») y detección del tipo sin confundirlo con DEVENGAMIENTOS; se mantiene también el formato viejo.
> 2. Mes leído del título de A1 (09-2026, 09 2026, 09.2026, - 09- 2026), ignorando fechas dd/mm/aaaa (caso MACRO) y con el nombre del archivo como respaldo.
> 3. Asientos extra bajo el total, sin encabezado (BBVA, COMAFI, MACRO): salen como asientos propios numerados a continuación.
> 4. Excluir los bloques «Este asiento no se registra» (transferencias entre bancos) y omitir las líneas con cuenta y sin importe, con alerta informativa.
> 5. Pruebas con ese Excel real.

Decisiones: asientos extra propios; conviven los dos formatos; alerta informativa para las líneas sin importe. Sin cambio de pantallas (no aplica Diseño previo).

### Lo ejecutado

- `Parsers/LectorBancosFormatoNuevo.cs` (nuevo): lee la hoja del formato nuevo. `ParserBancos` elige el lector hoja por hoja según la fila de títulos.
- `Meses.BuscarEnTitulo` (`Texto.cs`): el mes «mm sep aaaa» del título, sin tomar el que es parte de una fecha completa.
- `DetectorTipo`: las hojas del formato nuevo cuentan por su fila «Diferencia» y no por «Total» (que es de DEVENGAMIENTOS).
- `AsientoLeido.LineasSinImporte` y alerta **A17** (informativa) en el `Validador`.
- Pruebas: `ParserBancosFormatoNuevoTests` (6, con planillas armadas) y 3 con el Excel real (15 hojas, 18 asientos registrables, 10 bloques «no se registra», 2 líneas sin importe, TXT 0001–0018 fecha 30/09/2026; Debe y Haber difieren en 0,01).
- Documentación: `docs/asientos-estudio/README.md` (formato nuevo y A17).
- Revisiones de Codex: `docs/Revisiones/00300-review-1.md` (8 hallazgos, todos corregidos) y `00300-review-2.md` (7 hallazgos, corregidos después de la ronda y sin re-revisión: no hay tercera). Pruebas: 220, con el Excel real.
- Versión: **no se publicó**; queda en la rama `feature/00300`, sin mergear.

## TAREA 00301 — 17/12/2026

**Pedido:** «mergeá feature/00300 a main y pusheá, y publica».

**Ejecutado:** merge de `feature/00300` a `main` (--no-ff) y push. Versión **1.5.0** (MENOR: funcionalidad nueva de la 00300) en `Directory.Build.props`; fila en `docs/Versiones.md`; `docs/sql/Actualizacion_1.5.0.sql` (sólo registra la versión). Paquete sólo web `output/ConciliadorContable-1.5.0-web.rar`, sin los `appsettings*.json` (el módulo de asientos es sólo web; no se generó el de escritorio). Tag `v1.5.0`.

## TAREA 00323 — 22/12/2026

### Lo que se pidió

> quiero que cambiemos la tabla del formulario web de los movimientos de los bancos de table a un control syncfusion porque necesito incorporar filtros por columnas

Numeración acordada (pantalla Procesador, filtro tipo Excel):

> 1. Reemplazar la tabla por una grilla Syncfusion, sin perder lo que hace hoy.
> 2. Filtros por columna; los totales de filas, la exportación, «Marcar conciliados» y «Eliminar seleccionados» alcanzan sólo lo filtrado.
> 3. «y agregale que la columna de cuenta final tenga validacion»: se rechaza la cuenta que no está en el catálogo; «se puede dejar vacia».
> 4. «Corregila»: la consulta de movimientos del archivo duplicaba filas si una cuenta tenía más de un centro de costo.
> 5. La misma consulta no fijaba el orden de las filas.

Sin diseño previo: una sola pantalla existente, sin cambio de flujo.

### Lo ejecutado

- **Línea 1:** `Procesador.razor(.cs)` usa `SfGrid` virtualizado; `FilaProcesador.cs` (nuevo) expone los valores como se muestran; `CeldaEditable.razor` (nuevo) guarda cada celda sin mover la grilla ni el foco.
- **Línea 2:** filtro Excel en todas las columnas de datos, que se suma al buscador, «Sólo pendientes» y «Validar»; botón «Quitar filtros de columna»; los ids de las acciones masivas se fijan al abrir la confirmación. `FiltrosSyncfusionLocalizer.cs` (nuevo) traduce el filtro.
- **Línea 3:** `AgrupadorConceptos/Services/CuentaFinalService.cs` (nuevo) valida contra `bancos.CuentasContables` al guardar; sugerencias al escribir. Sólo en la web: el escritorio no valida.
- **Líneas 4 y 5:** `MovimientoStorage.SelectPorArchivo` (web y escritorio) toma un solo nombre por cuenta, con preferencia por la fila sin centro de costo, y ordena por `Id`, que es el orden del extracto. El error venía de la TAREA 00098.
- Pruebas: `ProcesadorTests.cs` (7 nuevas) y una con base en `ConceptosValidacionTests.cs` (147 en total), más prueba en el navegador con 3.000 movimientos en una base descartable.
- Reparto: programó Codex, revisó Claude. `docs/Revisiones/00323-review-1.md` (5 hallazgos, corregidos) y `00323-review-2.md` (1 menor corregido; los 2 problemas anteriores de `SelectPorArchivo` se corrigieron después, en las líneas 4 y 5, sin tercera ronda).
- Versión: publicada en la **1.6.0** (TAREA 00325).

## TAREA 00325 — 22/12/2026

**Pedido:** «Mergeá y publicá» (la 00323).

**Ejecutado:** merge de `feature/00323` a `main` (--no-ff) y push. Versión **1.6.0** (MENOR) en `Directory.Build.props`; fila en `docs/Versiones.md`; `docs/sql/Actualizacion_1.6.0.sql` (sólo registra la versión). Paquete sólo web `output/ConciliadorContable-1.6.0-web.rar`, sin los `appsettings*.json`; no se generó el de escritorio. Tag `v1.6.0`.
