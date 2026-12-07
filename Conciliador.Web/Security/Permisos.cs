// Fecha: 14/10/2026 - TAREA: 00097 - Linea: 1 - Catálogo único de permisos de la web: alimenta las políticas, el menú lateral y el inicio.
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
namespace Conciliador.Web.Security;
public static class Permisos
{
    public static readonly string[] Arca = { "ArcaOffline", "ArcaPerfiles", "ArcaEquivalencias", "ArcaPyR" };
    public static readonly string[] Agrupador = { "AgrProcesador", "AgrHomologaciones", "AgrConciliacion", "AgrConciliacionInterna", "AgrCuentasContables", "AgrClaveMaestra" }; // Fecha: 26/10/2026 - TAREA: 00135 - Linea: 3 - AgrClaveMaestra: definir y cambiar la clave maestra del blindaje
    // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 7,8 - Asientos para el estudio: generar (cargar, revisar, generar el TXT y ver el historial) y configurar (carpeta, codificación, formato). Se otorgan por separado.
    public static readonly string[] Asientos = { "AsientosGenerar", "AsientosConfig" };
    // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 4 - El catálogo completo, en un solo lugar: lo usan las políticas, la pantalla de permisos y la validación de lo que llega del navegador.
    public static readonly string[] Todos = Arca.Concat(Agrupador).Concat(Asientos).ToArray();
    // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 1 - La pantalla de usuarios es sólo para rol Admin. No es un permiso tildable: el escritorio no lo conocería y un permiso que sólo existe en la web se vuelve inadministrable desde el otro lado.
    public const string SoloAdmin = "SoloAdmin";
    /// <summary>Nombre de cada permiso para la pantalla de administración, con el mismo texto que el escritorio (<c>Usuario.NombresModulos</c>).</summary>
    // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 4 - Los permisos se tildan por módulo: hace falta el nombre legible, no la clave.
    public static readonly IReadOnlyDictionary<string, string> Nombres = new Dictionary<string, string>
    {
        ["ArcaOffline"] = "Comprobantes offline",
        ["ArcaPerfiles"] = "Perfiles de comprobantes",
        ["ArcaEquivalencias"] = "Equivalencias",
        ["ArcaPyR"] = "Percepciones y retenciones",
        ["AgrProcesador"] = "Procesador de movimientos",
        ["AgrHomologaciones"] = "Gestión de homologaciones",
        ["AgrConciliacion"] = "Conciliación externa",
        ["AgrConciliacionInterna"] = "Conciliación interna",
        ["AgrCuentasContables"] = "Cuentas contables",
        ["AgrClaveMaestra"] = "Clave maestra del blindaje",
        ["AsientosGenerar"] = "Generar e historial",
        ["AsientosConfig"] = "Configuración",
    };
    /// <summary>Una política por permiso: Admin o el permiso propio, como en el escritorio.</summary>
    public static void Registrar(AuthorizationOptions o)
    {
        // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 4 - Recorre el catálogo único en vez de concatenar los tres arreglos acá: un módulo nuevo entra solo, y es la misma lista que valida lo que llega del navegador.
        foreach (var permiso in Todos)
            o.AddPolicy(permiso, p => p.RequireAuthenticatedUser().RequireAssertion(c => Tiene(c.User, permiso)));
        // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 1 - Administración de usuarios: exige el rol, no un permiso.
        o.AddPolicy(SoloAdmin, p => p.RequireAuthenticatedUser().RequireRole("Admin"));
    }
    // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 1 - SoloAdmin no se puede conceder tildándolo: un usuario con ese texto en PermisosJson no entra igual.
    public static bool Tiene(ClaimsPrincipal usuario, string permiso) =>
        permiso == SoloAdmin ? usuario.IsInRole("Admin") : usuario.IsInRole("Admin") || usuario.HasClaim("permission", permiso);
}
