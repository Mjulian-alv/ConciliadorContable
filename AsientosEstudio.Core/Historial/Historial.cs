// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 7 - Modelos del historial de generaciones (§8): qué se generó, con qué parámetros y con qué alertas, para auditar lo que se le mandó al estudio.
using System.Text;
using System.Text.Json;

namespace AsientosEstudio.Core;

/// <summary>
/// Lo que define «el mismo TXT» a partir de un Excel: el tipo, los meses y las opciones del archivo. Con el hash del Excel forma la clave del aviso A16 (ya se generó).
/// El JSON es CANÓNICO: mismo contenido, mismos bytes (propiedades en orden fijo, meses ordenados y sin repetir), así dos generaciones iguales se reconocen con una comparación de texto.
/// </summary>
public sealed record ParametrosGeneracion(TipoPlanilla Tipo, IReadOnlyList<Mes> Meses, CodificacionTxt Codificacion, FormatoFechaTxt FormatoFecha, NumeracionAsientos Numeracion, bool FilaDeTitulos)
{
    public static ParametrosGeneracion Desde(TipoPlanilla tipo, IEnumerable<Mes> meses, OpcionesTxt opciones) =>
        new(tipo, meses.Distinct().OrderBy(m => m).ToList(), opciones.Codificacion, opciones.FormatoFecha, opciones.Numeracion, opciones.FilaDeTitulos);

    public string ToJson()
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("tipo", Tipo.ToString());
            w.WriteStartArray("meses");
            foreach (var m in Meses.Distinct().OrderBy(m => m)) w.WriteStringValue(m.TextoIso);
            w.WriteEndArray();
            w.WriteString("codificacion", Codificacion.ToString());
            w.WriteString("formatoFecha", FormatoFecha.ToString());
            w.WriteString("numeracion", Numeracion.ToString());
            w.WriteBoolean("filaDeTitulos", FilaDeTitulos);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }
}

/// <summary>Una generación que se acaba de hacer, lista para registrar. <see cref="Alertas"/> son todas las del resultado de la validación, aceptadas o no.</summary>
public sealed record NuevaGeneracion(
    string Usuario, string ArchivoOrigen, string HashExcel, ParametrosGeneracion Parametros,
    int Asientos, int Lineas, decimal TotalDebe, decimal TotalHaber,
    string ArchivoTxt, string HashTxt, IReadOnlyList<Alerta> Alertas, DateTime? FechaHora = null);

/// <summary>Fecha: 03/12/2026 - TAREA: 00180 - Linea: 6 - Ya hay una generación con el mismo Excel y los mismos parámetros que el usuario no confirmó (A16, revisión 1 de Codex, hallazgo 1).</summary>
public sealed class GeneracionDuplicadaException : Exception
{
    public Generacion Previa { get; }
    public GeneracionDuplicadaException(Generacion previa) : base("Este Excel ya se generó con los mismos parámetros.") => Previa = previa;
}

/// <summary>
/// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 6,7 - El TXT se escribió pero no se pudo saber si el historial lo registró (la base dejó de responder en el COMMIT). El archivo se conserva en
/// <see cref="Ruta"/>: borrarlo a ciegas podía dejar un registro de un archivo que ya no está (revisión 2 de Codex, hallazgo 1).
/// </summary>
public sealed class PublicacionIncierta : Exception
{
    public string Ruta { get; }
    public PublicacionIncierta(string ruta, Exception causa) : base("El archivo se guardó pero no se pudo confirmar su registro en el historial.", causa) => Ruta = ruta;
}

/// <summary>Una fila del historial, con los conteos de alertas que muestra la lista.</summary>
public sealed class Generacion
{
    public int Id { get; set; }
    public DateTime FechaHora { get; set; }
    public string Usuario { get; set; } = "";
    public TipoPlanilla Tipo { get; set; }
    public string ArchivoOrigen { get; set; } = "";
    public string HashExcel { get; set; } = "";
    public string MesDesde { get; set; } = "";
    public string MesHasta { get; set; } = "";
    public string Parametros { get; set; } = "";
    public int Asientos { get; set; }
    public int Lineas { get; set; }
    public decimal TotalDebe { get; set; }
    public decimal TotalHaber { get; set; }
    public string ArchivoTxt { get; set; } = "";
    public string HashTxt { get; set; } = "";

    /// <summary>Alertas bloqueantes que el usuario aceptó para poder generar.</summary>
    public int AlertasAceptadas { get; set; }
    /// <summary>Líneas que salieron con la cuenta vacía (A1).</summary>
    public int LineasSinCuenta { get; set; }
    /// <summary>Asientos que quedaron con un centavo de diferencia, informados y sin ajustar (A5 y A6 de 0,01).</summary>
    public int DescuadresDeCentavo { get; set; }
    public int Advertencias { get; set; }

    public decimal Diferencia => TotalDebe - TotalHaber;
}

/// <summary>Una alerta tal como quedó guardada en el historial.</summary>
public sealed class AlertaRegistrada
{
    public int Id { get; set; }
    public int IdGeneracion { get; set; }
    public string Codigo { get; set; } = "";
    public string Severidad { get; set; } = "";
    public string? Hoja { get; set; }
    public string? Mes { get; set; }
    public string? Asiento { get; set; }
    public int? Fila { get; set; }
    public string? Cuenta { get; set; }
    public string Mensaje { get; set; } = "";
    public string Resolucion { get; set; } = "";
    public string? Detalle { get; set; }
    public string? ResueltaPor { get; set; }
    public DateTime? ResueltaEn { get; set; }
}

public sealed record FiltroHistorial
{
    public TipoPlanilla? Tipo { get; init; }
    public bool SoloConAlertasAceptadas { get; init; }
    public bool SoloConLineasSinCuenta { get; init; }
    /// <summary>Texto a buscar en el nombre del archivo de origen o en el usuario.</summary>
    public string? Texto { get; init; }
    public int Maximo { get; init; } = 200;
}
