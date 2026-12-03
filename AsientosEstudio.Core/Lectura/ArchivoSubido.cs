// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 8 - Validación del archivo subido (§8) ANTES de abrirlo con ClosedXML: extensión .xlsx, tamaño máximo, sin macros, sin contraseña y que
// sea de verdad un libro de Excel. Cada rechazo dice dónde, causa y arreglo (maqueta 01-carga-error). No se ejecuta nada del archivo: solo se mira el contenedor ZIP.
using System.IO.Compression;

namespace AsientosEstudio.Core;

public sealed record ProblemaArchivo(string Donde, string Causa, string Arreglo)
{
    public string Texto => $"Dónde: {Donde}. Causa: {Causa} Arreglo: {Arreglo}";
}

public static class ArchivoSubido
{
    /// <summary>
    /// Un .xlsx son bytes ZIP que se descomprimen al abrirlos: sin un tope sobre lo descomprimido, un archivo chico podría llenar la memoria («zip bomb»).
    /// Un libro de asientos de 20 MB descomprime a mucho menos que esto.
    /// </summary>
    // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 8 - Baja de 400 a 150 MB y se mide sobre los bytes reales (revisión 1 de Codex, hallazgo 5): ClosedXML materializa el libro entero en memoria.
    public const long TopeDescomprimidoBytes = 150L * 1024 * 1024;

    private static readonly byte[] FirmaZip = { 0x50, 0x4B, 0x03, 0x04 };
    private static readonly byte[] FirmaOle = { 0xD0, 0xCF, 0x11, 0xE0 };

    /// <summary>
    /// Lo que se puede saber SIN leer el contenido: extensión, vacío y tamaño. Es lo primero que se mira en la web, antes de pedirle al navegador los bytes: un archivo de 300 MB
    /// se rechaza por su tamaño declarado sin copiarlo a memoria.
    /// </summary>
    public static IReadOnlyList<ProblemaArchivo> ValidarPrevio(string? nombre, long tamano, long tamanoMaximoBytes)
    {
        var p = new List<ProblemaArchivo>();
        var donde = Donde(nombre);
        var ext = Path.GetExtension(nombre ?? "").ToLowerInvariant();

        if (ext == ".xlsm")
            p.Add(new(donde + " (extensión .xlsm)", "los libros con macros no se procesan: una macro podría ejecutarse al abrirlos.",
                "En Excel, Archivo → Guardar como → Libro de Excel (.xlsx) y volvé a cargarlo."));
        else if (ext != ".xlsx")
            p.Add(new(donde + (ext.Length > 0 ? $" (extensión {ext})" : " (sin extensión)"), "solo se aceptan libros de Excel en formato .xlsx.",
                "En Excel, Archivo → Guardar como → Libro de Excel (.xlsx) y volvé a cargarlo."));

        if (tamano == 0)
        {
            p.Add(new(donde, "el archivo está vacío.", "Verificá que se haya guardado bien y volvé a cargarlo."));
            return p;
        }
        if (tamano > tamanoMaximoBytes)
        {
            p.Add(new(donde, $"pesa {Mb(tamano)} y el máximo es {Mb(tamanoMaximoBytes)}.",
                "Quitá del libro las hojas que no hacen falta, o subí el tamaño máximo en Configuración."));
            return p;
        }
        return p;
    }

    private static string Donde(string? nombre) => string.IsNullOrWhiteSpace(nombre) ? "archivo subido" : $"archivo subido «{Path.GetFileName(nombre)}»";

    /// <summary>Lista vacía = el archivo se puede abrir. Con el primer problema ya alcanza para rechazarlo; se devuelven todos los que se detecten sin abrir el libro.</summary>
    public static IReadOnlyList<ProblemaArchivo> Validar(string? nombre, Stream contenido, long tamanoMaximoBytes)
    {
        long largo;
        try { largo = contenido.Length; }
        catch (NotSupportedException) { return new[] { new ProblemaArchivo(Donde(nombre), "no se pudo medir el tamaño del archivo.", "Volvé a cargarlo.") }; }

        var p = ValidarPrevio(nombre, largo, tamanoMaximoBytes).ToList();
        if (p.Count > 0) return p; // ya se sabe que se rechaza; no hace falta abrirlo para decir lo mismo con otras palabras
        var donde = Donde(nombre);

        // Es un .xlsx de tamaño aceptable: se mira qué hay adentro.
        contenido.Position = 0;
        var cabecera = new byte[4];
        var leidos = contenido.Read(cabecera, 0, 4);
        contenido.Position = 0;

        if (leidos == 4 && cabecera.AsSpan().SequenceEqual(FirmaOle))
        {
            // Un libro .xlsx protegido con contraseña se guarda como contenedor OLE cifrado, no como ZIP. Un .xls viejo con extensión cambiada también.
            p.Add(new(donde, "el archivo está protegido con contraseña, o es un formato anterior a Excel 2007 con la extensión cambiada.",
                "Abrilo en Excel, quitá la contraseña (Archivo → Información → Proteger libro) y guardalo como .xlsx."));
            return p;
        }
        if (leidos < 4 || !cabecera.AsSpan().SequenceEqual(FirmaZip))
        {
            p.Add(new(donde, "no es un libro de Excel válido o está dañado.", "Abrilo en Excel; si lo abre, guardalo de nuevo como .xlsx y volvé a cargarlo."));
            return p;
        }

        try
        {
            using var zip = new ZipArchive(contenido, ZipArchiveMode.Read, leaveOpen: true);
            if (zip.Entries.Any(e => e.FullName.Equals("xl/vbaProject.bin", StringComparison.OrdinalIgnoreCase)))
                p.Add(new(donde, "el libro contiene macros (vbaProject.bin) aunque se llame .xlsx.",
                    "En Excel, Archivo → Guardar como → Libro de Excel (.xlsx): al guardar sin macros se eliminan."));
            if (!zip.Entries.Any(e => e.FullName.Equals("xl/workbook.xml", StringComparison.OrdinalIgnoreCase)))
                p.Add(new(donde, "es un archivo ZIP pero no tiene un libro de Excel adentro.", "Cargá el .xlsx con las planillas de asientos."));
            // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 8 - Se cuentan los bytes que REALMENTE salen al descomprimir, no los declarados en el ZIP (revisión 1 de Codex, hallazgo 5): un
            // encabezado puede mentir sobre el largo. Se corta apenas se pasa el tope, así que una bomba no se llega a descomprimir entera.
            var descomprimido = zip.Entries.Sum(e => e.Length);
            if (descomprimido <= TopeDescomprimidoBytes) descomprimido = Math.Max(descomprimido, BytesReales(zip));
            if (descomprimido > TopeDescomprimidoBytes)
                p.Add(new(donde, $"descomprimido ocupa más de {Mb(TopeDescomprimidoBytes)}, mucho más de lo razonable para un libro de asientos.", "Revisá el archivo: puede estar dañado."));
        }
        catch (InvalidDataException)
        {
            p.Add(new(donde, "no es un libro de Excel válido o está dañado.", "Abrilo en Excel; si lo abre, guardalo de nuevo como .xlsx y volvé a cargarlo."));
        }
        finally { try { contenido.Position = 0; } catch (NotSupportedException) { } }
        return p;
    }

    // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 8 - Suma lo que cada entrada entrega de verdad al leerla, cortando al pasar el tope (revisión 1 de Codex, hallazgo 5).
    private static long BytesReales(ZipArchive zip)
    {
        long total = 0;
        var buffer = new byte[81920];
        foreach (var e in zip.Entries)
        {
            using var s = e.Open();
            int n;
            while ((n = s.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += n;
                if (total > TopeDescomprimidoBytes) return total;
            }
        }
        return total;
    }

    public static IReadOnlyList<ProblemaArchivo> Validar(string? nombre, byte[] bytes, long tamanoMaximoBytes)
    {
        using var ms = new MemoryStream(bytes, writable: false);
        return Validar(nombre, ms, tamanoMaximoBytes);
    }

    /// <summary>«20,0 MB» con coma decimal, sin depender de la cultura de la máquina.</summary>
    private static string Mb(long bytes) =>
        (bytes / 1024d / 1024d).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') + " MB";
}
