// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 7 - Acceso a asientos.Generaciones y asientos.GeneracionAlertas. SQL siempre parametrizado; la generación y sus alertas se
// escriben en UNA transacción: o queda todo registrado o no queda nada (un historial con una generación sin sus alertas mentiría sobre lo que se mandó).
using Dapper;

namespace AsientosEstudio.Core.Data;

public static class HistorialStorage
{
    private const int MaxMensaje = 1000, MaxDetalle = 500, MaxCuenta = 300, MaxAsiento = 100, MaxHoja = 100, MaxUsuario = 100;

    public static int Registrar(NuevaGeneracion g)
    {
        using var cn = AsientosDb.Open();
        using var tx = cn.BeginTransaction();
        var id = Insertar(cn, tx, g);
        tx.Commit();
        return id;
    }

    /// <summary>
    /// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 6,7 - Publica el TXT Y lo audita en una sola operación (revisión 1 de Codex, hallazgos 1 y 2). Bajo un candado de SQL por Excel+parámetros
    /// (así dos usuarios no pasan A16 a la vez), dentro de una transacción: 1) revisa si ya hay una generación igual y, si la hay y no es la que el usuario confirmó, corta con
    /// <see cref="GeneracionDuplicadaException"/>; 2) inserta la generación y sus alertas; 3) llama a <paramref name="publicar"/> (escribe el archivo y devuelve su ruta); 4) anota la ruta y
    /// confirma. Si publicar falla no queda historial; si el commit falla después de publicar se llama a <paramref name="compensar"/> para sacar el archivo recién escrito. Nunca queda un
    /// TXT publicado sin su registro, ni un registro de un TXT que no se escribió.
    /// </summary>
    public static int RegistrarPublicando(NuevaGeneracion g, int? previaConfirmadaId, Func<string> publicar, Action<string>? compensar = null)
    {
        using var cn = AsientosDb.Open();
        using var tx = cn.BeginTransaction();
        var clave = "asientos:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(g.HashExcel + "|" + g.Parametros.ToJson())));
        var p = new DynamicParameters();
        p.Add("Resource", clave);
        p.Add("LockMode", "Exclusive");
        p.Add("LockOwner", "Transaction");
        p.Add("LockTimeout", 30000);
        p.Add("Ret", dbType: System.Data.DbType.Int32, direction: System.Data.ParameterDirection.ReturnValue);
        cn.Execute("sp_getapplock", p, tx, commandType: System.Data.CommandType.StoredProcedure);
        if (p.Get<int>("Ret") < 0)
            throw new InvalidOperationException("Otra generación del mismo Excel está en curso y no terminó a tiempo. Probá de nuevo en un momento.");

        var previa = BuscarPrevia(cn, tx, g.HashExcel, g.Parametros);
        if (previa != null && previa.Id != previaConfirmadaId) throw new GeneracionDuplicadaException(previa);

        var id = Insertar(cn, tx, g with { ArchivoTxt = "(pendiente)" });
        var ruta = publicar();
        try
        {
            cn.Execute("UPDATE asientos.Generaciones SET ArchivoTxt = @Ruta WHERE Id = @Id", new { Ruta = Cortar(ruta, 400), Id = id }, tx);
            tx.Commit();
        }
        catch (Exception ex)
        {
            // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 6,7 - Un error en el COMMIT no prueba que no se confirmó (la respuesta puede perderse después de confirmar): antes de sacar el archivo se mira,
            // desde OTRA conexión, si la generación quedó registrada (revisión 2 de Codex, hallazgo 1). Si quedó, es un éxito; si no, se compensa; si no se puede saber, el archivo se CONSERVA y se avisa.
            try { tx.Rollback(); } catch (Exception) { /* ya confirmada o conexión caída */ }
            bool? registrada = null;
            try
            {
                using var otra = AsientosDb.Open();
                registrada = otra.ExecuteScalar<int>("SELECT COUNT(*) FROM asientos.Generaciones WHERE Id = @Id AND ArchivoTxt = @Ruta", new { Id = id, Ruta = Cortar(ruta, 400) }) > 0;
            }
            catch (Exception) { /* sin saber */ }
            if (registrada == true) return id;
            if (registrada == false) { try { compensar?.Invoke(ruta); } catch (Exception) { /* no se pudo sacar el archivo: se informa el error original */ } throw; }
            throw new PublicacionIncierta(ruta, ex);
        }
        return id;
    }

    private static int Insertar(System.Data.IDbConnection cn, System.Data.IDbTransaction tx, NuevaGeneracion g)
    {
        var meses = g.Parametros.Meses.Distinct().OrderBy(m => m).ToList();
        if (meses.Count == 0) throw new ArgumentException("La generación necesita al menos un mes.", nameof(g));
        var fecha = g.FechaHora ?? DateTime.Now;

        var id = cn.QuerySingle<int>(@"
            INSERT asientos.Generaciones(FechaHora, Usuario, TipoPlanilla, ArchivoOrigen, HashExcel, MesDesde, MesHasta, Parametros, Asientos, Lineas, TotalDebe, TotalHaber, ArchivoTxt, HashTxt)
            OUTPUT INSERTED.Id
            VALUES(@FechaHora, @Usuario, @Tipo, @ArchivoOrigen, @HashExcel, @MesDesde, @MesHasta, @Parametros, @Asientos, @Lineas, @TotalDebe, @TotalHaber, @ArchivoTxt, @HashTxt)",
            new
            {
                FechaHora = fecha, Usuario = Cortar(g.Usuario, MaxUsuario), Tipo = g.Parametros.Tipo.ToString(), ArchivoOrigen = Cortar(g.ArchivoOrigen, 260),
                g.HashExcel, MesDesde = meses[0].TextoIso, MesHasta = meses[^1].TextoIso, Parametros = g.Parametros.ToJson(),
                g.Asientos, g.Lineas, g.TotalDebe, g.TotalHaber, g.ArchivoTxt, g.HashTxt,
            }, tx);

        if (g.Alertas.Count > 0)
            cn.Execute(@"
                INSERT asientos.GeneracionAlertas(IdGeneracion, Codigo, Severidad, Hoja, Mes, Asiento, Fila, Cuenta, Mensaje, Resolucion, Detalle, ResueltaPor, ResueltaEn)
                VALUES(@IdGeneracion, @Codigo, @Severidad, @Hoja, @Mes, @Asiento, @Fila, @Cuenta, @Mensaje, @Resolucion, @Detalle, @ResueltaPor, @ResueltaEn)",
                g.Alertas.Select(a => new
                {
                    IdGeneracion = id, a.Codigo, Severidad = a.Severidad.ToString(), Hoja = Cortar(a.Hoja, MaxHoja), Mes = a.Mes?.TextoIso,
                    Asiento = Cortar(a.AsientoTexto, MaxAsiento), a.Fila, Cuenta = Cortar(a.Cuenta, MaxCuenta),
                    Mensaje = Cortar($"{a.Titulo}: {a.Causa}", MaxMensaje)!, Resolucion = a.Resolucion.ToString(), Detalle = Cortar(a.Detalle, MaxDetalle),
                    ResueltaPor = Cortar(a.ResueltaPor, MaxUsuario),
                    // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 7 - La hora de la decisión, no la de la generación (revisión 1 de Codex, hallazgo 7). Si la alerta no trae hora (resuelta por la
                    // herramienta sin decisión del usuario) y tiene responsable, se usa la de la generación.
                    ResueltaEn = a.ResueltaEn ?? (a.ResueltaPor is null ? (DateTime?)null : fecha),
                }).ToList(), tx);

        return id;
    }

    public static Generacion? Obtener(int id)
    {
        using var cn = AsientosDb.Open();
        return cn.QueryFirstOrDefault<Generacion>(Seleccion + " WHERE g.Id = @Id", new { Id = id });
    }

    public static Generacion? Ultima()
    {
        using var cn = AsientosDb.Open();
        return cn.QueryFirstOrDefault<Generacion>("SELECT TOP 1" + Seleccion.Substring("SELECT".Length) + " ORDER BY g.FechaHora DESC, g.Id DESC");
    }

    public static List<Generacion> Listar(FiltroHistorial? filtro = null)
    {
        filtro ??= new FiltroHistorial();
        var donde = new List<string>();
        var p = new DynamicParameters();
        if (filtro.Tipo is { } t) { donde.Add("g.TipoPlanilla = @Tipo"); p.Add("Tipo", t.ToString()); }
        if (filtro.SoloConAlertasAceptadas) donde.Add("EXISTS (SELECT 1 FROM asientos.GeneracionAlertas a WHERE a.IdGeneracion = g.Id AND a.Resolucion = 'Aceptada')");
        if (filtro.SoloConLineasSinCuenta) donde.Add("EXISTS (SELECT 1 FROM asientos.GeneracionAlertas a WHERE a.IdGeneracion = g.Id AND a.Codigo = 'A1')");
        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            donde.Add(@"(g.ArchivoOrigen LIKE @Texto ESCAPE '\' OR g.Usuario LIKE @Texto ESCAPE '\')");
            p.Add("Texto", "%" + EscaparLike(filtro.Texto.Trim()) + "%");
        }
        p.Add("Maximo", Math.Clamp(filtro.Maximo, 1, 1000));

        var sql = "SELECT TOP (@Maximo)" + Seleccion.Substring("SELECT".Length) + (donde.Count > 0 ? " WHERE " + string.Join(" AND ", donde) : "") + " ORDER BY g.FechaHora DESC, g.Id DESC";
        using var cn = AsientosDb.Open();
        return cn.Query<Generacion>(sql, p).ToList();
    }

    public static List<AlertaRegistrada> Alertas(int idGeneracion)
    {
        using var cn = AsientosDb.Open();
        return cn.Query<AlertaRegistrada>(@"
            SELECT Id, IdGeneracion, Codigo, Severidad, Hoja, Mes, Asiento, Fila, Cuenta, Mensaje, Resolucion, Detalle, ResueltaPor, ResueltaEn
            FROM asientos.GeneracionAlertas WHERE IdGeneracion = @Id ORDER BY Id", new { Id = idGeneracion }).ToList();
    }

    /// <summary>
    /// A16: la generación más reciente con el mismo Excel (hash) y los mismos parámetros, o null. Se busca por el índice del hash y se compara el JSON canónico.
    /// </summary>
    public static Generacion? BuscarPrevia(string hashExcel, ParametrosGeneracion parametros)
    {
        using var cn = AsientosDb.Open();
        return BuscarPrevia(cn, null, hashExcel, parametros);
    }

    // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 6 - La misma búsqueda, pero dentro de la transacción de RegistrarPublicando (revisión 1 de Codex, hallazgo 1).
    private static Generacion? BuscarPrevia(System.Data.IDbConnection cn, System.Data.IDbTransaction? tx, string hashExcel, ParametrosGeneracion parametros) =>
        cn.QueryFirstOrDefault<Generacion>("SELECT TOP 1" + Seleccion.Substring("SELECT".Length) + " WHERE g.HashExcel = @Hash AND g.Parametros = @Parametros ORDER BY g.FechaHora DESC, g.Id DESC",
            new { Hash = hashExcel, Parametros = parametros.ToJson() }, tx);

    // ------------------------------------------------------------------ internos
    private const string Seleccion = @"SELECT
            g.Id, g.FechaHora, g.Usuario, g.TipoPlanilla AS Tipo, g.ArchivoOrigen, g.HashExcel, g.MesDesde, g.MesHasta, g.Parametros, g.Asientos, g.Lineas, g.TotalDebe, g.TotalHaber, g.ArchivoTxt, g.HashTxt,
            (SELECT COUNT(*) FROM asientos.GeneracionAlertas a WHERE a.IdGeneracion = g.Id AND a.Resolucion = 'Aceptada') AS AlertasAceptadas,
            (SELECT COUNT(*) FROM asientos.GeneracionAlertas a WHERE a.IdGeneracion = g.Id AND a.Codigo = 'A1') AS LineasSinCuenta,
            (SELECT COUNT(*) FROM asientos.GeneracionAlertas a WHERE a.IdGeneracion = g.Id AND a.Codigo IN ('A5', 'A6') AND a.Severidad = 'Advertencia') AS DescuadresDeCentavo,
            (SELECT COUNT(*) FROM asientos.GeneracionAlertas a WHERE a.IdGeneracion = g.Id AND a.Severidad = 'Advertencia') AS Advertencias
        FROM asientos.Generaciones g";

    private static string? Cortar(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..(max - 1)] + "…";

    private static string EscaparLike(string s) => s.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_").Replace("[", @"\[");
}
