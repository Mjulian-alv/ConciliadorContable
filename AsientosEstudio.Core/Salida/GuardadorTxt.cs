// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 6 - Guarda el TXT en la carpeta de destino (§3): nunca pisa un archivo existente sin confirmar, escribe de forma atómica
// (archivo temporal en la misma carpeta y renombrado: el estudio nunca ve un TXT a medio escribir) y no deja que el nombre se salga de la carpeta.
namespace AsientosEstudio.Core;

/// <summary>Qué hacer si ya existe un archivo con ese nombre. Lo decide el usuario en la pantalla de resumen; por defecto no se pisa.</summary>
public enum SiYaExiste { NoGuardar, Pisar, OtroNombre }

// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 6 - «Cambio»: el archivo de destino no es el que el usuario vio al confirmar el pisado (revisión 1 de Codex, hallazgo 4); hay que volver a pedir confirmación.
// «VersionVista»: cómo está el archivo de destino en el momento del conflicto o del cambio; es la versión a la que se ata la confirmación de pisar.
public sealed record ResultadoGuardado(bool Ok, string? Ruta, bool YaExistia, string? Error, bool Cambio = false, VersionDestino? VersionVista = null);

/// <summary>Fecha: 03/12/2026 - TAREA: 00180 - Linea: 6 - El guardado no se hizo; sirve para abortar la transacción de <c>HistorialStorage.RegistrarPublicando</c> llevando el resultado a quien llama.</summary>
public sealed class GuardadoFallidoException : Exception
{
    public ResultadoGuardado Resultado { get; }
    public GuardadoFallidoException(ResultadoGuardado resultado) : base(resultado.Error ?? "No se pudo guardar el archivo.") => Resultado = resultado;
}

/// <summary>
/// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 6 - Cómo estaba el archivo de destino cuando se mostró el aviso de conflicto (revisión 1 de Codex, hallazgo 4). La confirmación de
/// «pisar» vale para ESA versión: si otro usuario guarda ahí en el medio, ya no es la que se vio y no se pisa sin volver a preguntar.
/// </summary>
public readonly record struct VersionDestino(bool Existe, long Tamano, long UltimaEscrituraTicks);

public static class GuardadorTxt
{
    // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 6 - Un candado por ruta completa: dentro del proceso, dos guardados al mismo destino se ordenan y el segundo ve lo que dejó el primero.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, object> Candados = new(StringComparer.OrdinalIgnoreCase);

    public static bool Existe(string carpeta, string nombre) => File.Exists(Path.Combine(carpeta, nombre));

    public static VersionDestino Version(string carpeta, string nombre)
    {
        var f = new FileInfo(Path.Combine(carpeta, nombre));
        return f.Exists ? new VersionDestino(true, f.Length, f.LastWriteTimeUtc.Ticks) : new VersionDestino(false, 0, 0);
    }

    /// <summary>«BANCOS 05-2026.txt» → «BANCOS 05-2026 (2).txt», el primero que esté libre.</summary>
    public static string NombreLibre(string carpeta, string nombre)
    {
        if (!Existe(carpeta, nombre)) return nombre;
        var baseNombre = Path.GetFileNameWithoutExtension(nombre);
        var ext = Path.GetExtension(nombre);
        for (var n = 2; ; n++)
        {
            var candidato = $"{baseNombre} ({n}){ext}";
            if (!Existe(carpeta, candidato)) return candidato;
        }
    }

    public static ResultadoGuardado Guardar(string carpeta, string nombre, byte[] bytes, SiYaExiste siYaExiste = SiYaExiste.NoGuardar, VersionDestino? versionObservada = null)
    {
        if (string.IsNullOrWhiteSpace(nombre) || nombre != Path.GetFileName(nombre) || nombre.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || nombre is "." or "..")
            return new(false, null, false, $"El nombre «{nombre}» no es un nombre de archivo válido: no puede llevar carpetas ni caracteres que Windows no admite.");
        if (string.IsNullOrWhiteSpace(carpeta) || !Directory.Exists(carpeta))
            return new(false, null, false, $"La carpeta de destino «{carpeta}» no existe. Creala o corregí la ruta en Configuración.");

        lock (Candados.GetOrAdd(Path.GetFullPath(Path.Combine(carpeta, nombre)), _ => new object()))
            return GuardarBajoCandado(carpeta, nombre, bytes, siYaExiste, versionObservada);
    }

    private static ResultadoGuardado GuardarBajoCandado(string carpeta, string nombre, byte[] bytes, SiYaExiste siYaExiste, VersionDestino? versionObservada)
    {
        var existia = Existe(carpeta, nombre);
        // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 6 - Pisar solo la versión que el usuario vio (revisión 1 de Codex, hallazgo 4). Sin versión observada (llamadas que no pasaron por el aviso) se pisa como antes.
        if (siYaExiste == SiYaExiste.Pisar && versionObservada is { } vista && Version(carpeta, nombre) != vista)
            return new(false, Path.Combine(carpeta, nombre), existia, $"El archivo «{nombre}» cambió en la carpeta de destino desde que se mostró el aviso (lo guardó otra persona o proceso). No se pisó: revisá el resumen y confirmá de nuevo.", Cambio: true, VersionVista: Version(carpeta, nombre));
        if (existia && siYaExiste == SiYaExiste.NoGuardar)
            return new(false, Path.Combine(carpeta, nombre), true, $"Ya existe «{nombre}» en la carpeta de destino y no se pisa sin confirmar. Elegí pisarlo, guardarlo con otro nombre o cancelar.", VersionVista: Version(carpeta, nombre));

        var temporal = Path.Combine(carpeta, "." + nombre + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllBytes(temporal, bytes);
            if (!existia || siYaExiste == SiYaExiste.Pisar)
            {
                var destino = Path.Combine(carpeta, nombre);
                // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 6 - Se repite la comprobación de la versión JUSTO antes del reemplazo, después de escribir el temporal (revisión 2 de Codex, hallazgo 3):
                // en una carpeta lenta (red) pasa tiempo entre la primera comprobación y el reemplazo. Queda una ventana de milisegundos entre esta comprobación y el Move: no hay exclusión entre procesos.
                if (siYaExiste == SiYaExiste.Pisar && versionObservada is { } vistaAntes && Version(carpeta, nombre) != vistaAntes)
                    return new(false, destino, Existe(carpeta, nombre), $"El archivo «{nombre}» cambió en la carpeta de destino mientras se preparaba el reemplazo. No se pisó: revisá el resumen y confirmá de nuevo.", Cambio: true, VersionVista: Version(carpeta, nombre));
                File.Move(temporal, destino, overwrite: siYaExiste == SiYaExiste.Pisar);
                return new(true, destino, existia, null);
            }

            // OtroNombre: puede que otro proceso tome el nombre libre justo ahora; File.Move sin overwrite falla en ese caso y se prueba con el siguiente.
            for (var intento = 0; intento < 50; intento++)
            {
                var libre = Path.Combine(carpeta, NombreLibre(carpeta, nombre));
                try { File.Move(temporal, libre, overwrite: false); return new(true, libre, true, null); }
                catch (IOException) when (File.Exists(libre)) { /* lo ocupó otro: se busca el siguiente */ }
            }
            return new(false, null, true, "No se encontró un nombre libre para guardar el archivo. Probá de nuevo o elegí otra carpeta.");
        }
        catch (UnauthorizedAccessException)
        {
            return new(false, null, existia, $"El usuario con el que corre el servicio no puede escribir en «{carpeta}». Dale permiso de escritura o elegí otra carpeta.");
        }
        catch (IOException ex)
        {
            return new(false, null, existia, $"No se pudo guardar el archivo en «{carpeta}»: {ex.Message}");
        }
        finally
        {
            try { if (File.Exists(temporal)) File.Delete(temporal); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
