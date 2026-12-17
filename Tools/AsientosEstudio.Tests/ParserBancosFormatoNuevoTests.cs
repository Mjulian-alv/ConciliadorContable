// Fecha: 17/12/2026 - TAREA: 00300 - Linea: 1,2,3,4 - BANCOS en el formato nuevo de Contable (una hoja por banco, «Total» + «Diferencia», sin «ASIENTO n») con planillas armadas en el test.
using AsientosEstudio.Core;

static class ParserBancosFormatoNuevoTests
{
    static object?[] F(params object?[] c) => c;
    static readonly object?[] Titulos = F("Cuenta", "Descripción", "Debe", "Haber");
    static readonly object?[] Total = F("", "Total", 10, 10);
    static readonly object?[] Dif = F("", "Diferencia (Haber - Debe)", "", 0);

    static IReadOnlyList<HojaLeida> Leer(string libro, params HojaCruda[] hojas) =>
        new ParserBancos().Leer(new LibroCrudo { Nombre = libro, HashExcel = new string('0', 64), Hojas = hojas });

    static HojaCruda Hoja(string nombre, params object?[][] filas) => ParserBancosTests.Hoja(nombre, filas);

    public static void Run(Action<string, Action> test)
    {
        test("Bancos nuevo: un asiento por hoja, mes del título, concepto «MM-AAAA-HOJA» y las líneas con su fila", () =>
        {
            var a = Leer("x.xlsx", Hoja("NBSF", F("NBSF 09-2026"), Titulos,
                F("4.01.06.006", "COMISIONES", 10, 0), F("1.01.01.005", "NBSF", null, 10), Total, Dif)).Single().Asientos.Single();
            Afirmar.Igual(new Mes(2026, 9), a.Mes!.Value); Afirmar.Igual("09-2026-NBSF", a.Concepto); Afirmar.Igual(EstadoAsiento.Registrable, a.Estado);
            Afirmar.Igual(2, a.Lineas.Count); Afirmar.Igual(3, a.Lineas[0].Fila); Afirmar.Igual("4.01.06.006", a.Lineas[0].Codigo); Afirmar.Igual(10m, a.Lineas[1].Haber);
            Afirmar.Igual(2, a.FilaEncabezado);
        });
        test("Bancos nuevo: el mes se lee de los cuatro formatos de título y no de las fechas completas", () =>
        {
            foreach (var t in new[] { "BNA CC 09 2026", "MACRO FACE 09.2026", "SANTANDER - 09- 2026", "Asiento - Consolidado Bancario - 03/12/2026 12:08 - MACRO 09-2026.xlsx (05/10/2026 12:29)" })
            {
                var a = Leer("x.xlsx", Hoja("H", F(t), Titulos, F("1.1", "X", 10), F("1.2", "Y", null, 10), Total, Dif)).Single().Asientos.Single();
                Afirmar.Igual(new Mes(2026, 9), a.Mes!.Value, t);
            }
        });
        test("Bancos nuevo: sin mes en el título se usa el del nombre del archivo; sin ninguno queda sin mes (M1)", () =>
        {
            var h = Hoja("H", F("Consolidado del 03/12/2026"), Titulos, F("1.1", "X", 10), F("1.2", "Y", null, 10), Total, Dif);
            Afirmar.Igual(new Mes(2026, 9), Leer("ASIENTOS BANCOS 09-2026.xlsx", h).Single().Asientos.Single().Mes!.Value);
            Afirmar.Verdad(Leer("bancos.xlsx", h).Single().Asientos.Single().Mes is null, "sin mes en ningún lado");
        });
        test("Bancos nuevo: lo que hay debajo del total, sin encabezado, es un asiento propio y la nota suelta se ignora", () =>
        {
            var asientos = Leer("x.xlsx", Hoja("BBVA", F("BBVA 09-2026"), Titulos, F("1.1", "X", 10), F("1.2", "Y", null, 10), Total, Dif, F(),
                F("4.01.06.010", "Gastos", 7), F("2.01.06.016", "a Deuda Plan Ahorro (P)", null, 7), F(null, "Por actualización valor cuota"), F(),
                F("2.2", "Otro", 3), F("2.3", "Contra", null, 3))).Single().Asientos;
            Afirmar.Igual(3, asientos.Count);
            Afirmar.Igual("1", asientos[0].NumeroOrigen); Afirmar.Igual("2", asientos[1].NumeroOrigen); Afirmar.Igual("3", asientos[2].NumeroOrigen);
            Afirmar.Igual(2, asientos[1].Lineas.Count); Afirmar.Igual(8, asientos[1].FilaEncabezado); Afirmar.Igual("09-2026-BBVA", asientos[1].Concepto);
            Afirmar.Igual(2, asientos[2].Lineas.Count);
            Afirmar.Verdad(asientos.All(a => a.Estado == EstadoAsiento.Registrable), "los tres se registran");
            Afirmar.Igual(3, asientos.Select(a => new ClaveAsiento(a.Hoja, a.FilaEncabezado)).Distinct().Count());
        });
        test("Bancos nuevo: «Las transferencias…» / «Este asiento no se registra» hasta el final de la hoja no se registra (A10)", () =>
        {
            var asientos = Leer("x.xlsx", Hoja("GALICIA", F("GALICIA 09-2026"), Titulos, F("1.1", "X", 10), F("1.2", "Y", null, 10), Total, Dif, F(),
                F("Las transferencias hacia otros bancos se registran en el Banco receptor."), F("Este asiento no se registra"),
                F(null, "BANCO BBVA CC 1064/9", 5), F(null, "GALICIA", null, 5))).Single().Asientos;
            Afirmar.Igual(2, asientos.Count);
            Afirmar.Igual(EstadoAsiento.Registrable, asientos[0].Estado); Afirmar.Igual(EstadoAsiento.NoSeRegistra, asientos[1].Estado);
            Afirmar.Igual(2, asientos[1].Lineas.Count);
        });
        test("Bancos nuevo: una línea con cuenta y sin Debe ni Haber se omite y se avisa (A17); un 0 explícito sigue siendo línea", () =>
        {
            var libro = new LibroLeido { Tipo = TipoPlanilla.Bancos, Nombre = "x.xlsx", HashExcel = new string('0', 64),
                Hojas = Leer("x.xlsx", Hoja("BNA CA", F("BNA 09-2026"), Titulos, F("1.1", "X", 10, 0), F("4.01.16.010", "IMP A LOS DEB Y CRED NO COMP"), F("1.2", "Y", null, 10), Total, Dif)) };
            var a = libro.Asientos.Single();
            Afirmar.Igual(2, a.Lineas.Count); Afirmar.Igual(1, a.LineasSinImporte.Count); Afirmar.Igual(4, a.LineasSinImporte[0].Fila);
            var r = Validador.Validar(libro);
            var alerta = r.Alertas.Single(x => x.Codigo == "A17");
            Afirmar.Igual(Severidad.Informativa, alerta.Severidad); Afirmar.Igual(4, alerta.Fila!.Value);
            Afirmar.Verdad(!r.Alertas.Any(x => x.BloqueaGeneracion), "no bloquea");
        });

        // Fecha: 17/12/2026 - TAREA: 00300 - Linea: 1,2,3,4 - Revisión 1 de Codex (hallazgos 1 a 7): un caso por hallazgo.
        test("Bancos nuevo (rev. 1, h.1): una línea con cuenta «Diferencia de cambio» es un movimiento y no el cierre", () =>
        {
            var a = Leer("x.xlsx", Hoja("H", F("H 09-2026"), Titulos, F("1.1", "X", 10), F("5.1", "Diferencia de cambio", 5), F("1.2", "Y", null, 15), Total, Dif)).Single().Asientos.Single();
            Afirmar.Igual(3, a.Lineas.Count);
        });
        test("Bancos nuevo (rev. 1, h.2): una nota «Las transferencias pendientes…» antes del total no corta el asiento", () =>
        {
            var a = Leer("x.xlsx", Hoja("H", F("H 09-2026"), Titulos, F("1.1", "X", 10), F("Las transferencias pendientes se conciliaron"), F("1.2", "Y", null, 10), Total, Dif)).Single().Asientos;
            Afirmar.Igual(1, a.Count); Afirmar.Igual(EstadoAsiento.Registrable, a[0].Estado); Afirmar.Igual(2, a[0].Lineas.Count);
        });
        test("Bancos nuevo (rev. 1, h.3): un subtotal «Total» no parte el principal; una fila vacía entre el Debe y el Haber de un adicional no lo parte; una nota entre dos adicionales los separa", () =>
        {
            var a = Leer("x.xlsx", Hoja("H", F("H 09-2026"), Titulos, F("1.1", "X", 4), F(null, "Total", 4, 0), F("1.3", "Z", 6), F("1.2", "Y", null, 10), Total, Dif, F(),
                F("2.1", "A", 7), F(), F("2.2", "B", null, 7), F(null, "Por actualización valor cuota"),
                F("3.1", "C", 3), F("3.2", "D", null, 3))).Single().Asientos;
            Afirmar.Igual(3, a.Count);
            Afirmar.Igual(3, a[0].Lineas.Count); // el subtotal «Total» no es un movimiento (revisión 2, hallazgo 6)
            Afirmar.Igual(2, a[1].Lineas.Count); Afirmar.Igual(2, a[2].Lineas.Count);
        });
        test("Bancos nuevo (rev. 1, h.4): una tabla auxiliar con los títulos nuevos al pie de una hoja del formato viejo no cambia su lectura ni su detección", () =>
        {
            var h = Hoja("BBVA", F("MES 05/2026"), F("ASIENTO 1"), F("Código", "Cuenta / concepto", "Debe", "Haber"), F("1.1", "X", 10), F("1.2", "Y", null, 10), F(null, "SUMATORIA DEL ASIENTO", 10, 10), F(),
                Titulos, F("9.9", "Aux", 1), F("", "Diferencia (Haber - Debe)", "", 0));
            Afirmar.Igual("05-2026-BBVA", Leer("x.xlsx", h).Single().Asientos.Single().Concepto);
            Afirmar.Igual(TipoPlanilla.Bancos, DetectorTipo.Detectar(new LibroCrudo { Nombre = "x", HashExcel = "0", Hojas = new[] { h } }).Tipo!.Value);
            var dev = Hoja("05-2026", F("ASIENTO X"), F("Cuenta", "Descripción", "Debe", "Haber"), F("1.1", "Diferencia de cambio", 5), F("1.2", "Y", null, 5), F(null, "TOTAL", 5, 5));
            Afirmar.Igual(TipoPlanilla.Devengamientos, DetectorTipo.Detectar(new LibroCrudo { Nombre = "x", HashExcel = "0", Hojas = new[] { dev } }).Tipo!.Value);
        });
        test("Bancos nuevo (rev. 1, h.5 y 6): «NBSF 1 - 09-2026» se lee como septiembre; con dígitos Unicode no se rompe la carga", () =>
        {
            Afirmar.Igual(new Mes(2026, 9), Meses.BuscarEnTitulo("NBSF 1 - 09-2026")!.Value);
            Afirmar.Verdad(Meses.BuscarEnTitulo("NBSF \u0660\u0669-2026") is null, "dígitos Unicode no son un mes");
            Afirmar.Verdad(Meses.BuscarEnTitulo("Consolidado del 03/12/2026") is null, "una fecha completa no es un mes");
        });
        test("Bancos nuevo (rev. 1, h.7): un adicional con todas las cuentas sin importe se omite (A8) y avisa cada fila (A17)", () =>
        {
            var libro = new LibroLeido { Tipo = TipoPlanilla.Bancos, Nombre = "x.xlsx", HashExcel = new string('0', 64),
                Hojas = Leer("x.xlsx", Hoja("H", F("H 09-2026"), Titulos, F("1.1", "X", 10), F("1.2", "Y", null, 10), Total, Dif, F(), F("2.1", "A"), F("2.2", "B"))) };
            var r = Validador.Validar(libro);
            Afirmar.Igual(1, r.Alertas.Count(x => x.Codigo == "A8")); Afirmar.Igual(2, r.Alertas.Count(x => x.Codigo == "A17"));
        });
        // Fecha: 17/12/2026 - TAREA: 00300 - Linea: 1,2,3,4 - Revisión 2 de Codex (hallazgos 1 a 6): un caso por hallazgo.
        test("Bancos nuevo (rev. 2, h.1): una hoja con «Total» y sin «Diferencia» se lee con el lector nuevo y no se pierde", () =>
        {
            var h = Hoja("H", F("H 09-2026"), Titulos, F("1.1", "X", 10), F("1.2", "Y", null, 10), Total);
            Afirmar.Igual(2, Leer("x.xlsx", h).Single().Asientos.Single().Lineas.Count);
            Afirmar.Igual(TipoPlanilla.Bancos, DetectorTipo.Detectar(new LibroCrudo { Nombre = "x", HashExcel = "0", Hojas = new[] { h } }).Tipo!.Value);
        });
        test("Bancos nuevo (rev. 2, h.2): dos adicionales descuadrados que se compensan salen como dos asientos (y cada uno avisa su descuadre)", () =>
        {
            var libro = new LibroLeido { Tipo = TipoPlanilla.Bancos, Nombre = "x.xlsx", HashExcel = new string('0', 64),
                Hojas = Leer("x.xlsx", Hoja("H", F("H 09-2026"), Titulos, F("1.1", "X", 10), F("1.2", "Y", null, 10), Total, Dif, F(),
                    F("2.1", "A", 100), F("2.2", "B", null, 90), F(), F("3.1", "C", 90), F("3.2", "D", null, 100))) };
            Afirmar.Igual(3, libro.Asientos.Count());
            Afirmar.Igual(2, Validador.Validar(libro).Alertas.Count(x => x.Codigo == "A6"));
        });
        test("Bancos nuevo (rev. 2, h.3): una fecha completa con espacios («03/ 12/2026») no se toma como mes", () =>
        {
            Afirmar.Verdad(Meses.BuscarEnTitulo("MACRO 03/ 12/2026") is null, "fecha con espacios");
            Afirmar.Igual(new Mes(2026, 9), Meses.BuscarEnTitulo("MACRO 03/ 12/2026 - 09-2026")!.Value);
        });
        test("Bancos nuevo (rev. 2, h.4): un rótulo «Este asiento no se registra» antes de un «Total» existente no excluye los movimientos", () =>
        {
            var a = Leer("x.xlsx", Hoja("H", F("H 09-2026"), Titulos, F("1.1", "X", 10), F("Este asiento no se registra"), F("1.2", "Y", null, 10), Total, F("nota"), Dif)).Single().Asientos;
            Afirmar.Igual(1, a.Count); Afirmar.Igual(EstadoAsiento.Registrable, a[0].Estado); Afirmar.Igual(2, a[0].Lineas.Count);
        });
        test("Bancos nuevo (rev. 2, h.5): un «MES» posterior con una tabla auxiliar de títulos nuevos no desplaza al lector viejo", () =>
        {
            var h = Hoja("BBVA", F("MES 05/2026"), F("ASIENTO 1"), F("Código", "Cuenta / concepto", "Debe", "Haber"), F("1.1", "X", 10), F("1.2", "Y", null, 10), F(),
                F("MES 06/2026"), F(), Titulos, F("9.9", "Aux", 1), F("", "Diferencia informativa", "", 0));
            Afirmar.Igual(2, Leer("x.xlsx", h).Single().Asientos.Single(a => a.Mes == new Mes(2026, 5)).Lineas.Count);
        });
        test("Bancos nuevo: el detector lo reconoce como BANCOS y no como DEVENGAMIENTOS, y el formato viejo sigue andando", () =>
        {
            var nuevo = new LibroCrudo { Nombre = "x.xlsx", HashExcel = "0", Hojas = new[] {
                Hoja("A", F("A 09-2026"), Titulos, F("1.1", "X", 10), F("1.2", "Y", null, 10), Total, Dif),
                Hoja("B", F("B 09-2026"), Titulos, F("1.1", "X", 10), F("1.2", "Y", null, 10), Total, Dif) } };
            Afirmar.Igual(TipoPlanilla.Bancos, DetectorTipo.Detectar(nuevo).Tipo!.Value);
            var viejo = new LibroCrudo { Nombre = "y.xlsx", HashExcel = "0", Hojas = new[] {
                Hoja("A", F("MES 05/2026"), F("ASIENTO 1"), F("Código", "Cuenta / concepto", "Debe", "Haber"), F("1.1", "X", 10), F("1.2", "Y", null, 10), F(null, "SUMATORIA DEL ASIENTO", 10, 10)) } };
            Afirmar.Igual(TipoPlanilla.Bancos, DetectorTipo.Detectar(viejo).Tipo!.Value);
            Afirmar.Igual("05-2026-A", Leer("y.xlsx", viejo.Hojas[0]).Single().Asientos.Single().Concepto);
        });
    }
}
