// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 6 - Guardado del TXT en la carpeta de destino: no pisa sin confirmar, otro nombre, escritura atómica y nombres que no se salen de la carpeta.
using AsientosEstudio.Core;

static class GuardadorTxtTests
{
    static void ConCarpeta(Action<string> prueba)
    {
        var c = Path.Combine(Path.GetTempPath(), "asientos-guardar-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(c);
        try { prueba(c); } finally { Directory.Delete(c, true); }
    }

    static byte[] B(string s) => System.Text.Encoding.UTF8.GetBytes(s);

    public static void Run(Action<string, Action> test)
    {
        test("Guardar: un archivo nuevo se escribe con exactamente esos bytes y no queda ningún temporal", () => ConCarpeta(c =>
        {
            var r = GuardadorTxt.Guardar(c, "BANCOS 05-2026 a 08-2026.txt", B("uno"));
            Afirmar.Verdad(r.Ok && !r.YaExistia && r.Error is null, r.Error ?? ""); Afirmar.Igual(Path.Combine(c, "BANCOS 05-2026 a 08-2026.txt"), r.Ruta!);
            Afirmar.Verdad(File.ReadAllBytes(r.Ruta!).SequenceEqual(B("uno")), "bytes");
            Afirmar.Igual(1, Directory.GetFileSystemEntries(c).Length, "entradas en la carpeta");
        }));
        test("Guardar: si ya existe NO se pisa por defecto, se avisa y el archivo original queda intacto", () => ConCarpeta(c =>
        {
            File.WriteAllBytes(Path.Combine(c, "a.txt"), B("original"));
            var r = GuardadorTxt.Guardar(c, "a.txt", B("nuevo"));
            Afirmar.Verdad(!r.Ok && r.YaExistia && r.Error!.Contains("no se pisa"), r.Error ?? "");
            Afirmar.Igual("original", File.ReadAllText(Path.Combine(c, "a.txt"))); Afirmar.Igual(1, Directory.GetFileSystemEntries(c).Length, "sin temporales");
        }));
        test("Guardar: confirmando, se pisa el existente", () => ConCarpeta(c =>
        {
            File.WriteAllBytes(Path.Combine(c, "a.txt"), B("original"));
            var r = GuardadorTxt.Guardar(c, "a.txt", B("nuevo"), SiYaExiste.Pisar);
            Afirmar.Verdad(r.Ok && r.YaExistia, r.Error ?? ""); Afirmar.Igual("nuevo", File.ReadAllText(Path.Combine(c, "a.txt"))); Afirmar.Igual(1, Directory.GetFileSystemEntries(c).Length, "sin temporales");
        }));
        test("Guardar: con «otro nombre» queda «… (2).txt», después «… (3).txt», y el original no se toca", () => ConCarpeta(c =>
        {
            File.WriteAllBytes(Path.Combine(c, "a.txt"), B("original"));
            var r2 = GuardadorTxt.Guardar(c, "a.txt", B("dos"), SiYaExiste.OtroNombre); var r3 = GuardadorTxt.Guardar(c, "a.txt", B("tres"), SiYaExiste.OtroNombre);
            Afirmar.Igual("a (2).txt", Path.GetFileName(r2.Ruta!)); Afirmar.Igual("a (3).txt", Path.GetFileName(r3.Ruta!));
            Afirmar.Igual("original", File.ReadAllText(Path.Combine(c, "a.txt"))); Afirmar.Igual("dos", File.ReadAllText(r2.Ruta!)); Afirmar.Igual("tres", File.ReadAllText(r3.Ruta!));
            Afirmar.Igual("a (4).txt", GuardadorTxt.NombreLibre(c, "a.txt")); Afirmar.Igual("b.txt", GuardadorTxt.NombreLibre(c, "b.txt"));
        }));
        test("Guardar: otro nombre sobre un archivo que no existe usa el nombre pedido", () => ConCarpeta(c =>
        {
            var r = GuardadorTxt.Guardar(c, "nuevo.txt", B("x"), SiYaExiste.OtroNombre);
            Afirmar.Verdad(r.Ok && !r.YaExistia && Path.GetFileName(r.Ruta!) == "nuevo.txt", r.Error ?? "");
        }));
        test("Guardar: una carpeta que no existe no se crea y se dice cómo arreglarlo", () =>
        {
            var c = Path.Combine(Path.GetTempPath(), "asientos-no-existe-" + Guid.NewGuid().ToString("N"));
            var r = GuardadorTxt.Guardar(c, "a.txt", B("x"));
            Afirmar.Verdad(!r.Ok && r.Error!.Contains("no existe") && r.Error.Contains("Configuración"), r.Error ?? ""); Afirmar.Verdad(!Directory.Exists(c), "no se creó");
        });
        test("Guardar: un nombre con carpetas, con «..» o con caracteres inválidos se rechaza y no escribe fuera de la carpeta", () => ConCarpeta(c =>
        {
            foreach (var n in new[] { @"..\fuera.txt", "../fuera.txt", @"sub\a.txt", @"C:\a.txt", "..", ".", "", "  ", "a|b.txt", "a?.txt" })
            {
                var r = GuardadorTxt.Guardar(c, n, B("x"));
                Afirmar.Verdad(!r.Ok && r.Error!.Contains("no es un nombre de archivo válido"), $"«{n}»: {r.Error}");
            }
            Afirmar.Igual(0, Directory.GetFileSystemEntries(c).Length, "no se escribió nada");
            Afirmar.Verdad(!File.Exists(Path.Combine(Path.GetDirectoryName(c)!, "fuera.txt")), "nada afuera");
        }));
    }
}
