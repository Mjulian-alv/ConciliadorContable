// Fecha: 09/12/2026 - TAREA: 00268 - Linea: 1, 2, 3 - Conceptos estándar que requieren validación: la marca y su historial, importar sin cuenta, cambiar el concepto final en la conciliación externa y el rastro de CuentaFinal. Usa una base SQL temporal; si no hay SQL disponible se omite.
using AgrupadorConceptos.Data;
using AgrupadorConceptos.Models;
using AgrupadorConceptos.Services;
using ClosedXML.Excel;
using Conciliador.Comun;
using Dapper;
using Microsoft.Data.SqlClient;

static class ConceptosValidacionTests
{
    static void Check(bool ok, string mensaje = "Condición falsa") { if (!ok) throw new Exception(mensaje); }

    static T Rechaza<T>(Action accion, string que) where T : Exception
    {
        try { accion(); }
        catch (T ex) { return ex; }
        throw new Exception("No rechazó: " + que);
    }

    static MemoryStream Extracto(params (DateTime Fecha, string Concepto, decimal Monto)[] filas)
    {
        using var libro = new XLWorkbook(); var h = libro.AddWorksheet("Hoja1");
        h.Cell(1, 1).Value = "Fecha"; h.Cell(1, 2).Value = "Concepto"; h.Cell(1, 3).Value = "Monto";
        for (int i = 0; i < filas.Length; i++) { h.Cell(i + 2, 1).Value = filas[i].Fecha; h.Cell(i + 2, 2).Value = filas[i].Concepto; h.Cell(i + 2, 3).Value = filas[i].Monto; }
        var ms = new MemoryStream(); libro.SaveAs(ms); ms.Position = 0; return ms;
    }

    public static void Run(Action<string, Action> test)
    {
        string maestra = Environment.GetEnvironmentVariable("AGRUPADOR_TEST_SQL") ?? @"Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=20";
        string nombre = "AgrWebVal_" + Guid.NewGuid().ToString("N");
        SqlConnection? admin = null;
        try { admin = new SqlConnection(maestra); admin.Open(); admin.Execute("DECLARE @s nvarchar(max)='CREATE DATABASE '+QUOTENAME(@N); EXEC(@s)", new { N = nombre }); }
        catch (Exception ex) { Console.WriteLine("OMITIDAS: conceptos que requieren validación con base (sin SQL de prueba: " + ex.GetType().Name + "). Definí AGRUPADOR_TEST_SQL."); admin?.Dispose(); return; }
        try
        {
            SqlDb.ConnectionString = new SqlConnectionStringBuilder(maestra) { InitialCatalog = nombre }.ConnectionString;
            using var autorizada = BlindajeService.AutorizarAdministracionClave();
            void Reiniciar() => typeof(DatabaseHelper).GetField("_inicializada", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.SetValue(null, false);
            Reiniciar();
            DatabaseHelper.InitializeDatabase();
            using var cn = SqlDb.GetConnection(); cn.Open();

            int cuentaA = cn.QuerySingle<int>("INSERT bancos.CuentasContables(Cuenta,Descripcion) OUTPUT INSERTED.Id VALUES('C100','Proveedores locales')");
            int cuentaB = cn.QuerySingle<int>("INSERT bancos.CuentasContables(Cuenta,Descripcion) OUTPUT INSERTED.Id VALUES('C200','Transferencias a identificar')");
            int Concepto(string n, int? cuenta) => cn.QuerySingle<int>("INSERT bancos.ConceptosEstandar(Nombre,IdCuentaContable) OUTPUT INSERTED.Id VALUES(@N,@C)", new { N = n, C = cuenta });
            int proveedores = Concepto("PROVEEDORES", cuentaA);
            int anton = Concepto("TRANSF ANTONIAZZI", cuentaB);
            int revisar = Concepto("REVISAR", null);
            int sinCuenta = Concepto("SIN CUENTA", null);
            int perfilId = cn.QuerySingle<int>(@"INSERT bancos.PerfilesBanco(NombreBanco,ColumnaConcepto,ColumnaDescripcion,EsCodigo,FilaEncabezado,TipoImporte,ColumnaImporteUnico,ColumnaFecha)
                OUTPUT INSERTED.Id VALUES('Banco X','Concepto','Concepto',0,1,1,'Monto','Fecha')");
            cn.Execute("INSERT bancos.HomologacionConceptos(IdPerfilBanco,ValorOriginal,IdConceptoEstandar) VALUES(@P,'PROV',@C),(@P,'ANTON',@A)", new { P = perfilId, C = proveedores, A = anton });
            var perfil = cn.QuerySingle<PerfilBanco>("SELECT * FROM bancos.PerfilesBanco WHERE Id=@Id", new { Id = perfilId });
            var d1 = new DateTime(2026, 12, 1); var d2 = new DateTime(2026, 12, 2);

            List<Dictionary<string, object?>> HistConcepto(int id) =>
                cn.Query("SELECT Campo, ValorAnterior, ValorNuevo, Origen, Usuario FROM bancos.ConceptosEstandarHistorial WHERE IdConcepto=@Id ORDER BY Id", new { Id = id })
                  .Select(r => ((IDictionary<string, object?>)r).ToDictionary(k => k.Key, k => k.Value)).ToList();
            List<Dictionary<string, object?>> HistMov(int id, string campo) =>
                cn.Query("SELECT Campo, ValorAnterior, ValorNuevo, Origen, Usuario FROM bancos.MovimientosArchivoHistorial WHERE IdMovimiento=@Id AND Campo=@C ORDER BY Id", new { Id = id, C = campo })
                  .Select(r => ((IDictionary<string, object?>)r).ToDictionary(k => k.Key, k => k.Value)).ToList();
            string Cuenta(int idMov) => cn.QuerySingle<string?>("SELECT CuentaFinal FROM bancos.MovimientosArchivo WHERE Id=@Id", new { Id = idMov }) ?? "";
            string Final(int idMov) => cn.QuerySingle<string>("SELECT ConceptoFinal FROM bancos.MovimientosArchivo WHERE Id=@Id", new { Id = idMov });
            string Estandar(int idMov) => cn.QuerySingle<string>("SELECT ConceptoEstandar FROM bancos.MovimientosArchivo WHERE Id=@Id", new { Id = idMov });

            // ---------- Ítem 1: la marca y su historial ----------
            test("Marca: nace sin marcar; marcarla deja una fila de historial con el origen «Concepto estándar» y el usuario", () =>
            {
                Check(!cn.QuerySingle<bool>("SELECT RequiereValidacion FROM bancos.ConceptosEstandar WHERE Id=@Id", new { Id = anton }), "Nace sin marcar");
                using (AuditoriaContexto.Usar(usuario: "mjulian")) HomologacionStorage.ActualizarRequiereValidacion(anton, true);
                HomologacionStorage.ActualizarRequiereValidacion(revisar, true);
                var h = HistConcepto(anton);
                Check(h.Count == 1 && (string)h[0]["Campo"]! == "RequiereValidacion" && (string)h[0]["ValorAnterior"]! == "0" && (string)h[0]["ValorNuevo"]! == "1", "Marcar: una fila 0 → 1");
                Check((string)h[0]["Origen"]! == "Concepto estándar" && (string)h[0]["Usuario"]! == "mjulian", "Origen y usuario");
                Check(HomologacionStorage.ObtenerConceptosQueRequierenValidacion().SetEquals(new[] { "TRANSF ANTONIAZZI", "REVISAR" }), "Lista de marcados");
                Check(HomologacionStorage.ObtenerListadoConceptosEstandar().Single(c => c.Id == anton).RequiereValidacion, "El listado trae la marca");
            });
            test("Historial de conceptos: el cambio de cuenta se guarda como código; un UPDATE sin cambios no registra nada", () =>
            {
                HomologacionStorage.ActualizarCuentaConcepto(anton, cuentaA);
                HomologacionStorage.ActualizarCuentaConcepto(anton, cuentaB);
                HomologacionStorage.ActualizarCuentaConcepto(anton, cuentaB); // igual a lo que ya había
                cn.Execute("UPDATE bancos.ConceptosEstandar SET RequiereValidacion=RequiereValidacion, IdCuentaContable=IdCuentaContable WHERE Id=@Id", new { Id = anton });
                var h = HistConcepto(anton);
                Check(h.Count == 3, "Marca + dos cambios de cuenta (" + h.Count + ")");
                Check((string)h[1]["Campo"]! == "CuentaContable" && (string)h[1]["ValorAnterior"]! == "C200" && (string)h[1]["ValorNuevo"]! == "C100", "C200 → C100");
                Check((string)h[2]["ValorAnterior"]! == "C100" && (string)h[2]["ValorNuevo"]! == "C200", "C100 → C200");
            });

            // ---------- Ítem 2: importar sin completar la cuenta ----------
            var movs = ImportacionService.ImportarArchivo(Extracto((d1, "PROV 1", 1000m), (d1, "ANTON 2", 500m), (d2, "PROV 3", 300m), (d2, "OTRO 4", 77m)), "a.xlsx", perfil);
            int idArchivo = movs[0].IdArchivo;
            var mP1 = movs.Single(m => m.ConceptoOriginal == "PROV 1"); var mA = movs.Single(m => m.ConceptoOriginal == "ANTON 2");
            var mP3 = movs.Single(m => m.ConceptoOriginal == "PROV 3"); var mO = movs.Single(m => m.ConceptoOriginal == "OTRO 4");
            test("El diccionario de cuentas devuelve vacío para un concepto marcado y la cuenta para el resto", () =>
            {
                var d = HomologacionStorage.ObtenerCuentasPorConcepto();
                Check(d["TRANSF ANTONIAZZI"] == "" && d["REVISAR"] == "", "Marcado: vacío aunque tenga cuenta");
                Check(d["PROVEEDORES"] == "C100" && d["SIN CUENTA"] == "", "El resto: su cuenta, o vacío si no tiene");
            });
            test("Importar: un concepto marcado se homologa pero no completa la cuenta; uno sin marcar sí", () =>
            {
                Check(Estandar(mA.Id) == "TRANSF ANTONIAZZI" && Final(mA.Id) == "TRANSF ANTONIAZZI", "El concepto sí se escribe");
                Check(Cuenta(mA.Id) == "", "La cuenta queda vacía: «" + Cuenta(mA.Id) + "»");
                Check(Cuenta(mP1.Id) == "C100" && Estandar(mP1.Id) == "PROVEEDORES", "Sin marcar: completa la cuenta");
            });
            test("Marcar o desmarcar un concepto no toca los movimientos ya importados", () =>
            {
                HomologacionStorage.ActualizarRequiereValidacion(anton, false);
                Check(Cuenta(mA.Id) == "" && Cuenta(mP1.Id) == "C100", "Desmarcar: nada cambia en los movimientos");
                HomologacionStorage.ActualizarRequiereValidacion(anton, true);
                Check(Cuenta(mA.Id) == "", "Marcar de nuevo: tampoco");
            });
            test("Re-homologar con un concepto marcado no completa la cuenta", () =>
            {
                var perfilReh = cn.QuerySingle<PerfilBanco>("SELECT * FROM bancos.PerfilesBanco WHERE Id=@Id", new { Id = perfilId });
                var otro = ImportacionService.ImportarArchivo(Extracto((d1, "ANTON 9", 90m)), "r.xlsx", perfilReh);
                Check(Cuenta(otro[0].Id) == "" && Estandar(otro[0].Id) == "TRANSF ANTONIAZZI", "Importación posterior con la marca vigente");
                cn.Execute("UPDATE bancos.MovimientosArchivo SET CuentaFinal=NULL, ConceptoEstandar=N'Pendiente Homologar', ConceptoFinal=N'' WHERE Id=@Id", new { Id = otro[0].Id });
                var rehomologados = SesionMovimientosService.RehomologarPendientes(otro[0].IdArchivo, perfilReh);
                var m = rehomologados.Single(x => x.Id == otro[0].Id);
                Check(m.ConceptoEstandar == "TRANSF ANTONIAZZI" && string.IsNullOrWhiteSpace(m.CuentaFinal), "Re-homologado sin cuenta: «" + m.CuentaFinal + "»");
            });

            // ---------- Ítem 3: cambiar el concepto final en la conciliación externa ----------
            var externos = new List<ConciliacionItemExterno> { new() { Fecha = d2, Importe = 300m, Detalle = "OP 300" }, new() { Fecha = d1, Importe = 1000m, Detalle = "OP 1000" } };
            var sesion = ConciliacionExternService.CrearSesion("Sesión validación", new List<int> { idArchivo }, new[] { "TRANSF ANTONIAZZI" }, externos);
            test("Cambiar el concepto: el final y la cuenta pasan a los del concepto elegido; el estándar no cambia y queda en el historial", () =>
            {
                ResultadoCambioConcepto r;
                using (AuditoriaContexto.Usar(usuario: "mjulian")) r = ConciliacionExternService.CambiarConceptoFinal(sesion.Id, new[] { mA.Id }, proveedores);
                Check(r.Cambiados == 1 && r.Concepto == "PROVEEDORES" && r.Cuenta == "C100" && !r.RequiereValidacion, "Resultado");
                Check(r.FueraDeLosConceptosDeLaSesion, "PROVEEDORES no está entre los conceptos de la sesión");
                Check(Final(mA.Id) == "PROVEEDORES" && Cuenta(mA.Id) == "C100", "Final y cuenta");
                Check(Estandar(mA.Id) == "TRANSF ANTONIAZZI", "El estándar sigue siendo lo que resolvió la homologación");
                var hc = HistMov(mA.Id, "CuentaFinal");
                Check(hc.Count == 1 && ((string?)hc[0]["ValorAnterior"] ?? "") == "" && (string)hc[0]["ValorNuevo"]! == "C100", "Historial de la cuenta: vacía → C100");
                Check((string)hc[0]["Origen"]! == "Conciliación externa" && (string)hc[0]["Usuario"]! == "mjulian", "Origen y usuario");
                var hf = HistMov(mA.Id, "ConceptoFinal");
                Check(hf.Count == 1 && (string)hf[0]["ValorAnterior"]! == "TRANSF ANTONIAZZI" && (string)hf[0]["ValorNuevo"]! == "PROVEEDORES" && (string)hf[0]["Origen"]! == "Conciliación externa", "Historial del concepto final");
            });
            test("Cambiar a un concepto que requiere validación reemplaza la cuenta por vacía", () =>
            {
                var r = ConciliacionExternService.CambiarConceptoFinal(sesion.Id, new[] { mA.Id }, revisar);
                Check(r.RequiereValidacion && r.Cuenta == "" && Final(mA.Id) == "REVISAR" && Cuenta(mA.Id) == "", "Vacía y concepto REVISAR");
                var hc = HistMov(mA.Id, "CuentaFinal");
                Check(hc.Count == 2 && (string)hc[1]["ValorAnterior"]! == "C100" && ((string?)hc[1]["ValorNuevo"] ?? "") == "", "Historial: C100 → vacía");
            });
            test("Cambiar a un concepto sin cuenta y sin marca: cuenta vacía, y si ya estaba vacía no se registra un cambio inexistente", () =>
            {
                var r = ConciliacionExternService.CambiarConceptoFinal(sesion.Id, new[] { mO.Id }, sinCuenta);
                Check(!r.RequiereValidacion && r.Cuenta == "" && Final(mO.Id) == "SIN CUENTA" && Cuenta(mO.Id) == "", "Sin cuenta");
                Check(HistMov(mO.Id, "CuentaFinal").Count == 0 && HistMov(mO.Id, "ConceptoFinal").Count == 1, "Sólo cambió el concepto final");
            });
            // Fecha: 09/12/2026 - TAREA: 00268 - Linea: 3 - Revisión 1 (hallazgo 7): destino marcado que SÍ tiene cuenta, para probar que la marca manda sobre ella
            test("Cambiar a un concepto marcado que tiene cuenta propia deja la cuenta vacía (la marca manda)", () =>
            {
                cn.Execute("UPDATE bancos.MovimientosArchivo SET CuentaFinal=N'C100', ConceptoFinal=N'PROVEEDORES' WHERE Id=@Id", new { Id = mO.Id });
                var r = ConciliacionExternService.CambiarConceptoFinal(sesion.Id, new[] { mO.Id }, anton);
                Check(r.RequiereValidacion && r.Cuenta == "" && Final(mO.Id) == "TRANSF ANTONIAZZI" && Cuenta(mO.Id) == "", "Marcado con cuenta: vacía («" + Cuenta(mO.Id) + "»)");
            });
            test("Una escritura con la cuenta leída antes de marcar no la completa: la marca se comprueba al escribir", () =>
            {
                var viejo = ImportacionService.ImportarArchivo(Extracto((d1, "OTRO 11", 11m)), "carrera.xlsx", perfil)[0];
                var copia = MovimientoStorage.ObtenerPorArchivo(viejo.IdArchivo).Single(m => m.Id == viejo.Id);
                copia.ConceptoEstandar = "TRANSF ANTONIAZZI"; copia.CuentaFinal = "C200"; // lo que habría leído antes de que se marcara
                MovimientoStorage.ActualizarConceptos(new[] { copia });
                Check(string.IsNullOrWhiteSpace(Cuenta(viejo.Id)) && Estandar(viejo.Id) == "TRANSF ANTONIAZZI", "Sin cuenta: «" + Cuenta(viejo.Id) + "»");
            });
            test("Cambiar el concepto de una cuenta cargada a mano la reemplaza por la del concepto nuevo", () =>
            {
                cn.Execute("UPDATE bancos.MovimientosArchivo SET CuentaFinal=N'MANUAL' WHERE Id=@Id", new { Id = mO.Id });
                var r = ConciliacionExternService.CambiarConceptoFinal(sesion.Id, new[] { mO.Id }, proveedores);
                Check(r.Cuenta == "C100" && Cuenta(mO.Id) == "C100", "Reemplazada: «" + Cuenta(mO.Id) + "»");
            });
            test("Se rechaza: lista vacía o repetida, concepto inexistente y movimiento ajeno a la sesión", () =>
            {
                Rechaza<ArgumentException>(() => ConciliacionExternService.CambiarConceptoFinal(sesion.Id, Array.Empty<int>(), proveedores), "lista vacía");
                Rechaza<ArgumentException>(() => ConciliacionExternService.CambiarConceptoFinal(sesion.Id, new[] { mA.Id, mA.Id }, proveedores), "repetidos");
                Rechaza<InvalidOperationException>(() => ConciliacionExternService.CambiarConceptoFinal(sesion.Id, new[] { mA.Id }, 999999), "concepto inexistente");
                var ajeno = ImportacionService.ImportarArchivo(Extracto((d1, "PROV 5", 5m)), "ajeno.xlsx", perfil)[0];
                var ex = Rechaza<InvalidOperationException>(() => ConciliacionExternService.CambiarConceptoFinal(sesion.Id, new[] { ajeno.Id }, proveedores), "movimiento de otro archivo");
                Check(ex.Message.Contains("no pertenecen"), ex.Message);
                Check(Final(ajeno.Id) == "PROVEEDORES" && Cuenta(ajeno.Id) == "C100", "El ajeno no se tocó");
            });
            test("Se rechaza un movimiento apareado o conciliado, sin guardar nada del resto de la selección", () =>
            {
                var item300 = ConciliacionExternService.ObtenerItemsPendientes(sesion.Id).Single(x => x.Importe == 300m);
                ConciliacionExternService.ConciliarSeleccion(sesion.Id, item300.Id, new[] { mP3.Id }, TipoMatch.Manual);
                // Fecha: 09/12/2026 - TAREA: 00268 - Linea: 3 - Revisión 1 (hallazgo 7): el libre tiene concepto y cuenta reales, para que una escritura previa al rechazo se note
                var libreConDatos = ImportacionService.ImportarArchivo(Extracto((d1, "PROV 8", 8m)), "libre.xlsx", perfil)[0];
                var sesionLibre = ConciliacionExternService.CrearSesion("Sesión lote", new List<int> { libreConDatos.IdArchivo, idArchivo }, new[] { "PROVEEDORES" }, new List<ConciliacionItemExterno>());
                Rechaza<MovimientoApareadoException>(() => ConciliacionExternService.CambiarConceptoFinal(sesionLibre.Id, new[] { libreConDatos.Id, mP3.Id }, sinCuenta), "apareado en lote");
                Check(Final(libreConDatos.Id) == "PROVEEDORES" && Cuenta(libreConDatos.Id) == "C100", "Todo o nada: el libre conserva concepto y cuenta");
                string antesA = Final(mA.Id);
                Rechaza<MovimientoApareadoException>(() => ConciliacionExternService.CambiarConceptoFinal(sesion.Id, new[] { mA.Id, mP3.Id }, revisar), "apareado");
                Check(Final(mA.Id) == antesA && Final(mP3.Id) == "PROVEEDORES", "Todo o nada: ni el libre ni el apareado cambiaron");
                cn.Execute("UPDATE bancos.MovimientosArchivo SET Conciliado=1, ConciliadoFecha=CAST(GETDATE() AS date) WHERE Id=@Id", new { Id = mP1.Id });
                Rechaza<MovimientoConciliadoException>(() => ConciliacionExternService.CambiarConceptoFinal(sesion.Id, new[] { mP1.Id }, revisar), "conciliado");
            });
            test("Se rechaza con la sesión finalizada", () =>
            {
                ConciliacionExternService.MarcarFinalizada(sesion.Id);
                var ex = Rechaza<InvalidOperationException>(() => ConciliacionExternService.CambiarConceptoFinal(sesion.Id, new[] { mA.Id }, proveedores), "sesión finalizada");
                Check(ex.Message.Contains("en proceso") && Final(mA.Id) == "REVISAR", ex.Message);
            });
            test("Se rechaza con el archivo blindado", () =>
            {
                var b = ImportacionService.ImportarArchivo(Extracto((d1, "ANTON 7", 70m)), "blindado.xlsx", perfil);
                var sesionB = ConciliacionExternService.CrearSesion("Sesión blindada", new List<int> { b[0].IdArchivo }, new[] { "TRANSF ANTONIAZZI" }, new List<ConciliacionItemExterno> { new() { Fecha = d1, Importe = 70m, Detalle = "OP 70" } });
                BlindajeTests.Blindar(b[0].IdArchivo);
                Rechaza<ArchivoBlindadoException>(() => ConciliacionExternService.CambiarConceptoFinal(sesionB.Id, new[] { b[0].Id }, proveedores), "archivo blindado");
                Check(Final(b[0].Id) == "TRANSF ANTONIAZZI" && Cuenta(b[0].Id) == "", "No se tocó");
            });

            // ---------- Rastro de CuentaFinal ----------
            test("La edición manual de la cuenta final queda en el historial con origen «Manual»", () =>
            {
                var libre = ImportacionService.ImportarArchivo(Extracto((d1, "OTRO 6", 6m)), "manual.xlsx", perfil)[0];
                using (AuditoriaContexto.Usar(usuario: "mjulian")) MovimientoStorage.ActualizarCuentaFinal(libre.Id, "C555");
                var h = HistMov(libre.Id, "CuentaFinal");
                Check(h.Count == 1 && (string)h[0]["ValorNuevo"]! == "C555" && (string)h[0]["Origen"]! == "Manual" && (string)h[0]["Usuario"]! == "mjulian", "Historial de la edición manual");
            });
            test("Una base con el trigger viejo (sin CuentaFinal) recibe el nuevo al abrir el módulo", () =>
            {
                cn.Execute("CREATE OR ALTER TRIGGER bancos.TR_MovimientosArchivo_Historial ON bancos.MovimientosArchivo AFTER UPDATE AS BEGIN SET NOCOUNT ON; END");
                Check(cn.QuerySingle<int>("SELECT COUNT(*) FROM sys.triggers WHERE name=N'TR_MovimientosArchivo_Historial' AND OBJECT_DEFINITION(object_id) LIKE N'%CuentaFinal%'") == 0, "Precondición: trigger viejo");
                Reiniciar(); DatabaseHelper.InitializeDatabase();
                Check(cn.QuerySingle<int>("SELECT COUNT(*) FROM sys.triggers WHERE name=N'TR_MovimientosArchivo_Historial' AND OBJECT_DEFINITION(object_id) LIKE N'%CuentaFinal%'") == 1, "Trigger reemplazado");
                int antes = HistMov(mA.Id, "CuentaFinal").Count;
                cn.Execute("UPDATE bancos.MovimientosArchivo SET CuentaFinal=N'ZZZ' WHERE Id=@Id", new { Id = mA.Id });
                Check(HistMov(mA.Id, "CuentaFinal").Count == antes + 1, "El trigger nuevo audita CuentaFinal");
                Check(cn.QuerySingle<int>("SELECT COUNT(*) FROM sys.triggers WHERE name=N'TR_ConceptosEstandar_Historial'") == 1, "El trigger de conceptos sigue creado y no se duplica");
            });

            // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 4 - Un archivo y cuentas propios prueban que el catálogo por centro no multiplica filas ni altera los importes.
            test("Extracto: la cuenta por centro de costo aporta un solo nombre y conserva todos los movimientos", () =>
            {
                const string cuentaMultiple = "T323-MULTI", cuentaUnica = "T323-UNICA", cuentaAusente = "T323-AUSENTE";
                const string descripcionGeneral = "Cuenta sin centro de costo", descripcionUnica = "Cuenta de un solo centro";
                // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 5 - Las fechas desordenadas permiten distinguir el orden del extracto de un orden por fecha.
                var filas = new[]
                {
                    (Fecha: d2, Concepto: "Item múltiple", Monto: 125m, Cuenta: cuentaMultiple),
                    (Fecha: d1, Concepto: "Item ausente", Monto: -40m, Cuenta: cuentaAusente),
                    (Fecha: d2, Concepto: "Item sin cuenta", Monto: 15m, Cuenta: ""),
                    (Fecha: d1, Concepto: "Item único", Monto: -30m, Cuenta: cuentaUnica)
                };
                using var extracto = Extracto(filas.Select(f => (f.Fecha, f.Concepto, f.Monto)).ToArray());
                var importados = ImportacionService.ImportarArchivo(extracto, "orden-y-cuentas-00323.xlsx", perfil);

                // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 4 - Insertar el nombre general después de los centros distingue la prioridad del mero orden por Id.
                using (var tx = cn.BeginTransaction())
                {
                    cn.Execute(@"INSERT bancos.CuentasContables(Cuenta,Descripcion,CentroCosto)
                        VALUES(@Cuenta,N'Cuenta de ventas',N'VENTAS'),(@Cuenta,N'Cuenta de compras',N'COMPRAS')",
                        new { Cuenta = cuentaMultiple }, tx);
                    cn.Execute(@"INSERT bancos.CuentasContables(Cuenta,Descripcion,CentroCosto)
                        VALUES(@Multiple,@General,N''),(@Unica,@DescripcionUnica,N'VENTAS')",
                        new { Multiple = cuentaMultiple, General = descripcionGeneral, Unica = cuentaUnica, DescripcionUnica = descripcionUnica }, tx);
                    cn.Execute("UPDATE bancos.MovimientosArchivo SET CuentaFinal=@Cuenta WHERE Id=@Id",
                        importados.Zip(filas, (m, f) => new { m.Id, f.Cuenta }), tx);
                    tx.Commit();
                }

                var leidos = MovimientoStorage.ObtenerPorArchivo(importados[0].IdArchivo);
                Check(leidos.Count == filas.Length && leidos.Count(m => m.CuentaFinal == cuentaMultiple) == 1,
                    "La cuenta con varios centros debe devolver un solo movimiento");
                Check(leidos.Single(m => m.CuentaFinal == cuentaMultiple).NombreCuenta == descripcionGeneral,
                    "Debe preferirse la descripción sin centro aunque tenga un Id mayor");
                Check(leidos.Single(m => m.CuentaFinal == cuentaUnica).NombreCuenta == descripcionUnica,
                    "La descripción de la cuenta con una sola coincidencia se conserva");
                Check(string.IsNullOrEmpty(leidos.Single(m => m.CuentaFinal == cuentaAusente).NombreCuenta)
                    && string.IsNullOrEmpty(leidos.Single(m => m.CuentaFinal == "").NombreCuenta),
                    "Una cuenta ausente o vacía conserva el movimiento sin nombre");
                Check(leidos.Sum(m => m.Debitos) == importados.Sum(m => m.Debitos)
                    && leidos.Sum(m => m.Creditos) == importados.Sum(m => m.Creditos),
                    "Los totales de débitos y créditos deben coincidir con lo importado");
                // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 5 - La lectura debe respetar tanto los Id como la secuencia original del extracto.
                Check(leidos.Select(m => m.Id).SequenceEqual(importados.Select(m => m.Id).OrderBy(id => id))
                    && leidos.Select(m => m.ConceptoOriginal).SequenceEqual(filas.Select(f => f.Concepto)),
                    "El archivo debe leerse por Id y en el orden del extracto");
            });
        }
        finally
        {
            SqlConnection.ClearAllPools();
            try { admin!.Execute("DECLARE @s nvarchar(max)='ALTER DATABASE '+QUOTENAME(@N)+' SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE '+QUOTENAME(@N); EXEC(@s)", new { N = nombre }); } catch { }
            admin!.Dispose();
        }
    }
}
