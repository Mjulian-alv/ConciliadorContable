// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 8 - Acceso a asientos.Configuracion (clave y valor). Solo SQL parametrizado, sin lógica de negocio.
using Dapper;

namespace AsientosEstudio.Core.Data;

public static class ConfiguracionStorage
{
    /// <summary>La configuración guardada, con los valores de fábrica donde falte algo. En una base nueva devuelve todo por defecto.</summary>
    public static ConfiguracionAsientos Obtener()
    {
        using var cn = AsientosDb.Open();
        var pares = cn.Query<(string Clave, string Valor)>("SELECT Clave, Valor FROM asientos.Configuracion")
            .ToDictionary(p => p.Clave, p => p.Valor, StringComparer.Ordinal);
        return ConfiguracionAsientos.DesdePares(pares);
    }

    /// <summary>
    /// Guarda la configuración. Si no pasa la validación no se escribe nada y se devuelven los problemas; una lista vacía quiere decir que se guardó.
    /// Las seis claves se escriben en una sola transacción: nunca queda a medias.
    /// </summary>
    public static IReadOnlyList<ProblemaConfiguracion> Guardar(ConfiguracionAsientos configuracion)
    {
        var problemas = configuracion.Validar();
        if (problemas.Count > 0) return problemas;

        using var cn = AsientosDb.Open();
        using var tx = cn.BeginTransaction();
        foreach (var (clave, valor) in configuracion.ComoPares())
            cn.Execute(@"
                MERGE asientos.Configuracion WITH (HOLDLOCK) AS destino
                USING (SELECT @Clave AS Clave) AS origen ON destino.Clave = origen.Clave
                WHEN MATCHED THEN UPDATE SET Valor = @Valor
                WHEN NOT MATCHED THEN INSERT (Clave, Valor) VALUES (@Clave, @Valor);",
                new { Clave = clave, Valor = valor }, tx);
        tx.Commit();
        return Array.Empty<ProblemaConfiguracion>();
    }
}
