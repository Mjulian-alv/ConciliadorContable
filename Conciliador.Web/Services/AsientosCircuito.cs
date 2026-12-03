// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 4,5,6,7 - Estado de «Generar asientos» por circuito de usuario: el archivo cargado y todo lo que se decidió sobrevive a ir a otra pantalla y volver, como el
// Procesador del Agrupador. Nada se comparte entre usuarios (es un servicio scoped). La lógica vive en AsientosEstudio.Core; esto solo guarda en qué paso está cada uno.
using AsientosEstudio.Core;

namespace Conciliador.Web.Services;

/// <summary>Lo que quedó después de generar: para mostrar el resultado y poder volver a descargar el archivo sin regenerarlo.</summary>
public sealed record ResultadoGeneracion(
    int IdGeneracion, string NombreArchivo, string Ruta, bool SoloDescarga, int Asientos, int Lineas, decimal TotalDebe, decimal TotalHaber,
    string Codificacion, string HashTxt, string HashExcel, string Usuario, DateTime FechaHora, byte[] Contenido, string? AvisoHistorial)
{
    public long Tamano => Contenido.LongLength;
}

public sealed class AsientosCircuito
{
    public const int PasoCarga = 0, PasoVistaPrevia = 1, PasoAlertas = 2, PasoResumen = 3;

    public SesionAsientos? Sesion { get; set; }
    public int Paso { get; set; }
    /// <summary>El archivo se rechazó antes de abrirlo: cada problema con dónde, causa y arreglo.</summary>
    public IReadOnlyList<ProblemaArchivo> ProblemasCarga { get; set; } = Array.Empty<ProblemaArchivo>();
    public ConfiguracionAsientos Config { get; set; } = new();
    public ResultadoGeneracion? Resultado { get; set; }

    // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 6,7 - Hay una generación publicándose (revisión 1 de Codex, hallazgo 3). Vive en el circuito y no en el componente: si el usuario sale de la
    // pantalla o vuelve a un paso anterior mientras se guarda, el componente se destruye pero la operación sigue, y no se puede cambiar la selección ni empezar otra hasta que termine.
    public bool Generando { get; set; }

    /// <summary>El paso más lejano al que se puede ir con lo que hay: sin archivo, solo la carga; con un bloqueante sin resolver no se pasa de las alertas.</summary>
    public int PasoMaximo
    {
        get
        {
            if (Sesion?.Validacion is null) return PasoCarga;
            if (Sesion.Validacion.Asientos.Count == 0 || Sesion.Validacion.Alertas.Any(a => a.Codigo is "A11" or "M1" && a.BloqueaGeneracion)) return PasoVistaPrevia;
            return Sesion.Validacion.HayBloqueantes ? PasoAlertas : PasoResumen;
        }
    }

    /// <summary>Vuelve al principio: sin archivo, sin decisiones y sin resultado.</summary>
    public void Reiniciar()
    {
        Sesion = null; Paso = PasoCarga; ProblemasCarga = Array.Empty<ProblemaArchivo>(); Resultado = null;
    }
}

/// <summary>Textos y clases de presentación que comparten las pantallas de asientos. Los importes salen siempre con miles y coma, sin depender de la cultura de la máquina.</summary>
public static class AsientosVista
{
    public static string Importe(decimal v) => Validador.Importe(v);

    /// <summary>Diferencia con signo: «+0,01», «−0,01» o «0,00».</summary>
    public static string Dif(decimal v) => v == 0m ? "0,00" : (v > 0 ? "+" : "−") + Importe(Math.Abs(v));

    public static string ClasePunto(EstadoVista e) => e switch { EstadoVista.Ok => "ok", EstadoVista.Advertencia => "w", EstadoVista.Error => "e", _ => "o" };

    public static (string Clase, string Texto) Etiqueta(Severidad s) => s switch
    {
        Severidad.Bloqueante => ("b", "BLOQUEANTE"),
        Severidad.Advertencia => ("a", "ADVERTENCIA"),
        _ => ("i", "INFORMATIVA"),
    };

    public static string TextoEstado(EstadoVista e) => e switch
    {
        EstadoVista.Ok => "✓ OK", EstadoVista.Advertencia => "⚠ Advertencia", EstadoVista.Error => "✕ Error", _ => "Omitido",
    };

    public static string ClaseEstado(EstadoVista e) => e switch { EstadoVista.Ok => "ok", EstadoVista.Advertencia => "a", EstadoVista.Error => "b", _ => "o" };

    /// <summary>«1,8 MB» / «76,4 KB».</summary>
    public static string Tamano(long bytes) => bytes >= 1024 * 1024
        ? (bytes / 1024d / 1024d).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') + " MB"
        : (bytes / 1024d).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') + " KB";

    public static string Nombre(TipoPlanilla t) => t switch { TipoPlanilla.Bancos => "BANCOS", TipoPlanilla.Devengamientos => "DEVENGAMIENTOS", _ => "VARIOS" };

    /// <summary>Un hash largo como «9f3c1d…a71e» para mostrarlo en una celda.</summary>
    public static string HashCorto(string hash) => hash.Length <= 12 ? hash : hash[..6] + "…" + hash[^4..];
}
