// Fecha: 22/12/2026 - TAREA: 00323 - Linea: 2 - Las acciones masivas se prueban con el conjunto visible, incluidas las selecciones que hayan quedado ocultas.
using AgrupadorConceptos.Models;
using AgrupadorConceptos.Services;
using Conciliador.Web.Components.Pages.Agrupador;
using Conciliador.Web.Services;
using Syncfusion.Blazor;

static class ProcesadorTests
{
    static void Check(bool ok, string mensaje)
    {
        if (!ok) throw new Exception(mensaje);
    }

    public static void Run(Action<string, Action> test)
    {
        var visibles = new[]
        {
            new FilaProcesador(new MovimientoProcesado { Id = 3 }),
            new FilaProcesador(new MovimientoProcesado { Id = 2, Conciliado = true }),
            new FilaProcesador(new MovimientoProcesado { Id = 1 })
        };
        test("Procesador: selección oculta no amplía la baja ni limita la conciliación visible", () =>
        {
            var seleccion = new HashSet<int> { 99 };
            Check(FilaProcesador.SeleccionVisible(visibles, seleccion).Count == 0, "La baja incluyó un id oculto");
            Check(FilaProcesador.IdsParaConciliar(visibles, seleccion).SequenceEqual(new[] { 3, 1 }),
                "La conciliación debe mantener el orden y excluir ids ocultos o conciliados");
        });
        test("Procesador: con selección visible sólo se concilia lo marcado y elegible", () =>
        {
            var seleccion = new HashSet<int> { 2, 1, 99 };
            Check(FilaProcesador.SeleccionVisible(visibles, seleccion).SequenceEqual(new[] { 2, 1 }), "La baja perdió el orden visible");
            Check(FilaProcesador.IdsParaConciliar(visibles, seleccion).SequenceEqual(new[] { 1 }), "Se amplió la selección visible");
            Check(FilaProcesador.IdsParaConciliar(visibles, new HashSet<int> { 2 }).Count == 0,
                "Marcar sólo un conciliado no debe afectar otras filas");
            Check(FilaProcesador.IdsParaConciliar(Array.Empty<FilaProcesador>(), seleccion).Count == 0, "Una vista vacía no puede conciliar");
        });
        test("Procesador: la fila de vista expone importes, pendiente y estados como se muestran", () =>
        {
            var fila = new FilaProcesador(new MovimientoProcesado
            {
                ConceptoEstandar = ConceptosBancarios.PendienteHomologar,
                Debitos = -123m, Creditos = -4m, Conciliado = true, ConciliadoFecha = new DateTime(2026, 12, 22),
                Apareado = true, ApareadoEn = "Conciliación externa 12"
            });
            Check(fila.Debitos == 123m && fila.Creditos == 4m && fila.ConceptoEstandar == "Pendiente de homologar",
                "La grilla no debe filtrar por los valores internos");
            Check(fila.Conciliado == "Conciliado 22/12/2026" && fila.ApareadoEn == "Conciliación externa 12", "Estados de la grilla");
        });
        test("Procesador: Syncfusion mantiene el recurso original para las claves sin traducir", () =>
        {
            var localizador = new FiltrosSyncfusionLocalizer();
            Check(localizador.GetText("Grid_SelectAll") == "Seleccionar todo", "Filtro Excel sin traducir");
            Check(localizador.GetText("Grid_Add") == new SyncfusionStringLocalizer().GetText("Grid_Add"), "Falta el respaldo de Syncfusion");
        });

        // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 3 - El valor vacío siempre se permite y cada guardado no vacío consulta el catálogo vigente.
        test("Procesador: cuenta vacía permitida sin consultar el catálogo", () =>
        {
            Check(CuentaFinalService.Validar("  ", () => throw new Exception("No debía consultar")) == "", "No permitió vaciar");
        });
        test("Procesador: cuenta recortada y sin distinción de mayúsculas devuelve el código canónico", () =>
        {
            var catalogo = new[]
            {
                new CuentaContable { Cuenta = "Ab-101", CentroCosto = "A" },
                new CuentaContable { Cuenta = "Ab-101", CentroCosto = "B" }
            };
            Check(CuentaFinalService.Validar(" ab-101 ", () => catalogo) == "Ab-101", "No conservó el código del catálogo");
            RechazaCuenta("ab-101", () => new[] { new CuentaContable { Cuenta = "CD-202" } }, "no existe");
        });
        test("Procesador: rechaza con un motivo distinto si el catálogo está vacío", () =>
            RechazaCuenta("ab-101", () => Array.Empty<CuentaContable>(), "catálogo de cuentas contables está vacío"));
    }

    // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 3 - La prueba comprueba el mensaje que llega al editor al rechazar una cuenta.
    static void RechazaCuenta(string codigo, Func<IEnumerable<CuentaContable>> catalogo, string motivo)
    {
        try { CuentaFinalService.Validar(codigo, catalogo); }
        catch (InvalidOperationException ex) when (ex.Message.Contains(motivo)) { return; }
        throw new Exception($"Se esperaba el motivo «{motivo}»");
    }
}
