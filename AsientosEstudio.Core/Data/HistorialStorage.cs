// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 7 - Acceso a asientos.Generaciones y asientos.GeneracionAlertas. SQL siempre parametrizado; la generación y sus alertas se
// escriben en UNA transacción: o queda todo registrado o no queda nada (un historial con una generación sin sus alertas mentiría sobre lo que se mandó).
using Dapper;

namespace AsientosEstudio.Core.Data;

public static class HistorialStorage
{
    private const int MaxMensaje = 1000, MaxDetalle = 500, MaxCuenta = 300, MaxAsiento = 100, MaxHoja = 100, MaxUsuario = 100;

    public static int Registrar(NuevaGeneracion g)
    {
        var meses = g.Parametros.Meses.Distinct().OrderBy(m => m).ToList();
        if (meses.Count == 0) throw new ArgumentException("La generación necesita al menos un mes.", nameof(g));
        var fecha = g.FechaHora ?? DateTime.Now;

        using var cn = AsientosDb.Open();
        using var tx = cn.BeginTransaction();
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
                    // Quien acepta lo hace en el momento de generar: la fecha de la decisión es la de la generación.
                    ResueltaEn = a.ResueltaPor is null ? (DateTime?)null : fecha,
                }).ToList(), tx);

        tx.Commit();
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
        return cn.QueryFirstOrDefault<Generacion>("SELECT TOP 1" + Seleccion.Substring("SELECT".Length) + " WHERE g.HashExcel = @Hash AND g.Parametros = @Parametros ORDER BY g.FechaHora DESC, g.Id DESC",
            new { Hash = hashExcel, Parametros = parametros.ToJson() });
    }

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
