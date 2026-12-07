// Fecha: 05/10/2026 - TAREA: 00064 - Linea: 3 - El cierre revoca circuitos abiertos; reiniciar el host exige un nuevo ingreso.
using System.Collections.Concurrent;
using System.Security.Claims;
namespace Conciliador.Web.Security;
public sealed class SessionRegistry
{
    // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 3,4,5 - Cada sesión guarda además de quién es: cambiarle los permisos a alguien tiene que cortarle las sesiones abiertas, y acá sólo se tenía el identificador de sesión.
    readonly ConcurrentDictionary<string,(string Usuario,long Expira)> active=new();
    public void Register(ClaimsPrincipal p){foreach(var item in active.Where(x=>x.Value.Expira<=DateTimeOffset.UtcNow.ToUnixTimeSeconds()))active.TryRemove(item.Key,out _);active[p.FindFirst("session")!.Value]=(p.Identity?.Name??"",long.Parse(p.FindFirst("expires")!.Value));}
    public bool IsActive(ClaimsPrincipal p)=>active.TryGetValue(p.FindFirst("session")?.Value??"",out var s)&&s.Expira>DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    public void Revoke(ClaimsPrincipal p)=>active.TryRemove(p.FindFirst("session")?.Value??"",out _);
    // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 3,4,5 - Al cambiarle rol, permisos o estado a alguien se le cortan las sesiones: el menú y el inicio se arman con los claims de la cookie, así que sin esto seguiría viendo lo de antes (aunque AccessGuard ya le cortaría cada acción). Una sesión de AppHub se rehace sola en el pedido siguiente, con los permisos nuevos.
    /// <summary>Revoca todas las sesiones de un usuario. Devuelve cuántas cortó.</summary>
    public int RevocarUsuario(string usuario)
    {
        if(string.IsNullOrWhiteSpace(usuario))return 0;
        var cortadas=0;
        foreach(var item in active.Where(x=>string.Equals(x.Value.Usuario,usuario,StringComparison.OrdinalIgnoreCase)))
            if(active.TryRemove(item.Key,out _))cortadas++;
        return cortadas;
    }
}
