// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 8 - Configuración de la herramienta (§3, D2): carpeta de destino, codificación, formato de fecha, numeración, fila de títulos y
// tamaño máximo del Excel. Los valores de fábrica son los del prompt; los cuatro supuestos del TXT (fecha, numeración, codificación, títulos) son configurables porque
// hay que confirmarlos con el estudio. Global, no por empresa/ejercicio: este repo no tiene ese concepto (guía, D4).
using System.Globalization;

namespace AsientosEstudio.Core;

/// <summary>Un problema de configuración con dónde, causa y arreglo (§8).</summary>
public sealed record ProblemaConfiguracion(string Campo, string Causa, string Arreglo)
{
    public string Texto => $"{Campo}: {Causa} {Arreglo}";
}

public sealed record ConfiguracionAsientos
{
    // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 8 - Es la carpeta que usa hoy el proceso manual. Con el disco D: fuera de circulación (20/11/2026) todo vive en C:.
    public const string CarpetaPorDefecto = @"C:\DESARROLLOS CONTABLE\HOMOLOGADOR\ASIENTO CONTABLE ESTUDIO";

    public const int TamanoMaximoMBPorDefecto = 20;
    public const int TamanoMaximoMBTope = 200;

    public string CarpetaDestino { get; init; } = CarpetaPorDefecto;
    public CodificacionTxt Codificacion { get; init; } = CodificacionTxt.Windows1252;
    public FormatoFechaTxt FormatoFecha { get; init; } = FormatoFechaTxt.DdMmAaaa;
    public NumeracionAsientos Numeracion { get; init; } = NumeracionAsientos.CorrelativoGlobal;
    public bool FilaDeTitulos { get; init; }
    public int TamanoMaximoMB { get; init; } = TamanoMaximoMBPorDefecto;

    public long TamanoMaximoBytes => TamanoMaximoMB * 1024L * 1024L;

    /// <summary>Lo que el generador necesita del TXT.</summary>
    public OpcionesTxt ComoOpcionesTxt() => new()
    {
        Codificacion = Codificacion, FormatoFecha = FormatoFecha, Numeracion = Numeracion, FilaDeTitulos = FilaDeTitulos,
    };

    // ------------------------------------------------------------------ claves y valores (tabla asientos.Configuracion)
    public const string ClaveCarpeta = "CarpetaDestino";
    public const string ClaveCodificacion = "Codificacion";
    public const string ClaveFormatoFecha = "FormatoFecha";
    public const string ClaveNumeracion = "Numeracion";
    public const string ClaveFilaDeTitulos = "FilaDeTitulos";
    public const string ClaveTamano = "TamanoMaximoMB";

    public IReadOnlyDictionary<string, string> ComoPares() => new Dictionary<string, string>
    {
        [ClaveCarpeta] = CarpetaDestino,
        [ClaveCodificacion] = Codificacion == CodificacionTxt.Utf8 ? "utf8" : "cp1252",
        [ClaveFormatoFecha] = FormatoFecha == FormatoFechaTxt.AaaaMmDd ? "aaaammdd" : "dd/mm/aaaa",
        [ClaveNumeracion] = Numeracion == NumeracionAsientos.ReiniciaPorFecha ? "reinicia-por-fecha" : "global",
        [ClaveFilaDeTitulos] = FilaDeTitulos ? "1" : "0",
        [ClaveTamano] = TamanoMaximoMB.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>
    /// Arma la configuración desde lo guardado. Una clave que falta o un valor que no se entiende toma el valor de fábrica: una base a medio llenar o editada
    /// a mano no tiene que dejar la herramienta sin poder abrirse.
    /// </summary>
    public static ConfiguracionAsientos DesdePares(IReadOnlyDictionary<string, string> pares)
    {
        string? V(string k) => pares.TryGetValue(k, out var v) ? v : null;
        var porDefecto = new ConfiguracionAsientos();
        return new ConfiguracionAsientos
        {
            CarpetaDestino = string.IsNullOrWhiteSpace(V(ClaveCarpeta)) ? porDefecto.CarpetaDestino : V(ClaveCarpeta)!.Trim(),
            Codificacion = V(ClaveCodificacion) switch { "utf8" => CodificacionTxt.Utf8, "cp1252" => CodificacionTxt.Windows1252, _ => porDefecto.Codificacion },
            FormatoFecha = V(ClaveFormatoFecha) switch { "aaaammdd" => FormatoFechaTxt.AaaaMmDd, "dd/mm/aaaa" => FormatoFechaTxt.DdMmAaaa, _ => porDefecto.FormatoFecha },
            Numeracion = V(ClaveNumeracion) switch { "reinicia-por-fecha" => NumeracionAsientos.ReiniciaPorFecha, "global" => NumeracionAsientos.CorrelativoGlobal, _ => porDefecto.Numeracion },
            FilaDeTitulos = V(ClaveFilaDeTitulos) switch { "1" => true, "0" => false, _ => porDefecto.FilaDeTitulos },
            TamanoMaximoMB = int.TryParse(V(ClaveTamano), NumberStyles.None, CultureInfo.InvariantCulture, out var mb) && mb is >= 1 and <= TamanoMaximoMBTope ? mb : porDefecto.TamanoMaximoMB,
        };
    }

    // ------------------------------------------------------------------ validación (sintáctica: que la carpeta exista y se pueda escribir lo prueba ProbarCarpeta)
    public IReadOnlyList<ProblemaConfiguracion> Validar()
    {
        var p = new List<ProblemaConfiguracion>();
        if (string.IsNullOrWhiteSpace(CarpetaDestino))
            p.Add(new("Carpeta de destino", "está vacía.", "Indicá la carpeta donde se guarda el TXT."));
        else if (CarpetaDestino.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || CarpetaDestino.Contains('*') || CarpetaDestino.Contains('?'))
            p.Add(new("Carpeta de destino", "tiene caracteres que Windows no admite en una ruta.", "Corregí la ruta."));
        else if (!Path.IsPathRooted(CarpetaDestino))
            p.Add(new("Carpeta de destino", "no es una ruta completa.", @"Escribila completa, por ejemplo C:\carpeta o \\servidor\recurso."));
        if (CarpetaDestino.Length > 400)
            p.Add(new("Carpeta de destino", "es demasiado larga.", "Usá una ruta de hasta 400 caracteres."));
        if (TamanoMaximoMB is < 1 or > TamanoMaximoMBTope)
            p.Add(new("Tamaño máximo del Excel", $"debe estar entre 1 y {TamanoMaximoMBTope} MB.", "Corregí el valor."));
        return p;
    }

    // ------------------------------------------------------------------ la carpeta de destino
    /// <summary>
    /// «Probar carpeta»: existe y se puede escribir. No la crea: si no existe se dice y se arregla a propósito (es una ruta de la empresa, no se inventa).
    /// Escribe un archivo temporal y lo borra, así detecta también la falta de permiso de escritura del usuario con el que corre el servicio.
    /// </summary>
    public static (bool Ok, string Mensaje) ProbarCarpeta(string? carpeta)
    {
        if (string.IsNullOrWhiteSpace(carpeta)) return (false, "La carpeta de destino está vacía. Indicala en Configuración.");
        try
        {
            if (!Directory.Exists(carpeta))
                return (false, $"La carpeta «{carpeta}» no existe o el servicio no la ve. Creala o corregí la ruta en Configuración.");
            var prueba = Path.Combine(carpeta, ".prueba-escritura-" + Guid.NewGuid().ToString("N") + ".tmp");
            File.WriteAllBytes(prueba, new byte[] { 0x30 });
            File.Delete(prueba);
            return (true, $"La carpeta «{carpeta}» existe y se puede escribir.");
        }
        catch (UnauthorizedAccessException)
        {
            return (false, $"El usuario con el que corre el servicio no puede escribir en «{carpeta}». Dale permiso de escritura o elegí otra carpeta.");
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException)
        {
            return (false, $"No se pudo usar «{carpeta}»: {ex.Message}");
        }
    }
}
