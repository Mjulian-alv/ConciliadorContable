// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 7,8 - Parámetros canónicos (clave del aviso A16) y persistencia: schema, configuración, historial de generaciones y sus alertas.
// Las pruebas con base usan una base desechable en LocalDB (o la de la variable ASIENTOS_TEST_SQL) y se saltan, avisando, si no hay SQL: no tocan la base productiva.
using AsientosEstudio.Core;
using AsientosEstudio.Core.Data;
using Conciliador.Comun;
using Dapper;
using Microsoft.Data.SqlClient;

static class HistorialTests
{
    static readonly Mes May = new(2026, 5), Jun = new(2026, 6), Ago = new(2026, 8);
    static readonly DateTime Ahora = new(2026, 12, 3, 9, 30, 0);

    static Alerta Al(string codigo, Severidad sev, string titulo = "Título", string causa = "Causa", ResolucionAlerta res = ResolucionAlerta.Ninguna, string? por = null,
        string? hoja = "BBVA", Mes? mes = null, int? fila = null, string? cuenta = null, string? detalle = null, string? asiento = null) => new()
    {
        Codigo = codigo, Severidad = sev, Titulo = titulo, Causa = causa, Accion = "Acción", Hoja = hoja, Mes = mes, Fila = fila, Cuenta = cuenta, Detalle = detalle,
        AsientoTexto = asiento, Resolucion = res, ResueltaPor = por,
    };

    static ParametrosGeneracion P(TipoPlanilla t = TipoPlanilla.Bancos, params Mes[] meses) => ParametrosGeneracion.Desde(t, meses.Length == 0 ? new[] { May, Jun } : meses, new OpcionesTxt());

    static NuevaGeneracion G(string archivo = "BANCOS FCE 2027.xlsx", string hash = "a", string usuario = "M. Julián", ParametrosGeneracion? p = null, IReadOnlyList<Alerta>? alertas = null,
        DateTime? fecha = null, string hashTxt = "b") => new(usuario, archivo, hash.PadRight(64, '0'), p ?? P(), 140, 965, 44074058175.96m, 44074058175.97m, @"C:\salida\" + archivo + ".txt", hashTxt.PadRight(64, '0'),
        alertas ?? Array.Empty<Alerta>(), fecha ?? Ahora);

    static int Cuenta(SqlConnection cn, string tabla) => cn.ExecuteScalar<int>($"SELECT COUNT(*) FROM asientos.{tabla}");

    public static void Run(Action<string, Action> test)
    {
        // ---------------------------------------------------------------- sin base
        test("Parámetros: el JSON es canónico (meses ordenados y sin repetir, propiedades en orden fijo) y no depende de la cultura", () =>
        {
            const string esperado = "{\"tipo\":\"Bancos\",\"meses\":[\"2026-05\",\"2026-06\"],\"codificacion\":\"Windows1252\",\"formatoFecha\":\"DdMmAaaa\",\"numeracion\":\"CorrelativoGlobal\",\"filaDeTitulos\":false}";
            Afirmar.Igual(esperado, P(TipoPlanilla.Bancos, May, Jun).ToJson());
            Afirmar.Igual(esperado, P(TipoPlanilla.Bancos, Jun, May, May).ToJson()); // otro orden y un mes repetido: mismo JSON
            var antes = System.Globalization.CultureInfo.CurrentCulture;
            try { System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("ar-SA"); Afirmar.Igual(esperado, P(TipoPlanilla.Bancos, May, Jun).ToJson()); }
            finally { System.Globalization.CultureInfo.CurrentCulture = antes; }
        });
        test("Parámetros: cada parámetro que cambia el TXT cambia el JSON (tipo, meses, codificación, fecha, numeración, títulos)", () =>
        {
            var baseJson = P().ToJson();
            var o = new OpcionesTxt();
            var otros = new[]
            {
                P(TipoPlanilla.Varios).ToJson(), P(TipoPlanilla.Bancos, May).ToJson(), P(TipoPlanilla.Bancos, May, Jun, Ago).ToJson(),
                ParametrosGeneracion.Desde(TipoPlanilla.Bancos, new[] { May, Jun }, o with { Codificacion = CodificacionTxt.Utf8 }).ToJson(),
                ParametrosGeneracion.Desde(TipoPlanilla.Bancos, new[] { May, Jun }, o with { FormatoFecha = FormatoFechaTxt.AaaaMmDd }).ToJson(),
                ParametrosGeneracion.Desde(TipoPlanilla.Bancos, new[] { May, Jun }, o with { Numeracion = NumeracionAsientos.ReiniciaPorFecha }).ToJson(),
                ParametrosGeneracion.Desde(TipoPlanilla.Bancos, new[] { May, Jun }, o with { FilaDeTitulos = true }).ToJson(),
            };
            Afirmar.Igual(8, otros.Append(baseJson).Distinct().Count(), "JSON distintos (los 7 que cambian un parámetro y el de base)");
        });
        test("Meses: el texto ISO ordena bien como texto y tiene siempre 7 caracteres", () =>
        {
            Afirmar.Igual("2026-05", May.TextoIso); Afirmar.Igual("2028-02", new Mes(2028, 2).TextoIso);
            var orden = new[] { new Mes(2027, 1), May, new Mes(2026, 12) }.Select(m => m.TextoIso).OrderBy(x => x, StringComparer.Ordinal).ToList();
            Afirmar.Igual("2026-05,2026-12,2027-01", string.Join(",", orden));
        });

        // ---------------------------------------------------------------- con base
        var maestra = Environment.GetEnvironmentVariable("ASIENTOS_TEST_SQL") ?? @"Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=20";
        var nombre = "AsientosTest_" + Guid.NewGuid().ToString("N");
        var conectada = false; var motivo = "";
        var original = SqlDb.ConnectionString;
        try
        {
            using var admin = new SqlConnection(maestra); admin.Open();
            admin.Execute("DECLARE @s nvarchar(max)='CREATE DATABASE '+QUOTENAME(@N); EXEC(@s)", new { N = nombre });
            conectada = true;
        }
        catch (Exception ex) { motivo = ex.GetType().Name + ". Definí ASIENTOS_TEST_SQL"; }

        var pruebas = new List<(string, Action)>();
        void Con(string n, Action a) => pruebas.Add((n, a));

        Con("Base: el schema se crea solo, es idempotente y NO tiene tabla de mapeos de cuentas (se decidió no usarlos)", () =>
        {
            AsientosDb.Inicializar(); AsientosDb.Inicializar();
            using var cn = AsientosDb.Open();
            var tablas = cn.Query<string>("SELECT t.name FROM sys.tables t WHERE t.schema_id = SCHEMA_ID('asientos') ORDER BY t.name").ToList();
            Afirmar.Igual("Configuracion,GeneracionAlertas,Generaciones", string.Join(",", tablas));
            cn.Execute(SqlSchemaParaPruebas()); // correrlo de nuevo sobre una base ya creada no falla ni duplica
            Afirmar.Igual(3, cn.ExecuteScalar<int>("SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID('asientos')"), "tablas");
            Afirmar.Verdad(cn.ExecuteScalar<int>("SELECT COUNT(*) FROM sys.indexes WHERE name = 'IX_AsientosGeneraciones_HashExcel'") == 1, "índice del A16");
        });
        Con("Configuración en la base: una base nueva devuelve los valores de fábrica; guardar y leer devuelve lo mismo", () =>
        {
            Afirmar.Igual(new ConfiguracionAsientos(), ConfiguracionStorage.Obtener());
            var c = new ConfiguracionAsientos { CarpetaDestino = @"C:\Otra\Carpeta", Codificacion = CodificacionTxt.Utf8, FormatoFecha = FormatoFechaTxt.AaaaMmDd, Numeracion = NumeracionAsientos.ReiniciaPorFecha, FilaDeTitulos = true, TamanoMaximoMB = 35 };
            Afirmar.Igual(0, ConfiguracionStorage.Guardar(c).Count, "problemas"); Afirmar.Igual(c, ConfiguracionStorage.Obtener());
        });
        Con("Configuración en la base: guardar dos veces actualiza (no duplica las seis claves) y una configuración inválida no escribe nada", () =>
        {
            var primera = new ConfiguracionAsientos { TamanoMaximoMB = 30 };
            ConfiguracionStorage.Guardar(primera); ConfiguracionStorage.Guardar(primera with { TamanoMaximoMB = 40 });
            using var cn = AsientosDb.Open();
            Afirmar.Igual(6, Cuenta(cn, "Configuracion"), "claves");
            var problemas = ConfiguracionStorage.Guardar(primera with { CarpetaDestino = "", TamanoMaximoMB = 99 });
            Afirmar.Verdad(problemas.Count >= 1, "devuelve problemas"); Afirmar.Igual(40, ConfiguracionStorage.Obtener().TamanoMaximoMB, "no se escribió nada");
            Afirmar.Igual(6, Cuenta(cn, "Configuracion"), "claves tras el intento inválido");
        });
        Con("Historial: se registra la generación con todos sus datos, el rango de meses y sus alertas", () =>
        {
            var alertas = new[]
            {
                Al("A1", Severidad.Advertencia, "Línea sin código de cuenta", "La línea «COMAFI BURSATIL» no tiene código.", hoja: "COMAFI", mes: May, fila: 4, cuenta: "COMAFI BURSATIL", asiento: "05-2026-COMAFI"),
                Al("A5", Severidad.Advertencia, "Descuadre por redondeo", "Queda 0,01.", hoja: "MACRO 663", mes: Jun, detalle: "Debe 300,00 · Haber 300,01 · diferencia −0,01"),
                Al("A6", Severidad.Bloqueante, "Asiento descuadrado", "Diferencia de 1.250,00.", res: ResolucionAlerta.Aceptada, por: "M. Julián", hoja: "06-2026", mes: Jun),
                Al("A7", Severidad.Informativa, "Informativo excluido", "Excluido."),
            };
            var id = HistorialStorage.Registrar(G(p: P(TipoPlanilla.Bancos, Jun, May), alertas: alertas, hash: "9f3c"));
            var g = HistorialStorage.Obtener(id)!;
            Afirmar.Igual("M. Julián", g.Usuario); Afirmar.Igual(TipoPlanilla.Bancos, g.Tipo); Afirmar.Igual("BANCOS FCE 2027.xlsx", g.ArchivoOrigen); Afirmar.Igual("9f3c".PadRight(64, '0'), g.HashExcel);
            Afirmar.Igual("2026-05", g.MesDesde); Afirmar.Igual("2026-06", g.MesHasta); Afirmar.Igual(Ahora, g.FechaHora);
            Afirmar.Igual(140, g.Asientos); Afirmar.Igual(965, g.Lineas); Afirmar.Igual(44074058175.96m, g.TotalDebe); Afirmar.Igual(44074058175.97m, g.TotalHaber); Afirmar.Igual(-0.01m, g.Diferencia);
            Afirmar.Igual(P(TipoPlanilla.Bancos, May, Jun).ToJson(), g.Parametros); Afirmar.Igual(@"C:\salida\BANCOS FCE 2027.xlsx.txt", g.ArchivoTxt);
            // 1 aceptada (A6), 1 sin cuenta (A1), 1 descuadre de centavo (A5: el A6 es bloqueante) y 2 advertencias (A1 y A5).
            Afirmar.Igual("1,1,1,2", $"{g.AlertasAceptadas},{g.LineasSinCuenta},{g.DescuadresDeCentavo},{g.Advertencias}");
            var guardadas = HistorialStorage.Alertas(id);
            Afirmar.Igual(4, guardadas.Count); Afirmar.Igual("A1,A5,A6,A7", string.Join(",", guardadas.Select(a => a.Codigo)));
            var a1 = guardadas[0]; Afirmar.Igual("Advertencia", a1.Severidad); Afirmar.Igual("COMAFI", a1.Hoja!); Afirmar.Igual("2026-05", a1.Mes!); Afirmar.Igual(4, a1.Fila!.Value);
            Afirmar.Igual("COMAFI BURSATIL", a1.Cuenta!); Afirmar.Igual("05-2026-COMAFI", a1.Asiento!); Afirmar.Igual("Línea sin código de cuenta: La línea «COMAFI BURSATIL» no tiene código.", a1.Mensaje);
            Afirmar.Igual("Ninguna", a1.Resolucion); Afirmar.Verdad(a1.ResueltaPor is null && a1.ResueltaEn is null, "sin resolver");
            var a6 = guardadas[2]; Afirmar.Igual("Aceptada", a6.Resolucion); Afirmar.Igual("M. Julián", a6.ResueltaPor!); Afirmar.Igual(Ahora, a6.ResueltaEn!.Value);
            Afirmar.Igual("Debe 300,00 · Haber 300,01 · diferencia −0,01", guardadas[1].Detalle!);
        });
        Con("Historial: los conteos de la lista (aceptadas, sin cuenta, centavos, advertencias) salen de las alertas guardadas", () =>
        {
            var alertas = new[]
            {
                Al("A1", Severidad.Advertencia), Al("A1", Severidad.Advertencia), Al("A1", Severidad.Advertencia),
                Al("A5", Severidad.Advertencia), Al("A6", Severidad.Advertencia), Al("A6", Severidad.Bloqueante, res: ResolucionAlerta.Aceptada, por: "x"),
                Al("A3", Severidad.Advertencia, res: ResolucionAlerta.Ignorada), Al("A7", Severidad.Informativa),
            };
            var g = HistorialStorage.Obtener(HistorialStorage.Registrar(G(archivo: "conteos.xlsx", alertas: alertas)))!;
            Afirmar.Igual(1, g.AlertasAceptadas, "aceptadas"); Afirmar.Igual(3, g.LineasSinCuenta, "sin cuenta"); Afirmar.Igual(2, g.DescuadresDeCentavo, "centavos (A5 y el A6 de 0,01, no el bloqueante)"); Afirmar.Igual(6, g.Advertencias, "advertencias");
        });
        Con("Historial: textos largos se cortan al tamaño de la columna en vez de romper el registro", () =>
        {
            var larga = new string('x', 5000);
            var id = HistorialStorage.Registrar(G(archivo: "largo.xlsx", usuario: new string('u', 300), alertas: new[] { Al("A1", Severidad.Advertencia, causa: larga, hoja: new string('h', 300), cuenta: larga, detalle: larga, asiento: larga) }));
            var g = HistorialStorage.Obtener(id)!; var a = HistorialStorage.Alertas(id).Single();
            Afirmar.Igual(100, g.Usuario.Length); Afirmar.Igual(1000, a.Mensaje.Length); Afirmar.Igual(100, a.Hoja!.Length); Afirmar.Igual(300, a.Cuenta!.Length); Afirmar.Igual(500, a.Detalle!.Length); Afirmar.Igual(100, a.Asiento!.Length);
            Afirmar.Verdad(a.Mensaje.EndsWith("…"), "avisa que se cortó");
        });
        Con("Historial: es atómico — si falla el guardado de una alerta no queda ni la generación ni ninguna alerta", () =>
        {
            using var cn = AsientosDb.Open();
            int g0 = Cuenta(cn, "Generaciones"), a0 = Cuenta(cn, "GeneracionAlertas");
            var lanzo = false;
            try { HistorialStorage.Registrar(G(archivo: "atomico.xlsx", alertas: new[] { Al("A1", Severidad.Advertencia), Al("A99999", Severidad.Advertencia) })); } // «A99999» no entra en VARCHAR(4)
            catch (SqlException) { lanzo = true; }
            Afirmar.Verdad(lanzo, "tenía que fallar");
            Afirmar.Igual(g0, Cuenta(cn, "Generaciones"), "generaciones"); Afirmar.Igual(a0, Cuenta(cn, "GeneracionAlertas"), "alertas");
        });
        Con("Historial: sin meses no se registra (la generación necesita un rango)", () =>
        {
            var lanzo = false;
            try { HistorialStorage.Registrar(G(p: new ParametrosGeneracion(TipoPlanilla.Bancos, Array.Empty<Mes>(), CodificacionTxt.Windows1252, FormatoFechaTxt.DdMmAaaa, NumeracionAsientos.CorrelativoGlobal, false))); }
            catch (ArgumentException) { lanzo = true; }
            Afirmar.Verdad(lanzo, "ArgumentException");
        });
        Con("Historial: la lista va de la más reciente a la más vieja y filtra por tipo, alertas aceptadas, líneas sin cuenta y texto (con % y _ literales)", () =>
        {
            using (var cn = AsientosDb.Open()) { cn.Execute("DELETE asientos.GeneracionAlertas; DELETE asientos.Generaciones;"); }
            HistorialStorage.Registrar(G(archivo: "VIEJO BANCOS.xlsx", fecha: new DateTime(2026, 10, 1, 8, 0, 0), alertas: new[] { Al("A1", Severidad.Advertencia) }));
            HistorialStorage.Registrar(G(archivo: "VARIOS 05-2026.xlsx", p: P(TipoPlanilla.Varios), usuario: "Otra Persona", fecha: new DateTime(2026, 11, 1, 8, 0, 0),
                alertas: new[] { Al("A6", Severidad.Bloqueante, res: ResolucionAlerta.Aceptada, por: "Otra Persona") }));
            HistorialStorage.Registrar(G(archivo: "descuento 100% final_v2.xlsx", p: P(TipoPlanilla.Devengamientos), fecha: new DateTime(2026, 11, 20, 8, 0, 0)));
            HistorialStorage.Registrar(G(archivo: "descuento 1000 finalXv2.xlsx", p: P(TipoPlanilla.Devengamientos), fecha: new DateTime(2026, 11, 25, 8, 0, 0)));
            string Nombres(FiltroHistorial? f = null) => string.Join("|", HistorialStorage.Listar(f).Select(g => g.ArchivoOrigen));
            Afirmar.Igual("descuento 1000 finalXv2.xlsx|descuento 100% final_v2.xlsx|VARIOS 05-2026.xlsx|VIEJO BANCOS.xlsx", Nombres());
            Afirmar.Igual("VARIOS 05-2026.xlsx", Nombres(new FiltroHistorial { Tipo = TipoPlanilla.Varios }));
            Afirmar.Igual("VARIOS 05-2026.xlsx", Nombres(new FiltroHistorial { SoloConAlertasAceptadas = true }));
            Afirmar.Igual("VIEJO BANCOS.xlsx", Nombres(new FiltroHistorial { SoloConLineasSinCuenta = true }));
            Afirmar.Igual("VARIOS 05-2026.xlsx", Nombres(new FiltroHistorial { Texto = "otra pers" })); // por usuario
            Afirmar.Igual("descuento 100% final_v2.xlsx", Nombres(new FiltroHistorial { Texto = "100%" }));      // el % es literal, no comodín
            Afirmar.Igual("descuento 100% final_v2.xlsx", Nombres(new FiltroHistorial { Texto = "final_v2" }));   // el _ es literal, no «cualquier carácter»
            Afirmar.Igual("", Nombres(new FiltroHistorial { Texto = "[a-z]" }));                                  // el [ es literal, no un rango
            Afirmar.Igual(2, HistorialStorage.Listar(new FiltroHistorial { Maximo = 2 }).Count, "máximo");
            Afirmar.Igual("descuento 1000 finalXv2.xlsx", HistorialStorage.Ultima()!.ArchivoOrigen);
        });
        Con("A16: se reconoce un Excel ya generado con los mismos parámetros, aunque los meses vengan en otro orden, y devuelve la más reciente", () =>
        {
            using (var cn = AsientosDb.Open()) { cn.Execute("DELETE asientos.GeneracionAlertas; DELETE asientos.Generaciones;"); }
            HistorialStorage.Registrar(G(hash: "excel1", fecha: new DateTime(2026, 11, 1, 8, 0, 0), usuario: "Primero"));
            var id2 = HistorialStorage.Registrar(G(hash: "excel1", fecha: new DateTime(2026, 11, 2, 8, 0, 0), usuario: "Segundo"));
            var previa = HistorialStorage.BuscarPrevia("excel1".PadRight(64, '0'), P(TipoPlanilla.Bancos, Jun, May));
            Afirmar.Verdad(previa is not null, "debería encontrarla"); Afirmar.Igual(id2, previa!.Id); Afirmar.Igual("Segundo", previa.Usuario); Afirmar.Igual(new DateTime(2026, 11, 2, 8, 0, 0), previa.FechaHora);
        });
        Con("A16: otro Excel, otro mes, otro tipo o una opción distinta del TXT NO es «ya generado»", () =>
        {
            using (var cn = AsientosDb.Open()) { cn.Execute("DELETE asientos.GeneracionAlertas; DELETE asientos.Generaciones;"); }
            HistorialStorage.Registrar(G(hash: "excel1"));
            var h = "excel1".PadRight(64, '0');
            Afirmar.Verdad(HistorialStorage.BuscarPrevia(h, P()) is not null, "control: sí la encuentra");
            Afirmar.Verdad(HistorialStorage.BuscarPrevia("otro".PadRight(64, '0'), P()) is null, "otro Excel");
            Afirmar.Verdad(HistorialStorage.BuscarPrevia(h, P(TipoPlanilla.Bancos, May)) is null, "otro rango de meses");
            Afirmar.Verdad(HistorialStorage.BuscarPrevia(h, P(TipoPlanilla.Varios)) is null, "otro tipo");
            Afirmar.Verdad(HistorialStorage.BuscarPrevia(h, ParametrosGeneracion.Desde(TipoPlanilla.Bancos, new[] { May, Jun }, new OpcionesTxt { Codificacion = CodificacionTxt.Utf8 })) is null, "otra codificación");
            Afirmar.Verdad(HistorialStorage.BuscarPrevia(h, ParametrosGeneracion.Desde(TipoPlanilla.Bancos, new[] { May, Jun }, new OpcionesTxt { FormatoFecha = FormatoFechaTxt.AaaaMmDd })) is null, "otro formato de fecha");
        });
        // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 6,7 - Pruebas de la revisión 1 de Codex: hora real de la aceptación, publicar+auditar atómico y A16 bajo concurrencia.
        Con("Historial: la alerta aceptada guarda la hora en que se aceptó, no la de la generación", () =>
        {
            var aceptada = Ahora.AddHours(-3);
            var id = HistorialStorage.Registrar(G(archivo: "hora.xlsx", alertas: new[] { Al("A6", Severidad.Bloqueante, res: ResolucionAlerta.Aceptada, por: "M. Julián") with { ResueltaEn = aceptada }, Al("A1", Severidad.Advertencia) }));
            var a = HistorialStorage.Alertas(id);
            Afirmar.Igual(aceptada, a[0].ResueltaEn!.Value); Afirmar.Verdad(a[1].ResueltaEn is null, "la que nadie resolvió sigue sin hora");
        });
        Con("Publicar+auditar: publica, anota la ruta real en el historial y devuelve el id", () =>
        {
            using (var cn = AsientosDb.Open()) { cn.Execute("DELETE asientos.GeneracionAlertas; DELETE asientos.Generaciones;"); }
            var llamadas = 0;
            var id = HistorialStorage.RegistrarPublicando(G(hash: "pub1", alertas: new[] { Al("A1", Severidad.Advertencia) }), null, () => { llamadas++; return @"C:\destino\real (2).txt"; });
            Afirmar.Igual(1, llamadas, "publicó una vez");
            var g = HistorialStorage.Obtener(id)!; Afirmar.Igual(@"C:\destino\real (2).txt", g.ArchivoTxt); Afirmar.Igual(1, HistorialStorage.Alertas(id).Count, "alertas");
        });
        Con("Publicar+auditar: si publicar falla no queda ni la generación ni las alertas (nada auditado de un archivo que no se escribió)", () =>
        {
            using var cn = AsientosDb.Open();
            cn.Execute("DELETE asientos.GeneracionAlertas; DELETE asientos.Generaciones;");
            var lanzo = false;
            try { HistorialStorage.RegistrarPublicando(G(hash: "pub2", alertas: new[] { Al("A1", Severidad.Advertencia) }), null, () => throw new IOException("disco lleno")); }
            catch (IOException) { lanzo = true; }
            Afirmar.Verdad(lanzo, "propaga el error"); Afirmar.Igual(0, Cuenta(cn, "Generaciones"), "generaciones"); Afirmar.Igual(0, Cuenta(cn, "GeneracionAlertas"), "alertas");
            Afirmar.Verdad(HistorialStorage.BuscarPrevia("pub2".PadRight(64, '0'), P()) is null, "A16 no la ve");
        });
        Con("Publicar+auditar: si ya hay una generación igual y no es la confirmada, corta SIN publicar; con la confirmación de esa misma generación, sigue", () =>
        {
            using (var cn = AsientosDb.Open()) { cn.Execute("DELETE asientos.GeneracionAlertas; DELETE asientos.Generaciones;"); }
            var primera = HistorialStorage.RegistrarPublicando(G(hash: "dup"), null, () => "uno.txt");
            var publico = false;
            GeneracionDuplicadaException? dup = null;
            try { HistorialStorage.RegistrarPublicando(G(hash: "dup", usuario: "Otro"), null, () => { publico = true; return "dos.txt"; }); } catch (GeneracionDuplicadaException ex) { dup = ex; }
            Afirmar.Verdad(dup is not null && dup.Previa.Id == primera && !publico, "cortó sin publicar y dice cuál es la previa");
            // Una confirmación de OTRA generación (que ya no es la más reciente) tampoco alcanza.
            try { HistorialStorage.RegistrarPublicando(G(hash: "dup", usuario: "Otro"), primera + 999, () => { publico = true; return "dos.txt"; }); dup = null; } catch (GeneracionDuplicadaException ex) { dup = ex; }
            Afirmar.Verdad(dup is not null && !publico, "la confirmación debe ser de la generación que hay");
            var segunda = HistorialStorage.RegistrarPublicando(G(hash: "dup", usuario: "Otro"), primera, () => { publico = true; return "dos.txt"; });
            Afirmar.Verdad(publico && segunda != primera, "con la confirmación de la previa sí genera");
            // Ahora la previa es la segunda: confirmar la primera ya no vale.
            var lanzo = false;
            try { HistorialStorage.RegistrarPublicando(G(hash: "dup", usuario: "Tercero"), primera, () => "tres.txt"); } catch (GeneracionDuplicadaException) { lanzo = true; }
            Afirmar.Verdad(lanzo, "se pidió confirmar de nuevo contra la generación nueva");
        });
        Con("Publicar+auditar: dos usuarios a la vez con el mismo Excel — solo uno publica, el otro recibe el aviso de duplicado", () =>
        {
            using (var cn = AsientosDb.Open()) { cn.Execute("DELETE asientos.GeneracionAlertas; DELETE asientos.Generaciones;"); }
            var publicados = 0; var duplicados = 0; var otros = 0;
            using var salida = new ManualResetEventSlim();
            var tareas = Enumerable.Range(0, 4).Select(i => Task.Run(() =>
            {
                salida.Wait();
                try { HistorialStorage.RegistrarPublicando(G(hash: "carrera", usuario: "U" + i), null, () => { Thread.Sleep(150); Interlocked.Increment(ref publicados); return $"c{i}.txt"; }); }
                catch (GeneracionDuplicadaException) { Interlocked.Increment(ref duplicados); }
                catch (Exception) { Interlocked.Increment(ref otros); }
            })).ToArray();
            salida.Set(); Task.WaitAll(tareas);
            Afirmar.Igual(1, publicados, "publicaron"); Afirmar.Igual(3, duplicados, "avisados de duplicado"); Afirmar.Igual(0, otros, "otros errores");
            Afirmar.Igual(1, HistorialStorage.Listar().Count, "generaciones registradas");
        });
        Con("Historial: «Ultima» devuelve null en una base sin generaciones", () =>
        {
            using (var cn = AsientosDb.Open()) { cn.Execute("DELETE asientos.GeneracionAlertas; DELETE asientos.Generaciones;"); }
            Afirmar.Verdad(HistorialStorage.Ultima() is null && HistorialStorage.Listar().Count == 0, "vacío");
        });

        if (!conectada)
        {
            foreach (var (n, _) in pruebas) test(n, () => throw new Saltada("sin SQL de prueba (" + motivo + ")"));
            return;
        }
        try
        {
            SqlDb.ConnectionString = new SqlConnectionStringBuilder(maestra) { InitialCatalog = nombre }.ConnectionString;
            foreach (var (n, a) in pruebas) test(n, a);
        }
        finally
        {
            SqlDb.ConnectionString = original;
            try
            {
                SqlConnection.ClearAllPools();
                using var admin = new SqlConnection(maestra); admin.Open();
                admin.Execute("DECLARE @s nvarchar(max)='ALTER DATABASE '+QUOTENAME(@N)+' SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE '+QUOTENAME(@N); EXEC(@s)", new { N = nombre });
            }
            catch (Exception ex) { Console.WriteLine("AVISO: no se pudo borrar la base de prueba " + nombre + ": " + ex.Message); }
        }
    }

    /// <summary>El DDL del módulo, para volver a correrlo sobre una base ya creada (el tipo es interno al Core).</summary>
    static string SqlSchemaParaPruebas() =>
        (string)typeof(AsientosDb).Assembly.GetType("AsientosEstudio.Core.Data.SqlSchema")!.GetField("Ddl")!.GetValue(null)!;
}
