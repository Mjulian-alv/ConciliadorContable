using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using AgrupadorConceptos.Models;
using Dapper;

namespace AgrupadorConceptos.Data
{
    /// <summary>
    /// Acceso a bancos.HomologacionConceptos y bancos.ConceptosEstandar:
    /// el mapeo ValorOriginal (lo que dice el banco) → ConceptoEstandar (lo que
    /// usa la contabilidad).
    /// </summary>
    internal static class HomologacionStorage
    {
        /// <summary>
        /// Diccionario ValorOriginal → ConceptoEstandar del perfil, case-insensitive.
        ///
        /// El ORDER BY no es cosmético: cuando el perfil no es por código, el match se
        /// hace por substring y puede haber varias claves candidatas para la misma
        /// descripción; gana la primera del diccionario. Sin un orden fijo, dos
        /// pantallas resolvían el mismo movimiento de forma distinta.
        /// </summary>
        /// <param name="idHomologacionAExcluir">
        /// Regla que hay que dejar afuera. Sirve para preguntar "¿qué pasaría si esta
        /// regla no existiera?" antes de borrarla. Se excluye en el SQL y no sacando la
        /// clave después, porque quitarla del diccionario ya armado no garantiza que el
        /// resto conserve el orden del ORDER BY, y ese orden es la precedencia.
        /// </param>
        public static Dictionary<string, string> ObtenerDiccionario(int idPerfilBanco, int? idHomologacionAExcluir = null)
        {
            using var cn = DatabaseHelper.Open();
            return cn.Query(@"
                SELECT h.ValorOriginal, c.Nombre AS ConceptoEstandar
                FROM bancos.HomologacionConceptos h
                INNER JOIN bancos.ConceptosEstandar c ON h.IdConceptoEstandar = c.Id
                WHERE h.IdPerfilBanco = @IdPerfil
                  AND (@IdExcluir IS NULL OR h.Id <> @IdExcluir)
                ORDER BY h.ValorOriginal DESC",
                new { IdPerfil = idPerfilBanco, IdExcluir = idHomologacionAExcluir })
                .ToDictionary(x => (string)x.ValorOriginal, x => (string)x.ConceptoEstandar,
                              StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Listado para la pantalla de gestión, con el banco resuelto.</summary>
        /// <param name="idPerfilBanco">Perfil a listar, o null para todos.</param>
        public static List<HomologacionListado> ObtenerListado(int? idPerfilBanco = null)
        {
            using var cn = DatabaseHelper.Open();
            // Fecha: 28/08/2026 - TAREA: 00003 - Linea: 3 - Filtro por perfil y orden por clave
            // El ORDER BY replica el del diccionario (ValorOriginal DESC): la grilla tiene
            // que leerse en el mismo orden de precedencia con el que resuelve el matcher.
            return cn.Query<HomologacionListado>(@"
                SELECT h.Id, h.IdPerfilBanco, h.IdConceptoEstandar,
                       p.NombreBanco AS Banco, h.ValorOriginal, c.Nombre AS ConceptoEstandar
                FROM bancos.HomologacionConceptos h
                JOIN bancos.PerfilesBanco     p ON h.IdPerfilBanco      = p.Id
                JOIN bancos.ConceptosEstandar c ON h.IdConceptoEstandar = c.Id
                WHERE (@IdPerfil IS NULL OR h.IdPerfilBanco = @IdPerfil)
                ORDER BY p.NombreBanco, h.ValorOriginal DESC",
                new { IdPerfil = idPerfilBanco }).ToList();
        }

        // Fecha: 28/08/2026 - TAREA: 00003 - Linea: 1 - Baja con los movimientos ya resueltos
        /// <summary>
        /// Borra la regla y persiste en la misma transacción los movimientos que la baja
        /// dejó modificados. Atómico a propósito: media baja aplicada es peor que ninguna.
        /// </summary>
        /// <param name="movimientos">Ya vienen con ConceptoEstandar/ConceptoFinal decididos
        /// por HomologacionAdminService. Puede venir vacío: la regla se borra igual.</param>
        // Fecha: 05/11/2026 - TAREA: 00162 - Linea: 2 - Revisión 1, hallazgo 4: devuelve cuántos movimientos escribió la transacción, para contar los que la base salteó por estar apareados
        /// <returns>Cuántos movimientos se escribieron; los que no, estaban apareados en una conciliación o en un archivo blindado.</returns>
        public static int EliminarYActualizarMovimientos(
            int idHomologacion, IReadOnlyCollection<MovimientoProcesado> movimientos)
        {
            using var cn = DatabaseHelper.Open();
            using var tx = cn.BeginTransaction();
            // Fecha: 08/10/2026 - TAREA: 00076 - Linea: 1 - Tomar el bloqueo antes de modificar reglas o movimientos.
            ConciliacionMutationStorage.Bloquear(cn, tx);

            cn.Execute("DELETE FROM bancos.HomologacionConceptos WHERE Id = @Id",
                new { Id = idHomologacion }, tx);

            int escritos = MovimientoStorage.ActualizarConceptos(movimientos, cn, tx);

            tx.Commit();
            return escritos;
        }

        // Fecha: 28/08/2026 - TAREA: 00003 - Linea: 2 - Edicion: reapuntar la regla y arrastrar
        /// <summary>
        /// Reapunta la regla a otro concepto (buscándolo o creándolo) y persiste en la misma
        /// transacción los movimientos que arrastra. Hace UPDATE en vez del DELETE+INSERT que
        /// usa <see cref="Guardar"/>, así el Id de la regla sobrevive a la edición.
        /// </summary>
        /// <returns>Id del concepto estándar al que quedó apuntando.</returns>
        public static int ReapuntarYActualizarMovimientos(
            int idHomologacion, string nombreConcepto, IReadOnlyCollection<MovimientoProcesado> movimientos) =>
            ReapuntarYActualizarMovimientos(idHomologacion, nombreConcepto, movimientos, out _);

        // Fecha: 05/11/2026 - TAREA: 00162 - Linea: 2 - Revisión 1, hallazgo 4: también informa cuántos movimientos escribió la transacción
        public static int ReapuntarYActualizarMovimientos(
            int idHomologacion, string nombreConcepto, IReadOnlyCollection<MovimientoProcesado> movimientos, out int escritos)
        {
            using var cn = DatabaseHelper.Open();
            using var tx = cn.BeginTransaction();
            // Fecha: 08/10/2026 - TAREA: 00076 - Linea: 1 - El orden de bloqueos evita una baja concurrente con una edición de regla.
            ConciliacionMutationStorage.Bloquear(cn, tx);

            int idConcepto = ObtenerOCrearConcepto(cn, tx, nombreConcepto);

            cn.Execute(@"
                UPDATE bancos.HomologacionConceptos
                SET IdConceptoEstandar = @IdConcepto
                WHERE Id = @Id",
                new { IdConcepto = idConcepto, Id = idHomologacion }, tx);

            escritos = MovimientoStorage.ActualizarConceptos(movimientos, cn, tx);

            tx.Commit();
            return idConcepto;
        }

        public static List<ConceptoEstandar> ObtenerConceptosEstandar()
        {
            using var cn = DatabaseHelper.Open();
            return cn.Query<ConceptoEstandar>(
                "SELECT * FROM bancos.ConceptosEstandar ORDER BY Nombre").ToList();
        }

        // Fecha: 05/09/2026 - TAREA: 00021 - Linea: 3 - Listado para Gestion de Conceptos Estandar
        /// <summary>
        /// Un concepto por fila, con su cuenta (si tiene) y cuántos movimientos la usan hoy.
        /// </summary>
        public static List<ConceptoEstandarListado> ObtenerListadoConceptosEstandar()
        {
            using var cn = DatabaseHelper.Open();
            return cn.Query<ConceptoEstandarListado>(@"
                -- Fecha: 09/12/2026 - TAREA: 00268 - Linea: 1 - El listado trae la marca RequiereValidacion
                SELECT c.Id, c.Nombre, c.IdCuentaContable, c.RequiereValidacion,
                       cc.Cuenta, cc.Descripcion AS DescripcionCuenta,
                       ISNULL(m.Movimientos, 0) AS Movimientos
                FROM bancos.ConceptosEstandar c
                LEFT JOIN bancos.CuentasContables cc ON c.IdCuentaContable = cc.Id
                LEFT JOIN (
                    SELECT ConceptoEstandar, COUNT(*) AS Movimientos
                    FROM bancos.MovimientosArchivo
                    GROUP BY ConceptoEstandar
                ) m ON m.ConceptoEstandar = c.Nombre
                ORDER BY c.Nombre").ToList();
        }

        // Fecha: 05/09/2026 - TAREA: 00021 - Linea: 3 - Asignar/quitar la cuenta de un concepto
        public static void ActualizarCuentaConcepto(int idConcepto, int? idCuentaContable)
        {
            // Fecha: 09/12/2026 - TAREA: 00268 - Linea: 1 - El cambio de cuenta de un concepto deja rastro con su origen
            using var origen = AuditoriaContexto.Usar(AuditoriaContexto.ConceptoEstandar);
            using var cn = DatabaseHelper.Open();
            cn.Execute("UPDATE bancos.ConceptosEstandar SET IdCuentaContable = @IdCuenta WHERE Id = @Id",
                new { IdCuenta = idCuentaContable, Id = idConcepto });
        }

        // Fecha: 05/09/2026 - TAREA: 00021 - Linea: 4 - Cuenta de cada concepto, para completar CuentaFinal
        /// <summary>
        /// Nombre del concepto (case-insensitive) → código de cuenta, o "" si no tiene
        /// asignada. Es lo que necesita HomologacionMatcher.EscribirCuenta para autocompletar
        /// CuentaFinal en el mismo momento en que se resuelve el concepto.
        /// </summary>
        // Fecha: 09/12/2026 - TAREA: 00268 - Linea: 2 - Un concepto que requiere validación devuelve cuenta vacía
        // Este diccionario es el único origen de la cuenta para importación, homologación, re-homologación, baja y reapuntado de
        // reglas, y el UPDATE de MovimientoStorage: filtrar acá cubre todas las rutas sin repetir la condición en cada una, y una
        // ruta nueva que lo use hereda la marca. Vacía = «no completar» para HomologacionMatcher.EscribirCuenta.
        public static Dictionary<string, string> ObtenerCuentasPorConcepto()
        {
            using var cn = DatabaseHelper.Open();
            return cn.Query(@"
                SELECT c.Nombre, cc.Cuenta, c.RequiereValidacion
                FROM bancos.ConceptosEstandar c
                LEFT JOIN bancos.CuentasContables cc ON c.IdCuentaContable = cc.Id")
                .ToDictionary(x => (string)x.Nombre,
                              x => (bool)x.RequiereValidacion ? "" : (string)(x.Cuenta ?? ""),
                              StringComparer.OrdinalIgnoreCase);
        }

        // Fecha: 09/12/2026 - TAREA: 00268 - Linea: 2 - Conceptos marcados, para la insignia «Validar» de las grillas
        /// <summary>Nombres (sin distinguir mayúsculas) de los conceptos estándar que requieren validación.</summary>
        public static HashSet<string> ObtenerConceptosQueRequierenValidacion()
        {
            using var cn = DatabaseHelper.Open();
            return cn.Query<string>("SELECT Nombre FROM bancos.ConceptosEstandar WHERE RequiereValidacion = 1")
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        // Fecha: 09/12/2026 - TAREA: 00268 - Linea: 1 - Marcar o desmarcar «requiere validación»
        /// <summary>
        /// No modifica los movimientos ya importados: la marca rige de ahora en más. El historial de conceptos lo escribe el
        /// trigger, con el origen y el usuario que informe <see cref="AuditoriaContexto"/>.
        /// </summary>
        public static void ActualizarRequiereValidacion(int idConcepto, bool requiere)
        {
            using var origen = AuditoriaContexto.Usar(AuditoriaContexto.ConceptoEstandar);
            using var cn = DatabaseHelper.Open();
            cn.Execute("UPDATE bancos.ConceptosEstandar SET RequiereValidacion = @Requiere WHERE Id = @Id",
                new { Requiere = requiere, Id = idConcepto });
        }

        /// <summary>
        /// Da de alta la homologación del valor para el perfil: busca o crea el concepto
        /// estándar, pisa la homologación previa de ese mismo valor y guarda la nueva.
        ///
        /// Las tres operaciones van en una transacción: antes se hacían sueltas y un
        /// fallo intermedio podía dejar un ConceptoEstandar recién creado sin
        /// homologación, o el valor sin ninguna homologación tras el DELETE.
        /// </summary>
        /// <returns>Id del concepto estándar usado.</returns>
        public static int Guardar(int idPerfilBanco, string valorOriginal, string nombreConcepto)
        {
            using var cn = DatabaseHelper.Open();
            using var tx = cn.BeginTransaction();

            // Fecha: 28/08/2026 - TAREA: 00003 - Linea: 2 - Extraido para reusarlo en el reapuntado
            int idConcepto = ObtenerOCrearConcepto(cn, tx, nombreConcepto);

            cn.Execute(@"
                DELETE FROM bancos.HomologacionConceptos
                WHERE IdPerfilBanco = @IdPerfilBanco AND ValorOriginal = @ValorOriginal",
                new { IdPerfilBanco = idPerfilBanco, ValorOriginal = valorOriginal }, tx);

            cn.Execute(@"
                INSERT INTO bancos.HomologacionConceptos (IdPerfilBanco, ValorOriginal, IdConceptoEstandar)
                VALUES (@IdPerfilBanco, @ValorOriginal, @IdConceptoEstandar)",
                new { IdPerfilBanco = idPerfilBanco, ValorOriginal = valorOriginal, IdConceptoEstandar = idConcepto }, tx);

            tx.Commit();
            return idConcepto;
        }

        // Fecha: 28/08/2026 - TAREA: 00003 - Linea: 2 - Buscar o crear el concepto estandar
        /// <summary>
        /// Id del concepto con ese nombre, creándolo si no existía. Va siempre dentro de la
        /// transacción del llamador: si se creara suelto y el resto fallara, quedaría un
        /// ConceptoEstandar huérfano sin ninguna homologación que lo use.
        /// </summary>
        private static int ObtenerOCrearConcepto(IDbConnection cn, IDbTransaction tx, string nombreConcepto)
        {
            int? id = cn.QueryFirstOrDefault<int?>(
                "SELECT Id FROM bancos.ConceptosEstandar WHERE LOWER(Nombre) = LOWER(@Nombre)",
                new { Nombre = nombreConcepto }, tx);

            return id ?? cn.QuerySingle<int>(
                "INSERT INTO bancos.ConceptosEstandar (Nombre) OUTPUT INSERTED.Id VALUES (@Nombre);",
                new { Nombre = nombreConcepto }, tx);
        }
    }
}
