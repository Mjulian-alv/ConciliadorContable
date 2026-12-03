// Fecha: 14/11/2026 - TAREA: 00180 - Linea: 6 - Generador del TXT para Holistor Contable (§3, «Archivo Único de Movimientos», una columna Debe y otra Haber).
// Una línea por movimiento, 11 columnas separadas por TAB (siempre las 11, aunque estén vacías: 10 tabuladores), sin fila de títulos salvo que se configure,
// fin de línea CRLF y codificación ANSI Windows-1252 (los conceptos llevan acentos) o UTF-8. Los importes salen con coma decimal, 2 decimales y sin separador
// de miles. Todo en decimal. No se ajusta ningún centavo: cada línea es el redondeo half-up de su origen.
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace AsientosEstudio.Core;

public enum CodificacionTxt { Windows1252, Utf8 }
public enum FormatoFechaTxt { DdMmAaaa, AaaaMmDd }

public sealed record OpcionesTxt
{
    public CodificacionTxt Codificacion { get; init; } = CodificacionTxt.Windows1252;
    public FormatoFechaTxt FormatoFecha { get; init; } = FormatoFechaTxt.DdMmAaaa;
    public NumeracionAsientos Numeracion { get; init; } = NumeracionAsientos.CorrelativoGlobal;
    public bool FilaDeTitulos { get; init; }
}

public sealed record ValidacionGlobal(string Nombre, bool Ok, string Detalle);

public sealed class ResultadoTxt
{
    public required PlanDeSalida Plan { get; init; }
    public required IReadOnlyList<ValidacionGlobal> Validaciones { get; init; }

    /// <summary>Todas las validaciones previas pasaron. Si no, <see cref="Bytes"/> es null: no se entrega un archivo que no se pueda mandar.</summary>
    public bool Ok => Validaciones.All(v => v.Ok);

    public byte[]? Bytes { get; init; }
    public string? Texto { get; init; }
    public string? HashTxt { get; init; }
    public int Lineas { get; init; }

    /// <summary>Líneas con algún carácter que la codificación no puede representar (se escribió «?»). Solo pasa con Windows-1252.</summary>
    public int LineasConCaracteresReemplazados { get; init; }
}

public static class GeneradorTxt
{
    public const string Separador = "\t";
    public const string FinDeLinea = "\r\n";

    private static readonly string[] Titulos =
        { "Fecha", "Número de asiento", "Número de cuenta", "Debe", "Haber", "Concepto", "Leyenda", "Tipo", "Centro de Costo", "Fecha alternat.", "Unidad" };

    /// <summary>
    /// Genera el TXT. Se niega si todavía hay alertas bloqueantes sin resolver ni aceptar: eso se decide antes, en pantalla.
    /// Las validaciones globales corren sobre lo que se va a escribir; si alguna falla no se entregan bytes.
    /// </summary>
    public static ResultadoTxt Generar(LibroLeido libro, ResultadoValidacion resultado, OpcionesTxt? opciones = null)
    {
        opciones ??= new OpcionesTxt();
        if (resultado.HayBloqueantes) throw new InvalidOperationException("Hay alertas bloqueantes sin resolver ni aceptar: no se puede generar el TXT.");

        var plan = PlanDeSalida.Armar(libro, resultado, opciones.Numeracion);
        var lineas = Armar(plan, opciones);
        var validaciones = Validar(plan, resultado, lineas, opciones);
        if (validaciones.Any(v => !v.Ok)) return new ResultadoTxt { Plan = plan, Validaciones = validaciones, Lineas = lineas.Count };

        var enc = Codificador(opciones.Codificacion);
        var sb = new StringBuilder();
        var reemplazadas = 0;
        foreach (var l in lineas)
        {
            if (enc.GetString(enc.GetBytes(l)) != l) reemplazadas++;
            sb.Append(l).Append(FinDeLinea);
        }
        var texto = sb.ToString();
        var bytes = enc.GetBytes(texto);
        return new ResultadoTxt
        {
            Plan = plan, Validaciones = validaciones, Texto = texto, Bytes = bytes, Lineas = lineas.Count,
            HashTxt = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), LineasConCaracteresReemplazados = reemplazadas,
        };
    }

    // ------------------------------------------------------------------ las líneas
    /// <summary>Las líneas del archivo, sin el fin de línea. Una por movimiento, en el orden del plan.</summary>
    public static List<string> Armar(PlanDeSalida plan, OpcionesTxt opciones)
    {
        var lineas = new List<string>();
        if (opciones.FilaDeTitulos) lineas.Add(string.Join(Separador, Titulos));
        foreach (var a in plan.Asientos)
            foreach (var l in a.Asiento.Lineas)
                lineas.Add(Linea(a, l, opciones));
        return lineas;
    }

    private static string Linea(AsientoSalida a, LineaCalculada l, OpcionesTxt op) => string.Join(Separador, new[]
    {
        Fecha(a.Fecha, op.FormatoFecha),
        a.Numero.ToString("0000", CultureInfo.InvariantCulture),      // 4 dígitos; si hubiera más de 9999 asientos, crece (un número no se trunca)
        Limpiar(l.Codigo),
        Importe(l.Debe),
        Importe(l.Haber),
        Limpiar(a.Concepto),
        "", "", "", "", "",                                              // Leyenda, Tipo, Centro de Costo, Fecha alternat., Unidad: vacíos
    });

    public static string Fecha(DateTime f, FormatoFechaTxt formato) =>
        f.ToString(formato == FormatoFechaTxt.DdMmAaaa ? "dd/MM/yyyy" : "yyyyMMdd", CultureInfo.InvariantCulture);

    /// <summary>«1398900661,60»: coma decimal, 2 decimales, sin separador de miles y sin depender de la cultura de la máquina. Sin importe: «0,00».</summary>
    public static string Importe(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',');

    /// <summary>Un campo no puede traer tabuladores ni saltos de línea: romperían las 11 columnas.</summary>
    private static string Limpiar(string s) => s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

    private static Encoding Codificador(CodificacionTxt c)
    {
        if (c == CodificacionTxt.Utf8) return new UTF8Encoding(false);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        // Lo que no existe en Windows-1252 sale como «?»; se cuenta en LineasConCaracteresReemplazados para avisarlo.
        return Encoding.GetEncoding(1252, new EncoderReplacementFallback("?"), DecoderFallback.ReplacementFallback);
    }

    // ------------------------------------------------------------------ validaciones globales previas (§6)
    private static List<ValidacionGlobal> Validar(PlanDeSalida plan, ResultadoValidacion resultado, List<string> lineas, OpcionesTxt op)
    {
        var v = new List<ValidacionGlobal>();
        var datos = op.FilaDeTitulos ? lineas.Skip(1).ToList() : lineas;

        // 1. Debe contra Haber. Un centavo de diferencia por asiento es esperable y está informado (A5/A6); lo que no puede haber es una diferencia sin alerta.
        var sinAlerta = plan.Asientos.Where(a => a.Asiento.Diferencia != 0m
            && !resultado.Alertas.Any(x => x.Asiento == a.Asiento.Clave && x.Codigo is "A5" or "A6")).ToList();
        var conCentavos = plan.Asientos.Count(a => a.Asiento.Diferencia != 0m);
        v.Add(new ValidacionGlobal("Total Debe y total Haber del archivo",
            sinAlerta.Count == 0,
            sinAlerta.Count > 0 ? $"{sinAlerta.Count} asientos están descuadrados sin ninguna alerta que lo explique."
            : plan.Diferencia == 0m ? "Debe y Haber cuadran."
            : $"Debe y Haber difieren en {Validador.Importe(Math.Abs(plan.Diferencia))}: {conCentavos} asientos con diferencia, todos informados (A5/A6) y sin ajustar."));

        // 2. Cada línea tiene sus 11 columnas (10 tabuladores).
        var malas = datos.Count(l => l.Count(c => c == '\t') != 10);
        v.Add(new ValidacionGlobal("11 columnas por línea", malas == 0, malas == 0 ? $"{datos.Count} líneas con 10 tabuladores." : $"{malas} líneas no tienen 10 tabuladores."));

        // 3. Fechas: el último día real del mes del asiento (incluido febrero bisiesto).
        var fechasMalas = plan.Asientos.Count(a => a.Asiento.Origen.Mes is not { } m || a.Fecha != m.UltimoDia || a.Fecha.Day != DateTime.DaysInMonth(a.Fecha.Year, a.Fecha.Month));
        v.Add(new ValidacionGlobal("Fechas válidas", fechasMalas == 0, fechasMalas == 0 ? "Todas las fechas son el último día de su mes." : $"{fechasMalas} asientos con fecha inválida."));

        // 4. Numeración correlativa, sin huecos ni repeticiones.
        var numeracionOk = true; var detalleNum = "";
        if (op.Numeracion == NumeracionAsientos.CorrelativoGlobal)
        {
            for (var i = 0; i < plan.Asientos.Count; i++)
                if (plan.Asientos[i].Numero != i + 1) { numeracionOk = false; detalleNum = $"el asiento {i + 1} lleva el número {plan.Asientos[i].Numero}."; break; }
            if (numeracionOk) detalleNum = plan.Asientos.Count == 0 ? "No hay asientos." : $"0001 a {plan.Asientos.Count.ToString("0000", CultureInfo.InvariantCulture)}, sin huecos ni repeticiones.";
        }
        else
        {
            foreach (var g in plan.Asientos.GroupBy(a => a.Fecha))
                if (!g.Select(a => a.Numero).SequenceEqual(Enumerable.Range(1, g.Count()))) { numeracionOk = false; detalleNum = $"la numeración de {Fecha(g.Key, FormatoFechaTxt.DdMmAaaa)} no es correlativa."; break; }
            if (numeracionOk) detalleNum = "Correlativa dentro de cada fecha, sin huecos ni repeticiones.";
        }
        v.Add(new ValidacionGlobal("Numeración correlativa", numeracionOk, detalleNum));

        // 5. Hay algo para escribir.
        v.Add(new ValidacionGlobal("Hay asientos para generar", plan.Asientos.Count > 0, plan.Asientos.Count > 0 ? $"{plan.Asientos.Count} asientos y {plan.CantidadLineas} líneas." : "El rango elegido no tiene asientos registrables."));
        return v;
    }

    // ------------------------------------------------------------------ nombre del archivo
    /// <summary>«BANCOS FCE 2027.xlsx» con 05/2026 a 08/2026 → «BANCOS FCE 2027 05-2026 a 08-2026.txt» (§3). Sin caracteres que Windows no admita.</summary>
    public static string NombreSugerido(string nombreOrigen, Mes desde, Mes hasta)
    {
        // Se toma el último tramo de la ruta y se quita la extensión a mano: Path.GetFileNameWithoutExtension trata «:» como separador de unidad
        // en Windows y «a:b.xlsx» quedaba en «b». Recién después se reemplazan los caracteres que Windows no admite en un nombre.
        var baseNombre = (nombreOrigen ?? "").Split('\\', '/').Last();
        var punto = baseNombre.LastIndexOf('.');
        if (punto > 0) baseNombre = baseNombre[..punto];
        foreach (var c in Path.GetInvalidFileNameChars()) baseNombre = baseNombre.Replace(c, '_');
        baseNombre = baseNombre.Trim();
        if (baseNombre.Length == 0) baseNombre = "Asientos";
        return desde == hasta ? $"{baseNombre} {desde.TextoGuion}.txt" : $"{baseNombre} {desde.TextoGuion} a {hasta.TextoGuion}.txt";
    }
}
