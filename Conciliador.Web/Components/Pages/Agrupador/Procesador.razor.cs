// Fecha: 14/10/2026 - TAREA: 00097 - Linea: 2 - Lógica del Procesador web: importar (con avance), cargar un archivo leído, homologar una fila o un grupo, editar en el lugar, exportar y dar de baja.
using AgrupadorConceptos.Data;
using AgrupadorConceptos.Models;
using AgrupadorConceptos.Services;
using Conciliador.Web.Security;
using Conciliador.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
// Fecha: 22/12/2026 - TAREA: 00323 - Linea: 1 - Los eventos de la grilla conservan la fila activa y los gestos de la tabla anterior.
using Syncfusion.Blazor.Grids;
namespace Conciliador.Web.Components.Pages.Agrupador;
public partial class Procesador
{
    enum Dialogo { Ninguno, Homologar, ConfirmarRehomologar, Pendientes, PendientesHomologar, Consolidado, BorrarArchivo, EliminarSeleccion, Bloqueo, MarcarConciliados, Desblindar, Historial } // Fecha: 26/10/2026 - TAREA: 00135 - Linea: 2, 3 - Diálogos de blindaje, clave maestra e historial
    static readonly System.Globalization.CultureInfo ar = new("es-AR");
    [Inject] AccessGuard Access { get; set; } = default!;
    [Inject] IJSRuntime JS { get; set; } = default!;
    [Inject] AgrupadorWorkspace Work { get; set; } = default!;
    [SupplyParameterFromQuery(Name = "perfil")] public int? PerfilInicial { get; set; }

    List<PerfilBanco> perfiles = new();
    List<ArchivoImportado> archivos = new();
    int perfilId, archivoSel;
    ArchivoSubido? subido;
    // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 2 - La fuente aplica los filtros rápidos; la vista se actualiza cuando la grilla termina su consulta.
    SfGrid<FilaProcesador>? grid;
    List<FilaProcesador> filas = new(), vista = new();
    bool vistaDesactualizada = true, hayFiltrosColumnas;
    int revisionVista;
    LoteMovimientos? loteConfirmado;
    sealed record LoteMovimientos(int ArchivoId, string NombreArchivo, List<int> Ids, bool TieneSeleccion);
    // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 3 - Las sugerencias se comparten; la cuenta se verifica con una lectura nueva al guardar.
    List<CuentaContable> sugerenciasCuenta = new();
    HashSet<int> seleccion = new();
    MovimientoProcesado? actual;
    // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 1 - Syncfusion administra el orden para que coincida con sus encabezados.
    string filtro = "";
    bool soloPendientes;
    // Fecha: 09/12/2026 - TAREA: 00268 - Linea: 2 - Conceptos que requieren validación; se relee cuando cambia la lista de movimientos en pantalla
    bool soloValidar; int cantidadAValidar; HashSet<string> conceptosAValidar = new(StringComparer.OrdinalIgnoreCase); List<MovimientoProcesado>? movsDeConceptosAValidar;
    int homologados;
    decimal sumaDebitos, sumaCreditos;
    Dialogo dialogo;
    string? aviso, error, mensajeBloqueo, valorGrupo, tituloConsolidado;
    // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 3 - Revisión 1, hallazgo 3: el error de edición tiene su propio ciclo y se muestra también junto a la grilla.
    string? errorCelda;
    // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 1 - Revisión 1, hallazgo 2: la exclusión por movimiento y campo sobrevive al reciclado virtual de la celda.
    readonly HashSet<(int Id, bool EsCuenta)> celdasGuardando = new();
    // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 1 - Revisión 1, hallazgo 1: si la edición afecta a un filtro rápido, se vuelve a evaluar al cambiar los filtros.
    bool filtrosRapidosPendientes;
    bool ocupado, importando, yaHomologado;
    int paso, guardados, total;
    IReadOnlyList<IncidenciaFechaImportacion>? incidencias;
    List<LineaConsolidado> lineasConsolidado = new();
    List<LineaAsiento> lineasAsiento = new(); // Fecha: 23/10/2026 - TAREA: 00126 - Linea: 1 - Hoja Asiento del Excel del consolidado
    int pendientesConsolidado;

    List<MovimientoProcesado>? Movs => Work.Movimientos;
    PerfilBanco? Perfil => perfiles.Find(p => p.Id == perfilId);
    ArchivoImportado? archivoSeleccionado => archivos.Find(a => a.Id == archivoSel);
    // Fecha: 26/10/2026 - TAREA: 00135 - Linea: 3 - El blindaje se mira sobre el archivo cuyos movimientos están en la grilla, no sobre el elegido en la lista
    ArchivoImportado? ArchivoEnTrabajo => Work.ArchivoId == 0 ? null : archivos.Find(a => a.Id == Work.ArchivoId);
    bool Blindado => ArchivoEnTrabajo?.Blindado == true;
    ModificacionesArchivo modBaja = new();
    string tituloBloqueo = "No se puede borrar"; string? notaBloqueo;
    // Fecha: 12/11/2026 - TAREA: 00181 - Linea: 1 - Eliminar movimientos sólo se frena por pares; las sesiones abiertas no cuentan
    const string NotaBajaMovimientos = "El motivo posible: movimientos tomados por pares de conciliación, de una conciliación en proceso o finalizada. Un error de base de datos se informa aparte, con su mensaje.";
    const string NotaBaja = "Los motivos posibles: movimientos tomados por pares de conciliación, o una sesión externa o interna en proceso o finalizada que alcanza el archivo. Un error de base de datos se informa aparte, con su mensaje.";
    static bool EsPendiente(MovimientoProcesado m) => m.ConceptoEstandar == ConceptosBancarios.PendienteHomologar;
    // Fecha: 09/12/2026 - TAREA: 00268 - Linea: 2 - Revisión posterior: concepto marcado y sin cuenta final. No es un campo del movimiento: se deduce de la marca del concepto
    bool EsAValidar(MovimientoProcesado m) => !EsPendiente(m) && string.IsNullOrWhiteSpace(m.CuentaFinal)
        && !string.IsNullOrEmpty(m.ConceptoEstandar) && conceptosAValidar.Contains(m.ConceptoEstandar);

    protected override async Task OnInitializedAsync()
    {
        try { perfiles = await Task.Run(() => PerfilBancoStorage.ObtenerTodos()); }
        catch (Exception) { error = "No se pudieron leer los perfiles de banco. Probá de nuevo; si sigue, avisá a sistemas."; return; }
        int deseado = PerfilInicial ?? Work.PerfilId;
        perfilId = perfiles.Any(p => p.Id == deseado) ? deseado : 0;
        if (perfilId != Work.PerfilId) Work.LimpiarArchivo();
        Work.PerfilId = perfilId;
        await CargarArchivos(Work.ArchivoId == 0 ? null : Work.ArchivoId);
        Recalcular();
        // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 3 - Al volver a la pantalla, el archivo en trabajo ya puede estar cargado.
        if (Movs != null) await CargarSugerenciasCuenta();
    }

    async Task CambioPerfil()
    {
        // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 3 - Revisión 1, hallazgo 3: el aviso de edición pertenece al archivo en trabajo.
        LimpiarErrorCelda();
        aviso = error = null; incidencias = null; seleccion.Clear(); actual = null;
        Work.PerfilId = perfilId; Work.LimpiarArchivo();
        await CargarArchivos(null);
        Recalcular();
    }

    async Task CargarArchivos(int? seleccionar)
    {
        archivos = perfilId == 0 ? new() : await Task.Run(() => ArchivoImportadoStorage.ObtenerPorPerfil(perfilId));
        archivoSel = seleccionar.HasValue && archivos.Any(a => a.Id == seleccionar.Value) ? seleccionar.Value : archivos.FirstOrDefault()?.Id ?? 0;
    }

    async Task CargarDatos()
    {
        // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 3 - Revisión 1, hallazgo 3: la carga empieza sin un aviso de la edición anterior.
        LimpiarErrorCelda();
        aviso = error = null; incidencias = null;
        var perfil = Perfil; if (perfil == null || archivoSel == 0) return;
        ocupado = true;
        try
        {
            int idArchivo = archivoSel;
            // Vuelve a pasar la homologación sobre los pendientes, por si se agregaron reglas desde la última carga.
            Work.Movimientos = await Task.Run(() => SesionMovimientosService.RehomologarPendientes(idArchivo, perfil));
            // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 2 - Sólo un cambio de archivo reinicia los filtros de columna mediante la clave de la grilla.
            if (Work.ArchivoId != idArchivo) hayFiltrosColumnas = false;
            Work.ArchivoId = idArchivo; seleccion.Clear(); actual = null;
            Recalcular();
            // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 3 - El catálogo pudo cambiar desde que se abrió el archivo anterior.
            await CargarSugerenciasCuenta();
        }
        catch (Exception ex) { error = "No se pudo cargar el archivo: " + ex.Message; }
        finally { ocupado = false; }
    }

    async Task Elegir(InputFileChangeEventArgs e)
    {
        // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 3 - Revisión 1, hallazgo 3: elegir otro extracto cierra el aviso de edición.
        LimpiarErrorCelda();
        error = null; subido = null; incidencias = null;
        try { subido = await ArchivosWeb.LeerAsync(e.File); }
        catch (Exception ex) { error = ex.Message; }
    }

    async Task Importar()
    {
        // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 3 - Revisión 1, hallazgo 3: el aviso previo no acompaña al progreso de la importación.
        LimpiarErrorCelda();
        var perfil = Perfil;
        if (perfil == null) { error = "Elegí un perfil de banco."; return; }
        if (subido == null) { error = "Elegí un archivo."; return; }
        aviso = error = null; incidencias = null;
        try { await Access.Require("AgrProcesador"); }
        catch (UnauthorizedAccessException ex) { error = ex.Message; return; }
        importando = true; ocupado = true; paso = 0; guardados = total = 0;
        var archivo = subido;
        try
        {
            var movimientos = await Task.Run(() => ImportacionService.ImportarArchivo(archivo.Abrir(), archivo.Nombre, perfil, p =>
            {
                paso = p.Paso; guardados = p.Guardados; total = p.Total;
                // Cada 500 filas (o la última) para no saturar la conexión del circuito.
                if (p.Paso != ProgresoImportacion.PasoGuardando || p.Guardados % 500 == 0 || p.Guardados == p.Total) _ = InvokeAsync(StateHasChanged);
            }));
            paso = 3; StateHasChanged();
            int idArchivo = movimientos.Count > 0 ? movimientos[0].IdArchivo : 0;
            await CargarArchivos(idArchivo);
            // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 2 - El archivo importado empieza sin los filtros de columna del extracto anterior.
            if (Work.ArchivoId != idArchivo) hayFiltrosColumnas = false;
            Work.Movimientos = movimientos; Work.ArchivoId = idArchivo; seleccion.Clear(); actual = null; subido = null;
            Recalcular();
            // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 3 - Las sugerencias quedan disponibles al habilitar la edición del nuevo extracto.
            await CargarSugerenciasCuenta();
            aviso = $"Archivo leído: {movimientos.Count.ToString("N0", ar)} movimiento(s) de «{archivo.Nombre}».";
        }
        catch (FechasImportacionException ex) { incidencias = ex.Incidencias; }
        catch (InvalidOperationException ex) { error = "No se pudo importar el archivo: " + ex.Message; }
        catch (Exception ex) { error = "Ocurrió un error al procesar el archivo: " + ex.Message; }
        finally { importando = false; ocupado = false; }
    }

    string Clase(int i) => paso > i ? "done" : paso == i ? "now" : "";
    string Marca(int i) => paso > i ? "✔" : paso == i ? "●" : "○";
    int Porcentaje() => paso switch { 0 => 10, 1 => 30, 2 => total > 0 ? 65 + (int)(20.0 * guardados / total) : 65, _ => 95 };

    // ---- grilla: filtro, orden, selección y totales ----
    // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 2 - Mientras Syncfusion recalcula, ninguna acción puede usar una vista de filtros anterior.
    void Recalcular()
    {
        // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 3 - Revisión 1, hallazgo 3: los filtros rápidos dan por terminada la edición anterior.
        LimpiarErrorCelda();
        // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 1 - Revisión 1, hallazgo 1: tras recalcular ya se tomaron en cuenta las ediciones en curso de la vista.
        filtrosRapidosPendientes = false;
        InvalidarVista();
        var movs = Movs;
        if (movs == null) { filas = new(); hayFiltrosColumnas = false; homologados = 0; sumaDebitos = sumaCreditos = 0; return; }
        homologados = movs.Count(m => !EsPendiente(m));
        sumaDebitos = movs.Sum(m => Math.Abs(m.Debitos)); sumaCreditos = movs.Sum(m => Math.Abs(m.Creditos));
        // Fecha: 09/12/2026 - TAREA: 00268 - Linea: 2 - Insignia y filtro «Validar»
        if (!ReferenceEquals(movsDeConceptosAValidar, movs))
        {
            movsDeConceptosAValidar = movs;
            try { conceptosAValidar = HomologacionStorage.ObtenerConceptosQueRequierenValidacion(); }
            catch (Exception) { conceptosAValidar = new(StringComparer.OrdinalIgnoreCase); }
        }
        cantidadAValidar = movs.Count(EsAValidar);
        if (cantidadAValidar == 0) soloValidar = false;
        // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 2 - Los filtros rápidos preparan la fuente; Syncfusion aplica después los filtros de columna y el orden.
        IEnumerable<MovimientoProcesado> q = movs;
        if (soloPendientes) q = q.Where(EsPendiente);
        if (soloValidar) q = q.Where(EsAValidar);
        var f = filtro?.Trim();
        if (!string.IsNullOrEmpty(f))
            q = q.Where(m => Contiene(m.ConceptoOriginal, f) || Contiene(m.DescripcionOriginal, f) || Contiene(m.ConceptoEstandar, f) || EsPendiente(m) && Contiene("Pendiente de homologar", f) || Contiene(m.ConceptoFinal, f) || Contiene(m.CuentaFinal, f));
        filas = q.Select(m => new FilaProcesador(m)).ToList();
    }

    static bool Contiene(string? texto, string f) => texto != null && texto.Contains(f, StringComparison.OrdinalIgnoreCase);

    // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 2 - Las acciones masivas esperan el resultado completo de la consulta, sin depender de las filas virtualizadas.
    void InvalidarVista()
    {
        revisionVista++;
        vistaDesactualizada = true;
        vista = new();
    }

    void AntesDeCambiarVista(ActionEventArgs<FilaProcesador> e)
    {
        if (e.RequestType is Syncfusion.Blazor.Grids.Action.Sorting or Syncfusion.Blazor.Grids.Action.Filtering
            or Syncfusion.Blazor.Grids.Action.ClearFiltering or Syncfusion.Blazor.Grids.Action.FilterBeforeOpen)
        {
            // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 3 - Revisión 1, hallazgo 3: abrir el filtro también cierra el aviso, aunque la consulta todavía no cambie.
            LimpiarErrorCelda();
            if (e.RequestType == Syncfusion.Blazor.Grids.Action.FilterBeforeOpen) return;
            // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 1 - Revisión 1, hallazgo 1: cambiar un filtro de columna también aplica los filtros rápidos al valor editado.
            if (filtrosRapidosPendientes && e.RequestType != Syncfusion.Blazor.Grids.Action.Sorting) Recalcular();
            else InvalidarVista();
        }
    }

    async Task ActualizarVista()
    {
        var grilla = grid;
        if (!vistaDesactualizada || grilla == null || !ReferenceEquals(grilla.DataSource, filas)) return;

        int revision = revisionVista;
        var resultado = await grilla.GetFilteredRecordsAsync();
        if (!ReferenceEquals(grilla, grid) || revision != revisionVista || Movs == null) return;

        vista = (resultado as IEnumerable<FilaProcesador>)?.ToList() ?? new();
        hayFiltrosColumnas = grilla.FilterSettings?.Columns?.Count > 0;
        vistaDesactualizada = false;
    }

    async Task QuitarFiltrosColumnas()
    {
        if (grid == null) return;
        InvalidarVista();
        await grid.ClearFilteringAsync();
        await ActualizarVista();
    }

    // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 1 - Los clics de casillas y editores no cambian la fila actual ni disparan homologaciones.
    static bool EsCeldaDeAccion(GridColumn? columna) => string.IsNullOrEmpty(columna?.Field)
        || columna.Field is nameof(FilaProcesador.ConceptoFinal) or nameof(FilaProcesador.CuentaFinal);

    void ElegirFila(RecordClickEventArgs<FilaProcesador> e)
    {
        // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 3 - Revisión 1, hallazgo 3: elegir una fila termina la acción de edición anterior.
        if (EsCeldaDeAccion(e.Column)) return;
        LimpiarErrorCelda();
        actual = e.RowData?.Movimiento;
    }

    void HomologarFila(RecordDoubleClickEventArgs<FilaProcesador> e)
    {
        if (EsCeldaDeAccion(e.Column) || e.RowData == null || ocupado || Blindado) return;
        actual = e.RowData.Movimiento;
        AbrirHomologar();
    }

    // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 3 - Revisión 1, hallazgo 3: marcar movimientos limpia el aviso de edición.
    void Marcar(int id, bool marcar) { LimpiarErrorCelda(); if (marcar) seleccion.Add(id); else seleccion.Remove(id); }

    // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 2 - Marcar visibles recorre el resultado de todos los filtros, incluso fuera del scroll.
    void MarcarVisibles(bool marcar)
    {
        foreach (var fila in vista) Marcar(fila.Id, marcar);
    }

    List<int> SeleccionVisible() => FilaProcesador.SeleccionVisible(vista, seleccion);
    List<int> IdsParaConciliar() => FilaProcesador.IdsParaConciliar(vista, seleccion);

    // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 3 - Una falla al leer sugerencias no impide abrir el extracto; la cuenta se valida al intentar guardarla.
    async Task CargarSugerenciasCuenta()
    {
        try { sugerenciasCuenta = await Task.Run(CuentaFinalService.ObtenerSugerencias); }
        catch (Exception) { sugerenciasCuenta = new(); error = "No se pudieron cargar las sugerencias de cuentas contables."; }
    }

    // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 1 - Los dos editores respetan el blindaje y los cambios concurrentes que informa el storage.
    bool EdicionBloqueada(MovimientoProcesado m) => ocupado || Blindado || m.Conciliado || m.Apareado;

    // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 3 - Revisión 1, hallazgo 3: se redibujan los avisos sólo cuando cambia el motivo de edición.
    void LimpiarErrorCelda() => errorCelda = null;

    void MostrarErrorCelda(string? mensaje, bool cambioEnFila = false)
    {
        if (errorCelda == mensaje && !cambioEnFila) return;
        errorCelda = mensaje;
        StateHasChanged();
    }

    // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 1 - Revisión 1, hallazgo 1: se conserva la fuente y el conjunto filtrado al guardar; la celda recibe el valor vigente.
    async Task<string> GuardarCelda(MovimientoProcesado m, string nuevo, bool esCuenta)
    {
        string ValorVigente() => (esCuenta ? m.CuentaFinal : m.ConceptoFinal) ?? "";
        var movimientos = Movs;
        if (movimientos?.Contains(m) != true) return ValorVigente();
        // Fecha: 23/10/2026 - TAREA: 00125 - Linea: 4 - Un movimiento conciliado no se edita (como en el escritorio).
        if (m.Conciliado)
        {
            MostrarErrorCelda("Este movimiento ya está marcado como conciliado y no se puede editar.");
            return ValorVigente();
        }
        // Fecha: 05/11/2026 - TAREA: 00162 - Linea: 2 - Un movimiento apareado en una conciliación no se edita, aunque la sesión no esté cerrada.
        if (m.Apareado)
        {
            MostrarErrorCelda(m.MensajeApareado);
            return ValorVigente();
        }

        // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 1 - Revisión 1, hallazgo 2: mientras se guarda un campo, Tab puede llevar el foco a cualquier otra celda.
        var celda = (m.Id, esCuenta);
        if (Blindado || !celdasGuardando.Add(celda)) return ValorVigente();
        string anterior = ValorVigente();
        MostrarErrorCelda(null);
        bool requeriaValidacion = esCuenta && EsAValidar(m);
        bool cambioEnFila = false;
        string? motivo = null;
        try
        {
            // Fecha: 26/10/2026 - TAREA: 00135 - Linea: 2 - El historial guarda quién editó.
            string usuario = await Access.RequireUser("AgrProcesador");
            using var aud = AuditoriaContexto.Usar(usuario: usuario);
            if (esCuenta)
            {
                // Fecha: 05/11/2026 - TAREA: 00162 - Linea: 2 - El storage comprueba el bloqueo para cualquier par y sesión.
                // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 3 - Sólo se guarda el código canónico y el modelo no cambia hasta que confirma la base.
                nuevo = await Task.Run(() =>
                {
                    var codigo = CuentaFinalService.Validar(nuevo);
                    MovimientoStorage.ActualizarCuentaFinal(m.Id, codigo);
                    return codigo;
                });
                m.CuentaFinal = nuevo;
            }
            else
            {
                await Task.Run(() => MovimientoStorage.ActualizarConceptoFinal(m.Id, nuevo));
                m.ConceptoFinal = nuevo;
            }
        }
        // Fecha: 05/11/2026 - TAREA: 00162 - Linea: 2 - Si otra sesión apareó el movimiento después de la carga, el storage rechaza el cambio y se marca la fila.
        catch (MovimientoApareadoException ex)
        {
            m.Apareado = true; m.ApareadoEn = ex.Par.Detalle; m.MensajeApareado = motivo = ex.Message;
            cambioEnFila = true;
        }
        // Fecha: 05/11/2026 - TAREA: 00162 - Linea: 2 - Revisión 1, hallazgo 1: también se bloquea lo que otra sesión marcó como conciliado después de cargar la grilla.
        catch (MovimientoConciliadoException ex)
        {
            m.Conciliado = true; motivo = ex.Message; cambioEnFila = true;
        }
        catch (Exception ex)
        {
            motivo = ex is UnauthorizedAccessException ? ex.Message
                : $"No se pudo guardar {(esCuenta ? "la cuenta final" : "el concepto final")}: {ex.Message}";
        }
        finally { celdasGuardando.Remove(celda); }

        // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 1 - Revisión 1, hallazgo 1: el contador y los bloqueos se actualizan sin volver a aplicar los filtros.
        if (ReferenceEquals(movimientos, Movs))
        {
            bool requiereValidacion = esCuenta && EsAValidar(m);
            if (anterior != ValorVigente() && (!string.IsNullOrWhiteSpace(filtro) || soloValidar && requiereValidacion != requeriaValidacion))
                filtrosRapidosPendientes = true;
            if (requiereValidacion != requeriaValidacion)
            {
                cantidadAValidar += requiereValidacion ? 1 : -1;
                cambioEnFila = true;
            }
            MostrarErrorCelda(motivo, cambioEnFila);
        }
        return ValorVigente();
    }

    // ---- homologar una fila ----
    void AbrirHomologar()
    {
        // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 3 - Revisión 1, hallazgo 3: el doble clic para homologar también inicia otra acción.
        LimpiarErrorCelda();
        aviso = error = null;
        if (Perfil == null || Movs == null) { error = "Primero cargue la sesión de un archivo."; return; }
        if (actual == null) { error = "Seleccioná un movimiento de la grilla que quieras homologar."; return; }
        // Fecha: 05/11/2026 - TAREA: 00162 - Linea: 2 - Homologar una fila es una acción sobre ese movimiento: si está apareado se rechaza (las reglas del perfil lo saltean)
        if (actual.Apareado) { error = actual.MensajeApareado; return; }
        yaHomologado = !EsPendiente(actual);
        dialogo = yaHomologado ? Dialogo.ConfirmarRehomologar : Dialogo.Homologar;
    }
    void TrasConfirmarRehomologar(bool confirma) => dialogo = confirma ? Dialogo.Homologar : Dialogo.Ninguno;
    async Task TrasHomologar(ResultadoHomologar r)
    {
        dialogo = Dialogo.Ninguno;
        if (!r.Exitosa || Perfil == null || Movs == null) return;
        ocupado = true;
        try
        {
            var perfil = Perfil; var movs = Movs; bool rehomologa = yaHomologado;
            // Fecha: 26/10/2026 - TAREA: 00135 - Linea: 2 - El historial guarda quién homologó
            string usuario = await Access.RequireUser("AgrProcesador"); using var aud = AuditoriaContexto.Usar(usuario: usuario);
            int noModificados = 0; // Fecha: 05/11/2026 - TAREA: 00162 - Linea: 2 - Revisión 1, hallazgos 3 y 5: apareados que la base salteó
            await Task.Run(() =>
            {
                int a = 0;
                // Sólo en la re-homologación (que el usuario confirmó) se re-resuelven los de la misma regla; en el alta sobre un pendiente alcanza con el barrido de pendientes.
                if (rehomologa) SesionMovimientosService.ReaplicarHomologacion(SesionMovimientosService.MovimientosDeLaMismaRegla(movs, perfil, r.Valor), perfil, out a);
                SesionMovimientosService.RehomologarEnMemoria(movs, perfil, out int b);
                noModificados = a + b;
            });
            aviso = $"Homologación guardada: «{r.Valor}» → «{r.Concepto}».";
            if (HomologacionAdminService.AvisoNoModificados(0, noModificados) is string noMod) aviso += " " + noMod;
            Recalcular();
        }
        catch (Exception ex) { error = "No se pudo aplicar la homologación: " + ex.Message; }
        finally { ocupado = false; }
    }

    // ---- pendientes agrupados (homologación masiva) ----
    List<PendienteAgrupado> GruposPendientes() => (Movs ?? new()).Where(EsPendiente)
        .GroupBy(m => new { m.ConceptoOriginal, m.DescripcionOriginal })
        .Select(g => new PendienteAgrupado(g.Key.ConceptoOriginal, g.Key.DescripcionOriginal, g.Count(), g.Sum(x => Math.Abs(x.Debitos)), g.Sum(x => Math.Abs(x.Creditos))))
        .OrderByDescending(g => g.Cantidad).ToList();
    void HomologarGrupo(PendienteAgrupado g)
    {
        var perfil = Perfil; if (perfil == null) return;
        string valor = perfil.EsCodigo ? g.ConceptoOriginal : g.DescripcionOriginal;
        valorGrupo = string.IsNullOrEmpty(valor) ? g.ConceptoOriginal : valor;
        dialogo = Dialogo.PendientesHomologar;
    }
    async Task TrasHomologarGrupo(ResultadoHomologar r)
    {
        dialogo = Dialogo.Pendientes;
        if (!r.Exitosa || Perfil == null || Movs == null) return;
        var perfil = Perfil; var movs = Movs;
        try { string usuario = await Access.RequireUser("AgrProcesador"); using var aud = AuditoriaContexto.Usar(usuario: usuario); int noModificados = 0; await Task.Run(() => SesionMovimientosService.RehomologarEnMemoria(movs, perfil, out noModificados)); Recalcular(); aviso = $"Homologación guardada: «{r.Valor}» → «{r.Concepto}»."; /* Fecha: 05/11/2026 - TAREA: 00162 - Linea: 2 - Revisión 1, hallazgo 5: la homologación masiva avisa los apareados que no se modificaron */ if (HomologacionAdminService.AvisoNoModificados(0, noModificados) is string noMod) aviso += " " + noMod; }
        catch (Exception ex) { error = "No se pudo aplicar la homologación: " + ex.Message; dialogo = Dialogo.Ninguno; }
    }

    // ---- exportaciones ----
    void AbrirConsolidado()
    {
        aviso = error = null;
        if (Movs == null || Movs.Count == 0) { error = "No hay datos para exportar."; return; }
        lineasConsolidado = ConsolidadoExporter.Calcular(Movs);
        lineasAsiento = ConsolidadoExporter.CalcularAsiento(Movs);
        pendientesConsolidado = ConsolidadoExporter.ContarPendientes(Movs);
        tituloConsolidado = $"Consolidado bancario - {DateTime.Now:dd/MM/yyyy HH:mm} - {archivoSeleccionado?.DisplayName}";
        dialogo = Dialogo.Consolidado;
    }
    async Task ExportarConsolidado()
    {
        try
        {
            await Access.Require("AgrProcesador");
            var bytes = await Task.Run(() => ConsolidadoExporter.ExportarBytes(lineasConsolidado, lineasAsiento, tituloConsolidado ?? "Consolidado bancario"));
            await Descargar($"Consolidado_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx", bytes);
        }
        catch (Exception ex) { error = ex is UnauthorizedAccessException ? ex.Message : "No se pudo exportar: " + ex.Message; dialogo = Dialogo.Ninguno; }
    }
    async Task ExportarDetalle()
    {
        aviso = error = null;
        // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 2 - La exportación usa una instantánea de las filas en el orden que devolvió la grilla.
        if (Movs == null || vista.Count == 0) { error = "No hay datos para exportar."; return; }
        var visibles = vista;
        int totalArchivo = Movs.Count;
        string? archivo = ArchivoEnTrabajo?.DisplayName;
        try
        {
            await Access.Require("AgrProcesador");
            // Si la grilla está filtrada, que quede dicho en el archivo: quien lo recibe tiene que saber que no está viendo el extracto completo.
            string filtrado = visibles.Count < totalArchivo ? $" (filtrado: {visibles.Count} de {totalArchivo} movimientos)" : "";
            string titulo = $"Detalle del extracto - {DateTime.Now:dd/MM/yyyy HH:mm} - {archivo}{filtrado}";
            var encabezados = new List<string> { "Fecha", "Concepto original", "Descripción original", "Concepto estándar", "Débitos", "Créditos", "Concepto final", "Cuenta final" };
            // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 2 - Revisión 1, hallazgo 5: el Excel conserva el concepto estándar guardado, incluido el de los pendientes.
            var detalle = visibles.Select(f => new object[] { f.Fecha, f.ConceptoOriginal, f.Descripcion, f.Movimiento.ConceptoEstandar, f.Debitos, f.Creditos, f.ConceptoFinal, f.CuentaFinal }).ToList();
            var bytes = await Task.Run(() => TablaExcelExporter.ExportarBytes(encabezados, detalle, titulo, "Detalle"));
            await Descargar($"DetalleExtracto_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx", bytes);
        }
        catch (Exception ex) { error = ex is UnauthorizedAccessException ? ex.Message : "No se pudo exportar: " + ex.Message; }
    }
    async Task Descargar(string nombre, byte[] bytes)
    {
        using var stream = new MemoryStream(bytes); using var referencia = new DotNetStreamReference(stream);
        await JS.InvokeVoidAsync("downloadFile", nombre, referencia);
    }

    // ---- bajas ----
    // Fecha: 26/10/2026 - TAREA: 00135 - Linea: 1 - Antes de pedir la confirmación se cuenta lo modificado en el archivo
    async Task PedirBorrarArchivo()
    {
        // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 3 - Revisión 1, hallazgo 3: el aviso de edición se retira antes de abrir la baja.
        LimpiarErrorCelda();
        aviso = error = null;
        var archivo = archivoSeleccionado; if (archivo == null) return;
        try { modBaja = await Task.Run(() => EliminacionMovimientosStorage.ContarModificaciones(archivo.Id)); dialogo = Dialogo.BorrarArchivo; }
        catch (Exception ex) { error = "No se pudo revisar el archivo antes de darlo de baja: " + ex.Message; }
    }
    async Task TrasBorrarArchivo(bool confirma)
    {
        if (!confirma || archivoSeleccionado == null) { dialogo = Dialogo.Ninguno; return; }
        var archivo = archivoSeleccionado; ocupado = true;
        try
        {
            string usuario = await Access.RequireUser("AgrProcesador"); using var aud = AuditoriaContexto.Usar(usuario: usuario);
            await Task.Run(() => ArchivoImportadoStorage.Eliminar(archivo.Id));
            if (Work.ArchivoId == archivo.Id) { Work.LimpiarArchivo(); actual = null; seleccion.Clear(); }
            await CargarArchivos(null); Recalcular();
            // Fecha: 26/10/2026 - TAREA: 00135 - Linea: 1 - El archivo queda inactivo y sus movimientos archivados dentro de él
            aviso = $"Archivo dado de baja: «{archivo.NombreArchivo}». Sus movimientos quedaron archivados y el historial se conserva.";
            dialogo = Dialogo.Ninguno;
        }
        // La conciliación se informa por InvalidOperationException con su motivo; un error de base de datos no es «está conciliado».
        catch (InvalidOperationException ex) { tituloBloqueo = "No se puede dar de baja"; notaBloqueo = NotaBaja; mensajeBloqueo = ex.Message; dialogo = Dialogo.Bloqueo; }
        catch (UnauthorizedAccessException ex) { error = ex.Message; dialogo = Dialogo.Ninguno; }
        catch (Exception ex) { error = "No se pudo borrar el archivo por un error de la base de datos: " + ex.Message; dialogo = Dialogo.Ninguno; }
        finally { ocupado = false; }
    }
    // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 2 - Se fijan el archivo y los ids al pedir confirmación para que la baja ejecute lo que se mostró.
    void PedirEliminarSeleccion() => PedirLote(Dialogo.EliminarSeleccion, SeleccionVisible());

    void PedirLote(Dialogo tipo, List<int> ids)
    {
        var archivo = ArchivoEnTrabajo;
        if (archivo == null || ids.Count == 0 || ocupado || dialogo != Dialogo.Ninguno) return;
        aviso = error = null;
        loteConfirmado = new(archivo.Id, archivo.NombreArchivo, ids, vista.Any(f => seleccion.Contains(f.Id)));
        dialogo = tipo;
    }

    // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 2 - Los cambios de filtro mientras el diálogo está abierto no alteran la baja confirmada.
    async Task TrasEliminarSeleccion(bool confirma)
    {
        var lote = loteConfirmado;
        loteConfirmado = null;
        if (!confirma || lote == null || lote.ArchivoId != Work.ArchivoId) { dialogo = Dialogo.Ninguno; return; }
        var ids = lote.Ids; int idArchivo = lote.ArchivoId; ocupado = true;
        try
        {
            string usuario = await Access.RequireUser("AgrProcesador"); using var aud = AuditoriaContexto.Usar(usuario: usuario);
            await Task.Run(() => EliminacionMovimientosService.EliminarSeleccion(idArchivo, ids));
            Work.Movimientos = await Task.Run(() => MovimientoStorage.ObtenerPorArchivo(idArchivo));
            seleccion.Clear(); actual = null; Recalcular();
            aviso = $"{ids.Count.ToString("N0", ar)} movimiento(s) eliminado(s).";
            dialogo = Dialogo.Ninguno;
        }
        // Fecha: 12/11/2026 - TAREA: 00181 - Linea: 1 - La nota de la baja de movimientos habla sólo de pares
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { tituloBloqueo = "No se pueden eliminar"; notaBloqueo = NotaBajaMovimientos; mensajeBloqueo = ex.Message; dialogo = Dialogo.Bloqueo; }
        catch (UnauthorizedAccessException ex) { error = ex.Message; dialogo = Dialogo.Ninguno; }
        catch (Exception ex) { error = "No se pudo eliminar: " + ex.Message; dialogo = Dialogo.Ninguno; }
        finally { ocupado = false; }
    }

    // Fecha: 23/10/2026 - TAREA: 00125 - Linea: 4 - Marcado manual: el storage omite lo que está en cualquier par de conciliación y devuelve el motivo.
    // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 2 - Sin selección visible, sólo se confirma el conjunto filtrado al abrir el diálogo.
    void PedirMarcarConciliados() => PedirLote(Dialogo.MarcarConciliados, IdsParaConciliar());

    // Fecha: 22/12/2026 - TAREA: 00323 - Linea: 2 - La confirmación usa el lote fijado, aunque haya cambiado el resultado visible.
    async Task TrasMarcarConciliados(bool confirma)
    {
        var lote = loteConfirmado;
        loteConfirmado = null;
        if (!confirma || lote == null || lote.ArchivoId != Work.ArchivoId) { dialogo = Dialogo.Ninguno; return; }
        var ids = lote.Ids; int idArchivo = lote.ArchivoId; ocupado = true;
        try
        {
            string usuario = await Access.RequireUser("AgrProcesador"); using var aud = AuditoriaContexto.Usar(usuario: usuario);
            var r = await Task.Run(() => ConciliacionManualService.MarcarConciliados(ids));
            Work.Movimientos = await Task.Run(() => MovimientoStorage.ObtenerPorArchivo(idArchivo));
            seleccion.Clear(); actual = null; Recalcular();
            aviso = $"Se marcaron {r.Marcados.ToString("N0", ar)} movimiento(s) como conciliados.";
            if (r.Omitidos.Count > 0)
                aviso += $" No se marcaron {r.Omitidos.Count.ToString("N0", ar)}: " + string.Join("; ", r.Omitidos.GroupBy(o => o.Motivo).Select(g => $"{g.Count()} {g.Key}")) + ".";
            dialogo = Dialogo.Ninguno;
        }
        // Fecha: 26/10/2026 - TAREA: 00135 - Linea: 3 - Conciliar con un archivo que no se puede usar se rechaza con su propio título
        // Fecha: 05/11/2026 - TAREA: 00162 - Linea: 1 - Ya no se rechaza por archivo sin blindar: la nota deja de hablar del blindaje (el motivo real va en el mensaje)
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { tituloBloqueo = "No se puede conciliar"; notaBloqueo = "Actualizá la pantalla y volvé a intentar."; mensajeBloqueo = ex.Message; dialogo = Dialogo.Bloqueo; }
        catch (UnauthorizedAccessException ex) { error = ex.Message; dialogo = Dialogo.Ninguno; }
        catch (Exception ex) { error = "No se pudo marcar como conciliados: " + ex.Message; dialogo = Dialogo.Ninguno; }
        finally { ocupado = false; }
    }

    // ---- blindaje ----
    // Fecha: 26/10/2026 - TAREA: 00135 - Linea: 3 - Blindar, desblindar y clave maestra del archivo en trabajo
    async Task Blindar()
    {
        aviso = error = null;
        var archivo = ArchivoEnTrabajo; if (archivo == null) return;
        ocupado = true;
        try
        {
            string usuario = await Access.RequireUser("AgrProcesador");
            // Sin clave maestra nadie podría desblindar después. Se define en Administración de usuarios (escritorio): el servicio lo avisa.
            bool cambio = await Task.Run(() => BlindajeService.Blindar(archivo.Id, usuario));
            await CargarArchivos(archivo.Id);
            aviso = cambio ? $"Archivo blindado: «{archivo.NombreArchivo}». La homologación quedó cerrada." : "El archivo ya estaba blindado."; // Fecha: 05/11/2026 - TAREA: 00162 - Linea: 1 - Conciliar no necesita blindar
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException) { error = ex.Message; }
        catch (Exception ex) { error = "No se pudo blindar el archivo: " + ex.Message; }
        finally { ocupado = false; }
    }
    async Task TrasDesblindar(bool desblindado)
    {
        dialogo = Dialogo.Ninguno;
        if (!desblindado) return;
        await CargarArchivos(Work.ArchivoId);
        aviso = "Archivo desblindado. Ya se puede homologar y editar."; // Fecha: 05/11/2026 - TAREA: 00162 - Linea: 1 - Conciliar no necesita volver a blindar
    }

}
