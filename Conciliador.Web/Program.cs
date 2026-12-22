// Fecha: 05/10/2026 - TAREA: 00064 - Linea: 1 - La web exige conexión explícita y no usa los valores productivos por defecto.
using Conciliador.Web.Components;
using Conciliador.Web.Data;
using Conciliador.Web.Security;
using Conciliador.Web.Services;
using ArcaCliente.Web.Data;
using Microsoft.AspNetCore.Authentication.Cookies;
using System.Threading.RateLimiting;
using System.Globalization;
using Syncfusion.Blazor; // Fecha: 10/12/2026 - TAREA: 00268 - Linea: 10 - AddSyncfusionBlazor
var builder=WebApplication.CreateBuilder(args);
CultureInfo.DefaultThreadCurrentCulture=CultureInfo.GetCultureInfo("es-AR");CultureInfo.DefaultThreadCurrentUICulture=CultureInfo.GetCultureInfo("es-AR");
bool demo=builder.Configuration.GetValue<bool>("Web:Demo");
if(demo&&!builder.Environment.IsDevelopment())throw new InvalidOperationException("La demostración requiere Development y acceso local.");
builder.Services.AddSingleton(new WebMode(demo));builder.Services.AddSingleton<SessionRegistry>();
// Fecha: 06/10/2026 - TAREA: 00067 - Linea: 1 - Permite resolver la carpeta compartida cuando un perfil aún no tiene ubicación ARCA.
builder.Services.AddSingleton(new ArcaFolderOptions(builder.Configuration["Web:ArcaDirectory"]??""));
builder.Services.AddSingleton(new UserStorage(builder.Configuration["Web:UsersDatabasePath"]??""));
// Fecha: 07/12/2026 - TAREA: 00263 - Linea: 1 - Administración de usuarios y permisos desde la web: misma base de usuarios que el login y que el escritorio.
builder.Services.AddSingleton(new AdministracionUsuarios(builder.Configuration["Web:UsersDatabasePath"]??""));
// Fecha: 28/10/2026 - TAREA: 00140 - Linea: 2 - Identidad de AppHub: con AppHub:ClaveCompartida vacía queda apagada y la web funciona sola, como antes.
builder.Services.AddSingleton(IdentidadAppHubOptions.Desde(builder.Configuration));
// Fecha: 06/10/2026 - TAREA: 00072 - Linea: 1,2 - PyR comparte identidad y conexión, con persistencia independiente de los perfiles fiscales.
if(demo){builder.Services.AddSingleton<IWebConfigurationStore,DemoConfigurationStorage>();builder.Services.AddSingleton<IPyRProfileStore,DemoPyRProfileStorage>();}
else {
    string connection=builder.Configuration.GetConnectionString("Arca")??throw new InvalidOperationException("Configurá ConnectionStrings:Arca o activá Web:Demo en Development.");
    if(string.IsNullOrWhiteSpace(builder.Configuration["Web:UsersDatabasePath"]))throw new InvalidOperationException("Configurá Web:UsersDatabasePath.");
    // Fecha: 14/10/2026 - TAREA: 00097 - Linea: 1 - El Agrupador usa SqlDb: se fija una vez al arrancar, con la misma conexión explícita de ARCA.
    Conciliador.Comun.SqlDb.ConnectionString=connection;
    builder.Services.AddSingleton<IWebConfigurationStore>(new SqlConfigurationStorage(connection));
    builder.Services.AddSingleton<IPyRProfileStore>(new SqlPyRProfileStorage(connection));
}
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o=>{
// Fecha: 24/10/2026 - TAREA: 00125 - Linea: 11 - Web:CookieSegura=false permite probar por http (con https la cookie sigue siendo «Secure»); por defecto queda true.
    o.LoginPath="/account/login";o.AccessDeniedPath="/account/login";o.Cookie.Name="Conciliador.Web.Auth";o.Cookie.HttpOnly=true;o.Cookie.SameSite=SameSiteMode.Strict;o.Cookie.SecurePolicy=demo||!builder.Configuration.GetValue("Web:CookieSegura",true)?CookieSecurePolicy.SameAsRequest:CookieSecurePolicy.Always;o.ExpireTimeSpan=TimeSpan.FromHours(8);o.SlidingExpiration=false;
    o.Events.OnValidatePrincipal=async context=>{if(!context.HttpContext.RequestServices.GetRequiredService<SessionRegistry>().IsActive(context.Principal!) || !demo && await context.HttpContext.RequestServices.GetRequiredService<UserStorage>().Find(context.Principal?.Identity?.Name??"")==null)context.RejectPrincipal();};
});
// Fecha: 14/10/2026 - TAREA: 00097 - Linea: 1 - Las políticas de ARCA y del Agrupador salen de un único catálogo de permisos.
builder.Services.AddAuthorization(Permisos.Registrar);
builder.Services.AddCascadingAuthenticationState();builder.Services.AddScoped<AccessGuard>();builder.Services.AddScoped<Workspace>();
builder.Services.AddScoped<PyRWorkspace>();
// Fecha: 14/10/2026 - TAREA: 00097 - Linea: 2 - Estado del Procesador por circuito.
builder.Services.AddScoped<AgrupadorWorkspace>();
// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 4,5,6 - Estado de «Generar asientos» por circuito: el archivo cargado y lo decidido sobrevive a ir a otra pantalla y volver.
builder.Services.AddScoped<AsientosCircuito>();
// Fecha: 10/12/2026 - TAREA: 00268 - Linea: 10 - Syncfusion Blazor (grillas de la conciliación externa). La clave de licencia sale de la configuración (SyncfusionLicenseKey):
// va vacía en el appsettings.json versionado (el repo es público) y se carga en el del servidor o en la variable de entorno SyncfusionLicenseKey. Sin clave la web arranca igual, con el cartel de prueba de Syncfusion.
var syncfusionKey=builder.Configuration["SyncfusionLicenseKey"];
if(!string.IsNullOrWhiteSpace(syncfusionKey))Syncfusion.Licensing.SyncfusionLicenseProvider.RegisterLicense(syncfusionKey);
builder.Services.AddSyncfusionBlazor();
// Fecha: 22/12/2026 - TAREA: 00323 - Linea: 2 - Traducción del filtro Excel con respaldo de Syncfusion para las demás cadenas.
builder.Services.AddSingleton<ISyncfusionStringLocalizer, FiltrosSyncfusionLocalizer>();
builder.Services.AddRazorComponents().AddInteractiveServerComponents(o=>{o.DisconnectedCircuitRetentionPeriod=TimeSpan.FromMinutes(2);});
builder.Services.AddRazorPages();
builder.Services.AddRateLimiter(o=>{o.RejectionStatusCode=429;o.AddPolicy("login",context=>RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString()??"unknown",_=>new FixedWindowRateLimiterOptions{PermitLimit=10,Window=TimeSpan.FromMinutes(1),QueueLimit=0}));});
var app=builder.Build();
// Fecha: 24/10/2026 - TAREA: 00125 - Linea: 4 - PathBase opcional para servir la app bajo una subruta (/conciliador) detrás del Concentrador; vacío = raíz como hasta ahora.
// UseRouting va explícito después de UsePathBase: con WebApplication el implícito iría antes y emparejaría la ruta con el prefijo todavía puesto.
var pathBase=builder.Configuration["PathBase"]?.Trim('/');if(!string.IsNullOrEmpty(pathBase)){app.UsePathBase("/"+pathBase);app.UseRouting();}
// Fecha: 24/10/2026 - TAREA: 00125 - Linea: 11 - Web:ForzarHttps=false apaga HSTS y la redirección a https: detrás de AppHub la app recibe http por localhost y, sin esto, redirigiría en bucle. Por defecto queda true.
if(!demo){app.UseExceptionHandler("/Error");if(builder.Configuration.GetValue("Web:ForzarHttps",true)){app.UseHsts();app.UseHttpsRedirection();}await ((SqlConfigurationStorage)app.Services.GetRequiredService<IWebConfigurationStore>()).Initialize();await ((SqlPyRProfileStorage)app.Services.GetRequiredService<IPyRProfileStore>()).Initialize();
    // Fecha: 14/10/2026 - TAREA: 00097 - Linea: 1 - Si la base no está migrada a fechas tipadas, el arranque se detiene con el mensaje que pide migrar.
    AgrupadorConceptos.Data.DatabaseHelper.InitializeDatabase();
    // Fecha: 03/12/2026 - TAREA: 00252 - Linea: 1 - Con el esquema ya inicializado se registra la versión del programa en la base (dbo.VersionSistema); si la base está más nueva o no se puede escribir, queda el aviso en el ingreso y en api/version.
    Conciliador.Comun.VersionSistema.Registrar("Web");}
if(demo)app.Use(async(ctx,next)=>{if(ctx.Connection.RemoteIpAddress==null||!System.Net.IPAddress.IsLoopback(ctx.Connection.RemoteIpAddress)){ctx.Response.StatusCode=403;return;}await next();});
app.Use(async(ctx,next)=>{ctx.Response.Headers["X-Content-Type-Options"]="nosniff";ctx.Response.Headers["X-Frame-Options"]="DENY";await next();});
// Fecha: 28/10/2026 - TAREA: 00140 - Linea: 2,3 - Antes de la autenticación: si el pedido trae una identidad válida de AppHub abre la sesión de la web.
if(!demo)app.UseMiddleware<IdentidadAppHub>();
app.UseAuthentication();app.UseAuthorization();app.UseRateLimiter();app.UseAntiforgery();
app.MapStaticAssets();app.MapRazorPages().RequireRateLimiting("login");app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
// Fecha: 03/12/2026 - TAREA: 00252 - Linea: 1 - api/version: qué versión está desplegada (programa y base). Anónimo y sin datos sensibles, para saber hasta dónde está desplegado un cliente sin entrar al sistema.
app.MapGet("/api/version",()=>Results.Json(new{sistema="Conciliador Contable",version=Conciliador.Comun.VersionSistema.Codigo,@base=Conciliador.Comun.VersionSistema.Base,alDia=Conciliador.Comun.VersionSistema.Aviso==null,aviso=Conciliador.Comun.VersionSistema.Aviso})).AllowAnonymous();
app.Run();
