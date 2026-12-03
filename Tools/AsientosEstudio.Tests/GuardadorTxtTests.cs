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
        // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 6 - Pruebas de la revisión 1 de Codex (hallazgo 4): pisar vale solo para la versión que el usuario vio.
        test("Guardar: el conflicto informa la versión del archivo existente y pisar con esa versión funciona", () => ConCarpeta(c =>
        {
            File.WriteAllBytes(Path.Combine(c, "a.txt"), B("original"));
            var conflicto = GuardadorTxt.Guardar(c, "a.txt", B("nuevo"));
            Afirmar.Verdad(conflicto.VersionVista is { Existe: true, Tamano: 8 }, "versión vista");
            var r = GuardadorTxt.Guardar(c, "a.txt", B("nuevo"), SiYaExiste.Pisar, conflicto.VersionVista);
            Afirmar.Verdad(r.Ok && !r.Cambio, r.Error ?? ""); Afirmar.Igual("nuevo", File.ReadAllText(Path.Combine(c, "a.txt")));
        }));
        test("Guardar: si otro cambió el archivo después del aviso NO se pisa, se avisa que cambió y su versión nueva queda intacta", () => ConCarpeta(c =>
        {
            var ruta = Path.Combine(c, "a.txt");
            File.WriteAllBytes(ruta, B("original"));
            var vista = GuardadorTxt.Guardar(c, "a.txt", B("x")).VersionVista;
            File.WriteAllBytes(ruta, B("lo que guardó otra persona")); // otro usuario guarda en el medio
            var r = GuardadorTxt.Guardar(c, "a.txt", B("nuevo"), SiYaExiste.Pisar, vista);
            Afirmar.Verdad(!r.Ok && r.Cambio && r.YaExistia && r.Error!.Contains("cambió"), r.Error ?? ""); Afirmar.Igual("lo que guardó otra persona", File.ReadAllText(ruta));
            Afirmar.Verdad(r.VersionVista is { } nueva && nueva != vista, "informa la versión nueva, para volver a confirmar");
            var otra = GuardadorTxt.Guardar(c, "a.txt", B("nuevo"), SiYaExiste.Pisar, r.VersionVista); // con la versión nueva ya confirmada, sí
            Afirmar.Verdad(otra.Ok, otra.Error ?? ""); Afirmar.Igual("nuevo", File.ReadAllText(ruta));
            Afirmar.Igual(1, Directory.GetFileSystemEntries(c).Length, "sin temporales");
        }));
        // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 6 - Revisión 2 de Codex (hallazgo 3): el reemplazo también comprueba la versión después de escribir el temporal.
        test("Guardar: la versión se comprueba también justo antes del reemplazo (aquí con la versión observada ya vieja, sin que cambie nada durante el guardado)", () => ConCarpeta(c =>
        {
            var ruta = Path.Combine(c, "a.txt");
            File.WriteAllBytes(ruta, B("original"));
            var vista = GuardadorTxt.Version(c, "a.txt");
            File.WriteAllBytes(ruta, B("cambiado por otra persona")); // de otro largo: la versión es tamaño + fecha de escritura, y dos escrituras seguidas pueden compartir fecha
            var r = GuardadorTxt.Guardar(c, "a.txt", new byte[1024], SiYaExiste.Pisar, vista);
            Afirmar.Verdad(!r.Ok && r.Cambio, r.Error ?? ""); Afirmar.Igual("cambiado por otra persona", File.ReadAllText(ruta)); Afirmar.Igual(1, Directory.GetFileSystemEntries(c).Length, "sin temporales");
        }));
        test("Guardar: si el archivo desapareció después del aviso tampoco se pisa a ciegas (la versión cambió)", () => ConCarpeta(c =>
        {
            File.WriteAllBytes(Path.Combine(c, "a.txt"), B("original"));
            var vista = GuardadorTxt.Guardar(c, "a.txt", B("x")).VersionVista;
            File.Delete(Path.Combine(c, "a.txt"));
            var r = GuardadorTxt.Guardar(c, "a.txt", B("nuevo"), SiYaExiste.Pisar, vista);
            Afirmar.Verdad(!r.Ok && r.Cambio, r.Error ?? ""); Afirmar.Verdad(!File.Exists(Path.Combine(c, "a.txt")), "no escribió");
        }));
        test("Guardar: varios guardados a la vez con «otro nombre» sobre el mismo destino no se pisan entre sí ni se pierden", () => ConCarpeta(c =>
        {
            File.WriteAllBytes(Path.Combine(c, "a.txt"), B("original"));
            var rutas = new System.Collections.Concurrent.ConcurrentBag<string>();
            Parallel.For(0, 10, i => { var r = GuardadorTxt.Guardar(c, "a.txt", B("contenido " + i), SiYaExiste.OtroNombre); if (r.Ok) rutas.Add(r.Ruta!); });
            Afirmar.Igual(10, rutas.Distinct().Count(), "cada uno quedó en su propio archivo");
            Afirmar.Igual("original", File.ReadAllText(Path.Combine(c, "a.txt"))); Afirmar.Igual(11, Directory.GetFileSystemEntries(c).Length, "original + 10 y ningún temporal");
            Afirmar.Igual(10, rutas.Select(File.ReadAllText).Distinct().Count(), "los 10 contenidos distintos están");
        }));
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
