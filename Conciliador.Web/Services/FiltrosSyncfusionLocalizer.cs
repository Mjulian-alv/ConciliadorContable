// Fecha: 22/12/2026 - TAREA: 00323 - Linea: 2 - El filtro Excel se lee en español y las demás claves conservan los recursos originales de Syncfusion.
using System.Resources;
using Syncfusion.Blazor;

namespace Conciliador.Web.Services;

public sealed class FiltrosSyncfusionLocalizer : ISyncfusionStringLocalizer
{
    private readonly ISyncfusionStringLocalizer respaldo = new SyncfusionStringLocalizer();
    public ResourceManager ResourceManager => respaldo.ResourceManager;

    public string GetText(string key) => key switch
    {
        "Grid_SortAscending" => "Orden ascendente",
        "Grid_SortDescending" => "Orden descendente",
        "Grid_ClearFilter" or "Grid_ClearButton" => "Quitar filtro",
        "Grid_FilterButton" => "Filtrar",
        "Grid_FilterMenu" or "Grid_FilterMenuIconARIA" => "Menú de filtro",
        "Grid_FilterDescription" => "Filtrar esta columna",
        "Grid_FilterOperator" => "Operador del filtro",
        "Grid_FilterValue" => "Valor del filtro",
        "Grid_FilterCheckboxARIA" => "Casilla de filtro",
        "Grid_TextFilter" => "Filtros de texto",
        "Grid_NumberFilter" => "Filtros de número",
        "Grid_DateFilter" or "Grid_DateTimeFilter" => "Filtros de fecha",
        "Grid_TimeFilter" => "Filtros de hora",
        "Grid_Search" => "Buscar",
        "Grid_SelectAll" => "Seleccionar todo",
        "Grid_AddCurrentSelection" => "Agregar la selección actual al filtro",
        "Grid_Blanks" => "(Vacías)",
        "Grid_NoResult" => "Sin resultados",
        "Grid_OKButton" => "Aceptar",
        "Grid_CancelButton" or "Grid_Cancel" => "Cancelar",
        "Grid_Close" => "Cerrar",
        "Grid_Back" => "Volver",
        "Grid_True" or "Grid_FilterTrue" => "Verdadero",
        "Grid_False" or "Grid_FilterFalse" => "Falso",
        "Grid_CustomFilter" => "Filtro personalizado",
        "Grid_CustomFilterPlaceHolder" or "Grid_EnterValue" => "Ingresá un valor",
        "Grid_CustomFilterDatePlaceHolder" or "Grid_ChooseDate" => "Elegí una fecha",
        "Grid_ShowRowsWhere" => "Mostrar filas donde",
        "Grid_MatchCase" => "Distinguir mayúsculas",
        "Grid_Matchs" => "Coincidencias",
        "Grid_AND" => "Y",
        "Grid_OR" => "O",
        "Grid_Equal" => "Igual a",
        "Grid_NotEqual" => "Distinto de",
        "Grid_GreaterThan" => "Mayor que",
        "Grid_GreaterThanOrEqual" => "Mayor o igual que",
        "Grid_LessThan" => "Menor que",
        "Grid_LessThanOrEqual" => "Menor o igual que",
        "Grid_Between" => "Entre",
        "Grid_Contains" => "Contiene",
        "Grid_DoesNotContain" => "No contiene",
        "Grid_StartsWith" => "Empieza con",
        "Grid_DoesNotStartWith" => "No empieza con",
        "Grid_EndsWith" => "Termina con",
        "Grid_DoesNotEndWith" => "No termina con",
        "Grid_IsEmpty" => "Está vacío",
        "Grid_IsNotEmpty" => "No está vacío",
        "Grid_IsNull" => "Es nulo",
        "Grid_IsNotNull" => "No es nulo",
        "Grid_Like" => "Coincide con",
        "Grid_None" => "Ninguno",
        "Grid_InvalidFilterMessage" => "Revisá el valor del filtro.",
        _ => respaldo.GetText(key)
    };
}
