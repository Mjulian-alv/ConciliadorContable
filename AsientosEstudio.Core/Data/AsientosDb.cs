// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 7,8 - Conexión al schema asientos. Cualquier host que referencie la DLL puede abrir sus datos sin pasos especiales:
// Open() crea el schema si no existe (idempotente), como DatabaseHelper del Agrupador. La inicialización se recuerda POR cadena de conexión, no por proceso:
// si el host cambia SqlDb.ConnectionString (las pruebas apuntan a una base desechable), el schema se vuelve a asegurar en la base nueva.
using Conciliador.Comun;
using Dapper;
using Microsoft.Data.SqlClient;

namespace AsientosEstudio.Core.Data;

public static class AsientosDb
{
    private static readonly object Candado = new();
    private static string? _inicializadaPara;

    /// <summary>Conexión ya abierta a la base común, con el schema asientos garantizado.</summary>
    public static SqlConnection Open()
    {
        Inicializar();
        var cn = SqlDb.GetConnection();
        cn.Open();
        return cn;
    }

    public static void Inicializar()
    {
        var cs = SqlDb.ConnectionString;
        if (_inicializadaPara == cs) return;
        lock (Candado)
        {
            if (_inicializadaPara == cs) return;
            using var cn = SqlDb.GetConnection();
            cn.Open();
            try { cn.Execute(SqlSchema.Ddl); }
            catch (SqlException ex) when (ex.Number == 2714)
            {
                // Ventana de carrera entre IF OBJECT_ID(...) IS NULL y el CREATE TABLE: dos instalaciones abriendo el módulo por primera vez contra una base
                // recién provisionada. El objeto ya lo creó el otro proceso: no hay nada que hacer.
            }
            _inicializadaPara = cs;
        }
    }
}
