// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 6 - Guarda el TXT en la carpeta de destino (§3): nunca pisa un archivo existente sin confirmar, escribe de forma atómica
// (archivo temporal en la misma carpeta y renombrado: el estudio nunca ve un TXT a medio escribir) y no deja que el nombre se salga de la carpeta.
namespace AsientosEstudio.Core;

/// <summary>Qué hacer si ya existe un archivo con ese nombre. Lo decide el usuario en la pantalla de resumen; por defecto no se pisa.</summary>
public enum SiYaExiste { NoGuardar, Pisar, OtroNombre }

public sealed record ResultadoGuardado(bool Ok, string? Ruta, bool YaExistia, string? Error);

public static class GuardadorTxt
{
    public static bool Existe(string carpeta, string nombre) => File.Exists(Path.Combine(carpeta, nombre));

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

    public static ResultadoGuardado Guardar(string carpeta, string nombre, byte[] bytes, SiYaExiste siYaExiste = SiYaExiste.NoGuardar)
    {
        if (string.IsNullOrWhiteSpace(nombre) || nombre != Path.GetFileName(nombre) || nombre.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || nombre is "." or "..")
            return new(false, null, false, $"El nombre «{nombre}» no es un nombre de archivo válido: no puede llevar carpetas ni caracteres que Windows no admite.");
        if (string.IsNullOrWhiteSpace(carpeta) || !Directory.Exists(carpeta))
            return new(false, null, false, $"La carpeta de destino «{carpeta}» no existe. Creala o corregí la ruta en Configuración.");

        var existia = Existe(carpeta, nombre);
        if (existia && siYaExiste == SiYaExiste.NoGuardar)
            return new(false, Path.Combine(carpeta, nombre), true, $"Ya existe «{nombre}» en la carpeta de destino y no se pisa sin confirmar. Elegí pisarlo, guardarlo con otro nombre o cancelar.");

        var temporal = Path.Combine(carpeta, "." + nombre + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllBytes(temporal, bytes);
            if (!existia || siYaExiste == SiYaExiste.Pisar)
            {
                var destino = Path.Combine(carpeta, nombre);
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
