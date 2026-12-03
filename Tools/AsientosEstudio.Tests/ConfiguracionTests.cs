// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 8 - Configuración tipada: valores de fábrica, ida y vuelta por clave/valor, valores rotos, validación y «Probar carpeta».
using AsientosEstudio.Core;

static class ConfiguracionTests
{
    static string CarpetaTemporal()
    {
        var c = Path.Combine(Path.GetTempPath(), "asientos-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(c);
        return c;
    }

    public static void Run(Action<string, Action> test)
    {
        test("Configuración: los valores de fábrica son los del prompt (cp1252, dd/mm/aaaa, correlativo global, sin títulos, 20 MB, carpeta del proceso manual)", () =>
        {
            var c = new ConfiguracionAsientos();
            Afirmar.Igual(CodificacionTxt.Windows1252, c.Codificacion); Afirmar.Igual(FormatoFechaTxt.DdMmAaaa, c.FormatoFecha);
            Afirmar.Igual(NumeracionAsientos.CorrelativoGlobal, c.Numeracion); Afirmar.Verdad(!c.FilaDeTitulos, "sin fila de títulos"); Afirmar.Igual(20, c.TamanoMaximoMB);
            Afirmar.Igual(@"C:\DESARROLLOS CONTABLE\HOMOLOGADOR\ASIENTO CONTABLE ESTUDIO", c.CarpetaDestino); Afirmar.Igual(20L * 1024 * 1024, c.TamanoMaximoBytes);
            Afirmar.Verdad(c.Validar().Count == 0, "la configuración de fábrica es válida");
        });
        test("Configuración: ida y vuelta por clave y valor sin perder nada, con las seis claves", () =>
        {
            var c = new ConfiguracionAsientos
            {
                CarpetaDestino = @"C:\Salida\Estudio", Codificacion = CodificacionTxt.Utf8, FormatoFecha = FormatoFechaTxt.AaaaMmDd,
                Numeracion = NumeracionAsientos.ReiniciaPorFecha, FilaDeTitulos = true, TamanoMaximoMB = 50,
            };
            var pares = c.ComoPares();
            Afirmar.Igual("CarpetaDestino,Codificacion,FormatoFecha,Numeracion,FilaDeTitulos,TamanoMaximoMB", string.Join(",", pares.Keys));
            Afirmar.Igual(c, ConfiguracionAsientos.DesdePares(pares));
            Afirmar.Igual("utf8,aaaammdd,reinicia-por-fecha,1,50", string.Join(",", new[] { pares["Codificacion"], pares["FormatoFecha"], pares["Numeracion"], pares["FilaDeTitulos"], pares["TamanoMaximoMB"] }));
        });
        test("Configuración: una clave que falta o un valor que no se entiende toma el valor de fábrica, sin romper", () =>
        {
            var c = ConfiguracionAsientos.DesdePares(new Dictionary<string, string>
            {
                ["Codificacion"] = "ebcdic", ["FormatoFecha"] = "", ["Numeracion"] = "otra", ["FilaDeTitulos"] = "si", ["TamanoMaximoMB"] = "-5", ["CarpetaDestino"] = "   ",
            });
            Afirmar.Igual(new ConfiguracionAsientos(), c);
            Afirmar.Igual(new ConfiguracionAsientos(), ConfiguracionAsientos.DesdePares(new Dictionary<string, string>()));
            Afirmar.Igual(20, ConfiguracionAsientos.DesdePares(new Dictionary<string, string> { ["TamanoMaximoMB"] = "999" }).TamanoMaximoMB); // más del tope
            Afirmar.Igual(7, ConfiguracionAsientos.DesdePares(new Dictionary<string, string> { ["TamanoMaximoMB"] = "7" }).TamanoMaximoMB);
        });
        test("Configuración: se convierte en las opciones del TXT que usa el generador", () =>
        {
            var o = new ConfiguracionAsientos { Codificacion = CodificacionTxt.Utf8, FormatoFecha = FormatoFechaTxt.AaaaMmDd, Numeracion = NumeracionAsientos.ReiniciaPorFecha, FilaDeTitulos = true }.ComoOpcionesTxt();
            Afirmar.Igual(CodificacionTxt.Utf8, o.Codificacion); Afirmar.Igual(FormatoFechaTxt.AaaaMmDd, o.FormatoFecha);
            Afirmar.Igual(NumeracionAsientos.ReiniciaPorFecha, o.Numeracion); Afirmar.Verdad(o.FilaDeTitulos, "títulos");
        });
        test("Configuración: valida la carpeta (vacía, con caracteres inválidos, relativa, demasiado larga) y el tamaño, diciendo campo, causa y arreglo", () =>
        {
            Afirmar.Igual("Carpeta de destino", new ConfiguracionAsientos { CarpetaDestino = "" }.Validar().Single().Campo);
            Afirmar.Verdad(new ConfiguracionAsientos { CarpetaDestino = @"C:\a*b" }.Validar().Any(p => p.Causa.Contains("caracteres")), "comodín");
            Afirmar.Verdad(new ConfiguracionAsientos { CarpetaDestino = @"carpeta\relativa" }.Validar().Any(p => p.Causa.Contains("ruta completa")), "relativa");
            Afirmar.Verdad(new ConfiguracionAsientos { CarpetaDestino = @"C:\" + new string('x', 401) }.Validar().Any(p => p.Causa.Contains("larga")), "larga");
            Afirmar.Verdad(new ConfiguracionAsientos { TamanoMaximoMB = 0 }.Validar().Any(p => p.Campo.Contains("Tamaño")), "tamaño 0");
            Afirmar.Verdad(new ConfiguracionAsientos { TamanoMaximoMB = 201 }.Validar().Any(p => p.Campo.Contains("Tamaño")), "tamaño > tope");
            Afirmar.Verdad(new ConfiguracionAsientos { CarpetaDestino = @"\\servidor\recurso\asientos" }.Validar().Count == 0, "una ruta de red es válida");
            var p1 = new ConfiguracionAsientos { CarpetaDestino = "" }.Validar().Single();
            Afirmar.Verdad(p1.Texto.Contains(p1.Causa) && p1.Texto.Contains(p1.Arreglo), "el texto trae causa y arreglo");
        });
        test("Probar carpeta: una carpeta que existe y se puede escribir pasa, y no deja basura", () =>
        {
            var c = CarpetaTemporal();
            try
            {
                var (ok, msg) = ConfiguracionAsientos.ProbarCarpeta(c);
                Afirmar.Verdad(ok, msg); Afirmar.Igual(0, Directory.GetFileSystemEntries(c).Length, "archivos que quedaron");
            }
            finally { Directory.Delete(c, true); }
        });
        test("Probar carpeta: una carpeta que no existe NO se crea y se dice qué hacer; vacía o nula también se informa", () =>
        {
            var c = Path.Combine(Path.GetTempPath(), "asientos-no-existe-" + Guid.NewGuid().ToString("N"));
            var (ok, msg) = ConfiguracionAsientos.ProbarCarpeta(c);
            Afirmar.Verdad(!ok && msg.Contains("no existe") && msg.Contains("Configuración"), msg); Afirmar.Verdad(!Directory.Exists(c), "no se creó");
            Afirmar.Verdad(!ConfiguracionAsientos.ProbarCarpeta("").Ok && !ConfiguracionAsientos.ProbarCarpeta(null).Ok, "vacía");
        });
    }
}
