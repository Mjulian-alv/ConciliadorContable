// Fecha: 03/12/2026 - TAREA: 00252 - Linea: 1 - Número de versión del sistema: formato de la versión del programa y registro/aviso de la versión de la base (dbo.VersionSistema).
// Las pruebas con base usan una base desechable en LocalDB (o la de ASIENTOS_TEST_SQL) y se saltan, avisando, si no hay SQL: no tocan la base productiva.
using Conciliador.Comun;
using Dapper;
using Microsoft.Data.SqlClient;

static class VersionTests
{
    public static void Run(Action<string, Action> test)
    {
        test("Versión del programa: es MAYOR.MENOR.PARCHE, sin el «+commit» del SDK", () =>
        {
            Afirmar.Verdad(System.Text.RegularExpressions.Regex.IsMatch(VersionSistema.Codigo, @"^\d+\.\d+\.\d+$"), "formato: " + VersionSistema.Codigo);
        });

        var maestra = Environment.GetEnvironmentVariable("ASIENTOS_TEST_SQL") ?? @"Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=20";
        var nombre = "VersionTest_" + Guid.NewGuid().ToString("N");
        var conectada = false; var motivo = "";
        var original = SqlDb.ConnectionString;
        try
        {
            using var admin = new SqlConnection(maestra); admin.Open();
            admin.Execute("DECLARE @s nvarchar(max)='CREATE DATABASE '+QUOTENAME(@N); EXEC(@s)", new { N = nombre });
            conectada = true;
        }
        catch (Exception ex) { motivo = ex.GetType().Name + ". Definí ASIENTOS_TEST_SQL"; }

        var pruebas = new List<(string, Action)>();
        void Con(string n, Action a) => pruebas.Add((n, a));

        Con("Versión de la base: una base nueva crea dbo.VersionSistema, registra la versión del programa y queda al día", () =>
        {
            VersionSistema.Registrar("Prueba");
            Afirmar.Verdad(VersionSistema.Aviso is null, VersionSistema.Aviso ?? ""); Afirmar.Igual(VersionSistema.Codigo, VersionSistema.Base!, "base");
            using var cn = SqlDb.GetConnection();
            Afirmar.Igual(1, cn.ExecuteScalar<int>("SELECT COUNT(*) FROM dbo.VersionSistema WHERE Version = @V AND Aplicacion = 'Prueba'", new { V = VersionSistema.Codigo }), "fila registrada");
        });
        Con("Versión de la base: registrar de nuevo (otro arranque, otra aplicación) no duplica la fila", () =>
        {
            VersionSistema.Registrar("Otra"); VersionSistema.Registrar("Prueba");
            using var cn = SqlDb.GetConnection();
            Afirmar.Igual(1, cn.ExecuteScalar<int>("SELECT COUNT(*) FROM dbo.VersionSistema"), "filas");
        });
        Con("Versión de la base: si la base ya está en una versión más nueva, NO se baja y se avisa que este programa quedó viejo", () =>
        {
            using (var cn = SqlDb.GetConnection())
                cn.Execute("INSERT dbo.VersionSistema (Version, Mayor, Menor, Parche, Aplicacion) VALUES ('99.10.0', 99, 10, 0, 'Futuro')");
            VersionSistema.Registrar("Prueba");
            Afirmar.Verdad(VersionSistema.Aviso is not null && VersionSistema.Aviso.Contains("99.10.0"), VersionSistema.Aviso ?? "sin aviso"); Afirmar.Igual("99.10.0", VersionSistema.Base!, "base");
            using var cn2 = SqlDb.GetConnection();
            Afirmar.Igual(2, cn2.ExecuteScalar<int>("SELECT COUNT(*) FROM dbo.VersionSistema"), "no se registró una versión menor encima");
        });
        Con("Versión de la base: «1.10.0» es más nueva que «1.9.0» (se compara por números, no por texto)", () =>
        {
            using (var cn = SqlDb.GetConnection())
            {
                cn.Execute("DELETE dbo.VersionSistema");
                cn.Execute("INSERT dbo.VersionSistema (Version, Mayor, Menor, Parche, Aplicacion) VALUES ('1.9.0', 1, 9, 0, 'x'), ('1.10.0', 1, 10, 0, 'x')");
            }
            VersionSistema.Registrar("Prueba"); // el programa es 1.0.0: la base más nueva es la 1.10.0 y no la 1.9.0 (que por texto sería la mayor)
            Afirmar.Igual("1.10.0", VersionSistema.Base!, "base");
        });
        Con("Versión de la base: si no se puede conectar no lanza, deja el aviso con el script a correr y la base sin versión", () =>
        {
            var cadena = SqlDb.ConnectionString;
            try
            {
                SqlDb.ConnectionString = "Server=127.0.0.1,1;Database=x;User Id=x;Password=x;Connect Timeout=2;TrustServerCertificate=True;";
                VersionSistema.Registrar("Prueba");
                Afirmar.Verdad(VersionSistema.Aviso is not null && VersionSistema.Aviso.Contains("Actualizacion_" + VersionSistema.Codigo + ".sql"), VersionSistema.Aviso ?? "sin aviso"); Afirmar.Verdad(VersionSistema.Base is null, "base sin versión");
            }
            finally { SqlDb.ConnectionString = cadena; }
        });

        if (!conectada) { foreach (var (n, _) in pruebas) test(n, () => throw new Saltada("sin SQL de prueba (" + motivo + ")")); return; }
        try
        {
            var b = new SqlConnectionStringBuilder(maestra) { InitialCatalog = nombre };
            SqlDb.ConnectionString = b.ConnectionString;
            foreach (var (n, a) in pruebas) test(n, a);
        }
        finally
        {
            SqlDb.ConnectionString = original;
            try
            {
                SqlConnection.ClearAllPools();
                using var admin = new SqlConnection(maestra); admin.Open();
                admin.Execute("DECLARE @s nvarchar(max)='ALTER DATABASE '+QUOTENAME(@N)+' SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE '+QUOTENAME(@N); EXEC(@s)", new { N = nombre });
            }
            catch { /* la base desechable queda; no es un error de la prueba */ }
        }
    }
}
