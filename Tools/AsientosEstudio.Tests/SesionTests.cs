// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 4,5,6 - El circuito completo sin pantalla (cargar → tipo → meses → alertas → TXT), la vista previa y el CSV de alertas, con libros armados en memoria.
using System.Text;
using AsientosEstudio.Core;
using ClosedXML.Excel;

static class SesionTests
{
    static readonly Mes May = new(2026, 5), Jun = new(2026, 6), Sep = new(2026, 9);
    static readonly ConfiguracionAsientos Cfg = new();

    static object?[] F(params object?[] c) => c;

    /// <summary>Un libro BANCOS en memoria. Cada asiento: (mes, filas de cuenta); todos con el mismo encabezado y cierre que las planillas reales.</summary>
    static byte[] Bancos(params (string Hoja, (string Mes, object?[][] Lineas)[] Asientos)[] hojas)
    {
        using var wb = new XLWorkbook();
        foreach (var (nombre, asientos) in hojas)
        {
            var ws = wb.AddWorksheet(nombre);
            var r = 1; ws.Cell(r++, 1).Value = "BANCO " + nombre; r++;
            string? mesActual = null; var n = 0;
            foreach (var (mes, lineas) in asientos)
            {
                if (mes != mesActual) { ws.Cell(r++, 1).Value = "MES " + mes; mesActual = mes; n = 0; r++; }
                ws.Cell(r++, 1).Value = "ASIENTO " + (++n);
                ws.Cell(r, 1).Value = "Código"; ws.Cell(r, 2).Value = "Cuenta / concepto"; ws.Cell(r, 3).Value = "Debe"; ws.Cell(r++, 4).Value = "Haber";
                foreach (var l in lineas)
                {
                    for (var c = 0; c < l.Length; c++)
                        switch (l[c]) { case string s: ws.Cell(r, c + 1).Value = s; break; case decimal d: ws.Cell(r, c + 1).Value = d; break; case null: break; }
                    r++;
                }
                ws.Cell(r, 2).Value = "SUMATORIA DEL ASIENTO"; r += 2;
            }
        }
        using var ms = new MemoryStream(); wb.SaveAs(ms); return ms.ToArray();
    }

    static object?[] L(string cod, string nombre, decimal? d = null, decimal? h = null) => F(cod, nombre, d, h);
    static (string, object?[][]) Cuadra(string mes) => (mes, new[] { L("1.1", "CAJA", 100m), L("2.1", "A BANCO", null, 100m) });

    static SesionAsientos Abrir(byte[] bytes, string nombre = "BANCOS PRUEBA.xlsx")
    {
        var r = SesionAsientos.Cargar(nombre, bytes, Cfg);
        Afirmar.Verdad(r.Ok, string.Join(" / ", r.Problemas.Select(p => p.Texto)));
        return r.Sesion!;
    }

    // Una hoja con un asiento por mes y uno descuadrado por más de 0,01 en junio (A6 bloqueante).
    static byte[] LibroConBloqueante() => Bancos(("BBVA", new[]
    {
        Cuadra("05/2026"), ("06/2026", new[] { L("1.1", "CAJA", 100m), L("2.1", "A BANCO", null, 99.5m) }), Cuadra("09/2026"),
    }));

    public static void Run(Action<string, Action> test)
    {
        test("Sesión: cargar un BANCOS válido detecta el tipo, lo lee y deja todos los meses elegidos y la validación hecha", () =>
        {
            var s = Abrir(Bancos(("BBVA", new[] { Cuadra("05/2026"), Cuadra("06/2026") }), ("MUNICIPAL", new[] { Cuadra("05/2026") })));
            Afirmar.Igual(TipoPlanilla.Bancos, s.Tipo!.Value); Afirmar.Igual(TipoPlanilla.Bancos, s.Deteccion.Tipo!.Value);
            Afirmar.Igual("05/2026,06/2026", string.Join(",", s.MesesDisponibles.Select(m => m.Mes.Texto))); Afirmar.Igual(2, s.MesesElegidos.Count);
            Afirmar.Verdad(s.Validacion is not null && !s.Validacion.HayBloqueantes, "validada"); Afirmar.Igual(3, s.Validacion!.Asientos.Count);
            Afirmar.Igual("BANCOS PRUEBA.xlsx", s.NombreArchivo); Afirmar.Igual(64, s.HashExcel.Length);
        });
        test("Sesión: un archivo rechazado no abre sesión y dice por qué (macros, extensión, tamaño, dañado)", () =>
        {
            var libro = Bancos(("BBVA", new[] { Cuadra("05/2026") }));
            var r1 = SesionAsientos.Cargar("ventas.xlsm", libro, Cfg);
            Afirmar.Verdad(!r1.Ok && r1.Sesion is null && r1.Problemas.Single().Causa.Contains("macros"), "xlsm");
            Afirmar.Verdad(SesionAsientos.Cargar("datos.csv", libro, Cfg).Problemas.Single().Causa.Contains(".xlsx"), "csv");
            Afirmar.Verdad(SesionAsientos.Cargar("a.xlsx", libro, Cfg with { TamanoMaximoMB = 1 }).Ok, "1 MB alcanza para el libro de prueba");
            Afirmar.Verdad(SesionAsientos.Cargar("a.xlsx", Encoding.UTF8.GetBytes("no es un excel"), Cfg).Problemas.Single().Causa.Contains("dañado"), "dañado");
        });
        test("Sesión: el nombre del archivo se muestra sin la ruta del usuario", () =>
        {
            var s = SesionAsientos.Cargar(@"C:\Users\alguien\Escritorio\BANCOS.xlsx", Bancos(("BBVA", new[] { Cuadra("05/2026") })), Cfg).Sesion!;
            Afirmar.Igual("BANCOS.xlsx", s.NombreArchivo);
        });
        test("Sesión: un libro sin ninguna planilla reconocible queda sin tipo y sin libro, y lo demás se niega hasta que el usuario elija", () =>
        {
            using var wb = new XLWorkbook(); wb.AddWorksheet("Hoja1").Cell("A1").Value = "hola"; using var ms = new MemoryStream(); wb.SaveAs(ms);
            var r = SesionAsientos.Cargar("x.xlsx", ms.ToArray(), Cfg);
            Afirmar.Verdad(r.Ok && r.Sesion!.Tipo is null && r.Sesion.Libro is null && r.Sesion.Validacion is null && r.Sesion.Deteccion.Tipo is null, "sin tipo");
            var lanzo = false; try { r.Sesion!.ElegirMeses(new[] { May }); } catch (InvalidOperationException) { lanzo = true; }
            Afirmar.Verdad(lanzo, "ElegirMeses antes de elegir tipo");
        });
        test("Sesión: cambiar el tipo a mano vuelve a leer el libro con ese parser y descarta las aceptaciones", () =>
        {
            var s = Abrir(LibroConBloqueante());
            Afirmar.Verdad(s.Aceptar(s.Validacion!.Alertas.First(a => a.Aceptable), "M. Julián"), "se aceptó"); Afirmar.Igual(1, s.Aceptaciones.Count);
            Afirmar.Igual("05-2026-BBVA", s.Libro!.Asientos.First().Concepto);
            s.ElegirTipo(TipoPlanilla.Varios);
            // VARIOS entiende los marcadores de mes y los encabezados de un BANCOS, así que no falla: cambia el concepto de cada asiento. Por eso el tipo detectado se confirma en pantalla.
            Afirmar.Igual(TipoPlanilla.Varios, s.Tipo!.Value); Afirmar.Igual(0, s.Aceptaciones.Count, "aceptaciones");
            Afirmar.Igual("ASIENTO 1", s.Libro!.Asientos.First().Concepto, "el concepto cambia con el parser");
            s.ElegirTipo(TipoPlanilla.Bancos);
            Afirmar.Igual("05-2026-BBVA", s.Libro!.Asientos.First().Concepto); Afirmar.Igual(3, s.MesesDisponibles.Count); Afirmar.Verdad(s.Validacion!.HayBloqueantes, "vuelve a bloquear");
        });
        test("Sesión: elegir meses revalida solo esos; un mes que no está en el libro se ignora", () =>
        {
            var s = Abrir(LibroConBloqueante());
            Afirmar.Verdad(s.Validacion!.HayBloqueantes, "con junio bloquea");
            s.ElegirMeses(new[] { May, Sep, new Mes(2030, 1) });
            Afirmar.Igual("05/2026,09/2026", string.Join(",", s.MesesElegidos.OrderBy(m => m).Select(m => m.Texto))); Afirmar.Verdad(!s.Validacion!.HayBloqueantes, "sin junio no bloquea");
            Afirmar.Igual(2, s.Validacion.Asientos.Count);
            s.ElegirMeses(Array.Empty<Mes>()); Afirmar.Igual(0, s.Validacion!.Asientos.Count);
        });
        test("Sesión: las alertas aceptables se aceptan con el nombre de quien las acepta; M1, A11 y las que no bloquean, no", () =>
        {
            var s = Abrir(LibroConBloqueante());
            var a6 = s.Validacion!.Alertas.Single(a => a.Codigo == "A6" && a.BloqueaGeneracion);
            Afirmar.Verdad(a6.Aceptable, "A6 mayor a 0,01 se puede aceptar");
            Afirmar.Verdad(!s.Aceptar(a6, ""), "sin usuario no se acepta"); Afirmar.Verdad(s.Validacion.HayBloqueantes, "sigue bloqueando");
            Afirmar.Verdad(s.Aceptar(a6, " M. Julián "), "aceptada"); Afirmar.Verdad(!s.Validacion!.HayBloqueantes, "ya no bloquea");
            var ac = s.Validacion.Alertas.Single(a => a.Codigo == "A6"); Afirmar.Igual(ResolucionAlerta.Aceptada, ac.Resolucion); Afirmar.Igual("M. Julián", ac.ResueltaPor!);
            Afirmar.Verdad(s.Aceptar(a6, "Otra Persona") && s.Aceptaciones.Count == 1 && s.Aceptaciones[0].Usuario == "M. Julián", "aceptar dos veces no duplica ni cambia quién la aceptó");
            s.QuitarAceptacion("A6", a6.Asiento!.Value); Afirmar.Verdad(s.Validacion!.HayBloqueantes && s.Aceptaciones.Count == 0, "se puede deshacer");

            var m1 = new Alerta { Codigo = "M1", Severidad = Severidad.Bloqueante, Titulo = "t", Causa = "c", Accion = "a", Asiento = new ClaveAsiento("H", 1) };
            var a11 = m1 with { Codigo = "A11" }; var advertencia = m1 with { Codigo = "A1", Severidad = Severidad.Advertencia };
            Afirmar.Verdad(!m1.Aceptable && !a11.Aceptable && !advertencia.Aceptable, "propiedad Aceptable");
            Afirmar.Verdad(!s.Aceptar(m1, "x") && !s.Aceptar(a11, "x") && !s.Aceptar(advertencia, "x") && s.Aceptaciones.Count == 0, "no se aceptan");
        });
        // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 7 - Revisión 1 de Codex (hallazgo 7): la alerta aceptada lleva la hora de la decisión.
        test("Sesión: la alerta aceptada guarda la hora en que se aceptó y no cambia si se vuelve a validar o a aceptar", () =>
        {
            var s = Abrir(LibroConBloqueante());
            var a6 = s.Validacion!.Alertas.Single(a => a.Codigo == "A6" && a.BloqueaGeneracion);
            var antes = DateTime.Now.AddSeconds(-1);
            Afirmar.Verdad(s.Aceptar(a6, "M. Julián"), "aceptada");
            var despues = DateTime.Now.AddSeconds(1);
            var hora = s.Validacion!.Alertas.Single(a => a.Codigo == "A6").ResueltaEn;
            Afirmar.Verdad(hora is { } h && h >= antes && h <= despues, "hora de la decisión: " + hora);
            Thread.Sleep(1100);
            s.ElegirMeses(s.MesesElegidos); s.Aceptar(a6, "Otra Persona"); // revalida y vuelve a aceptar
            Afirmar.Igual(hora, s.Validacion!.Alertas.Single(a => a.Codigo == "A6").ResueltaEn, "la hora original se conserva");
        });
        // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 8 - Revisión 2 de Codex (hallazgo 4): el cupo de carga se pide antes de tener el archivo en memoria.
        test("Carga con cupo: el cupo se pide antes de leer el archivo, se libera al terminar o fallar, y con el límite lleno se rechaza sin pedir los bytes", () =>
        {
            var antes = LimiteDeCargas.Libres;
            var pidio = 0;
            var ok = SesionAsientos.CargarConCupoAsync("BANCOS PRUEBA.xlsx", () => { pidio++; Afirmar.Igual(antes - 1, LimiteDeCargas.Libres, "con el cupo tomado al pedir los bytes"); return Task.FromResult(Bancos(("BBVA", new[] { Cuadra("05/2026") }))); }, Cfg).GetAwaiter().GetResult();
            Afirmar.Verdad(ok.Ok && pidio == 1, "cargó"); Afirmar.Igual(antes, LimiteDeCargas.Libres, "cupo liberado");
            try { SesionAsientos.CargarConCupoAsync("x.xlsx", () => throw new IOException("se cortó la subida"), Cfg).GetAwaiter().GetResult(); } catch (IOException) { }
            Afirmar.Igual(antes, LimiteDeCargas.Libres, "cupo liberado aunque falle la subida");
            var espera = LimiteDeCargas.Espera; LimiteDeCargas.Espera = TimeSpan.FromMilliseconds(50);
            try
            {
                for (var i = 0; i < antes; i++) LimiteDeCargas.TomarParaPruebas();
                var lleno = SesionAsientos.CargarConCupoAsync("y.xlsx", () => { pidio++; return Task.FromResult(Array.Empty<byte>()); }, Cfg).GetAwaiter().GetResult();
                Afirmar.Verdad(!lleno.Ok && lleno.Problemas.Single().Causa.Contains("otras cargas") && pidio == 1, "rechazada sin pedir el archivo");
            }
            finally { for (var i = LimiteDeCargas.Libres; i < antes; i++) LimiteDeCargas.SoltarParaPruebas(); LimiteDeCargas.Espera = espera; }
            Afirmar.Igual(antes, LimiteDeCargas.Libres, "cupos restaurados");
        });
        test("A11 no se acepta ni forzando la decisión: el importe sin valor calculado solo se arregla en el Excel", () =>
        {
            var libro = new LibroLeido
            {
                Tipo = TipoPlanilla.Bancos, Nombre = "x", HashExcel = new string('0', 64),
                Hojas = new[] { new HojaLeida { Nombre = "H", Asientos = new[] { new AsientoLeido { Hoja = "H", Mes = May, Titulo = "t", Concepto = "c", Estado = EstadoAsiento.Registrable, FilaEncabezado = 2,
                    Lineas = new[] { new LineaLeida(4, "1.1", "X", 0m, 0m, ProblemaImporte.FormulaSinValor), new LineaLeida(5, "1.2", "Y", 0m, 5m) } } } } },
            };
            var r = Validador.Validar(libro, new OpcionesValidacion { Aceptaciones = new[] { new DecisionAceptar("A11", new ClaveAsiento("H", 2), "M. Julián") } });
            Afirmar.Verdad(r.HayBloqueantes && r.De("A11").Single().Resolucion == ResolucionAlerta.Ninguna, "A11 sigue bloqueando");
        });
        test("Sesión: AceptarTodas acepta solo lo aceptable y devuelve cuántas; generar sin aceptar se niega y con las aceptaciones sale el TXT", () =>
        {
            var s = Abrir(LibroConBloqueante());
            var lanzo = false; try { s.Generar(Cfg.ComoOpcionesTxt()); } catch (InvalidOperationException) { lanzo = true; }
            Afirmar.Verdad(lanzo, "se niega con bloqueantes");
            Afirmar.Igual(1, s.AceptarTodas("M. Julián")); Afirmar.Igual(0, s.AceptarTodas("M. Julián"), "la segunda vez ya están todas aceptadas");
            Afirmar.Igual(0, s.AceptarTodas(""), "sin usuario no se acepta nada");
            var r = s.Generar(Cfg.ComoOpcionesTxt());
            Afirmar.Verdad(r.Ok && r.Bytes is not null, "TXT generado"); Afirmar.Igual(6, r.Lineas); Afirmar.Igual(3, r.Plan.Asientos.Count);
            Afirmar.Igual("31/05/2026,30/06/2026,30/09/2026", string.Join(",", r.Plan.Asientos.Select(a => GeneradorTxt.Fecha(a.Fecha, FormatoFechaTxt.DdMmAaaa))));
        });
        test("Sesión: el rango del nombre del archivo da A9 para los meses de afuera, y el nombre sugerido sale de los meses elegidos", () =>
        {
            var bytes = Bancos(("BBVA", new[] { Cuadra("05/2026"), Cuadra("06/2026"), Cuadra("09/2026") }));
            var s = Abrir(bytes, "ASIENTOS 05-2026 a 08-2026.xlsx");
            Afirmar.Igual((May, new Mes(2026, 8)), s.RangoHabitual!.Value);
            var a9 = s.Validacion!.De("A9").Single(); Afirmar.Igual(Sep, a9.Mes!.Value);
            Afirmar.Igual("ASIENTOS 05-2026 a 08-2026 05-2026 a 09-2026.txt", s.NombreSugerido());
            s.ElegirMeses(new[] { May, Jun }); Afirmar.Igual("ASIENTOS 05-2026 a 08-2026 05-2026 a 06-2026.txt", s.NombreSugerido());
            s.ElegirMeses(new[] { Jun }); Afirmar.Igual("ASIENTOS 05-2026 a 08-2026 06-2026.txt", s.NombreSugerido());
            Afirmar.Verdad(Abrir(bytes, "BANCOS.xlsx").RangoHabitual is null && Abrir(bytes, "BANCOS.xlsx").Validacion!.De("A9").Count() == 0, "sin rango en el nombre no hay A9");
        });
        test("Sesión: los parámetros de la generación salen de lo elegido (tipo, meses y opciones del TXT) y el plan numera sin huecos", () =>
        {
            var s = Abrir(Bancos(("BBVA", new[] { Cuadra("05/2026"), Cuadra("06/2026") }), ("MUNICIPAL", new[] { Cuadra("06/2026") })));
            var p = s.Parametros(new OpcionesTxt { Codificacion = CodificacionTxt.Utf8 });
            Afirmar.Igual(TipoPlanilla.Bancos, p.Tipo); Afirmar.Igual("2026-05,2026-06", string.Join(",", p.Meses.Select(m => m.TextoIso))); Afirmar.Igual(CodificacionTxt.Utf8, p.Codificacion);
            var plan = s.Plan(new OpcionesTxt());
            Afirmar.Igual("1,2,3", string.Join(",", plan.Asientos.Select(a => a.Numero)));
            var por = plan.PorMes(); Afirmar.Igual(2, por.Count);
            Afirmar.Igual("31/05/2026:1:2:1-1,30/06/2026:2:4:2-3", string.Join(",", por.Select(m => $"{m.Fecha:dd/MM/yyyy}:{m.Asientos}:{m.Lineas}:{m.NumeroDesde}-{m.NumeroHasta}")));
        });

        // ---------------------------------------------------------------- vista previa
        test("Vista previa: el árbol va por mes, las hojas en el orden del Excel, con el peor estado de cada rama y el conteo de asientos a registrar", () =>
        {
            var s = Abrir(Bancos(
                ("MUNICIPAL", new[] { Cuadra("05/2026"), Cuadra("06/2026") }),
                ("BBVA", new[] { Cuadra("05/2026"), ("06/2026", new[] { L("1.1", "CAJA", 100m), L("2.1", "A BANCO", null, 99.5m) }) })));
            var arbol = VistaPrevia.Arbol(s.Validacion!, s.Libro!);
            Afirmar.Igual("05/2026,06/2026", string.Join(",", arbol.Select(n => n.Mes!.Value.Texto)));
            Afirmar.Igual("MUNICIPAL,BBVA", string.Join(",", arbol[0].Hojas.Select(h => h.Hoja)));
            Afirmar.Igual(2, arbol[0].Asientos); Afirmar.Igual(EstadoVista.Ok, arbol[0].Peor);
            Afirmar.Igual(EstadoVista.Error, arbol[1].Peor, "junio tiene un bloqueante"); Afirmar.Igual(EstadoVista.Ok, arbol[1].Hojas[0].Peor); Afirmar.Igual(EstadoVista.Error, arbol[1].Hojas[1].Peor);
        });
        test("Vista previa: al ver un mes entero los asientos salen hoja por hoja (orden del Excel) y no mezclados por fila; los números del TXT van de menor a mayor", () =>
        {
            // Dos hojas con asientos en las mismas filas: ordenar solo por fila los intercalaba (MUNICIPAL, BBVA, MUNICIPAL, BBVA).
            var s = Abrir(Bancos(("MUNICIPAL", new[] { Cuadra("05/2026"), Cuadra("05/2026") }), ("BBVA", new[] { Cuadra("05/2026"), Cuadra("05/2026") })));
            var mes = VistaPrevia.Asientos(s.Validacion!, May);
            Afirmar.Igual("MUNICIPAL,MUNICIPAL,BBVA,BBVA", string.Join(",", mes.Select(a => a.Origen.Hoja)));
            var n = VistaPrevia.Numeros(s.Plan(new OpcionesTxt()));
            Afirmar.Igual("1,2,3,4", string.Join(",", mes.Select(a => n[a.Clave])));
        });
        test("Vista previa: el peor estado — Error pesa más que Advertencia, esa más que OK, y los omitidos no cuentan salvo que todo esté omitido", () =>
        {
            Afirmar.Igual(EstadoVista.Error, VistaPrevia.Peor(new[] { EstadoVista.Ok, EstadoVista.Error, EstadoVista.Advertencia, EstadoVista.Omitido }));
            Afirmar.Igual(EstadoVista.Advertencia, VistaPrevia.Peor(new[] { EstadoVista.Ok, EstadoVista.Advertencia, EstadoVista.Omitido }));
            Afirmar.Igual(EstadoVista.Ok, VistaPrevia.Peor(new[] { EstadoVista.Omitido, EstadoVista.Ok }));
            Afirmar.Igual(EstadoVista.Omitido, VistaPrevia.Peor(new[] { EstadoVista.Omitido, EstadoVista.Omitido })); Afirmar.Igual(EstadoVista.Omitido, VistaPrevia.Peor(Array.Empty<EstadoVista>()));
        });
        test("Vista previa: los asientos de una rama van en orden de aparición, filtran por estado y cuentan por estado; el número del TXT sale del plan", () =>
        {
            var s = Abrir(Bancos(("BBVA", new[] { Cuadra("05/2026"), ("05/2026", new[] { L("", "SIN CUENTA", 5m), L("2.1", "Y", null, 5m) }), Cuadra("05/2026") })));
            var todos = VistaPrevia.Asientos(s.Validacion!, May, "BBVA");
            Afirmar.Igual(3, todos.Count); Afirmar.Verdad(todos.Select(a => a.Origen.FilaEncabezado).SequenceEqual(todos.Select(a => a.Origen.FilaEncabezado).OrderBy(x => x)), "orden de aparición");
            Afirmar.Igual(1, VistaPrevia.Asientos(s.Validacion!, May, "BBVA", EstadoVista.Advertencia).Count); Afirmar.Igual(0, VistaPrevia.Asientos(s.Validacion!, Jun).Count);
            var c = VistaPrevia.ContarPorEstado(s.Validacion!); Afirmar.Igual("2,1,0,0", $"{c[EstadoVista.Ok]},{c[EstadoVista.Advertencia]},{c[EstadoVista.Error]},{c[EstadoVista.Omitido]}");
            var n = VistaPrevia.Numeros(s.Plan(new OpcionesTxt())); Afirmar.Igual("1,2,3", string.Join(",", todos.Select(a => n[a.Clave])));
        });

        // ---------------------------------------------------------------- CSV de alertas
        test("CSV de alertas: BOM UTF-8, separador «;», CRLF, encabezado y una fila por alerta con su estado", () =>
        {
            var s = Abrir(LibroConBloqueante());
            var bytes = ExportadorAlertas.ACsv(s.Validacion!.Alertas);
            Afirmar.Verdad(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "BOM");
            var lineas = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            Afirmar.Igual("Severidad;Código;Alerta;Hoja;Mes;Asiento;Fila del Excel;Cuenta;Detalle;Causa;Qué hacer;Estado;Resuelta por", lineas[0]);
            Afirmar.Igual(s.Validacion.Alertas.Count + 1, lineas.Length);
            Afirmar.Verdad(lineas.Any(l => l.StartsWith("Bloqueante;A6;") && l.Contains("Abierta, bloquea")), "A6 abierta");
        });
        test("CSV de alertas: los textos con «;», comillas o saltos de línea no rompen las columnas y los que empiezan con = + - @ se neutralizan", () =>
        {
            Afirmar.Igual("\"a;b\"", ExportadorAlertas.Campo("a;b")); Afirmar.Igual("\"di \"\"hola\"\"\"", ExportadorAlertas.Campo("di \"hola\""));
            Afirmar.Igual("uno dos tres", ExportadorAlertas.Campo("uno\r\ndos\ntres")); Afirmar.Igual("", ExportadorAlertas.Campo(null)); Afirmar.Igual("", ExportadorAlertas.Campo(""));
            foreach (var peligro in new[] { "=SUMA(A1)", "+1+1", "-2", "@cmd" }) Afirmar.Verdad(ExportadorAlertas.Campo(peligro).StartsWith("'"), peligro);
            var a = new Alerta { Codigo = "A1", Severidad = Severidad.Advertencia, Titulo = "t", Causa = "c", Accion = "a", Cuenta = "=HYPERLINK(\"http://x\")" };
            var texto = Encoding.UTF8.GetString(ExportadorAlertas.ACsv(new[] { a }));
            Afirmar.Verdad(!texto.Contains(";=HYPERLINK") && texto.Contains("'=HYPERLINK"), "la cuenta del Excel no se vuelve fórmula");
        });
        test("CSV de alertas: el estado distingue abierta, informada, ignorada, normalizada y aceptada con quién", () =>
        {
            Alerta A(Severidad sv, ResolucionAlerta r = ResolucionAlerta.Ninguna, string? por = null) => new() { Codigo = "A6", Severidad = sv, Titulo = "t", Causa = "c", Accion = "a", Resolucion = r, ResueltaPor = por };
            Afirmar.Igual("Abierta, bloquea", ExportadorAlertas.EstadoTexto(A(Severidad.Bloqueante))); Afirmar.Igual("Aceptada", ExportadorAlertas.EstadoTexto(A(Severidad.Bloqueante, ResolucionAlerta.Aceptada, "x")));
            Afirmar.Igual("Informada, no bloquea", ExportadorAlertas.EstadoTexto(A(Severidad.Advertencia))); Afirmar.Igual("Informada", ExportadorAlertas.EstadoTexto(A(Severidad.Informativa)));
            Afirmar.Igual("Ignorada", ExportadorAlertas.EstadoTexto(A(Severidad.Advertencia, ResolucionAlerta.Ignorada))); Afirmar.Igual("Normalizada", ExportadorAlertas.EstadoTexto(A(Severidad.Advertencia, ResolucionAlerta.Normalizada)));
        });
    }
}
