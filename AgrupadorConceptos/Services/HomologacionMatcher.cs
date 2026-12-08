using System;
using System.Collections.Generic;
using System.Linq;
using AgrupadorConceptos.Models;

namespace AgrupadorConceptos.Services
{
    /// <summary>
    /// Única implementación del algoritmo de homologación: dado el diccionario
    /// ValorOriginal → ConceptoEstandar de un perfil, resuelve qué concepto le
    /// corresponde a un movimiento.
    ///
    /// El perfil define la estrategia: si EsCodigo, el valor del banco es un código
    /// y el match es exacto; si no, es texto libre y se busca la primera clave del
    /// diccionario contenida en la descripción.
    /// </summary>
    public static class HomologacionMatcher
    {
        // Fecha: 28/08/2026 - TAREA: 00003 - Linea: 1 - Devolver la clave que gana, no solo el concepto
        // Saber QUE regla resuelve un movimiento (y no solo con que concepto quedo) es lo
        // que permite calcular el impacto real de una baja. Atribuir por texto de concepto
        // no sirve: dos reglas distintas pueden apuntar al mismo ConceptoEstandar, y al
        // borrar una despegariamos movimientos que la otra sigue cubriendo.
        /// <summary>
        /// Devuelve la clave del diccionario que resuelve el valor, o null si no hay match.
        /// La clave devuelta es igual a la almacenada ignorando mayusculas (el diccionario
        /// es OrdinalIgnoreCase), asi que quien la compare tiene que usar OrdinalIgnoreCase.
        /// </summary>
        public static string ResolverClave(IDictionary<string, string> dicHomologacion, string valorABuscar, bool esCodigo)
        {
            if (dicHomologacion == null || string.IsNullOrEmpty(valorABuscar))
                return null;

            if (esCodigo)
                return dicHomologacion.ContainsKey(valorABuscar) ? valorABuscar : null;

            // Fecha: 08/12/2026 - TAREA: 00265 - Linea: 2 - La clave tiene que arrancar donde arranca una palabra
            var match = dicHomologacion.FirstOrDefault(d => ContieneClave(valorABuscar, d.Key));

            return match.Key;
        }

        // Fecha: 08/12/2026 - TAREA: 00265 - Linea: 2 - El "contiene" suelto homologaba por adentro de una palabra
        // La regla «Iva» de GALICIA pegó dentro de «COOPERATIVA AGRICOLA MIXTA DE» y dejó un pago a proveedores
        // como IVA 21. Con tres letras eso es cuestión de tiempo: cooperativa, iniciativa, privada, Rivadavia.
        /// <summary>
        /// True si la clave aparece en el texto **empezando donde empieza una palabra**: al principio del texto
        /// o después de un carácter de otra clase (una letra no puede venir pegada a una clave que arranca con
        /// letra, ni un dígito a una que arranca con dígito).
        /// </summary>
        /// <remarks>
        /// El borde se exige sólo al principio, a propósito. Hay claves que son prefijo deliberado de lo que trae
        /// el banco —SANTANDER tiene «Antoniaz», que resuelve «ANTONIAZZI»— y exigir borde también al final las
        /// rompería. Y la clase tiene que cambiar, no alcanza con "no alfanumérico": SANTANDER pega la razón
        /// social justo después del número de operación («…260428078american express arge…»), así que un dígito
        /// antes de una clave que arranca con letra sigue siendo borde válido.
        /// Una clave que arranca con separador (los CUIT de MACRO, «-30554188989») no tiene borde que exigir.
        /// </remarks>
        private static bool ContieneClave(string texto, string clave)
        {
            if (string.IsNullOrEmpty(clave)) return false;

            char inicial = clave[0];
            if (!char.IsLetterOrDigit(inicial))
                return texto.IndexOf(clave, StringComparison.OrdinalIgnoreCase) >= 0;

            for (int desde = 0; desde <= texto.Length - clave.Length; )
            {
                int i = texto.IndexOf(clave, desde, StringComparison.OrdinalIgnoreCase);
                if (i < 0) return false;
                if (!PegadaAlaClase(texto, i, inicial)) return true;
                desde = i + 1;
            }

            return false;
        }

        // Fecha: 08/12/2026 - TAREA: 00265 - Linea: 2 - Revisión 1, hallazgo 3: el acento descompuesto no abre un borde
        // Mirar un solo carácter hacia atrás alcanzaba para «COOPERATIVA», pero no si el extracto trae el acento como
        // marca combinante: en «COOPERATÍVA» el carácter anterior a «VA» es la tilde, que no es letra, y la clave
        // entraba igual. Dos grafías que se ven iguales tienen que resolver igual, así que se saltean las marcas.
        private static bool PegadaAlaClase(string texto, int i, char inicial)
        {
            int anterior = i - 1;
            while (anterior >= 0 && EsMarcaCombinante(texto[anterior])) anterior--;

            if (anterior < 0) return false;   // principio del texto: siempre es borde

            return char.IsLetter(inicial) ? char.IsLetter(texto[anterior]) : char.IsDigit(texto[anterior]);
        }

        private static bool EsMarcaCombinante(char c)
        {
            var categoria = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c);
            return categoria == System.Globalization.UnicodeCategory.NonSpacingMark
                || categoria == System.Globalization.UnicodeCategory.SpacingCombiningMark
                || categoria == System.Globalization.UnicodeCategory.EnclosingMark;
        }

        /// <summary>
        /// Devuelve el concepto estándar homologado, o null si no hay match.
        /// </summary>
        /// <param name="dicHomologacion">ValorOriginal → ConceptoEstandar. Se espera
        /// construido con StringComparer.OrdinalIgnoreCase y en orden estable
        /// (ver HomologacionStorage), porque con varias claves candidatas gana la primera.</param>
        public static string Resolver(IDictionary<string, string> dicHomologacion, string valorABuscar, bool esCodigo)
        {
            // Fecha: 28/08/2026 - TAREA: 00003 - Linea: 1 - Reimplementado sobre ResolverClave
            // Una sola definicion de "cual gana": si las dos rutinas resolvieran por su
            // cuenta, el impacto calculado podria no coincidir con lo que hizo la importacion.
            string clave = ResolverClave(dicHomologacion, valorABuscar, esCodigo);

            return clave != null && dicHomologacion.TryGetValue(clave, out string homologado)
                ? homologado
                : null;
        }

        /// <summary>
        /// Aplica el match a un movimiento ya existente. Pisa siempre ConceptoEstandar,
        /// pero respeta un ConceptoFinal que el usuario haya editado a mano en la grilla:
        /// solo lo sobrescribe si seguía pendiente.
        /// No hace nada si no hubo match.
        /// </summary>
        /// <returns>True si algo cambió; sirve para persistir sólo lo que realmente se modificó.</returns>
        /// <param name="cuentasPorConcepto">
        /// Nombre del concepto → cuenta, para completar CuentaFinal en el mismo paso
        /// (HomologacionStorage.ObtenerCuentasPorConcepto). Null si el llamador no la tiene
        /// a mano: en ese caso CuentaFinal no se toca.
        /// </param>
        public static bool AplicarA(MovimientoProcesado mov, bool esCodigo,
            IDictionary<string, string> dicHomologacion, IDictionary<string, string> cuentasPorConcepto = null)
        {
            string valorABuscar = mov.ConceptoOriginal;

            string homologado = Resolver(dicHomologacion, valorABuscar, esCodigo);
            // Fecha: 08/12/2026 - TAREA: 00265 - Linea: 1 - Revisión 1, hallazgo 2: una regla que apunta al sentinela no resuelve nada
            // Nada impide crear un concepto estándar llamado igual que el sentinela. Si una regla apuntara ahí, escribirlo
            // como concepto resuelto dejaría el movimiento con «Pendiente Homologar» en el final y hasta con una cuenta,
            // que es justo lo que la importación evitaba a mano antes de unificarse con el matcher.
            if (homologado == null || ConceptosBancarios.EstaPendiente(homologado)) return false;

            bool cambio = EscribirConcepto(mov, homologado);

            // Fecha: 05/09/2026 - TAREA: 00021 - Linea: 4 - Completar CuentaFinal junto con el concepto
            if (cuentasPorConcepto != null && cuentasPorConcepto.TryGetValue(homologado, out string cuenta))
                cambio |= EscribirCuenta(mov, cuenta);
            // Fecha: 26/10/2026 - TAREA: 00135 - Linea: 1 - Devolver si cambió: antes todo pendiente se reescribía aunque no hubiera match
            return cambio;
        }

        // Fecha: 28/08/2026 - TAREA: 00003 - Linea: 6 - Unica regla de escritura del concepto
        // Estaba duplicada con criterios distintos: AplicarA solo miraba EstaPendiente, y el
        // despegue de la re-homologacion pisaba ConceptoFinal sin mirar nada, borrando en
        // silencio lo que el usuario habia corregido a mano en la grilla.
        /// <summary>
        /// Escribe el concepto en el movimiento. <see cref="MovimientoProcesado.ConceptoEstandar"/>
        /// siempre; <see cref="MovimientoProcesado.ConceptoFinal"/> sólo si estaba pendiente o
        /// si venía siguiendo al ConceptoEstandar viejo — una edición manual no se pisa.
        /// </summary>
        /// <returns>True si algo cambió, para no persistir movimientos que quedaron iguales.</returns>
        public static bool EscribirConcepto(MovimientoProcesado mov, string conceptoNuevo)
        {
            string estandarViejo = mov.ConceptoEstandar;

            // Se evalúa ANTES de pisar ConceptoEstandar: después ya no se sabría si el
            // ConceptoFinal venía siguiendo al estándar o lo había escrito el usuario.
            bool finalSeguiaAlEstandar =
                ConceptosBancarios.EstaPendiente(mov.ConceptoFinal) ||
                string.Equals(mov.ConceptoFinal, estandarViejo, StringComparison.OrdinalIgnoreCase);

            bool cambio = false;

            if (!string.Equals(estandarViejo, conceptoNuevo, StringComparison.OrdinalIgnoreCase))
            {
                mov.ConceptoEstandar = conceptoNuevo;
                cambio = true;
            }

            if (finalSeguiaAlEstandar &&
                !string.Equals(mov.ConceptoFinal, conceptoNuevo, StringComparison.OrdinalIgnoreCase))
            {
                mov.ConceptoFinal = conceptoNuevo;
                cambio = true;
            }

            return cambio;
        }

        // Fecha: 05/09/2026 - TAREA: 00021 - Linea: 4 - Autocompletar CuentaFinal sin pisar lo editado
        /// <summary>
        /// Escribe CuentaFinal sólo mientras está vacía. A diferencia de EscribirConcepto,
        /// no hay una "CuentaEstandar" que trackee el último valor resuelto por el sistema
        /// (el diseño no agrega esa columna), así que no se puede distinguir "el usuario la
        /// vació a propósito" de "nunca se tocó". La regla es más simple pero segura: una vez
        /// que tiene contenido, sólo cambia si el usuario la edita a mano en la grilla.
        /// </summary>
        /// <returns>True si se completó (estaba vacía y cambió).</returns>
        public static bool EscribirCuenta(MovimientoProcesado mov, string cuentaNueva)
        {
            if (!string.IsNullOrWhiteSpace(mov.CuentaFinal)) return false;

            string valor = cuentaNueva ?? "";
            if (mov.CuentaFinal == valor) return false;

            mov.CuentaFinal = valor;
            return true;
        }
    }
}
