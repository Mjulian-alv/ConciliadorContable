// Fecha: 08/10/2026 - TAREA: 00076 - Linea: 1, 2 - Persistencia transaccional de sesiones y grupos externos.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using AgrupadorConceptos.Models;
using AgrupadorConceptos.Services;
using Dapper;

namespace AgrupadorConceptos.Data
{
    internal static class ConciliacionExternStorage
    {
        // Fecha: 13/10/2026 - TAREA: 00083 - Linea: 1 - Operar sobre días tipados evita reinterpretaciones culturales.
        public static List<ConciliacionPar> ObtenerPares(int idSesion)
        {
            using var cn = DatabaseHelper.GetConnection();
            cn.Open();
            return cn.Query<ConciliacionPar>(@"
                SELECT p.*, 
                       e.Fecha  AS FechaExterno,  e.Importe AS ImporteExterno, e.Detalle AS DetalleExterno,
                       e.Usuario AS UsuarioExterno, -- Fecha: 10/12/2026 - TAREA: 00268 - Linea: 9 - Usuario del archivo externo
                       m.Fecha  AS FechaExtracto, 
                       CASE WHEN m.Debitos <> 0 THEN m.Debitos ELSE m.Creditos END AS ImporteExtracto,
                       m.ConceptoFinal AS ConceptoFinalExtracto
                FROM bancos.ConciliacionPares p
                JOIN bancos.ConciliacionItemsExternos e ON p.IdItemExterno         = e.Id
                JOIN bancos.MovimientosArchivo        m ON p.IdMovimientoProcesado = m.Id
                WHERE p.IdSesion = @Id
                ORDER BY p.FechaConciliacion",
                new { Id = idSesion }).ToList();
        }

        public static ConciliacionSesion CrearSesion(string nombre, List<int> idsArchivos,
            IEnumerable<string> conceptos, IEnumerable<ConciliacionItemExterno> itemsExternos)
        {
            if (idsArchivos == null || idsArchivos.Count == 0 || idsArchivos.Distinct().Count() != idsArchivos.Count)
                throw new ArgumentException("Seleccioná archivos válidos y sin repetir.", nameof(idsArchivos));
            using var cn = DatabaseHelper.Open();
            using var tx = cn.BeginTransaction();
            ConciliacionMutationStorage.Bloquear(cn, tx);
            int presentes = cn.ExecuteScalar<int>("SELECT COUNT(*) FROM bancos.ArchivosImportados WHERE Id IN @Ids", new { Ids = idsArchivos }, tx);
            if (presentes != idsArchivos.Count) throw new InvalidOperationException("Uno de los archivos seleccionados ya no existe. Actualizá la lista.");
            // Fecha: 05/11/2026 - TAREA: 00162 - Linea: 1 - Conciliar ya no exige archivos blindados: sólo que ninguno esté dado de baja
            BlindajeStorage.ExigirActivos(cn, tx, idsArchivos);
            int id = cn.QuerySingle<int>(@"INSERT INTO bancos.ConciliacionSesiones
                (Nombre, FechaCreacion, IdArchivoImportado, ArchivosJson, ConceptosJson, Estado)
                OUTPUT INSERTED.Id VALUES (@Nombre, @Fecha, @PrimerArchivo, @Archivos, @Conceptos, 'EnProceso')",
                new { Nombre = nombre, Fecha = DateTime.Now, PrimerArchivo = idsArchivos[0],
                    Archivos = JsonSerializer.Serialize(idsArchivos), Conceptos = JsonSerializer.Serialize(conceptos.ToList()) }, tx);
            // Fecha: 13/10/2026 - TAREA: 00083 - Linea: 1 - Operar sobre días tipados evita reinterpretaciones culturales.
            foreach (var item in itemsExternos)
            {
                var p=new DynamicParameters(new {IdSesion=id,item.Importe,item.Detalle,item.Usuario}); // Fecha: 10/12/2026 - TAREA: 00268 - Linea: 9 - El usuario del archivo externo se guarda
                p.Add("Fecha",item.Fecha.Date,System.Data.DbType.Date);
                cn.Execute(@"INSERT INTO bancos.ConciliacionItemsExternos (IdSesion, Fecha, Importe, Detalle, Usuario, Conciliado)
                    VALUES (@IdSesion, @Fecha, @Importe, @Detalle, @Usuario, 0)",p,tx);
            }
            tx.Commit();
            return cn.QuerySingle<ConciliacionSesion>("SELECT * FROM bancos.ConciliacionSesiones WHERE Id = @Id", new { Id = id });
        }

        public static void EliminarSesion(int idSesion)
        {
            using var cn = DatabaseHelper.Open();
            using var tx = cn.BeginTransaction();
            ConciliacionMutationStorage.Bloquear(cn, tx);
            cn.Execute("DELETE FROM bancos.ConciliacionPares WHERE IdSesion = @Id", new { Id = idSesion }, tx);
            cn.Execute("DELETE FROM bancos.ConciliacionItemsExternos WHERE IdSesion = @Id", new { Id = idSesion }, tx);
            cn.Execute("DELETE FROM bancos.ConciliacionSesiones WHERE Id = @Id", new { Id = idSesion }, tx);
            tx.Commit();
        }

        public static void MarcarFinalizada(int idSesion)
        {
            // Fecha: 26/10/2026 - TAREA: 00135 - Linea: 2 - El historial registra que la conciliación vino de una sesión externa
            using var origen = AuditoriaContexto.Usar(AuditoriaContexto.ConciliacionExterna);
            using var cn = DatabaseHelper.Open();
            using var tx = cn.BeginTransaction();
            ConciliacionMutationStorage.Bloquear(cn, tx);
            // Fecha: 23/10/2026 - TAREA: 00125 - Linea: 2 - Al finalizar se guarda la fecha de cierre de la sesión
            int cambios = cn.Execute("UPDATE bancos.ConciliacionSesiones SET Estado = 'Finalizada', FinalizacionFecha = CAST(GETDATE() AS date) WHERE Id = @Id AND Estado = 'EnProceso'",
                new { Id = idSesion }, tx);
            if (cambios != 1) throw new InvalidOperationException("La sesión ya no está en proceso. Actualizá la pantalla.");
            // Fecha: 05/11/2026 - TAREA: 00162 - Linea: 1 - El cierre ya no exige archivos blindados: sólo que los de los pares sigan activos
            BlindajeStorage.ExigirActivosPorMovimientos(cn, tx,
                cn.Query<int>("SELECT DISTINCT IdMovimientoProcesado FROM bancos.ConciliacionPares WHERE IdSesion = @Id", new { Id = idSesion }, tx).ToList());
            // Fecha: 23/10/2026 - TAREA: 00125 - Linea: 2 - Los movimientos con par quedan marcados como conciliados
            // A diferencia de la interna no se toca CuentaFinal: la externa no asigna cuenta ni la exige. Los movimientos
            // sin par quedan sin conciliar. El estado EnProceso ya se validó arriba con el mismo lock.
            cn.Execute(@"UPDATE bancos.MovimientosArchivo SET Conciliado = 1, ConciliadoFecha = CAST(GETDATE() AS date)
                WHERE Id IN (SELECT IdMovimientoProcesado FROM bancos.ConciliacionPares WHERE IdSesion = @Id)",
                new { Id = idSesion }, tx);
            tx.Commit();
        }

        public static void ConciliarSeleccion(int idSesion, int idItemExterno, IReadOnlyCollection<int> idsMovimientos, TipoMatch tipoMatch)
        {
            if (idsMovimientos == null || idsMovimientos.Count == 0 ||
                idsMovimientos.Any(id => id <= 0) || idsMovimientos.Distinct().Count() != idsMovimientos.Count)
                throw new ArgumentException("Seleccioná movimientos válidos y sin repetir.", nameof(idsMovimientos));
            using var cn = DatabaseHelper.Open();
            using var tx = cn.BeginTransaction();
            ConciliacionMutationStorage.Bloquear(cn, tx);
            var sesion = cn.QuerySingleOrDefault<ConciliacionSesion>(
                "SELECT * FROM bancos.ConciliacionSesiones WHERE Id = @Id", new { Id = idSesion }, tx);
            if (sesion == null || sesion.Estado != "EnProceso")
                throw new InvalidOperationException("La sesión ya no está en proceso. Actualizá la pantalla.");
            var externo = cn.QuerySingleOrDefault<ConciliacionItemExterno>(
                "SELECT * FROM bancos.ConciliacionItemsExternos WHERE Id = @Id AND IdSesion = @Sesion",
                new { Id = idItemExterno, Sesion = idSesion }, tx);
            if (externo == null) throw new InvalidOperationException("El registro externo ya no pertenece a esta sesión.");
            int paresExistentes = cn.ExecuteScalar<int>(
                "SELECT COUNT(*) FROM bancos.ConciliacionPares WHERE IdSesion = @Sesion AND IdItemExterno = @Externo",
                new { Sesion = idSesion, Externo = idItemExterno }, tx);
            if (externo.Conciliado || paresExistentes != 0)
                throw new InvalidOperationException("El registro externo ya está conciliado o tiene datos inconsistentes. Actualizá la pantalla.");
            var archivos = LeerArchivos(sesion);
            var movimientos = cn.Query<MovimientoProcesado>(
                "SELECT * FROM bancos.MovimientosArchivo WHERE Id IN @Ids", new { Ids = idsMovimientos }, tx).ToList();
            if (movimientos.Count != idsMovimientos.Count || movimientos.Any(m => !archivos.Contains(m.IdArchivo)))
                throw new InvalidOperationException("Hay movimientos que ya no pertenecen a los archivos de la sesión.");
            // Fecha: 05/11/2026 - TAREA: 00162 - Linea: 1 - Conciliar ya no exige archivos blindados
            BlindajeStorage.ExigirActivos(cn, tx, movimientos.Select(m => m.IdArchivo).Distinct().ToList());
            // Fecha: 23/10/2026 - TAREA: 00125 - Linea: 3 - Un movimiento marcado como conciliado (a mano o por otra sesión finalizada) no se concilia de nuevo
            if (movimientos.Any(m => m.Conciliado))
                throw new InvalidOperationException("Hay movimientos que ya figuran como conciliados. Actualizá la pantalla.");
            int ocupados = cn.ExecuteScalar<int>(
                "SELECT COUNT(*) FROM bancos.ConciliacionPares WHERE IdSesion = @Sesion AND IdMovimientoProcesado IN @Ids",
                new { Sesion = idSesion, Ids = idsMovimientos }, tx);
            if (ocupados != 0) throw new InvalidOperationException("Hay movimientos ya asignados en esta sesión. Actualizá la pantalla.");
            if (movimientos.Sum(ComparadorConciliacion.ImporteEfectivo) != Math.Abs(externo.Importe))
                throw new InvalidOperationException("La suma seleccionada no coincide exactamente con el importe externo.");
            foreach (var idMovimiento in idsMovimientos)
                cn.Execute(@"INSERT INTO bancos.ConciliacionPares
                    (IdSesion, IdItemExterno, IdMovimientoProcesado, TipoMatch, FechaConciliacion)
                    VALUES (@IdSesion, @IdItemExterno, @IdMovimiento, @TipoMatch, @Fecha)",
                    new { IdSesion = idSesion, IdItemExterno = idItemExterno,
                        IdMovimiento = idMovimiento, TipoMatch = tipoMatch.ToString(), Fecha = DateTime.Now }, tx);
            int marcados = cn.Execute("UPDATE bancos.ConciliacionItemsExternos SET Conciliado = 1 WHERE Id = @Id AND IdSesion = @Sesion AND Conciliado = 0",
                new { Id = idItemExterno, Sesion = idSesion }, tx);
            if (marcados != 1) throw new InvalidOperationException("El registro externo cambió. Actualizá la pantalla.");
            tx.Commit();
        }

        // Fecha: 09/12/2026 - TAREA: 00268 - Linea: 3 - Cambiar el concepto final de movimientos pendientes y completar su cuenta
        /// <summary>
        /// Cambia el <c>ConceptoFinal</c> de movimientos del extracto de la sesión y les pone la cuenta del concepto elegido. Es la
        /// salida de los conceptos «que requieren validación»: la importación los deja sin cuenta y acá, al elegir el concepto
        /// definitivo, se completa. <c>ConceptoEstandar</c> no se toca: sigue siendo lo que resolvió la homologación.
        /// <para>
        /// La cuenta del concepto nuevo <b>reemplaza</b> a la anterior (cambiar el concepto es una decisión explícita y la cuenta vieja
        /// correspondía al concepto viejo). Si el concepto nuevo no tiene cuenta o también requiere validación, la cuenta queda
        /// vacía. Todo en una transacción y bajo el bloqueo de conciliación: nada queda a medias.
        /// </para>
        /// </summary>
        public static ResultadoCambioConcepto CambiarConceptoFinal(int idSesion, IReadOnlyCollection<int> idsMovimientos, int idConcepto)
        {
            if (idsMovimientos == null || idsMovimientos.Count == 0 ||
                idsMovimientos.Any(id => id <= 0) || idsMovimientos.Distinct().Count() != idsMovimientos.Count)
                throw new ArgumentException("Seleccioná movimientos válidos y sin repetir.", nameof(idsMovimientos));
            // El historial de movimientos registra que el cambio vino de una sesión externa (el usuario lo informa el host).
            using var origen = AuditoriaContexto.Usar(AuditoriaContexto.ConciliacionExterna);
            using var cn = DatabaseHelper.Open();
            using var tx = cn.BeginTransaction();
            ConciliacionMutationStorage.Bloquear(cn, tx);
            var sesion = cn.QuerySingleOrDefault<ConciliacionSesion>(
                "SELECT * FROM bancos.ConciliacionSesiones WHERE Id = @Id", new { Id = idSesion }, tx);
            if (sesion == null || sesion.Estado != "EnProceso")
                throw new InvalidOperationException("La sesión ya no está en proceso. Actualizá la pantalla.");
            var concepto = cn.QuerySingleOrDefault<(string Nombre, bool RequiereValidacion, string Cuenta)>(
                @"SELECT c.Nombre, c.RequiereValidacion, cc.Cuenta
                  FROM bancos.ConceptosEstandar c
                  LEFT JOIN bancos.CuentasContables cc ON cc.Id = c.IdCuentaContable
                  WHERE c.Id = @Id", new { Id = idConcepto }, tx);
            if (concepto.Nombre == null) throw new InvalidOperationException("El concepto ya no existe. Actualizá la pantalla.");
            var archivos = LeerArchivos(sesion);
            var movimientos = cn.Query<MovimientoProcesado>(
                "SELECT * FROM bancos.MovimientosArchivo WHERE Id IN @Ids", new { Ids = idsMovimientos }, tx).ToList();
            if (movimientos.Count != idsMovimientos.Count || movimientos.Any(m => !archivos.Contains(m.IdArchivo)))
                throw new InvalidOperationException("Hay movimientos que ya no pertenecen a los archivos de la sesión.");
            var idsArchivos = movimientos.Select(m => m.IdArchivo).Distinct().ToList();
            BlindajeStorage.ExigirActivos(cn, tx, idsArchivos);
            // Con el archivo blindado la homologación está cerrada: igual que toda edición manual de concepto o cuenta.
            BlindajeStorage.ExigirNoBlindadoPorMovimientos(cn, tx, idsMovimientos);
            // Apareado (en cualquier sesión) o conciliado: no se toca, con el mismo mensaje que las demás ediciones.
            ParesMovimientoStorage.ExigirSinPar(cn, tx, idsMovimientos);
            ParesMovimientoStorage.ExigirNoConciliado(cn, tx, idsMovimientos);
            string cuenta = concepto.RequiereValidacion ? "" : concepto.Cuenta ?? "";
            // Con cuenta vacía y la actual ya vacía (NULL o ""), se deja como está: NULL → "" sería una fila de historial sin cambio real.
            int cambiados = cn.Execute(@"UPDATE bancos.MovimientosArchivo SET
                    ConceptoFinal = @Concepto,
                    CuentaFinal   = CASE WHEN @Cuenta = N'' AND LTRIM(RTRIM(ISNULL(CuentaFinal, N''))) = N'' THEN CuentaFinal ELSE @Cuenta END
                WHERE Id IN @Ids", new { Concepto = concepto.Nombre, Cuenta = cuenta, Ids = idsMovimientos }, tx);
            // Fecha: 09/12/2026 - TAREA: 00268 - Linea: 3 - Revisión 1 (hallazgo 5): los conceptos de la sesión se leen antes de confirmar, para que un JSON inválido no deje el cambio hecho con un mensaje de error
            var conceptosSesion = string.IsNullOrWhiteSpace(sesion.ConceptosJson)
                ? new List<string>() : JsonSerializer.Deserialize<List<string>>(sesion.ConceptosJson) ?? new List<string>();
            tx.Commit();
            return new ResultadoCambioConcepto
            {
                Cambiados = cambiados, Concepto = concepto.Nombre, Cuenta = cuenta,
                RequiereValidacion = concepto.RequiereValidacion,
                FueraDeLosConceptosDeLaSesion = !conceptosSesion.Contains(concepto.Nombre, StringComparer.OrdinalIgnoreCase)
            };
        }

        public static void DesconciliarPar(int idPar)
        {
            using var cn = DatabaseHelper.Open();
            using var tx = cn.BeginTransaction();
            ConciliacionMutationStorage.Bloquear(cn, tx);
            var par = cn.QuerySingleOrDefault<ConciliacionPar>("SELECT * FROM bancos.ConciliacionPares WHERE Id = @Id", new { Id = idPar }, tx);
            if (par == null) return;
            string estado = cn.QuerySingleOrDefault<string>(
                "SELECT Estado FROM bancos.ConciliacionSesiones WHERE Id = @Id", new { Id = par.IdSesion }, tx);
            if (estado != "EnProceso") throw new InvalidOperationException("La sesión ya no está en proceso. Actualizá la pantalla.");
            cn.Execute("DELETE FROM bancos.ConciliacionPares WHERE IdSesion = @Sesion AND IdItemExterno = @Externo",
                new { Sesion = par.IdSesion, Externo = par.IdItemExterno }, tx);
            cn.Execute("UPDATE bancos.ConciliacionItemsExternos SET Conciliado = 0 WHERE Id = @Id AND IdSesion = @Sesion",
                new { Id = par.IdItemExterno, Sesion = par.IdSesion }, tx);
            tx.Commit();
        }

        private static HashSet<int> LeerArchivos(ConciliacionSesion sesion)
        {
            try
            {
                var archivos = string.IsNullOrWhiteSpace(sesion.ArchivosJson)
                    ? new List<int>() : JsonSerializer.Deserialize<List<int>>(sesion.ArchivosJson) ?? throw new JsonException();
                archivos.Add(sesion.IdArchivoImportado);
                return archivos.ToHashSet();
            }
            catch (JsonException)
            { throw new InvalidOperationException("Los archivos de la sesión no se pueden interpretar."); }
        }
    }
}
