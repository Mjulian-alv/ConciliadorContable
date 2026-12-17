// Fecha: 17/12/2026 - TAREA: 00300 - Linea: 1 - Lector de BANCOS en el formato nuevo (el que arma Contable): una hoja por banco, un solo asiento sin «ASIENTO n»,
// títulos «Cuenta | Descripción | Debe | Haber», cierre «Total» + «Diferencia (Haber - Debe)». ParserBancos decide por hoja cuál de los dos formatos lee.
// Fecha: 17/12/2026 - TAREA: 00300 - Linea: 2 - El mes sale del título de A1 («NBSF 09-2026»), con el nombre del archivo de respaldo.
// Fecha: 17/12/2026 - TAREA: 00300 - Linea: 3 - Debajo del total puede haber asientos adicionales, sin encabezado ni total propio (BBVA, COMAFI, MACRO): cada uno es un asiento.
// Fecha: 17/12/2026 - TAREA: 00300 - Linea: 4 - Desde «Las transferencias hacia otros bancos…» / «Este asiento no se registra» hasta el fin de la hoja no se registra (A10).
// Una línea con código y sin importe en ninguna de las dos columnas no es un movimiento: se omite y se avisa (A17).
// Columnas: A = cuenta, B = descripción, C = Debe, D = Haber. Las columnas F en adelante (cálculos auxiliares, p. ej. la cuota del préstamo en BNA CC) no se miran.
using System.Text.RegularExpressions;

namespace AsientosEstudio.Core;

internal static class LectorBancosFormatoNuevo
{
    /// <summary>La fila de títulos del formato nuevo: «Cuenta | Descripción | Debe | Haber». El formato viejo dice «Código | Cuenta / concepto».</summary>
    public static bool EsTitulos(HojaCruda h, int fila)
    {
        var a = Texto.Normalizar(h.Texto(fila, 1));
        var b = Texto.Normalizar(h.Texto(fila, 2));
        return a == "CUENTA" && b.StartsWith("DESCRIPCION", StringComparison.Ordinal)
            && Texto.Normalizar(h.Texto(fila, 3)) == "DEBE" && Texto.Normalizar(h.Texto(fila, 4)) == "HABER";
    }

    // Fecha: 17/12/2026 - TAREA: 00300 - Linea: 1 - Revisión 1 de Codex, hallazgo 4: la fila de títulos sola no alcanza para decir que la hoja es del formato nuevo (una tabla auxiliar con esos
    // títulos al pie de una hoja del formato viejo la haría perder sus «ASIENTO n»). Tiene que traer también el cierre «Diferencia (Haber - Debe)» y no el «SUMATORIA DEL ASIENTO» del viejo.
    public static int FilaTitulos(HojaCruda h)
    {
        // Fecha: 17/12/2026 - TAREA: 00300 - Linea: 1 - Revisión 2 de Codex, hallazgos 1 y 5: alcanza con «Diferencia» o con un «Total» (si falta la fila «Diferencia» la hoja sigue siendo del formato nuevo y no se pierde en silencio
        // por el lector viejo), pero una hoja con «ASIENTO n» o «SUMATORIA DEL ASIENTO» es del formato viejo aunque tenga más abajo una tabla auxiliar con los títulos nuevos.
        var titulos = 0; var cierre = false;
        for (var f = 1; f <= h.UltimaFila; f++)
        {
            if (titulos == 0 && EsTitulos(h, f)) titulos = f;
            if (titulos != 0 && f > titulos && (EsDiferencia(h, f) || EsTotal(h, f))) cierre = true;
            if (Texto.Normalizar(h.Texto(f, 2)) == "SUMATORIA DEL ASIENTO" || System.Text.RegularExpressions.Regex.IsMatch(Texto.Normalizar(h.Texto(f, 1)), @"^ASIENTO\s+[0-9]+\b")) return 0;
        }
        return cierre ? titulos : 0;
    }

    /// <summary>Total del asiento: «Total» en la descripción y sin código de cuenta.</summary>
    private static bool EsTotal(HojaCruda h, int fila) =>
        Texto.Normalizar(h.Texto(fila, 2)) == "TOTAL" && !Texto.PareceCodigo(h.Texto(fila, 1));

    // Fecha: 17/12/2026 - TAREA: 00300 - Linea: 1 - Revisión 1 de Codex, hallazgo 1: «Diferencia (Haber - Debe)» es una fila sin cuenta. Una línea con cuenta cuya descripción empieza con «Diferencia»
    // («Diferencia de cambio») es un movimiento y no se puede descartar como cierre.
    internal static bool EsDiferencia(HojaCruda h, int fila) =>
        Texto.Normalizar(h.Texto(fila, 2)).StartsWith("DIFERENCIA", StringComparison.Ordinal) && !Texto.PareceCodigo(h.Texto(fila, 1));

    // Fecha: 17/12/2026 - TAREA: 00300 - Linea: 4 - Revisión 1 de Codex, hallazgo 2: el rótulo tiene que ser el de verdad («Las transferencias hacia otros bancos…» o «Este asiento no se registra» exacto),
    // no cualquier nota que lo contenga, y solo vale después del total (o si la hoja no tiene total): una nota antes del total no puede dejar afuera los movimientos que siguen.
    private static bool EsInicioNoSeRegistra(HojaCruda h, int fila)
    {
        var a = Texto.Normalizar(h.Texto(fila, 1));
        return a.StartsWith("LAS TRANSFERENCIAS HACIA OTROS BANCOS", StringComparison.Ordinal) || a == "ESTE ASIENTO NO SE REGISTRA";
    }

    // Fecha: 17/12/2026 - TAREA: 00300 - Linea: 3 - Revisión 1 de Codex, hallazgo 3: el cierre del asiento principal es el «Total» que tiene a continuación la fila «Diferencia»; un subtotal rotulado «Total»
    // no lo parte. Si la hoja no trae ninguna «Diferencia», vale cualquier «Total».
    private static bool EsCierre(HojaCruda h, int fila, bool hayDiferencia)
    {
        if (!EsTotal(h, fila)) return false;
        if (!hayDiferencia) return true;
        var sig = Filas.SiguienteConContenido(h, fila);
        return sig != 0 && EsDiferencia(h, sig);
    }

    // Un asiento adicional cuadra cuando su Debe y su Haber suman lo mismo: solo entonces una fila en blanco o una nota lo separa del siguiente.
    // Fecha: 17/12/2026 - TAREA: 00300 - Linea: 3 - Revisión 2 de Codex, hallazgo 2: la separación ya no depende de que el adicional cuadre (dos adicionales descuadrados que se compensan salían como uno solo y no avisaban):
    // se separa cuando el abierto ya tiene Debe y Haber. Una fila en blanco entre el Debe y el Haber de un mismo adicional (solo Debe hasta ahí) no lo parte.
    private static bool TieneAmbosLados(BorradorAsiento a) => a.Lineas.Any(l => l.Debe != 0m) && a.Lineas.Any(l => l.Haber != 0m);

    public static HojaLeida Leer(HojaCruda h, string nombreLibro, int filaTitulos)
    {
        var titulo = TituloDeLaHoja(h, filaTitulos);
        var mes = Meses.BuscarEnTitulo(titulo) ?? Meses.BuscarEnTitulo(nombreLibro);
        var concepto = mes is { } m ? m.TextoGuion + "-" + h.Nombre : "";

        var asientos = new List<AsientoLeido>();
        BorradorAsiento? actual = null;
        var hayDiferencia = Enumerable.Range(filaTitulos + 1, Math.Max(0, h.UltimaFila - filaTitulos)).Any(f => EsDiferencia(h, f));
        // Fecha: 17/12/2026 - TAREA: 00300 - Linea: 4 - Revisión 2 de Codex, hallazgo 4: «hay total» es cualquier fila «Total», no solo la que tiene «Diferencia» pegada (una nota entre las dos no debe habilitar el rótulo antes del total).
        var hayTotal = Enumerable.Range(filaTitulos + 1, Math.Max(0, h.UltimaFila - filaTitulos)).Any(f => EsTotal(h, f));
        var enTotal = false;       // ya pasó el total del asiento principal: lo que sigue son asientos adicionales
        var noSeRegistra = false;  // ya empezó el bloque de transferencias: va hasta el final de la hoja
        var numero = 0;

        void Abrir(int fila, bool informativo)
        {
            numero++;
            var tituloAsiento = numero == 1 ? titulo : $"Asiento adicional de la hoja {h.Nombre} (fila {fila})";
            actual = new BorradorAsiento(numero.ToString(), tituloAsiento, concepto, numero == 1 && !informativo ? filaTitulos : fila, mes,
                informativo, EstadoAsiento.NoSeRegistra);
        }

        void Cerrar()
        {
            if (actual is not null) asientos.Add(actual.Construir(h.Nombre));
            actual = null;
        }

        for (var fila = filaTitulos + 1; fila <= h.UltimaFila; fila++)
        {
            var a = h.Texto(fila, 1);
            var b = h.Texto(fila, 2);
            var tieneImporte = h.TieneImporte(fila, 3) || h.TieneImporte(fila, 4);

            if (!noSeRegistra && (enTotal || !hayTotal) && EsInicioNoSeRegistra(h, fila))
            {
                Cerrar();
                noSeRegistra = true;
                continue; // la nota en sí es texto en A: no es una línea
            }

            if (noSeRegistra)
            {
                // Las líneas del bloque no tienen cuenta (solo el nombre del banco y el importe); se guardan para listarlas.
                if (b.Length == 0 && !tieneImporte) continue;
                if (actual is null) { Abrir(fila, informativo: true); }
                actual!.Lineas.Add(Filas.Linea(h, fila, a, b));
                continue;
            }

            if (!enTotal && EsCierre(h, fila, hayDiferencia))
            {
                Cerrar();
                enTotal = true;
                continue;
            }

            // Fecha: 17/12/2026 - TAREA: 00300 - Linea: 3 - Revisión 2 de Codex, hallazgo 6: un subtotal rotulado «Total» que no es el cierre no es un movimiento: se ignora y no descuadra el asiento.
            if (EsTotal(h, fila)) continue;
            if (EsDiferencia(h, fila)) continue; // la diferencia lleva un importe en D: no es un movimiento

            if (a.Length == 0 && b.Length == 0 && !tieneImporte)
            {
                // Una fila en blanco separa un asiento adicional del siguiente, pero solo si el que está abierto ya cuadra (una fila vacía entre su Debe y su Haber no lo parte).
                if (enTotal && actual is not null && TieneAmbosLados(actual)) Cerrar();
                continue;
            }

            // Una nota suelta (p. ej. «Por actualización valor cuota» debajo de un asiento adicional): texto sin código ni importes. Si el adicional ya cuadra, la nota también lo separa del siguiente.
            if (!tieneImporte && !Texto.PareceCodigo(a))
            {
                if (enTotal && actual is not null && TieneAmbosLados(actual)) Cerrar();
                continue;
            }

            if (actual is null) Abrir(fila, informativo: false);

            // Con código y sin nada en Debe ni Haber no es un movimiento: se omite y se avisa (A17).
            if (!tieneImporte)
            {
                actual!.SinImporte.Add(Filas.Linea(h, fila, a, b));
                continue;
            }

            actual!.Lineas.Add(Filas.Linea(h, fila, a, b));
        }

        Cerrar();
        return new HojaLeida { Nombre = h.Nombre, Orden = h.Orden, Asientos = asientos };
    }

    // El título de la hoja: el texto de la primera fila con algo en la columna A antes de los títulos.
    private static string TituloDeLaHoja(HojaCruda h, int filaTitulos)
    {
        for (var f = 1; f < filaTitulos; f++)
            if (h.Texto(f, 1).Length > 0) return h.Texto(f, 1);
        return "";
    }
}
