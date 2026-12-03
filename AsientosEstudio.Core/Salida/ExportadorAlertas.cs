// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 5 - Listado de alertas a CSV (§6): es lo que se le pasa al contador para que corrija el Excel. Punto y coma como separador y UTF-8 con BOM,
// que es lo que Excel en español abre bien con doble clic. Los textos que vienen del Excel de origen (cuentas, conceptos) se neutralizan contra la «inyección de fórmulas»:
// una celda que empiece con = + - @ se abriría como fórmula en el Excel del contador.
using System.Text;

namespace AsientosEstudio.Core;

public static class ExportadorAlertas
{
    private static readonly string[] Columnas =
        { "Severidad", "Código", "Alerta", "Hoja", "Mes", "Asiento", "Fila del Excel", "Cuenta", "Detalle", "Causa", "Qué hacer", "Estado", "Resuelta por" };

    public static byte[] ACsv(IEnumerable<Alerta> alertas)
    {
        var sb = new StringBuilder();
        sb.Append(string.Join(';', Columnas)).Append("\r\n");
        foreach (var a in alertas)
            sb.Append(string.Join(';', new[]
            {
                Campo(a.Severidad.ToString()), Campo(a.Codigo), Campo(a.Titulo), Campo(a.Hoja), Campo(a.Mes?.Texto), Campo(a.AsientoTexto), Campo(a.Fila?.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                Campo(a.Cuenta), Campo(a.Detalle), Campo(a.Causa), Campo(a.Accion), Campo(EstadoTexto(a)), Campo(a.ResueltaPor),
            })).Append("\r\n");
        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 7 - El historial exporta las alertas tal como quedaron guardadas, no las de una validación en curso.
    private static readonly string[] ColumnasRegistradas =
        { "Severidad", "Código", "Mensaje", "Hoja", "Mes", "Asiento", "Fila del Excel", "Cuenta", "Detalle", "Estado", "Resuelta por", "Resuelta en" };

    public static byte[] ACsv(IEnumerable<AlertaRegistrada> alertas)
    {
        var sb = new StringBuilder();
        sb.Append(string.Join(';', ColumnasRegistradas)).Append("\r\n");
        foreach (var a in alertas)
            sb.Append(string.Join(';', new[]
            {
                Campo(a.Severidad), Campo(a.Codigo), Campo(a.Mensaje), Campo(a.Hoja), Campo(a.Mes), Campo(a.Asiento), Campo(a.Fila?.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                Campo(a.Cuenta), Campo(a.Detalle), Campo(EstadoRegistrada(a)), Campo(a.ResueltaPor), Campo(a.ResueltaEn?.ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture)),
            })).Append("\r\n");
        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    /// <summary>Una alerta guardada con resolución «Ninguna» solo pudo quedar así si no bloqueaba: se informó.</summary>
    public static string EstadoRegistrada(AlertaRegistrada a) => a.Resolucion switch
    {
        "Aceptada" => "Aceptada", "Normalizada" => "Normalizada", "Ignorada" => "Ignorada", _ => "Informada",
    };

    /// <summary>Lo que dice la columna «Estado»: abierta, resuelta sola, ignorada o aceptada por alguien.</summary>
    public static string EstadoTexto(Alerta a) => a.Resolucion switch
    {
        ResolucionAlerta.Aceptada => "Aceptada",
        ResolucionAlerta.Normalizada => "Normalizada",
        ResolucionAlerta.Ignorada => "Ignorada",
        _ => a.Severidad == Severidad.Informativa ? "Informada" : a.BloqueaGeneracion ? "Abierta, bloquea" : "Informada, no bloquea",
    };

    /// <summary>Un valor como campo de CSV: sin saltos de línea ni tabuladores, neutralizado contra fórmulas y entre comillas si lleva «;» o comillas.</summary>
    public static string Campo(string? valor)
    {
        if (string.IsNullOrEmpty(valor)) return "";
        var v = valor.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ');
        if (v[0] is '=' or '+' or '-' or '@') v = "'" + v;
        return v.Contains(';') || v.Contains('"') ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
    }
}
