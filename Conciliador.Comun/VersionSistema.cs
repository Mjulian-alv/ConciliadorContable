// Fecha: 03/12/2026 - TAREA: 00252 - Linea: 1 - Número de versión del sistema y versión de la base común: qué versión es este programa, hasta qué versión está la base y
// si alguna de las dos va por detrás de la otra. La versión del código sale de Directory.Build.props (una sola fuente); la de la base, de dbo.VersionSistema.
using System.Reflection;
using Microsoft.Data.SqlClient;

namespace Conciliador.Comun;

public static class VersionSistema
{
    /// <summary>Versión de este programa («1.0.0»). Todos los proyectos de la solución llevan la misma, la de Directory.Build.props.</summary>
    public static string Codigo { get; } = LeerCodigo();

    /// <summary>Última versión registrada en la base, o null si todavía no se pudo leer.</summary>
    public static string Base { get; private set; }

    /// <summary>Texto para mostrar cuando programa y base no van a la par; null si están al día.</summary>
    public static string Aviso { get; private set; }

    static string LeerCodigo()
    {
        var ensamblado = typeof(VersionSistema).Assembly;
        var v = ensamblado.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? ensamblado.GetName().Version?.ToString(3) ?? "0.0.0";
        var i = v.IndexOf('+');
        return i >= 0 ? v[..i] : v;
    }

    // Fecha: 03/12/2026 - TAREA: 00252 - Linea: 1 - Mayor/Menor/Parche aparte para poder ordenar en SQL sin comparar texto («1.10.0» no es menor que «1.9.0»).
    public const string Ddl = @"
IF OBJECT_ID(N'dbo.VersionSistema', N'U') IS NULL
CREATE TABLE dbo.VersionSistema (
    Id         INT IDENTITY(1,1) CONSTRAINT PK_VersionSistema PRIMARY KEY,
    Version    VARCHAR(20)   NOT NULL,
    Mayor      INT           NOT NULL,
    Menor      INT           NOT NULL,
    Parche     INT           NOT NULL,
    FechaHora  DATETIME2(0)  NOT NULL CONSTRAINT DF_VersionSistema_Fecha DEFAULT SYSDATETIME(),
    Aplicacion NVARCHAR(60)  NOT NULL
);";

    /// <summary>
    /// Se llama cuando el programa ya inicializó el esquema de la base. Si la base no tiene todavía esta versión (o ninguna) la registra: el esquema se crea solo al
    /// arrancar, así que a esa altura la base está a la par del programa. Si la base ya está en una versión MÁS NUEVA, no la baja y avisa que este programa quedó viejo.
    /// Nunca lanza: una base que no deja escribir deja el aviso (con el script que corresponde) en lugar de impedir el arranque.
    /// </summary>
    public static void Registrar(string aplicacion)
    {
        try
        {
            using var cn = SqlDb.GetConnection();
            cn.Open();
            using (var ddl = new SqlCommand(Ddl, cn)) ddl.ExecuteNonQuery();

            string registrada;
            using (var leer = new SqlCommand("SELECT TOP 1 Version FROM dbo.VersionSistema ORDER BY Mayor DESC, Menor DESC, Parche DESC", cn))
                registrada = leer.ExecuteScalar() as string;

            var programa = System.Version.Parse(Codigo);
            var enBase = registrada is null ? null : System.Version.Parse(registrada);
            if (enBase is null || enBase < programa)
            {
                using var ins = new SqlCommand("INSERT dbo.VersionSistema (Version, Mayor, Menor, Parche, Aplicacion) VALUES (@V, @Ma, @Me, @P, @A)", cn);
                ins.Parameters.AddWithValue("@V", Codigo);
                ins.Parameters.AddWithValue("@Ma", programa.Major);
                ins.Parameters.AddWithValue("@Me", programa.Minor);
                ins.Parameters.AddWithValue("@P", Math.Max(programa.Build, 0));
                ins.Parameters.AddWithValue("@A", aplicacion);
                ins.ExecuteNonQuery();
                Base = Codigo; Aviso = null;
            }
            else if (enBase > programa)
            {
                Base = registrada;
                Aviso = $"Este programa es la versión {Codigo} pero la base ya está en la {registrada}. Instalá la versión {registrada} o una posterior antes de seguir trabajando.";
            }
            else { Base = registrada; Aviso = null; }
        }
        catch (Exception ex)
        {
            Base = null;
            Aviso = $"No se pudo comprobar ni registrar la versión de la base ({ex.Message}). Si la base está por detrás del programa, corré el script Actualizacion_{Codigo}.sql que viene con la publicación.";
        }
    }
}
