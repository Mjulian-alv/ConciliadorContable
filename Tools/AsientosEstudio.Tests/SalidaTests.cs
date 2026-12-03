// Fecha: 19/11/2026 - TAREA: 00180 - Linea: 6 - Plan de salida y generador del TXT con libros armados en el test: orden, numeración sin huecos, formato exacto de línea
// (11 columnas, CRLF, cp1252/UTF-8, coma decimal), fechas, validaciones globales y nombre sugerido.
using System.Text;
using AsientosEstudio.Core;

static class SalidaTests
{
    static readonly Mes May = new(2026, 5), Jun = new(2026, 6), Feb28 = new(2026, 2), Feb29 = new(2028, 2);

    static LineaLeida L(int fila, string cod, string nombre, decimal d = 0, decimal h = 0) => new(fila, cod, nombre, d, h);

    static AsientoLeido A(string hoja, int filaEnc, Mes? mes, string concepto, params LineaLeida[] lineas) =>
        new() { Hoja = hoja, Mes = mes, Titulo = concepto, Concepto = concepto, Estado = EstadoAsiento.Registrable, FilaEncabezado = filaEnc, Lineas = lineas };

    static AsientoLeido Con(AsientoLeido a, EstadoAsiento e) =>
        new() { Hoja = a.Hoja, Mes = a.Mes, Titulo = a.Titulo, Concepto = a.Concepto, Estado = e, FilaEncabezado = a.FilaEncabezado, Lineas = a.Lineas };

    // Un asiento que cuadra: 100 al Debe, 100 al Haber.
    static AsientoLeido Ok(string hoja, int fila, Mes mes, string concepto = "Concepto") =>
        A(hoja, fila, mes, concepto, L(fila + 2, "1.01.01.001", "CAJA", d: 100m), L(fila + 3, "2.01.01.001", "PROVEEDORES", h: 100m));

    /// <summary>El orden de las hojas es el orden de aparición en el argumento.</summary>
    static LibroLeido Libro(params AsientoLeido[] asientos) => new()
    {
        Tipo = TipoPlanilla.Bancos, Nombre = "x.xlsx", HashExcel = new string('0', 64),
        Hojas = asientos.GroupBy(a => a.Hoja).Select((g, i) => new HojaLeida { Nombre = g.Key, Orden = i, Asientos = g.ToList() }).ToList(),
    };

    static ResultadoTxt Gen(LibroLeido l, OpcionesTxt? o = null, OpcionesValidacion? v = null) => GeneradorTxt.Generar(l, Validador.Validar(l, v), o);

    static string[] Filas(ResultadoTxt r) => r.Texto!.Split("\r\n", StringSplitOptions.None);

    public static void Run(Action<string, Action> test)
    {
        test("TXT: una línea por movimiento con 11 columnas (10 tabuladores), las 5 últimas vacías, y sin fila de títulos", () =>
        {
            var r = Gen(Libro(A("BBVA", 2, May, "05-2026-BBVA", L(4, "2.01.01.003", "CHEQUES DIFERIDOS", d: 1398900661.60m), L(5, "1.01.01.007", "A BBVA", h: 1398900661.60m))));
            Afirmar.Verdad(r.Ok, "validaciones");
            var f = Filas(r);
            Afirmar.Igual(3, f.Length); Afirmar.Igual("", f[2]); // dos líneas y el cierre vacío de después del último CRLF
            Afirmar.Igual("31/05/2026\t0001\t2.01.01.003\t1398900661,60\t0,00\t05-2026-BBVA\t\t\t\t\t", f[0]);
            Afirmar.Igual("31/05/2026\t0001\t1.01.01.007\t0,00\t1398900661,60\t05-2026-BBVA\t\t\t\t\t", f[1]);
            Afirmar.Verdad(f.Take(2).All(x => x.Count(c => c == '\t') == 10 && x.Split('\t').Length == 11), "11 columnas");
            Afirmar.Igual(2, r.Lineas);
        });
        test("TXT: fin de línea CRLF en todas las líneas, también en la última, y ningún LF suelto", () =>
        {
            var r = Gen(Libro(Ok("H", 2, May)));
            Afirmar.Verdad(r.Texto!.EndsWith("\r\n"), "termina en CRLF");
            Afirmar.Igual(r.Texto!.Count(c => c == '\n'), r.Texto!.Count(c => c == '\r'), "cada LF tiene su CR");
            Afirmar.Igual(2, r.Texto!.Count(c => c == '\n'));
        });
        test("TXT: importes con coma decimal, 2 decimales y sin separador de miles, también con otra cultura; el cero es «0,00»", () =>
        {
            Afirmar.Igual("1398900661,60", GeneradorTxt.Importe(1398900661.6m)); Afirmar.Igual("0,00", GeneradorTxt.Importe(0m));
            Afirmar.Igual("0,05", GeneradorTxt.Importe(0.05m)); Afirmar.Igual("44074058175,97", GeneradorTxt.Importe(44074058175.97m)); Afirmar.Igual("-12,50", GeneradorTxt.Importe(-12.5m));
            var antes = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                foreach (var c in new[] { "es-AR", "en-US", "de-DE", "fr-FR" })
                {
                    System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(c);
                    Afirmar.Igual("1398900661,60", GeneradorTxt.Importe(1398900661.6m), c);
                    Afirmar.Igual("05/02/2026", GeneradorTxt.Fecha(new DateTime(2026, 2, 5), FormatoFechaTxt.DdMmAaaa), c);
                }
            }
            finally { System.Globalization.CultureInfo.CurrentCulture = antes; }
        });
        test("TXT: las líneas salen con el redondeo half-up de su origen (nunca double) y se informa lo que no cuadra sin ajustarlo", () =>
        {
            // Debe 100,005 → 100,01 (half-up); Haber 100,004 → 100,00: queda 0,01 de diferencia que se INFORMA (A5) y no se arregla.
            var l = Libro(A("H", 2, May, "C", L(4, "1.1", "X", d: 100.005m), L(5, "1.2", "Y", h: 100.004m)));
            var r = Gen(l); var f = Filas(r);
            Afirmar.Verdad(r.Ok, "no bloquea"); Afirmar.Igual("31/05/2026\t0001\t1.1\t100,01\t0,00\tC\t\t\t\t\t", f[0]); Afirmar.Igual("31/05/2026\t0001\t1.2\t0,00\t100,00\tC\t\t\t\t\t", f[1]);
            Afirmar.Igual(0.01m, r.Plan.Diferencia);
            Afirmar.Verdad(r.Validaciones.First(v => v.Nombre.StartsWith("Total Debe")).Detalle.Contains("sin ajustar"), "lo dice");
        });
        test("TXT: una línea sin código sale con la columna de cuenta vacía (A1) y el archivo se genera igual", () =>
        {
            var r = Gen(Libro(A("COMAFI", 2, May, "05-2026-COMAFI", L(4, "", "COMAFI BURSATIL", d: 500m), L(5, "1.01.01.001", "BANCO", h: 500m))));
            Afirmar.Verdad(r.Ok, "se genera"); Afirmar.Igual("31/05/2026\t0001\t\t500,00\t0,00\t05-2026-COMAFI\t\t\t\t\t", Filas(r)[0]);
        });
        test("TXT: el código con comas sale normalizado con puntos (A2)", () =>
        {
            var r = Gen(Libro(A("COMPRAS", 2, May, "Caja", L(4, "4,01,05,050", "ASSAL", d: 179067.47m), L(5, "1.1", "CAJA", h: 179067.47m))));
            Afirmar.Igual("31/05/2026\t0001\t4.01.05.050\t179067,47\t0,00\tCaja\t\t\t\t\t", Filas(r)[0]);
        });
        test("TXT: Windows-1252 por defecto (é = 0xE9, ñ = 0xF1) y UTF-8 si se configura (é = C3 A9), sin BOM", () =>
        {
            var l = Libro(A("H", 2, May, "Liquidación de sueldos y año de Pérez", L(4, "1.1", "X", d: 5m), L(5, "1.2", "Y", h: 5m)));
            var ansi = Gen(l); var utf = Gen(l, new OpcionesTxt { Codificacion = CodificacionTxt.Utf8 });
            Afirmar.Verdad(ansi.Bytes!.Contains((byte)0xE9) && ansi.Bytes!.Contains((byte)0xF1) && !ansi.Bytes!.Contains((byte)0xC3), "ANSI");
            Afirmar.Verdad(utf.Bytes!.Contains((byte)0xC3) && !utf.Bytes!.Contains((byte)0xE9), "UTF-8");
            Afirmar.Verdad(!(utf.Bytes![0] == 0xEF && utf.Bytes[1] == 0xBB), "sin BOM");
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            Afirmar.Igual(ansi.Texto!, Encoding.GetEncoding(1252).GetString(ansi.Bytes!)); Afirmar.Igual(utf.Texto!, Encoding.UTF8.GetString(utf.Bytes!));
            Afirmar.Igual(0, ansi.LineasConCaracteresReemplazados);
        });
        test("TXT: un carácter que Windows-1252 no tiene sale como «?» y se cuenta para avisarlo", () =>
        {
            var r = Gen(Libro(A("H", 2, May, "Pago Ω", L(4, "1.1", "X", d: 5m), L(5, "1.2", "Y", h: 5m))));
            Afirmar.Igual(2, r.LineasConCaracteresReemplazados); Afirmar.Verdad(r.Texto!.Contains("Pago ?") || r.Texto!.Contains("Pago Ω"), "texto");
            Afirmar.Verdad(Encoding.GetEncoding(1252).GetString(r.Bytes!).Contains("Pago ?"), "en los bytes sale «?»");
            Afirmar.Igual(0, Gen(Libro(A("H", 2, May, "Pago Ω", L(4, "1.1", "X", d: 5m), L(5, "1.2", "Y", h: 5m))), new OpcionesTxt { Codificacion = CodificacionTxt.Utf8 }).LineasConCaracteresReemplazados);
        });
        test("TXT: un tabulador o salto de línea dentro de un texto no rompe las 11 columnas", () =>
        {
            var r = Gen(Libro(A("H", 2, May, "Pago\ta\r\nproveedor", L(4, "1.1", "X", d: 5m), L(5, "1.2", "Y", h: 5m))));
            Afirmar.Verdad(Filas(r).Take(2).All(x => x.Count(c => c == '\t') == 10), "10 tabuladores"); Afirmar.Verdad(r.Texto!.Contains("Pago a  proveedor"), "limpiado");
        });
        test("Fechas: último día real del mes, con febrero bisiesto y no bisiesto, y formato aaaammdd configurable", () =>
        {
            var r = Gen(Libro(Ok("H", 2, Feb28), Ok("H", 10, Feb29), Ok("H", 20, May)));
            Afirmar.Igual("28/02/2026,31/05/2026,29/02/2028", string.Join(",", r.Plan.Asientos.Select(a => GeneradorTxt.Fecha(a.Fecha, FormatoFechaTxt.DdMmAaaa))));
            var iso = Gen(Libro(Ok("H", 2, Feb29)), new OpcionesTxt { FormatoFecha = FormatoFechaTxt.AaaaMmDd });
            Afirmar.Verdad(Filas(iso)[0].StartsWith("20280229\t0001\t"), Filas(iso)[0]);
            Afirmar.Verdad(r.Validaciones.First(v => v.Nombre == "Fechas válidas").Ok, "fechas válidas");
        });
        test("Orden: por mes, luego por hoja (en el orden del Excel) y luego por aparición, mezclando meses entre hojas", () =>
        {
            var l = Libro(
                Ok("MUNICIPAL", 2, May, "M-may-1"), Ok("MUNICIPAL", 10, Jun, "M-jun-1"),     // MUNICIPAL va primero en el Excel
                Ok("BBVA", 2, Jun, "B-jun-1"), Ok("BBVA", 10, May, "B-may-1"), Ok("BBVA", 20, May, "B-may-2"));
            var r = Gen(l);
            Afirmar.Igual("M-may-1,B-may-1,B-may-2,M-jun-1,B-jun-1", string.Join(",", r.Plan.Asientos.Select(a => a.Concepto)));
        });
        test("Numeración: correlativa en todo el archivo, sin reiniciar entre meses ni hojas, y los informativos, vacíos y fuera de mes no consumen número", () =>
        {
            var l = Libro(
                Ok("BBVA", 2, May, "a"), Con(Ok("BBVA", 10, May, "info"), EstadoAsiento.InformativoExcluido), Ok("BBVA", 20, May, "b"),
                Con(Ok("BBVA", 30, Jun, "vacio"), EstadoAsiento.VacioOmitido), Con(Ok("BBVA", 40, Jun, "ant"), EstadoAsiento.NoSeRegistra), Ok("BBVA", 50, Jun, "c"),
                Ok("MUNICIPAL", 2, May, "d"), Ok("MUNICIPAL", 10, Jun, "e"));
            var r = Gen(l);
            Afirmar.Igual("a=1,b=2,d=3,c=4,e=5", string.Join(",", r.Plan.Asientos.Select(a => a.Concepto + "=" + a.Numero)));
            Afirmar.Verdad(r.Validaciones.First(v => v.Nombre == "Numeración correlativa").Ok, "numeración");
            Afirmar.Igual("0001,0001,0002,0002,0003,0003,0004,0004,0005,0005", string.Join(",", Filas(r).Take(10).Select(x => x.Split('\t')[1])));
        });
        test("Numeración: todas las líneas de un asiento llevan el mismo número, con 4 dígitos", () =>
        {
            var l = Libro(A("H", 2, May, "uno", L(4, "1.1", "X", d: 30m), L(5, "1.2", "Y", d: 20m), L(6, "1.3", "Z", h: 50m)), Ok("H", 10, May, "dos"));
            var n = Filas(Gen(l)).Where(x => x.Length > 0).Select(x => x.Split('\t')[1]).ToList();
            Afirmar.Igual("0001,0001,0001,0002,0002", string.Join(",", n));
        });
        test("Numeración: la alternativa «reinicia por fecha» vuelve a 0001 en cada mes", () =>
        {
            var l = Libro(Ok("BBVA", 2, May, "a"), Ok("BBVA", 10, May, "b"), Ok("BBVA", 20, Jun, "c"), Ok("MUNICIPAL", 2, Jun, "d"));
            var r = Gen(l, new OpcionesTxt { Numeracion = NumeracionAsientos.ReiniciaPorFecha });
            Afirmar.Igual("a=1,b=2,c=1,d=2", string.Join(",", r.Plan.Asientos.Select(a => a.Concepto + "=" + a.Numero))); Afirmar.Verdad(r.Ok, "validaciones");
        });
        test("Selección de meses: el TXT solo lleva los meses elegidos y la numeración empieza en 0001 para el primero que sale", () =>
        {
            var l = Libro(Ok("H", 2, May, "mayo"), Ok("H", 10, Jun, "junio"));
            var r = Gen(l, v: new OpcionesValidacion { Meses = new HashSet<Mes> { Jun } });
            Afirmar.Igual("junio=1", string.Join(",", r.Plan.Asientos.Select(a => a.Concepto + "=" + a.Numero))); Afirmar.Verdad(Filas(r)[0].StartsWith("30/06/2026\t0001\t"), Filas(r)[0]);
        });
        test("Opción: la fila de títulos se agrega arriba y no cuenta como movimiento", () =>
        {
            var r = Gen(Libro(Ok("H", 2, May)), new OpcionesTxt { FilaDeTitulos = true });
            var f = Filas(r);
            Afirmar.Igual(11, f[0].Split('\t').Length); Afirmar.Verdad(f[0].StartsWith("Fecha\tNúmero de asiento\t"), f[0]); Afirmar.Igual(3, r.Lineas); Afirmar.Verdad(r.Ok, "validaciones con títulos");
            Afirmar.Verdad(f[1].StartsWith("31/05/2026\t0001"), f[1]);
        });
        test("Bloqueantes: con una alerta bloqueante sin resolver no se genera; aceptándola sí, y el asiento sale como vino", () =>
        {
            var l = Libro(A("H", 2, May, "C", L(4, "1.1", "X", d: 100m), L(5, "1.2", "Y", h: 99.5m)));
            Afirmar.Verdad(Validador.Validar(l).HayBloqueantes, "bloquea");
            var lanzo = false; try { Gen(l); } catch (InvalidOperationException) { lanzo = true; }
            Afirmar.Verdad(lanzo, "se niega a generar");
            var ok = Gen(l, v: new OpcionesValidacion { Aceptaciones = new[] { new DecisionAceptar("A6", new ClaveAsiento("H", 2), "M. Julián") } });
            Afirmar.Verdad(ok.Ok && ok.Bytes is not null, "aceptada: genera"); Afirmar.Igual(0.5m, ok.Plan.Diferencia);
            Afirmar.Verdad(ok.Validaciones.First(v => v.Nombre.StartsWith("Total Debe")).Ok, "la diferencia está explicada por la alerta A6");
        });
        // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 6 - Regresión pedida por Codex en la revisión 1: aun aceptando un descuadre, cada importe del TXT es el del origen redondeado half-up
        // por línea. La herramienta informa los centavos y nunca los compensa.
        test("TXT sin ajuste de centavos: aceptando un descuadre cada importe sale con el redondeo half-up de su origen, línea por línea", () =>
        {
            // Debe 100,005 → 100,01 · Debe 0,004 → 0,00 · Haber 100,014 → 100,01 · Haber 0,005 → 0,01 (half-up, no «al par»): el asiento queda descuadrado y se acepta tal cual.
            var l = Libro(A("H", 2, May, "C", L(4, "1.1", "X", d: 100.005m), L(5, "1.2", "Y", d: 0.004m), L(6, "2.1", "Z", h: 100.014m), L(7, "2.2", "W", h: 0.005m), L(8, "2.3", "V", h: 3m)));
            var r = Gen(l, v: new OpcionesValidacion { Aceptaciones = new[] { new DecisionAceptar("A6", new ClaveAsiento("H", 2), "M. Julián") } });
            Afirmar.Verdad(r.Ok && r.Texto is not null, "genera");
            var importes = Filas(r).Where(f => f.Length > 0).Select(f => f.Split('\t')).Select(c => (c[3], c[4])).ToArray();
            Afirmar.Igual("100,01|0,00;0,00|0,00;0,00|100,01;0,00|0,01;0,00|3,00", string.Join(";", importes.Select(i => i.Item1 + "|" + i.Item2)));
            Afirmar.Igual(100.01m + 0.00m, r.Plan.TotalDebe); Afirmar.Igual(100.01m + 0.01m + 3m, r.Plan.TotalHaber); // los totales son la suma de lo escrito: sin compensar
        });
        test("Asiento sin mes (M1): bloquea y no se puede aceptar, porque sin mes no hay fecha", () =>
        {
            var l = Libro(A("H", 2, null, "C", L(4, "1.1", "X", d: 5m), L(5, "1.2", "Y", h: 5m)));
            var r = Validador.Validar(l, new OpcionesValidacion { Aceptaciones = new[] { new DecisionAceptar("M1", new ClaveAsiento("H", 2), "M. Julián") } });
            Afirmar.Verdad(r.HayBloqueantes && r.De("M1").Single().Resolucion == ResolucionAlerta.Ninguna, "sigue bloqueando");
        });
        test("Validaciones globales: un asiento descuadrado SIN alerta que lo explique frena la entrega de bytes", () =>
        {
            var o = A("H", 2, May, "C", L(4, "1.1", "X", d: 100m), L(5, "1.2", "Y", h: 90m));
            var calc = new AsientoCalculado { Origen = o, Estado = EstadoVista.Ok, Lineas = o.Lineas.Select(x => new LineaCalculada(x, x.Codigo, x.Debe, x.Haber)).ToList() };
            var libro = Libro(o);
            var r = GeneradorTxt.Generar(libro, new ResultadoValidacion { Asientos = new[] { calc }, Alertas = Array.Empty<Alerta>() });
            Afirmar.Verdad(!r.Ok && r.Bytes is null && r.Texto is null, "no se entrega archivo");
            Afirmar.Verdad(r.Validaciones.First(v => v.Nombre.StartsWith("Total Debe")).Detalle.Contains("sin ninguna alerta"), "dice por qué");
        });
        test("Validaciones globales: sin asientos registrables no hay archivo y lo dice", () =>
        {
            var r = Gen(Libro(Con(Ok("H", 2, May), EstadoAsiento.VacioOmitido)));
            Afirmar.Verdad(!r.Ok && r.Bytes is null, "sin archivo"); Afirmar.Verdad(!r.Validaciones.First(v => v.Nombre == "Hay asientos para generar").Ok, "lo informa");
        });
        test("Hash: el SHA-256 del TXT es el de sus bytes, es estable y cambia si cambia el contenido", () =>
        {
            var a = Gen(Libro(Ok("H", 2, May, "x"))); var b = Gen(Libro(Ok("H", 2, May, "x"))); var c = Gen(Libro(Ok("H", 2, May, "y")));
            Afirmar.Igual(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(a.Bytes!)).ToLowerInvariant(), a.HashTxt!);
            Afirmar.Igual(a.HashTxt!, b.HashTxt!); Afirmar.Verdad(a.HashTxt != c.HashTxt, "cambia");
        });
        test("Nombre sugerido: «<origen> <mes desde> a <mes hasta>.txt», sin extensión doble ni caracteres inválidos", () =>
        {
            Afirmar.Igual("BANCOS FCE 2027 05-2026 a 08-2026.txt", GeneradorTxt.NombreSugerido("BANCOS FCE 2027.xlsx", May, new Mes(2026, 8)));
            Afirmar.Igual("ASIENTO DEVENGAMIENTOS 06-2026.txt", GeneradorTxt.NombreSugerido("ASIENTO DEVENGAMIENTOS.xlsx", Jun, Jun));
            Afirmar.Igual("a_b 05-2026.txt", GeneradorTxt.NombreSugerido("a:b.xlsx", May, May)); Afirmar.Igual("Asientos 05-2026.txt", GeneradorTxt.NombreSugerido("", May, May));
        });
    }
}
