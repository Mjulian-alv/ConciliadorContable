# Asientos para el estudio contable

Herramienta que lee las planillas Excel con asientos armadas por el área contable, las valida y genera el **TXT con separador TAB** que se importa en **Holistor Contable**
(«Archivo Único de Movimientos», una columna Debe y otra Haber), listo para enviar al estudio.

- Pedido y diseño: [`docs/Diseño/00180-asientos-estudio/asientos-estudio.md`](../Diseño/00180-asientos-estudio/asientos-estudio.md) (guía, flujograma y maquetas). **Esa guía manda** si algo de acá o del
  prompt original ([`docs/PROMPT_HERRAMIENTA_ASIENTOS_ESTUDIO.md`](../PROMPT_HERRAMIENTA_ASIENTOS_ESTUDIO.md)) se contradice: registra los cambios de alcance que se decidieron.
- TAREA 00180.

## Cómo se usa

En la web (`Conciliador.Web`), módulo **ASIENTOS PARA EL ESTUDIO** del menú:

1. **Generar asientos → 1 · Cargar y detectar.** Arrastrá o elegí el `.xlsx`. Se rechazan `.xls`, `.csv`, `.xlsm`, libros con macros, con contraseña, dañados, vacíos o más grandes que el máximo
   configurado, diciendo dónde, por qué y cómo arreglarlo. Se detecta el tipo de planilla (BANCOS, DEVENGAMIENTOS o VARIOS) y se puede cambiar a mano. Se eligen los meses a incluir.
2. **2 · Vista previa.** Árbol mes → hoja → asiento con su estado (OK, advertencia, error u omitido), totales y, por asiento, las líneas tal como se escriben en el TXT y su número.
3. **3 · Alertas.** Cada una con hoja, mes, asiento, fila del Excel, causa y qué hacer. Se puede exportar a CSV para que el contador corrija el origen. Solo una alerta **bloqueante** sin resolver impide generar.
4. **4 · Generar.** Resumen, validaciones globales y destino. Avisa si ese Excel ya se generó con los mismos parámetros (A16) y si ya existe un archivo con ese nombre; **nada se pisa sin confirmar**.
   Guarda el TXT en la carpeta de destino, ofrece descargarlo y deja registrada la generación.
5. **Historial de generaciones.** Quién, cuándo, de qué archivo, con qué parámetros y con qué alertas (incluidas las que alguien aceptó).
6. **Configuración.** Carpeta de destino, tamaño máximo del Excel, codificación, formato de fecha, numeración y fila de títulos.

**Permisos** (se otorgan desde el escritorio, en la administración de usuarios): `AsientosGenerar` (generar e historial) y `AsientosConfig` (configuración). Admin tiene los dos.
Sin base de datos configurada (modo demostración) el módulo no está disponible: guarda el historial en la base.

## Formato de salida

Una línea por movimiento, **11 columnas separadas por TAB** (siempre las 11: 10 tabuladores), sin fila de títulos (configurable), fin de línea **CRLF**, codificación **Windows-1252** (configurable a UTF-8).

| # | Columna | Contenido |
|---|---------|-----------|
| 1 | Fecha | Último día del mes del asiento, `dd/mm/aaaa` (configurable a `aaaammdd`) |
| 2 | Número de asiento | Correlativo, 4 dígitos, el mismo para todas las líneas del asiento. No se reinicia entre meses ni hojas (configurable a «reinicia por fecha») |
| 3 | Número de cuenta | El código tal cual del Excel, con puntos. Vacío si la línea no tiene cuenta (alerta A1) |
| 4 y 5 | Debe y Haber | Coma decimal, 2 decimales, sin separador de miles; `0,00` si no tiene importe |
| 6 | Concepto | Según el tipo de planilla (ver abajo) |
| 7 a 11 | Leyenda, Tipo, Centro de Costo, Fecha alternat., Unidad | Vacías |

Los importes son `decimal` (nunca `double`) y cada línea se redondea **half-up** a 2 decimales. **No se arreglan centavos**: si un asiento queda descuadrado por 0,01 se informa y sale tal cual.
Orden de salida: por mes, luego por hoja (en el orden del Excel), luego por orden de aparición. Los asientos informativos, vacíos o fuera del rango elegido no se numeran: la numeración no tiene huecos.

## Tipos de planilla

| Tipo | Estructura | Concepto del TXT |
|---|---|---|
| **BANCOS** | Una hoja por banco. Marcador `MES mm/aaaa`, encabezado `ASIENTO n`, cierre `SUMATORIA DEL ASIENTO`. Los `INFORMATIVO — NO SE REGISTRA` se excluyen | `MM-AAAA-NOMBRE DE LA HOJA` |
| **BANCOS** (formato nuevo, TAREA 00300) | Una hoja por banco con **un solo asiento** sin `ASIENTO n`: título en A1 con el mes (`NBSF 09-2026`, `BNA CC 09 2026`, `MACRO FACE 09.2026`; una fecha `dd/mm/aaaa` no cuenta y, si el título no trae mes, se usa el del nombre del archivo), títulos `Cuenta / Descripción / Debe / Haber`, cierre `Total` + `Diferencia (Haber - Debe)`. Debajo del total, cada bloque de líneas sin encabezado es **un asiento más** (numerados a continuación). Desde `Las transferencias hacia otros bancos…` / `Este asiento no se registra` hasta el final de la hoja no se registra (A10). Una línea con cuenta y sin Debe ni Haber se omite (A17). Conviven los dos formatos: se reconoce cuál es hoja por hoja | `MM-AAAA-NOMBRE DE LA HOJA` |
| **DEVENGAMIENTOS** | Una hoja por mes (`MM-AAAA`). Cada asiento con una línea de texto de encabezado y cierre `TOTAL` | El texto del encabezado |
| **VARIOS** | Hojas por circuito, varios meses por hoja (`05-2026` o `MAYO 2026`). Notas debajo de un asiento y columnas F a N se ignoran; se excluye el bloque del ejercicio anterior | El texto del encabezado, sin el prefijo `ASIENTO n — ` |

Las planillas **no tienen estructura rígida**: todo se reconoce por texto (sin tildes ni mayúsculas) y por contexto, nunca por número de fila. Los importes con fórmula se leen del **valor calculado guardado**, no se recalculan.

## Alertas

Severidades: **Bloqueante** (impide generar hasta corregir el Excel o, si admite aceptación, hasta que alguien la acepte: queda registrado quién), **Advertencia** (se informa, no bloquea) e **Informativa**.

| Cód. | Alerta | Severidad | Qué pasa |
|---|---|---|---|
| A1 | Línea sin código de cuenta | Advertencia | El TXT sale con la cuenta vacía en esa línea. No hay mapeo de nombres ni plan de cuentas |
| A2 | Código con formato inválido | Advertencia / Bloqueante | `4,01,05,050` se normaliza a `4.01.05.050` y se avisa. Si después no tiene forma de código (dígitos con puntos), bloquea (aceptable) |
| A3 | Fila de totales suelta | Advertencia | Fila sin código ni nombre con importes: se ignora |
| A4 | Línea con Debe y Haber a la vez | Bloqueante | Aceptable |
| A5 | Descuadre por redondeo | Advertencia | La suma sin redondear cuadra y al redondear queda 0,01. **No se ajusta** |
| A6 | Asiento descuadrado en el origen | Advertencia / Bloqueante | 0,01: se informa y no se toca. Mayor a 0,01: bloquea (aceptable) |
| A7 | Asiento informativo excluido | Informativa | No se valida su balance |
| A8 | Asiento vacío o en cero omitido | Informativa | No consume número |
| A9 | Mes fuera de rango | Informativa | El rango sale del nombre del archivo (`… 05-2026 a 08-2026.xlsx`); el usuario decide si lo incluye |
| A10 | Bloque «no se registra» / del ejercicio anterior | Informativa | Se excluye y se lista |
| A11 | Importe sin valor calculado | Bloqueante, **no aceptable** | Fórmula sin valor guardado, vínculo externo o error de Excel. Aceptarla sería leer la celda como cero en silencio |
| A12 | Más de 2 decimales en el origen | Informativa | Se redondeó half-up; informa cuántas líneas |
| A13 | Importe negativo | Advertencia | No se invierte el lado |
| A14 | Cuenta inexistente en el plan | — | **Fuera de alcance**: no se valida contra ningún plan de cuentas |
| A15 | Código repetido con nombres distintos | Informativa | Es normal; solo se muestra en el detalle |
| A16 | Archivo ya generado | Aviso en el resumen | Mismo Excel (hash) y mismos parámetros: pide confirmar antes de duplicar |
| A17 | Línea sin importe omitida | Informativa | Formato nuevo de BANCOS: la línea tiene cuenta y Debe y Haber vacíos (p. ej. «IMP A LOS DEB Y CRED NO COMP» sin importe). No sale en el TXT. Un `0` explícito sí es una línea |
| M1 | Asiento sin mes | Bloqueante, **no aceptable** | Sin mes no hay fecha para el TXT |

Validaciones globales antes de entregar el archivo: total Debe y Haber explicados por sus alertas, 11 columnas por línea, fechas válidas (último día real del mes, con febrero bisiesto) y numeración correlativa.
Si alguna falla no se entregan bytes.

## Arquitectura

```
AsientosEstudio.Core/            sin pantalla; lo usa Conciliador.Web (un anfitrión de escritorio se podría sumar sin tocarlo)
  Lectura/    LectorLibro (ClosedXML, valor calculado guardado, SHA-256) · Crudo (grilla de celdas) · ArchivoSubido (validación antes de abrir)
  Parsers/    IAsientoParser · ParserBancos · ParserDevengamientos · ParserVarios · DetectorTipo · Filas (reconocedores comunes)
  Validacion/ Validador (alertas) · Centavo (redondeo y descuadres) · Alertas (modelo) · Seleccion (meses y rango habitual)
  Salida/     PlanDeSalida (orden y numeración) · GeneradorTxt · GuardadorTxt (atómico, no pisa) · ExportadorAlertas (CSV)
  Sesion/     SesionAsientos (el circuito completo sin pantalla) · VistaPrevia (árbol)
  Configuracion/ ConfiguracionAsientos · Historial/ (modelos) · Data/ (schema asientos, configuración e historial)
Conciliador.Web/Components/Pages/Asientos/   Generar (asistente de 4 pasos) · Historial · Configuracion
Conciliador.Web/Services/AsientosCircuito.cs estado por usuario del asistente
Tools/AsientosEstudio.Tests/                 pruebas
```

**Base de datos** (base común `alvesu`, schema `asientos`, se crea sola al abrir el módulo, idempotente): `Configuracion`, `Generaciones` (una fila por TXT) y `GeneracionAlertas`.
El TXT no se guarda en la base: queda como archivo en la carpeta de destino, con su hash registrado.

## Cómo agregar un tipo de planilla

1. Una clase nueva en `AsientosEstudio.Core/Parsers/` que implemente `IAsientoParser` (devuelve las hojas con sus asientos, con el estado de cada uno y la fila de origen de cada línea; **no** valida ni descarta).
   Los reconocedores de `Filas.cs` y `BorradorAsiento` sirven para no repetir lógica.
2. Sumar el valor a `TipoPlanilla` (`Modelo.cs`), registrarlo en `Parsers.Para` y darle su firma a `DetectorTipo` (la fila de cierre que lo distingue de los otros).
3. Sumarlo a la lista de tipos de `PasoCarga.razor`.
4. Pruebas propias, con planillas armadas en el test (ver `ParserVariosTests.cs`) y, si hay muestras reales, en `MuestrasTests.cs`. Sumar un tipo no toca a los demás.

## Pruebas

```bash
dotnet run --project Tools/AsientosEstudio.Tests
```

Son ejecutables (sin framework de pruebas), el mismo arnés que `AgrupadorWeb.Tests`. Variables de entorno opcionales:

| Variable | Para qué | Si falta |
|---|---|---|
| `ASIENTOS_MUESTRAS` | Carpeta con los tres Excel reales y los TXT ya generados a mano (criterios de aceptación de §7 y comparación contra lo que el estudio recibió) | Esas pruebas se saltan avisando: **los Excel son datos contables reales y no se versionan** |
| `ASIENTOS_TEST_SQL` | Cadena de conexión a un SQL Server de pruebas (crea y borra una base `AsientosTest_…`) | Usa `(localdb)\MSSQLLocalDB`; si no hay, las pruebas con base se saltan avisando |
| `ASIENTOS_CULTURA` | Cultura de la prueba (por defecto `es-AR`) | — Correr también con `en-US`: nada debe depender de la cultura de la máquina |

Con los Excel reales, el TXT de DEVENGAMIENTOS sale **idéntico byte por byte** al que ya recibió el estudio; el de BANCOS y el de VARIOS difieren solo en las 4 líneas donde el proceso manual había ajustado un centavo
(líneas 592, 633 y 841 de BANCOS y 289 de VARIOS), consecuencia directa de no arreglar centavos.

## Seguridad y auditoría

- El archivo se valida antes de abrirlo (extensión, tamaño declarado, macros, contraseña, «zip bomb») y nunca se ejecuta nada de él. El tope descomprimido es de 150 MB, medido sobre los bytes que
  realmente salen y no sobre lo que declara el ZIP, y sólo se abren 2 libros a la vez en todo el servidor.
- **Publicar y auditar son una sola operación** (revisión 1 de Codex): bajo un candado de SQL por Excel + parámetros se vuelve a comprobar A16, se registra la generación, se escribe el TXT y se confirma.
  Si algo falla no queda ni historial ni archivo; nunca hay un TXT publicado sin su registro. «Pisar» sólo vale para la versión del archivo que el usuario vio al avisarle el conflicto.
- **Límites conocidos:** no hay tope de complejidad (cantidad de celdas) del libro ni medición real de memoria: un libro dentro de los 150 MB descomprimidos todavía se materializa entero en el servidor.
  La exclusión de «pisar» es dentro del proceso; otro proceso o el Explorador pueden escribir en la carpeta entre la comprobación y el reemplazo (se acota a milisegundos, no se elimina).
  Si se pisó un archivo y el `COMMIT` falla justo después, el archivo anterior no se puede devolver.
  Si el `COMMIT` da error se consulta desde otra conexión si quedó registrado: si quedó, es un éxito; si no, se borra el archivo nuevo (sólo si sigue teniendo los mismos bytes); si no se puede saber, el archivo se conserva y
  se avisa su ruta (conciliación manual: no hay «operación pendiente» persistida). El cupo de carga se mantiene mientras sube el archivo, así que dos subidas lentas demoran a las demás hasta 30 s.
- Cada acción de la web vuelve a comprobar la sesión y el permiso, también en circuitos ya abiertos.
- El nombre del archivo de salida no puede salirse de la carpeta de destino; la escritura es atómica; no se pisa nada sin confirmar.
- El listado de alertas a CSV neutraliza los textos que empiezan con `=`, `+`, `-` o `@` (inyección de fórmulas en el Excel del contador).
- Quedan registrados el hash del Excel y del TXT, los parámetros, el usuario, la fecha y las alertas, con quién aceptó las bloqueantes.
