// Fecha: 09/12/2026 - TAREA: 00268 - Linea: 3 - Resultado de cambiar el concepto final de movimientos en la conciliación externa
namespace AgrupadorConceptos.Models
{
    /// <summary>Qué hizo <c>CambiarConceptoFinal</c>: lo que las pantallas necesitan para avisarle a la persona.</summary>
    public class ResultadoCambioConcepto
    {
        /// <summary>Movimientos actualizados.</summary>
        public int Cambiados { get; set; }

        public string Concepto { get; set; }

        /// <summary>Cuenta que quedó en los movimientos; vacía si el concepto no tiene o requiere validación.</summary>
        public string Cuenta { get; set; }

        public bool RequiereValidacion { get; set; }

        /// <summary>
        /// El concepto elegido no está entre los que la sesión eligió conciliar: los movimientos salen de «Con concepto
        /// seleccionado» y quedan en «Resto».
        /// </summary>
        public bool FueraDeLosConceptosDeLaSesion { get; set; }
    }
}
