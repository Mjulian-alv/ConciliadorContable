// Fecha: 22/12/2026 - TAREA: 00323 - Linea: 3 - El Procesador web valida contra el catálogo vigente sin cambiar cómo guardan los demás consumidores.
using System;
using System.Collections.Generic;
using System.Linq;
using AgrupadorConceptos.Data;
using AgrupadorConceptos.Models;

namespace AgrupadorConceptos.Services;

public static class CuentaFinalService
{
    public static string Validar(string valor) => Validar(valor, CuentaContableStorage.ObtenerTodas);

    public static string Validar(string valor, Func<IEnumerable<CuentaContable>> leerCatalogo)
    {
        var codigo = valor?.Trim() ?? "";
        if (codigo.Length == 0)
            return "";

        var cuentas = leerCatalogo().Where(c => !string.IsNullOrWhiteSpace(c.Cuenta)).ToList();
        if (cuentas.Count == 0)
            throw new InvalidOperationException("El catálogo de cuentas contables está vacío. Sólo podés dejar la cuenta final vacía.");

        var cuenta = cuentas.Find(c => string.Equals(c.Cuenta.Trim(), codigo, StringComparison.OrdinalIgnoreCase));
        return cuenta?.Cuenta ?? throw new InvalidOperationException($"La cuenta «{codigo}» no existe en el catálogo de cuentas contables.");
    }

    public static List<CuentaContable> ObtenerSugerencias() =>
        CuentaContableStorage.ObtenerTodas()
            .Where(c => !string.IsNullOrWhiteSpace(c.Cuenta))
            .DistinctBy(c => c.Cuenta.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToList();
}
