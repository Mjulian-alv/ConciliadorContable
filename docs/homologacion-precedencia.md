# Precedencia entre reglas de homologación — caso conocido, sin arreglar

> **Fecha: 08/12/2026 - TAREA: 00267 - Linea: 1**
> Decisión tomada: **se deja como está**. No se arregla hasta que el caso se dé de verdad.
> Este documento existe para que, cuando pase, nadie tenga que volver a investigarlo.

## Qué pasa hoy

Cuando el perfil es de texto libre (`PerfilesBanco.EsCodigo = 0`), el movimiento se homologa
buscando cuál de las claves del perfil aparece en `ConceptoOriginal`. Si **más de una** clave
aparece, gana **la primera del diccionario**, y el diccionario viene ordenado así
(`HomologacionStorage.ObtenerDiccionario`):

```sql
ORDER BY h.ValorOriginal DESC
```

Es decir: **gana la que va primero en orden alfabético descendente**. No gana la más
específica, ni la más larga, ni la más antigua. Gana la que empieza con la letra más alta.

## De dónde viene

Commit `14c8ce0` del 28/08/2026 (TAREA 00003), que lo explica así:

> El diccionario pasa a ordenarse por ValorOriginal DESC en vez de por nombre de concepto. Con
> match por substring gana la primera clave del diccionario, asi que ese orden es la directiva
> de precedencia: ordenar por el valor deja juntas y en orden estable las claves que compiten
> entre si, mientras que ordenar por el nombre del concepto las mezclaba.

La intención era la correcta —que gane la más específica— y el orden elegido la cumple
**siempre que las dos claves compartan prefijo**: «Com. Gestion Transf.fdos Entre Bcos» ordena
después que «Com. Gestion» en ascendente, o sea antes en descendente, así que la larga gana.
Lo que no cubre es el caso en que la clave específica **no empieza** con la general.

## El caso exacto que lo rompe

Perfil **GALICIA** (Id 6), dos reglas reales en producción:

| Id | ValorOriginal | Concepto |
|---|---|---|
| 356 | `Iva` | IVA 21 |
| 357 | `Percep. Iva` | IVA PERCEPCION |

Un movimiento con `ConceptoOriginal = 'Percep. Iva'` matchea **las dos** («Iva» aparece adentro
de «Percep. Iva», empezando donde empieza una palabra, así que el límite de palabra de la
TAREA 00265 no lo frena). Gana «Percep. Iva» **sólo porque la `P` (80) va antes que la `I` (73)
en descendente**. Resultado correcto, por el motivo equivocado.

Se rompe cuando alguien carga una regla específica cuya primera letra ordena **antes** que la de
la general. Con las reglas de GALICIA de hoy bastaría con dar de alta `Alic. Iva` → IVA
PERCEPCION: perdería contra `Iva` y la percepción quedaría como IVA 21.

## Ya está pasando — perfil MACRO

**No es hipotético.** La consulta de detección de más abajo, corrida contra `alvesu` el
08/12/2026, devuelve un par real en el perfil **MACRO** (Id 4):

| Clave | Concepto | Quién gana |
|---|---|---|
| `CIRC.CERRADO` | CLIENTES | **gana** (`CI` ordena después que `CC`) |
| `CCERR ANTONIAZZI  30554188989 CIRC.CERRADO` | TRANSF ANTONIAZZI | pierde, siendo la específica |

Movimientos cuyo `ConceptoOriginal` es exactamente
`CCERR ANTONIAZZI  30554188989 CIRC.CERRADO`:

| Perfil | ConceptoEstandar | ConceptoFinal | Movimientos |
|---|---|---|---|
| 4 — MACRO | **CLIENTES** ❌ | TRANSF ANTONIAZZI (corregido a mano) | 3 |
| 14 — MACRO FACE 640 | TRANSF ANTONIAZZI ✔ | TRANSF ANTONIAZZI | 4 |

El perfil 14 acierta porque su regla (`CCERR ANTONIAZZI  30554188989`, sin el sufijo) no compite
con ninguna `CIRC.CERRADO`. En el perfil 4 el estándar quedó mal y **alguien ya lo venía
corrigiendo a mano en el ConceptoFinal**, movimiento por movimiento, sin que nadie supiera por
qué el estándar salía mal. Son los movimientos 160832 (archivo 136), 121449 y 121406
(archivo 91).

El síntoma es el mismo que el de la TAREA 00265: **el concepto estándar equivocado**, y si se
resolvió en la importación, además **sin ninguna fila en el historial que lo explique**, porque
eso entra por `INSERT` y el trigger `TR_MovimientosArchivo_Historial` es `AFTER UPDATE`.

## Cómo detectarlo

Esta consulta lista los pares de claves del mismo perfil donde una contiene a la otra y la
específica **pierde** con el orden actual. Al 08/12/2026 devuelve **un par**, el de MACRO de
arriba. Conviene correrla después de cargar reglas nuevas.

```sql
SELECT p.NombreBanco,
       general.ValorOriginal  AS ClaveGeneral,
       especifica.ValorOriginal AS ClaveEspecifica,
       cg.Nombre AS ConceptoQueGana,
       ce.Nombre AS ConceptoQuePierde
FROM bancos.HomologacionConceptos general
JOIN bancos.HomologacionConceptos especifica
     ON especifica.IdPerfilBanco = general.IdPerfilBanco
    AND especifica.Id <> general.Id
    AND especifica.ValorOriginal LIKE '%' + general.ValorOriginal + '%'
JOIN bancos.PerfilesBanco p ON p.Id = general.IdPerfilBanco AND p.EsCodigo = 0
JOIN bancos.ConceptosEstandar cg ON cg.Id = general.IdConceptoEstandar
JOIN bancos.ConceptosEstandar ce ON ce.Id = especifica.IdConceptoEstandar
WHERE general.ValorOriginal > especifica.ValorOriginal   -- la general gana el DESC
  AND cg.Id <> ce.Id                                      -- si van al mismo concepto, da igual
ORDER BY p.NombreBanco, general.ValorOriginal;
```

## Solución propuesta

**Ordenar por longitud y recién después alfabéticamente**, en
`AgrupadorConceptos/Data/HomologacionStorage.cs`, método `ObtenerDiccionario`:

```sql
ORDER BY LEN(h.ValorOriginal) DESC, h.ValorOriginal DESC
```

La clave más larga es la más específica, y entre dos de la misma longitud el alfabeto sigue
decidiendo, así que el orden sigue siendo estable. Es un cambio de una línea.

Hay que tocar **dos lugares, no uno**: `ObtenerListado` repite el mismo `ORDER BY` a propósito,
para que la grilla de gestión se lea en el mismo orden de precedencia con el que resuelve el
matcher. Si se cambia uno y no el otro, la pantalla miente.

### Antes de hacerlo

1. **Medir el impacto sobre la base**, igual que se hizo con el límite de palabra en la 00265:
   listar qué movimientos existentes cambiarían de concepto con el orden nuevo. No es un
   refactor: cambia el resultado de reglas que hoy funcionan.
2. Decidir qué hacer con los que cambian. Re-homologar sólo toca los pendientes, así que los ya
   resueltos **no se corrigen solos**: o se los devuelve a pendiente, o se arma un script como
   el de la 00265.
3. Agregar la prueba del par «Iva» / «Alic. Iva» en
   `Tools/AgrupadorWeb.Tests/HomologacionMatcherTests.cs`, que hoy tiene el par que gana de
   casualidad.

## Por qué no se hizo ahora

Decisión explícita del 08/12/2026: no complejizar el proceso en esta tanda. No estaba en el
pedido original y cambia el resultado de reglas que hoy funcionan bien, así que necesita su
propia tarea, con la medición de impacto y la decisión sobre los movimientos ya resueltos.

**Pero el caso de MACRO está vivo**, con 3 movimientos de estándar equivocado que alguien viene
tapando a mano en el ConceptoFinal. No es «esperar a que pase»: ya pasó, y hay un arreglo
manual repetido sosteniéndolo. Eso es lo primero a revisar cuando se retome.

## Lo que **no** es la solución

Reemplazar el match por un algoritmo de similitud (Levenshtein, trigramas) en el motor. Esto es
contabilidad: un movimiento mal homologado es un asiento que alguien firma, y «sacó 0.82» no es
una explicación auditable; además el umbral que hoy anda se rompe cuando el banco cambia una
palabra. Donde la similitud sí rinde es en **la pantalla**, sugiriendo conceptos parecidos para
los movimientos que quedaron pendientes y dejando que la persona confirme — y que esa
confirmación cree la regla exacta. Similitud para proponer, igualdad para decidir.
