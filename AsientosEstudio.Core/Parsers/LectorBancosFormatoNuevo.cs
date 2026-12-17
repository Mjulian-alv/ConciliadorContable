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

    public static int FilaTitulos(HojaCruda h)
    {
        for (var f = 1; f <= h.UltimaFila; f++)
            if (EsTitulos(h, f)) return f;
        return 0;
    }

    /// <summary>Total del asiento: «Total» en la descripción y sin código de cuenta.</summary>
    private static bool EsTotal(HojaCruda h, int fila) =>
        Texto.Normalizar(h.Texto(fila, 2)) == "TOTAL" && !Texto.PareceCodigo(h.Texto(fila, 1));

    private static bool EsDiferencia(HojaCruda h, int fila) => Texto.Normalizar(h.Texto(fila, 2)).StartsWith("DIFERENCIA", StringComparison.Ordinal);

    /// <summary>Arranque del bloque que no se registra: la nota de las transferencias o el rótulo «Este asiento no se registra», en la columna A.</summary>
    private static bool EsInicioNoSeRegistra(HojaCruda h, int fila)
    {
        var a = Texto.Normalizar(h.Texto(fila, 1));
        return a.StartsWith("LAS TRANSFERENCIAS", StringComparison.Ordinal) || a.Contains("NO SE REGISTRA", StringComparison.Ordinal);
    }

    public static HojaLeida Leer(HojaCruda h, string nombreLibro, int filaTitulos)
    {
        var titulo = TituloDeLaHoja(h, filaTitulos);
        var mes = Meses.BuscarEnTitulo(titulo) ?? Meses.BuscarEnTitulo(nombreLibro);
        var concepto = mes is { } m ? m.TextoGuion + "-" + h.Nombre : "";

        var asientos = new List<AsientoLeido>();
        BorradorAsiento? actual = null;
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

            if (!noSeRegistra && EsInicioNoSeRegistra(h, fila))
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

            if (EsTotal(h, fila))
            {
                Cerrar();
                enTotal = true;
                continue;
            }

            if (EsDiferencia(h, fila)) continue; // la diferencia lleva un importe en D: no es un movimiento

            if (a.Length == 0 && b.Length == 0 && !tieneImporte)
            {
                // Una fila en blanco cierra un asiento adicional; en el principal (antes del total) no corta nada.
                if (enTotal) Cerrar();
                continue;
            }

            // Una nota suelta (p. ej. «Por actualización valor cuota» debajo de un asiento adicional): texto sin código ni importes.
            if (!tieneImporte && !Texto.PareceCodigo(a)) continue;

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
