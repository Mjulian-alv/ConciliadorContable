// Fecha: 28/10/2026 - TAREA: 00140 - Linea: 2 - Identidad que manda AppHub: token JWT HS256 de vida corta en el encabezado X-AppHub-Identidad (contrato en AppHub/Docs/Contrato-Apps.md). Sin AppHub:ClaveCompartida la web funciona sola, como antes.
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace Conciliador.Web.Security;
/// <summary>Configuración de la sección «AppHub». Con la clave vacía la identidad de AppHub está apagada (modo autónomo).</summary>
public sealed record IdentidadAppHubOptions(string Aplicacion,string Clave,string[] AdministradoresIniciales,int ToleranciaSegundos)
{
    public bool Habilitada=>Clave.Length>0;
    public bool EsAdministradorInicial(string correo)=>AdministradoresIniciales.Any(c=>string.Equals(c.Trim(),correo.Trim(),StringComparison.OrdinalIgnoreCase));
    public static IdentidadAppHubOptions Desde(IConfiguration c)
    {
        var clave=(c["AppHub:ClaveCompartida"]??"").Trim();
        // El contrato pide al menos 32 caracteres: una clave corta se adivina; se prefiere no arrancar a funcionar mal.
        if(clave.Length>0&&clave.Length<32)throw new InvalidOperationException("AppHub:ClaveCompartida necesita al menos 32 caracteres (o dejala vacía para el modo autónomo).");
        var app=(c["AppHub:Aplicacion"]??"").Trim();
        if(clave.Length>0&&app.Length==0)throw new InvalidOperationException("Configurá AppHub:Aplicacion (la clave de esta app en AppHub).");
        return new(app,clave,c.GetSection("AppHub:AdministradoresIniciales").Get<string[]>()??Array.Empty<string>(),Math.Clamp(c.GetValue("AppHub:ToleranciaSegundos",30),0,300));
    }
}
// Fecha: 07/12/2026 - TAREA: 00263 - Linea: 10 - Administrador sale del claim «role» del token, como en RecursosHumanos. null = el token no lo trae (AppHub todavía no tiene IdentidadIncluirRol para esta app): en ese caso no se sincroniza nada y vale el rol que ya esté en la base.
public sealed record IdentidadToken(string Correo,string Nombre,string? Oid,bool? Administrador=null);
public static class TokenAppHub
{
    public const string Encabezado="X-AppHub-Identidad";
    static byte[]? Base64Url(string s){try{var t=s.Replace('-','+').Replace('_','/');return Convert.FromBase64String(t.PadRight(t.Length+(4-t.Length%4)%4,'='));}catch(FormatException){return null;}}
    /// <summary>Valida firma, algoritmo, emisor, destinatario, vencimiento y correo. Devuelve null y el motivo (sin datos del token) si algo falla.</summary>
    public static IdentidadToken? Validar(string token,IdentidadAppHubOptions o,DateTimeOffset ahora,out string motivo)
    {
        motivo="";var partes=token.Split('.');
        if(partes.Length!=3||partes.Any(p=>p.Length==0||p.Length>4096)){motivo="formato";return null;}
        var cab=Base64Url(partes[0]);var carga=Base64Url(partes[1]);var firma=Base64Url(partes[2]);
        if(cab==null||carga==null||firma==null){motivo="base64";return null;}
        try
        {
            using var h=JsonDocument.Parse(cab);
            if(h.RootElement.ValueKind!=JsonValueKind.Object||!h.RootElement.TryGetProperty("alg",out var alg)||alg.GetString()!="HS256"){motivo="algoritmo";return null;}
            var esperada=HMACSHA256.HashData(Encoding.UTF8.GetBytes(o.Clave),Encoding.ASCII.GetBytes(partes[0]+"."+partes[1]));
            if(!CryptographicOperations.FixedTimeEquals(esperada,firma)){motivo="firma";return null;}
            using var d=JsonDocument.Parse(carga);var r=d.RootElement;
            if(r.ValueKind!=JsonValueKind.Object){motivo="carga";return null;}
            string? S(string n)=>r.TryGetProperty(n,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():null;
            long? N(string n)=>r.TryGetProperty(n,out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetInt64(out var x)?x:null;
            if(S("iss")!="AppHub"){motivo="emisor";return null;}
            if(!string.Equals(S("aud"),o.Aplicacion,StringComparison.Ordinal)){motivo="destinatario";return null;}
            var exp=N("exp");var iat=N("iat");var t=ahora.ToUnixTimeSeconds();
            if(exp==null||exp<t-o.ToleranciaSegundos){motivo="vencido";return null;}
            if(iat==null||iat>t+o.ToleranciaSegundos){motivo="emitido en el futuro";return null;}
            var correo=(S("email")??"").Trim();
            if(correo.Length==0||correo.Length>200||!MailAddress.TryCreate(correo,out var m)||m.Address!=correo||!correo.Contains('@')){motivo="correo";return null;}
            var nombre=(S("name")??"").Trim();
            // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 10 - Un «role» que no sea admin ni user se trata como ausente, no se rechaza el token: dejar a todos afuera por un valor inesperado es peor que no sincronizar el rol.
            bool? administrador=S("role") switch{"admin"=>true,"user"=>false,_=>null};
            return new(correo,nombre.Length==0?correo:(nombre.Length>200?nombre[..200]:nombre),string.IsNullOrWhiteSpace(S("sub"))?null:S("sub"),administrador);
        }
        catch(JsonException){motivo="json";return null;}
    }
}
