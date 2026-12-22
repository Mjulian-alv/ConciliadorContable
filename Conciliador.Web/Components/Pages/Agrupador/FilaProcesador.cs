// Fecha: 22/12/2026 - TAREA: 00323 - Linea: 2 - La grilla filtra y ordena los mismos valores que muestran las plantillas.
using AgrupadorConceptos.Models;

namespace Conciliador.Web.Components.Pages.Agrupador;

public sealed class FilaProcesador(MovimientoProcesado movimiento)
{
    public MovimientoProcesado Movimiento { get; } = movimiento;
    public int Id => Movimiento.Id;
    public DateTime Fecha => Movimiento.Fecha.Date;
    public string ConceptoOriginal => Movimiento.ConceptoOriginal;
    public string Descripcion => Movimiento.DescripcionOriginal;
    public bool Pendiente => Movimiento.ConceptoEstandar == ConceptosBancarios.PendienteHomologar;
    public string ConceptoEstandar => Pendiente ? "Pendiente de homologar" : Movimiento.ConceptoEstandar;
    public decimal Debitos => Math.Abs(Movimiento.Debitos);
    public decimal Creditos => Math.Abs(Movimiento.Creditos);
    public string ConceptoFinal => Movimiento.ConceptoFinal;
    public string CuentaFinal => Movimiento.CuentaFinal;
    public string Conciliado => Movimiento.Conciliado
        ? $"Conciliado{Movimiento.ConciliadoFecha?.ToString(" dd/MM/yyyy")}"
        : "";
    public string ApareadoEn => Movimiento.Apareado ? Movimiento.ApareadoEn : "";

    // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 2 - Una selección que quedó oculta no limita la conciliación de las filas visibles.
    public static List<int> SeleccionVisible(IEnumerable<FilaProcesador> visibles, IReadOnlySet<int> seleccion) =>
        visibles.Where(f => seleccion.Contains(f.Id)).Select(f => f.Id).ToList();

    public static List<int> IdsParaConciliar(IReadOnlyList<FilaProcesador> visibles, IReadOnlySet<int> seleccion)
    {
        bool haySeleccionVisible = visibles.Any(f => seleccion.Contains(f.Id));
        return visibles.Where(f => (!haySeleccionVisible || seleccion.Contains(f.Id)) && !f.Movimiento.Conciliado)
            .Select(f => f.Id).ToList();
    }
}
