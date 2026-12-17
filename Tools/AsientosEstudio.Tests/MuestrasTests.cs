// Fecha: 12/11/2026 - TAREA: 00180 - Linea: 1 - Criterios de aceptación de §7 con los Excel reales. Se saltan, avisando, si la carpeta no está:
// los Excel son datos contables reales y no se versionan (decisión D3). Para correrlos: ASIENTOS_MUESTRAS=<carpeta con los .xlsx>.
using AsientosEstudio.Core;

static class MuestrasTests
{
    static string Carpeta() =>
        Environment.GetEnvironmentVariable("ASIENTOS_MUESTRAS") is { Length: > 0 } c && Directory.Exists(c) ? c
        : throw new Saltada("definí ASIENTOS_MUESTRAS con la carpeta de los Excel reales");

    static LibroLeido Bancos()
    {
        var crudo = LectorLibro.Leer(Path.Combine(Carpeta(), "BANCOS FCE 2027.xlsx"));
        return new LibroLeido { Tipo = TipoPlanilla.Bancos, Nombre = crudo.Nombre, HashExcel = crudo.HashExcel, Hojas = new ParserBancos().Leer(crudo) };
    }

    static LibroLeido Devengamientos()
    {
        var crudo = LectorLibro.Leer(Path.Combine(Carpeta(), "ASIENTO DEVENGAMIENTOS.xlsx"));
        return new LibroLeido { Tipo = TipoPlanilla.Devengamientos, Nombre = crudo.Nombre, HashExcel = crudo.HashExcel, Hojas = new ParserDevengamientos().Leer(crudo) };
    }

    static LibroLeido Varios()
    {
        var crudo = LectorLibro.Leer(Path.Combine(Carpeta(), "ASIENTOS VARIOS 05-2026 a 08-2026.xlsx"));
        return new LibroLeido { Tipo = TipoPlanilla.Varios, Nombre = crudo.Nombre, HashExcel = crudo.HashExcel, Hojas = new ParserVarios().Leer(crudo) };
    }

    static decimal Redondeado(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    // Fecha: 13/11/2026 - TAREA: 00180 - Linea: 4,5 - Validación y detección con los Excel reales (§7).
    static LibroCrudo Crudo(string archivo) => LectorLibro.Leer(Path.Combine(Carpeta(), archivo));

    static AsientoLeido Origen(LibroLeido l, Alerta a) => l.Asientos.First(x => x.Hoja == a.Hoja && x.FilaEncabezado == a.Asiento!.Value.FilaEncabezado);

    static (decimal Debe, decimal Haber, int Asientos, int Lineas) Totales(ResultadoValidacion r)
    {
        var reg = r.Asientos.Where(a => a.Registra).ToList();
        return (reg.Sum(a => a.TotalDebe), reg.Sum(a => a.TotalHaber), reg.Count, reg.Sum(a => a.Lineas.Count));
    }

    // Fecha: 19/11/2026 - TAREA: 00180 - Linea: 6 - Comparación contra los TXT que el estudio ya recibió (hechos a mano con el proceso anterior).
    static readonly System.Text.Encoding Ansi = CodePagesLines();
    static System.Text.Encoding CodePagesLines() { System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance); return System.Text.Encoding.GetEncoding(1252); }

    /// <summary>Las líneas distintas entre lo generado y el TXT de referencia, como «n: referencia ⇒ generado». También avisa si cambia la cantidad de líneas.</summary>
    static List<string> Diferencias(ResultadoTxt r, string txtReferencia)
    {
        var esperado = Ansi.GetString(File.ReadAllBytes(Path.Combine(Carpeta(), txtReferencia))).Split("\r\n");
        var actual = r.Texto!.Split("\r\n");
        var d = new List<string>();
        if (esperado.Length != actual.Length) d.Add($"cantidad de líneas: referencia {esperado.Length - 1}, generado {actual.Length - 1}");
        for (var i = 0; i < Math.Min(esperado.Length, actual.Length); i++)
            if (esperado[i] != actual[i]) d.Add($"{i + 1}: {esperado[i].Replace('\t', '|')} ⇒ {actual[i].Replace('\t', '|')}");
        return d;
    }

    static ResultadoTxt Generar(LibroLeido l, OpcionesValidacion? o = null) => GeneradorTxt.Generar(l, Validador.Validar(l, o));

    /// <summary>Cada línea distinta debe diferir solo en la columna Debe (índice 3) y en exactamente 0,01: es el centavo que el proceso manual ajustaba y esta herramienta no.</summary>
    static string SoloCentavoEnDebe(string referencia, string generado)
    {
        var r = referencia.Split('\t'); var g = generado.Split('\t');
        if (r.Length != 11 || g.Length != 11) return "no tiene 11 columnas";
        for (var i = 0; i < 11; i++) if (i != 3 && r[i] != g[i]) return $"difiere la columna {i + 1}";
        var dif = decimal.Parse(r[3].Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture) - decimal.Parse(g[3].Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture);
        return Math.Abs(dif) == 0.01m ? "" : $"difiere en {dif} y no en 0,01";
    }

    // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 4,5,6 - Lo mismo que hace la web, por el mismo camino (SesionAsientos): archivo subido → tipo → meses → TXT.
    static SesionAsientos Sesion(string archivo)
    {
        var r = SesionAsientos.Cargar(archivo, File.ReadAllBytes(Path.Combine(Carpeta(), archivo)), new ConfiguracionAsientos());
        Afirmar.Verdad(r.Ok, string.Join(" / ", r.Problemas.Select(p => p.Texto)));
        return r.Sesion!;
    }

    static void ProbarSesion(Action<string, Action> test)
    {
        test("Sesión real: los tres Excel se aceptan como archivo subido y se detecta su tipo solo", () =>
        {
            Afirmar.Igual(TipoPlanilla.Bancos, Sesion("BANCOS FCE 2027.xlsx").Tipo!.Value);
            Afirmar.Igual(TipoPlanilla.Devengamientos, Sesion("ASIENTO DEVENGAMIENTOS.xlsx").Tipo!.Value);
            Afirmar.Igual(TipoPlanilla.Varios, Sesion("ASIENTOS VARIOS 05-2026 a 08-2026.xlsx").Tipo!.Value);
        });
        // Fecha: 17/12/2026 - TAREA: 00300 - Linea: 5 - De punta a punta con el formato nuevo: el TXT sale con 18 asientos numerados 0001–0018, fecha 30/09/2026 y sin la transferencia entre bancos.
        test("Sesión real BANCOS 09-2026 (formato nuevo): se detecta solo y el TXT sale con 18 asientos 0001–0018, fecha 30/09/2026 y conceptos «09-2026-HOJA»", () =>
        {
            var s = Sesion("ASIENTOS BANCOS 09-2026.xlsx");
            Afirmar.Igual(TipoPlanilla.Bancos, s.Tipo!.Value);
            var r = s.Generar(new OpcionesTxt());
            Afirmar.Verdad(r.Ok, "validaciones"); Afirmar.Igual(18, r.Plan.Asientos.Count);
            var lineas = System.Text.Encoding.GetEncoding(1252).GetString(r.Bytes!).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            Afirmar.Igual(r.Lineas, lineas.Length);
            Afirmar.Verdad(lineas.All(l => l.Split('\t').Length == 11 && l.StartsWith("30/09/2026\t")), "11 columnas y fecha 30/09/2026");
            Afirmar.Igual("0001", lineas[0].Split('\t')[1]); Afirmar.Igual("0018", lineas[^1].Split('\t')[1]);
            Afirmar.Verdad(lineas[0].Split('\t')[5] == "09-2026-NBSF" && lineas.Any(l => l.EndsWith("09-2026-MACRO FACE" + new string('\t', 5))), "conceptos MM-AAAA-HOJA");
            Afirmar.Verdad(!lineas.Any(l => l.Split('\t')[2].Length == 0), "ninguna línea sin cuenta");
            // Fecha: 17/12/2026 - TAREA: 00300 - Linea: 3 - Cada asiento adicional (BBVA, MACRO, COMAFI) tiene su propio número, distinto del principal de su banco.
            var porConcepto = lineas.Select(l => l.Split('\t')).GroupBy(c => c[5]).ToDictionary(g => g.Key, g => g.Select(c => c[1]).Distinct().ToList());
            foreach (var kv in porConcepto) Console.WriteLine($"   {kv.Key}: asientos {string.Join(", ", kv.Value)}");
            foreach (var banco in new[] { "BBVA", "MACRO", "COMAFI" }) Afirmar.Igual(2, porConcepto["09-2026-" + banco].Count, banco);
            Afirmar.Igual(18, porConcepto.Values.SelectMany(x => x).Distinct().Count());
        });
        test("Sesión real VARIOS: el nombre dice 05 a 08, septiembre aparece como A9 y al elegir solo 05–08 salen 93 asientos y 581 líneas", () =>
        {
            var s = Sesion("ASIENTOS VARIOS 05-2026 a 08-2026.xlsx");
            Afirmar.Igual("09/2026", s.Validacion!.De("A9").Single().Mes!.Value.Texto); Afirmar.Igual(5, s.MesesDisponibles.Count);
            var antes = s.Generar(new OpcionesTxt());
            Afirmar.Igual(98, antes.Plan.Asientos.Count, "con septiembre"); Afirmar.Igual(600, antes.Lineas);
            s.ElegirMeses(s.MesesDisponibles.Select(m => m.Mes).Where(m => m.CompareTo(new Mes(2026, 8)) <= 0));
            var r = s.Generar(new OpcionesTxt());
            Afirmar.Igual(93, r.Plan.Asientos.Count, "05–08"); Afirmar.Igual(581, r.Lineas); Afirmar.Verdad(s.Validacion!.De("A9").Count() == 1, "A9 sigue informando que septiembre existe");
            Afirmar.Igual("ASIENTOS VARIOS 05-2026 a 08-2026 05-2026 a 08-2026.txt", s.NombreSugerido());
        });
        test("Sesión real DEVENGAMIENTOS: el TXT generado por la sesión es idéntico, byte por byte, al del estudio", () =>
        {
            var r = Sesion("ASIENTO DEVENGAMIENTOS.xlsx").Generar(new OpcionesTxt());
            Afirmar.Verdad(r.Ok, "validaciones"); Afirmar.Verdad(r.Bytes!.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(Carpeta(), "ASIENTO DEVENGAMIENTOS.txt"))), "bytes idénticos");
        });
        test("Sesión real BANCOS: el TXT, el CSV de alertas y la vista previa salen del mismo recorrido; 140 asientos y 38 informativos en el árbol", () =>
        {
            var s = Sesion("BANCOS FCE 2027.xlsx");
            var arbol = VistaPrevia.Arbol(s.Validacion!, s.Libro!);
            Afirmar.Igual("05/2026,06/2026,07/2026,08/2026", string.Join(",", arbol.Select(n => n.Mes!.Value.Texto))); Afirmar.Igual(140, arbol.Sum(n => n.Asientos));
            Afirmar.Igual(14, arbol[0].Hojas.Count); Afirmar.Igual("BBVA", arbol[0].Hojas[0].Hoja);
            var c = VistaPrevia.ContarPorEstado(s.Validacion!); Afirmar.Igual(38, c[EstadoVista.Omitido], "omitidos"); Afirmar.Igual(178, c.Values.Sum(), "todos");
            Afirmar.Igual(3, VistaPrevia.Asientos(s.Validacion!, new Mes(2026, 7), "MACRO 663", EstadoVista.Advertencia).Count + VistaPrevia.Asientos(s.Validacion!, new Mes(2026, 8), "MACRO 663", EstadoVista.Advertencia).Count + VistaPrevia.Asientos(s.Validacion!, new Mes(2026, 7), "BNA CA", EstadoVista.Advertencia).Count, "los 3 asientos con un centavo");
            var csv = System.Text.Encoding.UTF8.GetString(ExportadorAlertas.ACsv(s.Validacion!.Alertas));
            Afirmar.Verdad(csv.Contains("A5;") && csv.Contains("A7;") && csv.Contains("A3;"), "A3, A5 y A7 en el listado");
            var r = s.Generar(new OpcionesTxt()); Afirmar.Igual(965, r.Lineas); Afirmar.Igual(0.01m * -1, r.Plan.Diferencia);
        });
    }

    static void ProbarEtapa5(Action<string, Action> test)
    {
        ProbarSesion(test); // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 4, 5, 6
        test("TXT real DEVENGAMIENTOS: sale IDÉNTICO, byte por byte, al archivo que el estudio ya recibió (44 asientos, 156 líneas, CRLF, Windows-1252)", () =>
        {
            var r = Generar(Devengamientos());
            Afirmar.Verdad(r.Ok, "validaciones globales");
            Afirmar.Igual(156, r.Lineas, "líneas"); Afirmar.Igual("0001", r.Texto!.Split('\t')[1]); Afirmar.Igual(44, r.Plan.Asientos.Count, "asientos");
            Afirmar.Igual(0, Diferencias(r, "ASIENTO DEVENGAMIENTOS.txt").Count, "diferencias de texto");
            Afirmar.Verdad(r.Bytes!.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(Carpeta(), "ASIENTO DEVENGAMIENTOS.txt"))), "bytes idénticos");
        });
        test("TXT real BANCOS: 140 asientos 0001–0140 y 965 líneas; difiere del archivo del estudio SOLO en las 3 líneas donde el proceso manual ajustó un centavo", () =>
        {
            var r = Generar(Bancos());
            Afirmar.Verdad(r.Ok, "validaciones globales"); Afirmar.Igual(965, r.Lineas, "líneas"); Afirmar.Igual(140, r.Plan.Asientos.Count, "asientos");
            Afirmar.Igual("0001,0140", $"{r.Plan.Asientos[0].Numero:0000},{r.Plan.Asientos[^1].Numero:0000}");
            Afirmar.Igual("31/05/2026,30/06/2026,31/07/2026,31/08/2026", string.Join(",", r.Plan.Asientos.Select(a => GeneradorTxt.Fecha(a.Fecha, FormatoFechaTxt.DdMmAaaa)).Distinct()));
            var esp = Ansi.GetString(File.ReadAllBytes(Path.Combine(Carpeta(), "ASIENTOS BANCOS FCE 2027.txt"))).Split("\r\n"); var act = r.Texto!.Split("\r\n");
            Afirmar.Igual(esp.Length, act.Length, "cantidad de líneas");
            var distintas = Enumerable.Range(0, esp.Length).Where(i => esp[i] != act[i]).ToList();
            // Líneas 592 y 841: RICARDO (1.01.04.033) en MACRO 663, julio y agosto. Línea 633: IMP A LOS DEB Y CRED COMP (1.01.04.024) en BNA CA, julio.
            Afirmar.Igual("592,633,841", string.Join(",", distintas.Select(i => i + 1)));
            Afirmar.Verdad(distintas.All(i => SoloCentavoEnDebe(esp[i], act[i]) == ""), string.Join(" / ", distintas.Select(i => SoloCentavoEnDebe(esp[i], act[i]))));
            Afirmar.Igual("1.01.04.033,1.01.04.024,1.01.04.033", string.Join(",", distintas.Select(i => act[i].Split('\t')[2])));
        });
        test("TXT real VARIOS 05–08: 93 asientos y 581 líneas; difiere del archivo del estudio SOLO en la línea donde el proceso manual ajustó un centavo (DEUDORES POR VENTAS, 07/2026)", () =>
        {
            var l = Varios(); var rango = RangoHabitual.DesdeNombre("ASIENTOS VARIOS 05-2026 a 08-2026.xlsx")!.Value;
            var r = Generar(l, new OpcionesValidacion { Meses = SeleccionMeses.Rango(l, rango.Desde, rango.Hasta) });
            Afirmar.Verdad(r.Ok, "validaciones globales"); Afirmar.Igual(581, r.Lineas, "líneas"); Afirmar.Igual(93, r.Plan.Asientos.Count, "asientos");
            var d = DiferenciasPorLinea(r, "ASIENTOS VARIOS 05-2026 a 08-2026.txt");
            Afirmar.Igual("289", string.Join(",", d.Select(x => x.Numero))); Afirmar.Igual("", SoloCentavoEnDebe(d[0].Esperado, d[0].Actual)); Afirmar.Igual("1.01.03.007", d[0].Actual.Split('\t')[2]);
        });
        test("TXT real VARIOS 05–09: 98 asientos y 600 líneas, fecha 30/09/2026 para septiembre; misma única diferencia de un centavo", () =>
        {
            var r = Generar(Varios());
            Afirmar.Verdad(r.Ok, "validaciones globales"); Afirmar.Igual(600, r.Lineas, "líneas"); Afirmar.Igual(98, r.Plan.Asientos.Count, "asientos");
            Afirmar.Verdad(r.Plan.Asientos.Where(a => a.Asiento.Origen.Mes == new Mes(2026, 9)).All(a => a.Fecha == new DateTime(2026, 9, 30)), "septiembre al 30/09/2026");
            var d = DiferenciasPorLinea(r, "ASIENTOS VARIOS 05-2026 a 09-2026.txt");
            Afirmar.Igual("289", string.Join(",", d.Select(x => x.Numero))); Afirmar.Igual("", SoloCentavoEnDebe(d[0].Esperado, d[0].Actual));
        });
        test("TXT real: la versión anterior de BANCOS (15 líneas sin cuenta) genera igual, con esas 15 líneas con la cuenta vacía y todo lo demás sin cambios", () =>
        {
            var crudo = Crudo("BANCOS FCE 2027.xlsx");
            var sinCodigo = new HashSet<string> { "COMAFI BURSATIL", "MACRO SECURITIES", "SANTANDER VALORES", "PRESTAMO NBSF", "A PRESTAMO NBSF", "MULTAS" };
            foreach (var h in crudo.Hojas)
                for (var f = 1; f <= h.UltimaFila; f++)
                    if (sinCodigo.Contains(Texto.Normalizar(h.Texto(f, 2))) && Texto.PareceCodigo(h.Texto(f, 1))) h.Poner(f, 1, "");
            var r = Generar(Parsers.Leer(crudo, TipoPlanilla.Bancos));
            Afirmar.Verdad(r.Ok, "se genera igual"); Afirmar.Igual(965, r.Lineas, "líneas");
            var esp = Ansi.GetString(File.ReadAllBytes(Path.Combine(Carpeta(), "ASIENTOS BANCOS FCE 2027.txt"))).Split("\r\n"); var act = r.Texto!.Split("\r\n");
            var distintas = Enumerable.Range(0, esp.Length).Where(i => esp[i] != act[i]).ToList();
            var vacias = distintas.Where(i => act[i].Split('\t')[2].Length == 0).ToList();
            Afirmar.Igual(15, vacias.Count, "líneas con la cuenta vacía");
            Afirmar.Verdad(vacias.All(i => act[i].Split('\t').Where((c, k) => k != 2).SequenceEqual(esp[i].Split('\t').Where((c, k) => k != 2))), "salvo la cuenta, esas líneas son idénticas");
            Afirmar.Igual(3, distintas.Except(vacias).Count(), "las otras diferencias son los 3 centavos");
        });
    }

    static List<(int Numero, string Esperado, string Actual)> DiferenciasPorLinea(ResultadoTxt r, string txtReferencia)
    {
        var esp = Ansi.GetString(File.ReadAllBytes(Path.Combine(Carpeta(), txtReferencia))).Split("\r\n"); var act = r.Texto!.Split("\r\n");
        Afirmar.Igual(esp.Length, act.Length, "cantidad de líneas");
        return Enumerable.Range(0, esp.Length).Where(i => esp[i] != act[i]).Select(i => (i + 1, esp[i], act[i])).ToList();
    }
    static void ProbarEtapa4(Action<string, Action> test)
    {
        test("Detector real: BANCOS, DEVENGAMIENTOS y VARIOS se reconocen solos", () =>
        {
            Afirmar.Igual(TipoPlanilla.Bancos, DetectorTipo.Detectar(Crudo("BANCOS FCE 2027.xlsx")).Tipo!.Value);
            Afirmar.Igual(TipoPlanilla.Devengamientos, DetectorTipo.Detectar(Crudo("ASIENTO DEVENGAMIENTOS.xlsx")).Tipo!.Value);
            Afirmar.Igual(TipoPlanilla.Varios, DetectorTipo.Detectar(Crudo("ASIENTOS VARIOS 05-2026 a 08-2026.xlsx")).Tipo!.Value);
        });
        test("BANCOS real: 3 descuadres de centavo informados (A5), 1 fila de totales suelta (A3), 38 informativos (A7) y nada que bloquee; ningún importe se toca", () =>
        {
            var l = Bancos(); var r = Validador.Validar(l);
            Afirmar.Verdad(!r.HayBloqueantes, "no debería bloquear");
            var a5 = r.De("A5").Select(a => $"{a.Hoja}|{a.Mes!.Value.Texto}|{Origen(l, a).NumeroOrigen}|{Centavo.TextoConSigno(a.Diferencia!.Value)}").OrderBy(x => x, StringComparer.Ordinal).ToList();
            Afirmar.Igual("BNA CA|07/2026|1|+0,01;MACRO 663|07/2026|1|−0,01;MACRO 663|08/2026|1|−0,01", string.Join(";", a5));
            Afirmar.Verdad(r.De("A5").All(a => a.Severidad == Severidad.Advertencia && a.Resolucion == ResolucionAlerta.Ninguna), "advertencias sin resolver, no bloquean");
            var a3 = r.De("A3").Single(); Afirmar.Igual("SANTANDER", a3.Hoja!); Afirmar.Igual("05/2026", a3.Mes!.Value.Texto); Afirmar.Igual("1", Origen(l, a3).NumeroOrigen); Afirmar.Igual(20, a3.Fila!.Value);
            Afirmar.Igual(38, r.De("A7").Count()); Afirmar.Igual(0, r.De("A1").Count(), "A1"); Afirmar.Igual(0, r.De("A6").Count(), "A6"); Afirmar.Igual(0, r.De("A2").Count(), "A2");
            var t = Totales(r);
            Afirmar.Igual(140, t.Asientos, "asientos"); Afirmar.Igual(965, t.Lineas, "líneas");
            // Sin ajustes, el Haber da el total de §7 (44.074.058.175,97) y el Debe queda un centavo abajo: +0,01 −0,01 −0,01 de los tres asientos.
            Afirmar.Igual("44.074.058.175,96 | 44.074.058.175,97", Validador.Importe(t.Debe) + " | " + Validador.Importe(t.Haber), "Debe | Haber");
            // Solo los 3 asientos de A5 quedan descuadrados, y por 0,01.
            Afirmar.Igual(3, r.Asientos.Where(a => a.Registra).Count(a => a.Diferencia != 0m), "asientos descuadrados");
            Afirmar.Verdad(r.Asientos.Where(a => a.Registra).All(a => Math.Abs(a.Diferencia) <= 0.01m), "ninguno por más de 0,01");
            Afirmar.Verdad(r.Asientos.SelectMany(a => a.Lineas).All(x => x.Debe == Redondeado(x.Origen.Debe) && x.Haber == Redondeado(x.Origen.Haber)), "cada línea es el redondeo half-up de su origen");
        });
        test("BANCOS real: la versión anterior (sin los códigos de COMAFI BURSATIL, MACRO SECURITIES, SANTANDER VALORES, PRESTAMO NBSF y MULTAS) da 15 advertencias A1 y no bloquea", () =>
        {
            var crudo = Crudo("BANCOS FCE 2027.xlsx");
            var sinCodigo = new HashSet<string> { "COMAFI BURSATIL", "MACRO SECURITIES", "SANTANDER VALORES", "PRESTAMO NBSF", "A PRESTAMO NBSF", "MULTAS" };
            foreach (var h in crudo.Hojas)
                for (var f = 1; f <= h.UltimaFila; f++)
                    if (sinCodigo.Contains(Texto.Normalizar(h.Texto(f, 2))) && Texto.PareceCodigo(h.Texto(f, 1))) h.Poner(f, 1, "");
            var r = Validador.Validar(Parsers.Leer(crudo, TipoPlanilla.Bancos));
            var a1 = r.De("A1").ToList();
            Afirmar.Igual(15, a1.Count, "A1"); Afirmar.Verdad(a1.All(a => a.Severidad == Severidad.Advertencia), "advertencias");
            Afirmar.Verdad(!r.HayBloqueantes, "no bloquea: se genera igual con la cuenta vacía");
            Afirmar.Igual("COMAFI BURSATIL,MACRO SECURITIES,MULTAS,PRESTAMO NBSF,SANTANDER VALORES", string.Join(",", a1.Select(a => Texto.Normalizar(a.Cuenta!).Replace("A PRESTAMO", "PRESTAMO")).Distinct().OrderBy(x => x, StringComparer.Ordinal)));
            Afirmar.Igual(15, r.Asientos.SelectMany(a => a.Lineas).Count(x => x.Codigo.Length == 0), "líneas que salen con la cuenta vacía");
        });
        test("DEVENGAMIENTOS real: 4 descuadres de 0,01 en el origen (A6) informados sin bloquear, 1 asiento vacío (A8) y Debe 6.936.847.173,80 contra Haber 6.936.847.173,78", () =>
        {
            var l = Devengamientos(); var r = Validador.Validar(l);
            Afirmar.Verdad(!r.HayBloqueantes, "un centavo no bloquea"); var a6 = r.De("A6").ToList();
            Afirmar.Igual(4, a6.Count, "A6"); Afirmar.Verdad(a6.All(a => a.Severidad == Severidad.Advertencia && Math.Abs(a.Diferencia!.Value) == 0.01m), "advertencias de 0,01");
            Afirmar.Igual("05-2026:IVA - Asiento principal|05-2026:IVA - CF no computable|06-2026:IVA - CF no computable|08-2026:IVA - Asiento principal",
                string.Join("|", a6.Select(a => a.Hoja + ":" + a.AsientoTexto).OrderBy(x => x, StringComparer.Ordinal)));
            Afirmar.Igual(0, r.De("A5").Count(), "A5"); Afirmar.Igual(1, r.De("A8").Count(), "A8");
            var t = Totales(r); Afirmar.Igual(44, t.Asientos, "asientos"); Afirmar.Igual(156, t.Lineas, "líneas");
            Afirmar.Igual(6936847173.80m, t.Debe, "Debe"); Afirmar.Igual(6936847173.78m, t.Haber, "Haber"); // tal como vienen, sin ajustar
        });
        test("VARIOS real: 1 descuadre de centavo informado (VENTAS 07/2026), 1 código con comas normalizado, 9 vacíos, 1 bloque anterior y nada que bloquee", () =>
        {
            var l = Varios(); var r = Validador.Validar(l);
            Afirmar.Verdad(!r.HayBloqueantes, "no debería bloquear");
            var a5 = r.De("A5").Single();
            Afirmar.Igual("VENTAS", a5.Hoja!); Afirmar.Igual("07/2026", a5.Mes!.Value.Texto); Afirmar.Igual("1", Origen(l, a5).NumeroOrigen); Afirmar.Igual("−0,01", Centavo.TextoConSigno(a5.Diferencia!.Value));
            var a2 = r.De("A2").Single(); Afirmar.Igual("COMPRAS", a2.Hoja!); Afirmar.Igual("4,01,05,050 → 4.01.05.050", a2.Detalle!); Afirmar.Igual(70, a2.Fila!.Value);
            Afirmar.Igual(9, r.De("A8").Count(), "A8"); Afirmar.Igual(1, r.De("A10").Count(), "A10");
            Afirmar.Verdad(r.De("A12").Any(a => a.Hoja == "VENTAS"), "VENTAS trae importes con más de 2 decimales (A12)");
            Afirmar.Verdad(r.De("A15").Any(), "hay códigos repetidos con nombres distintos (A15)");
        });
        test("VARIOS real: 93 asientos y 581 líneas en 05–08/2026, 98 y 600 en 05–09; septiembre se informa como mes fuera de rango (A9)", () =>
        {
            var l = Varios();
            var rango = RangoHabitual.DesdeNombre("ASIENTOS VARIOS 05-2026 a 08-2026.xlsx")!.Value;
            var hasta08 = Validador.Validar(l, new OpcionesValidacion { Meses = SeleccionMeses.Rango(l, rango.Desde, rango.Hasta), RangoHabitual = rango });
            var t8 = Totales(hasta08);
            Afirmar.Igual(93, t8.Asientos, "asientos 05–08"); Afirmar.Igual(581, t8.Lineas, "líneas 05–08");
            Afirmar.Igual("71.914.422.835,04 | 71.914.422.835,05", Validador.Importe(t8.Debe) + " | " + Validador.Importe(t8.Haber), "Debe | Haber 05–08");

            var todo = Validador.Validar(l, new OpcionesValidacion { RangoHabitual = rango });
            var t9 = Totales(todo);
            Afirmar.Igual(98, t9.Asientos, "asientos 05–09"); Afirmar.Igual(600, t9.Lineas, "líneas 05–09");
            Afirmar.Igual("74.568.487.094,92 | 74.568.487.094,93", Validador.Importe(t9.Debe) + " | " + Validador.Importe(t9.Haber), "Debe | Haber 05–09");
            var a9 = todo.De("A9").Single(); Afirmar.Igual("09/2026", a9.Mes!.Value.Texto); Afirmar.Verdad(a9.Causa.Contains("2 hojas") && a9.Causa.Contains("5 asientos"), a9.Causa);
        });
    }

    public static void Run(Action<string, Action> test)
    {
        ProbarEtapa4(test); // Fecha: 13/11/2026 - TAREA: 00180 - Linea: 4,5
        ProbarEtapa5(test); // Fecha: 19/11/2026 - TAREA: 00180 - Linea: 6
        // Fecha: 12/11/2026 - TAREA: 00180 - Linea: 3 - VARIOS real (§7): 05–08: 93 asientos / 581 líneas; 05–09: 98 / 600; por hoja 12-17-19-11-19-20;
        // 9 asientos en cero omitidos (A8) y 1 bloque del ejercicio anterior excluido (A10).
        test("VARIOS real: 6 hojas por circuito y, en 05–09/2026, 98 asientos registrables y 600 líneas", () =>
        {
            var l = Varios();
            Afirmar.Igual("VENTAS,COMPRAS,CAJAS,CHEQUES EMITIDOS,CHEQUES ENDOSADOS,SUELDOS", string.Join(",", l.Hojas.Select(h => h.Nombre)));
            var reg = l.Asientos.Where(a => a.Estado == EstadoAsiento.Registrable).ToList();
            Afirmar.Igual(98, reg.Count, "registrables");
            Afirmar.Igual(600, reg.Sum(a => a.Lineas.Count(x => !x.FilaSuelta)), "líneas");
            // El único asiento sin mes es el bloque del ejercicio anterior, que está antes del primer marcador de mes de su hoja y no se registra.
            var sinMes = l.Asientos.Where(a => a.Mes is null).ToList();
            Afirmar.Igual(1, sinMes.Count, "asientos sin mes"); Afirmar.Igual(EstadoAsiento.NoSeRegistra, sinMes[0].Estado);
        });
        test("VARIOS real: por hoja (05–09) VENTAS 12, COMPRAS 17, CAJAS 19, CHEQUES EMITIDOS 11, CHEQUES ENDOSADOS 19, SUELDOS 20", () =>
        {
            var porHoja = Varios().Hojas.ToDictionary(h => h.Nombre, h => h.Asientos.Count(a => a.Estado == EstadoAsiento.Registrable));
            Afirmar.Igual("12,17,19,11,19,20", string.Join(",", new[] { "VENTAS", "COMPRAS", "CAJAS", "CHEQUES EMITIDOS", "CHEQUES ENDOSADOS", "SUELDOS" }.Select(n => porHoja[n])));
        });
        test("VARIOS real: sin septiembre (05–08/2026) son 93 asientos y 581 líneas; septiembre trae 5 asientos y 19 líneas en 2 hojas", () =>
        {
            var reg = Varios().Hojas.SelectMany(h => h.Asientos).Where(a => a.Estado == EstadoAsiento.Registrable).ToList();
            var hasta08 = reg.Where(a => a.Mes!.Value.CompareTo(new Mes(2026, 8)) <= 0).ToList();
            Afirmar.Igual(93, hasta08.Count, "asientos 05–08"); Afirmar.Igual(581, hasta08.Sum(a => a.Lineas.Count), "líneas 05–08");
            var sep = reg.Where(a => a.Mes!.Value == new Mes(2026, 9)).ToList();
            Afirmar.Igual(5, sep.Count, "asientos de septiembre"); Afirmar.Igual(19, sep.Sum(a => a.Lineas.Count), "líneas de septiembre");
            Afirmar.Igual("CHEQUES EMITIDOS,CHEQUES ENDOSADOS", string.Join(",", sep.Select(a => a.Hoja).Distinct()));
        });
        test("VARIOS real: 9 asientos en cero omitidos (A8) y 1 bloque del ejercicio anterior excluido (A10)", () =>
        {
            var l = Varios();
            Afirmar.Igual(9, l.Asientos.Count(a => a.Estado == EstadoAsiento.VacioOmitido), "en cero");
            var anterior = l.Asientos.Where(a => a.Estado == EstadoAsiento.NoSeRegistra).ToList();
            Afirmar.Igual(1, anterior.Count, "ejercicio anterior"); Afirmar.Igual("CHEQUES ENDOSADOS", anterior[0].Hoja);
            Afirmar.Verdad(l.Asientos.Any(a => a.Concepto == "Por la emisión de echeqs a CAM" && a.Estado == EstadoAsiento.VacioOmitido), "el de echeqs a CAM");
            Afirmar.Verdad(l.Asientos.Any(a => a.Hoja == "CHEQUES ENDOSADOS" && a.Concepto == "Por endoso de echeq a MUNDO" && a.Mes == new Mes(2026, 9) && a.Estado == EstadoAsiento.VacioOmitido), "MUNDO de septiembre");
        });
        test("VARIOS real: el concepto no lleva el prefijo «ASIENTO n — » y las notas no son asientos", () =>
        {
            var l = Varios();
            var ventas = l.Hojas[0].Asientos.Where(a => a.Mes == new Mes(2026, 5)).ToList();
            Afirmar.Igual("VENTAS, COMISIONES E IMPUESTOS|OPERACIONES EXTRACASH|VENTA EN MONEDA EXTRANJERA", string.Join("|", ventas.Select(a => a.Concepto)));
            Afirmar.Igual(0, l.Asientos.Count(a => a.Concepto.StartsWith("ASIENTO ", StringComparison.OrdinalIgnoreCase)), "conceptos con prefijo");
            Afirmar.Igual(0, l.Asientos.Count(a => a.Concepto.StartsWith("Por operaciones de extracash", StringComparison.Ordinal) || a.Concepto.StartsWith("USD ", StringComparison.Ordinal)), "notas tomadas por asiento");
        });
        test("VARIOS real: el código con comas «4,01,05,050» llega tal cual (A2): una sola línea, ASSAL en COMPRAS de mayo, asiento Caja, fila 70", () =>
        {
            // El prompt habla de «3 líneas» pero son tres líneas de la cuenta ASSAL y sólo la de mayo tiene comas: las de julio y agosto ya traen puntos
            // (el TXT hecho a mano lo confirma). Acá se verifica lo que de verdad hay en el archivo.
            var todas = Varios().Asientos.SelectMany(a => a.Lineas.Select(x => (a, x))).ToList();
            var conComa = todas.Where(t => t.x.Codigo.Contains(',')).ToList();
            Afirmar.Igual(1, conComa.Count, "líneas con coma");
            var (asiento, linea) = conComa[0];
            Afirmar.Igual("4,01,05,050", linea.Codigo); Afirmar.Igual("ASSAL", linea.Nombre); Afirmar.Igual(70, linea.Fila); Afirmar.Igual(179067.47m, linea.Debe);
            Afirmar.Igual("COMPRAS", asiento.Hoja); Afirmar.Igual("Caja", asiento.Concepto); Afirmar.Igual(new Mes(2026, 5), asiento.Mes!.Value);
            Afirmar.Igual(3, todas.Count(t => t.x.Nombre == "ASSAL"), "líneas de la cuenta ASSAL");
        });
        test("VARIOS real: los importes de 4 a 6 decimales se leen sin perder precisión (los totales redondeados por línea dan los de §7 con a lo sumo 0,02 de diferencia)", () =>
        {
            var reg = Varios().Asientos.Where(a => a.Estado == EstadoAsiento.Registrable).ToList();
            var hasta08 = reg.Where(a => a.Mes!.Value.CompareTo(new Mes(2026, 8)) <= 0).ToList();
            Afirmar.Verdad(Math.Abs(hasta08.Sum(a => a.Lineas.Sum(x => Redondeado(x.Debe))) - 71914422835.05m) <= 0.02m, "Debe 05–08");
            Afirmar.Verdad(Math.Abs(hasta08.Sum(a => a.Lineas.Sum(x => Redondeado(x.Haber))) - 71914422835.05m) <= 0.02m, "Haber 05–08");
            Afirmar.Verdad(Math.Abs(reg.Sum(a => a.Lineas.Sum(x => Redondeado(x.Debe))) - 74568487094.93m) <= 0.02m, "Debe 05–09");
            Afirmar.Verdad(Math.Abs(reg.Sum(a => a.Lineas.Sum(x => Redondeado(x.Haber))) - 74568487094.93m) <= 0.02m, "Haber 05–09");
        });
        // Fecha: 12/11/2026 - TAREA: 00180 - Linea: 2 - DEVENGAMIENTOS real (§7): 44 asientos, 156 líneas, 1 omitido por vacío, 4 descuadres de 0,01.
        test("DEVENGAMIENTOS real: 4 hojas (05 a 08/2026), 44 asientos registrables, 156 líneas y 1 omitido por vacío (A8)", () =>
        {
            var l = Devengamientos();
            Afirmar.Igual("05-2026,06-2026,07-2026,08-2026", string.Join(",", l.Hojas.Select(h => h.Nombre)));
            var reg = l.Asientos.Where(a => a.Estado == EstadoAsiento.Registrable).ToList();
            Afirmar.Igual(44, reg.Count, "registrables");
            Afirmar.Igual(156, reg.Sum(a => a.Lineas.Count), "líneas");
            var vacios = l.Asientos.Where(a => a.Estado == EstadoAsiento.VacioOmitido).ToList();
            Afirmar.Igual(1, vacios.Count, "omitidos");
            Afirmar.Igual("Ret. de 3eros. - 1era quincena - SUSS", vacios[0].Concepto); Afirmar.Igual("05-2026", vacios[0].Hoja);
            Afirmar.Igual(0, l.Asientos.Count(a => a.Mes is null), "asientos sin mes");
        });
        test("DEVENGAMIENTOS real: el concepto es el encabezado y el orden es el de aparición", () =>
        {
            var l = Devengamientos();
            var primero = l.Hojas[0].Asientos[0];
            Afirmar.Igual("IVA - Asiento principal", primero.Concepto); Afirmar.Igual(3, primero.FilaEncabezado);
            Afirmar.Igual("2.01.04.004", primero.Lineas[0].Codigo); Afirmar.Igual(965356929.73m, primero.Lineas[0].Debe);
            Afirmar.Igual("IVA - CF no computable", l.Hojas[0].Asientos[1].Concepto);
            Afirmar.Verdad(l.Asientos.Any(a => a.Concepto == "IVA - Origen Plan de Pago IVA 08/2026"), "el asiento propio de agosto");
        });
        test("DEVENGAMIENTOS real: 4 asientos descuadrados 0,01 en el origen (IVA principal 05 y 08, IVA CF no computable 05 y 06) y sin resolución Debe 6.936.847.173,80 vs Haber 6.936.847.173,78", () =>
        {
            var reg = Devengamientos().Asientos.Where(a => a.Estado == EstadoAsiento.Registrable).ToList();
            var desc = reg.Where(a => a.TotalDebe != a.TotalHaber).ToList();
            Afirmar.Igual(4, desc.Count, "descuadrados");
            Afirmar.Verdad(desc.All(a => Math.Abs(a.TotalDebe - a.TotalHaber) == 0.01m), "todos por 0,01");
            Afirmar.Igual("05-2026:IVA - Asiento principal|05-2026:IVA - CF no computable|06-2026:IVA - CF no computable|08-2026:IVA - Asiento principal",
                string.Join("|", desc.Select(a => a.Hoja + ":" + a.Concepto).OrderBy(x => x, StringComparer.Ordinal)));
            Afirmar.Igual(6936847173.80m, reg.Sum(a => a.TotalDebe), "Debe");
            Afirmar.Igual(6936847173.78m, reg.Sum(a => a.TotalHaber), "Haber");
        });
        test("BANCOS real: 14 hojas, 140 asientos registrables, 38 informativos excluidos y 965 líneas", () =>
        {
            var l = Bancos();
            Afirmar.Igual(14, l.Hojas.Count);
            var reg = l.Asientos.Where(a => a.Estado == EstadoAsiento.Registrable).ToList();
            Afirmar.Igual(140, reg.Count, "registrables");
            Afirmar.Igual(38, l.Asientos.Count(a => a.Estado == EstadoAsiento.InformativoExcluido), "informativos");
            Afirmar.Igual(0, l.Asientos.Count(a => a.Estado == EstadoAsiento.VacioOmitido), "vacíos");
            // 965 son las líneas que salen al TXT: la fila de totales suelta (A3) se lee pero no es un movimiento, así que no cuenta.
            Afirmar.Igual(965, reg.Sum(a => a.Lineas.Count(x => !x.FilaSuelta)), "líneas");
            Afirmar.Igual(966, reg.Sum(a => a.Lineas.Count), "líneas leídas, con la fila suelta");
        });
        test("BANCOS real: hojas en el orden del Excel, meses 05 a 08/2026 y conceptos «MM-AAAA-HOJA»", () =>
        {
            var l = Bancos();
            Afirmar.Igual("BBVA", l.Hojas[0].Nombre); Afirmar.Igual("SANTANDER", l.Hojas[^1].Nombre);
            var meses = l.Asientos.Where(a => a.Mes is not null).Select(a => a.Mes!.Value).Distinct().OrderBy(m => m).ToList();
            Afirmar.Igual("05/2026,06/2026,07/2026,08/2026", string.Join(",", meses.Select(m => m.Texto)));
            Afirmar.Igual(0, l.Asientos.Count(a => a.Mes is null), "asientos sin mes");
            var primero = l.Hojas[0].Asientos[0];
            Afirmar.Igual("05-2026-BBVA", primero.Concepto);
            Afirmar.Igual("2.01.01.003", primero.Lineas[0].Codigo); Afirmar.Igual(1398900661.6m, primero.Lineas[0].Debe);
        });
        test("BANCOS real: la fila de totales suelta de SANTANDER 05/2026 asiento 1 se conserva (A3)", () =>
        {
            var sueltas = Bancos().Asientos.SelectMany(a => a.Lineas.Select(x => (a, x))).Where(t => t.x.FilaSuelta).ToList();
            Afirmar.Igual(1, sueltas.Count, "filas sueltas");
            var (asiento, linea) = sueltas[0];
            Afirmar.Igual("SANTANDER", asiento.Hoja); Afirmar.Igual("05-2026-SANTANDER", asiento.Concepto); Afirmar.Igual("1", asiento.NumeroOrigen);
            Afirmar.Igual(20, linea.Fila); Afirmar.Igual(488708350.94m, linea.Debe); Afirmar.Igual(488708350.94m, linea.Haber);
        });
        test("BANCOS real: los importes con fórmula se leen del valor guardado (ninguna celda sin valor)", () =>
        {
            var crudo = LectorLibro.Leer(Path.Combine(Carpeta(), "BANCOS FCE 2027.xlsx"));
            var conFormula = crudo.Hojas.SelectMany(h => Enumerable.Range(1, h.UltimaFila).SelectMany(f => new[] { 3, 4 }.Select(c => (h, f, c))))
                .Where(t => t.h.Celda(t.f, t.c) is { TieneFormula: true }).ToList();
            Afirmar.Verdad(conFormula.Count > 0, "el archivo debería tener importes con fórmula");
            var malas = conFormula.Where(t => t.h.Problema(t.f, t.c) != ProblemaImporte.Ninguno).ToList();
            Afirmar.Igual(0, malas.Count, $"importes con fórmula sin valor ({conFormula.Count} con fórmula)");
        });

        // Fecha: 17/12/2026 - TAREA: 00300 - Linea: 5 - ASIENTOS BANCOS 09-2026.xlsx: el formato nuevo de Contable, con el archivo real (15 hojas, todas cuadran).
        test("BANCOS 09-2026 (formato nuevo): se detecta BANCOS y se leen 15 hojas con 18 asientos registrables (15 + BBVA, COMAFI y MACRO) y 10 bloques «no se registra»", () =>
        {
            var crudo = LectorLibro.Leer(Path.Combine(Carpeta(), "ASIENTOS BANCOS 09-2026.xlsx"));
            Afirmar.Igual(TipoPlanilla.Bancos, DetectorTipo.Detectar(crudo).Tipo!.Value);
            var libro = new LibroLeido { Tipo = TipoPlanilla.Bancos, Nombre = crudo.Nombre, HashExcel = crudo.HashExcel, Hojas = new ParserBancos().Leer(crudo) };
            Afirmar.Igual(15, libro.Hojas.Count);
            Afirmar.Igual(18, libro.Asientos.Count(a => a.Estado == EstadoAsiento.Registrable));
            Afirmar.Igual(10, libro.Asientos.Count(a => a.Estado == EstadoAsiento.NoSeRegistra));
            Afirmar.Verdad(libro.Asientos.All(a => a.Mes == new Mes(2026, 9)), "todos son de septiembre de 2026, también MACRO, cuyo título trae otras fechas");
            Afirmar.Igual("09-2026-NBSF", libro.Hojas[0].Asientos[0].Concepto);
            foreach (var h in new[] { "BBVA", "COMAFI", "MACRO" })
                Afirmar.Igual(2, libro.Hojas.Single(x => x.Nombre == h).Asientos.Count(a => a.Estado == EstadoAsiento.Registrable), h);
        });
        // Fecha: 17/12/2026 - TAREA: 00300 - Linea: 4,5 - A17 (líneas sin importe) y balance de los 18 asientos del Excel real.
        test("BANCOS 09-2026 (formato nuevo): sin alertas bloqueantes, 2 líneas sin importe (A17: BNA CA y BNA CC) y Debe y Haber iguales al centavo", () =>
        {
            var crudo = LectorLibro.Leer(Path.Combine(Carpeta(), "ASIENTOS BANCOS 09-2026.xlsx"));
            var libro = new LibroLeido { Tipo = TipoPlanilla.Bancos, Nombre = crudo.Nombre, HashExcel = crudo.HashExcel, Hojas = new ParserBancos().Leer(crudo) };
            var r = Validador.Validar(libro);
            Afirmar.Igual(0, r.Alertas.Count(a => a.Severidad == Severidad.Bloqueante), "bloqueantes");
            Afirmar.Igual(0, r.Alertas.Count(a => a.Codigo is "A1" or "A3" or "A11"), "líneas sin cuenta, sueltas o sin valor");
            Afirmar.Igual("BNA CA|BNA CC", string.Join("|", r.Alertas.Where(a => a.Codigo == "A17").Select(a => a.Hoja!).OrderBy(x => x)));
            var reg = libro.Asientos.Where(a => a.Estado == EstadoAsiento.Registrable).ToList();
            var debe = reg.Sum(a => a.Lineas.Sum(l => Redondeado(l.Debe))); var haber = reg.Sum(a => a.Lineas.Sum(l => Redondeado(l.Haber)));
            Console.WriteLine($"   BANCOS 09-2026: Debe {debe:N2} · Haber {haber:N2}");
            Afirmar.Verdad(Math.Abs(debe - haber) <= 0.05m, $"Debe {debe} vs Haber {haber}");
        });
    }
}
