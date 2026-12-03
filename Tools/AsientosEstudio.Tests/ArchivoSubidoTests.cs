// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 8 - Validación del archivo subido: extensión, tamaño, macros, contraseña y archivos dañados, con libros armados en memoria.
using System.IO.Compression;
using AsientosEstudio.Core;
using ClosedXML.Excel;

static class ArchivoSubidoTests
{
    const long Max = 20L * 1024 * 1024;

    static byte[] Xlsx()
    {
        using var wb = new XLWorkbook();
        wb.AddWorksheet("BBVA").Cell("A1").Value = "BANCO BBVA";
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    static byte[] Zip(Action<ZipArchive> armar)
    {
        using var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true)) armar(z);
        return ms.ToArray();
    }

    static void Entrada(ZipArchive z, string nombre, byte[] datos) { using var s = z.CreateEntry(nombre).Open(); s.Write(datos, 0, datos.Length); }

    static IReadOnlyList<ProblemaArchivo> V(string nombre, byte[] bytes, long max = Max) => ArchivoSubido.Validar(nombre, bytes, max);

    public static void Run(Action<string, Action> test)
    {
        test("Archivo subido: un .xlsx válido pasa, con cualquier mayúscula en la extensión, y el stream queda en el principio para leerlo después", () =>
        {
            Afirmar.Igual(0, V("BANCOS FCE 2027.xlsx", Xlsx()).Count); Afirmar.Igual(0, V("ASIENTOS.XLSX", Xlsx()).Count);
            using var ms = new MemoryStream(Xlsx());
            Afirmar.Igual(0, ArchivoSubido.Validar("a.xlsx", ms, Max).Count); Afirmar.Igual(0L, ms.Position, "posición");
            Afirmar.Verdad(LectorLibro.Leer(ms, "a.xlsx").Hojas.Count == 1, "se puede leer después de validar");
        });
        test("Archivo subido: .xlsm se rechaza por las macros, con dónde, causa y arreglo", () =>
        {
            var p = V("ASIENTOS VARIOS 05-2026.xlsm", Xlsx()).Single();
            Afirmar.Verdad(p.Donde.Contains("ASIENTOS VARIOS 05-2026.xlsm") && p.Donde.Contains(".xlsm"), p.Donde); Afirmar.Verdad(p.Causa.Contains("macros"), p.Causa); Afirmar.Verdad(p.Arreglo.Contains(".xlsx"), p.Arreglo);
            Afirmar.Verdad(p.Texto.Contains("Dónde:") && p.Texto.Contains("Causa:") && p.Texto.Contains("Arreglo:"), p.Texto);
        });
        test("Archivo subido: .xls, .csv, .xlsb, .txt y sin extensión se rechazan pidiendo .xlsx", () =>
        {
            foreach (var n in new[] { "viejo.xls", "datos.csv", "libro.xlsb", "notas.txt", "sinextension" })
            {
                var p = V(n, Xlsx()).Single();
                Afirmar.Verdad(p.Causa.Contains(".xlsx") && p.Arreglo.Contains(".xlsx"), n + ": " + p.Texto);
            }
        });
        test("Archivo subido: vacío, y más grande que el máximo configurado (dice cuánto pesa y cuál es el límite)", () =>
        {
            Afirmar.Verdad(V("a.xlsx", Array.Empty<byte>()).Single().Causa.Contains("vacío"), "vacío");
            var libro = Xlsx();
            var p = V("a.xlsx", libro, 1000).Single();
            Afirmar.Verdad(libro.Length > 1000, "el libro de prueba pesa más que el límite"); Afirmar.Verdad(p.Causa.Contains("pesa") && p.Causa.Contains("máximo") && p.Arreglo.Contains("Configuración"), p.Texto);
            Afirmar.Igual(0, V("a.xlsx", libro, libro.Length).Count); // justo en el límite pasa
        });
        test("Archivo subido: un .xlsx con vbaProject.bin adentro se rechaza por las macros aunque se llame .xlsx", () =>
        {
            var conMacros = Zip(z =>
            {
                using var origen = new ZipArchive(new MemoryStream(Xlsx()), ZipArchiveMode.Read);
                foreach (var e in origen.Entries) { using var s = e.Open(); using var ms = new MemoryStream(); s.CopyTo(ms); Entrada(z, e.FullName, ms.ToArray()); }
                Entrada(z, "xl/vbaProject.bin", new byte[] { 1, 2, 3 });
            });
            var p = V("ventas.xlsx", conMacros).Single();
            Afirmar.Verdad(p.Causa.Contains("macros") && p.Causa.Contains("vbaProject"), p.Texto);
        });
        test("Archivo subido: un libro protegido con contraseña (contenedor OLE) se rechaza y dice cómo quitarla", () =>
        {
            var ole = new byte[2048]; new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }.CopyTo(ole, 0);
            var p = V("protegido.xlsx", ole).Single();
            Afirmar.Verdad(p.Causa.Contains("contraseña") && p.Arreglo.Contains("contraseña"), p.Texto);
        });
        test("Archivo subido: bytes que no son un libro (texto, ZIP sin libro, ZIP dañado) se rechazan como dañados", () =>
        {
            Afirmar.Verdad(V("a.xlsx", System.Text.Encoding.UTF8.GetBytes("hola, esto no es un excel")).Single().Causa.Contains("dañado"), "texto");
            var sinLibro = Zip(z => Entrada(z, "datos.txt", new byte[] { 1 }));
            Afirmar.Verdad(V("a.xlsx", sinLibro).Single().Causa.Contains("no tiene un libro de Excel"), "ZIP sin xl/workbook.xml");
            var daniado = Xlsx(); Array.Clear(daniado, daniado.Length - 40, 40); // se pierde el directorio central del ZIP
            Afirmar.Verdad(V("a.xlsx", daniado).Single().Causa.Contains("dañado"), "ZIP dañado");
            Afirmar.Verdad(V("a.xlsx", new byte[] { 0x50, 0x4B }).Single().Causa.Contains("dañado"), "demasiado corto");
        });
        test("Archivo subido: un ZIP chico que descomprime a cientos de MB («zip bomb») se rechaza sin abrir el libro", () =>
        {
            var bomba = Zip(z =>
            {
                Entrada(z, "xl/workbook.xml", new byte[] { 1 });
                var e = z.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.SmallestSize);
                using var s = e.Open(); var bloque = new byte[1024 * 1024];
                for (var i = 0; i < 450; i++) s.Write(bloque, 0, bloque.Length);
            });
            Afirmar.Verdad(bomba.Length < Max, "comprimido es chico (" + bomba.Length + " bytes)");
            var p = V("bomba.xlsx", bomba).Single();
            Afirmar.Verdad(p.Causa.Contains("descomprimido"), p.Texto);
        });
        test("Archivo subido: el nombre se muestra sin la ruta (no se filtra la carpeta del usuario) y sin nombre igual se rechaza", () =>
        {
            var p = V(@"C:\Users\alguien\Escritorio\ventas.xlsm", Xlsx()).Single();
            Afirmar.Verdad(p.Donde.Contains("ventas.xlsm") && !p.Donde.Contains("alguien"), p.Donde);
            Afirmar.Verdad(ArchivoSubido.Validar(null, new MemoryStream(Xlsx()), Max).Single().Causa.Contains(".xlsx"), "sin nombre");
        });
    }
}
