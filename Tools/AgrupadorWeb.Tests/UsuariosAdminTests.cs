// Fecha: 07/12/2026 - TAREA: 00263 - Linea: 1,3,4,5,6,7,9,10 - Administración de usuarios y permisos desde la web: reglas del último Admin,
// criterios distintos para el rol y la contraseña, auditoría, y el rol que sincroniza AppHub desde el claim «role».
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Conciliador.Web.Data;
using Conciliador.Web.Security;
using Microsoft.Data.Sqlite;
static class UsuariosAdminTests
{
    static string Hash(string clave) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(clave))).ToLowerInvariant();

    static string NuevaBase(params string[] filas)
    {
        var db = Path.Combine(Path.GetTempPath(), "agr-admin-" + Guid.NewGuid() + ".db");
        using var c = new SqliteConnection("Data Source=" + db); c.Open(); using var cmd = c.CreateCommand();
        cmd.CommandText = "CREATE TABLE Usuarios(Id INTEGER PRIMARY KEY AUTOINCREMENT,Username TEXT NOT NULL UNIQUE COLLATE NOCASE,PasswordHash TEXT NOT NULL,Nombre TEXT NOT NULL DEFAULT '',Activo INTEGER NOT NULL DEFAULT 1,Rol TEXT NOT NULL DEFAULT 'Usuario',PermisosJson TEXT NOT NULL DEFAULT '[]',Correo TEXT NULL,OidMicrosoft TEXT NULL);"
            + string.Join(";", filas);
        cmd.ExecuteNonQuery(); return db;
    }

    /// <summary>Una fila de Usuarios: usuario, hash, nombre, activo, rol, permisos, correo, oid.</summary>
    static string Fila(string usuario, string nombre, string rol = "Usuario", int activo = 1, string permisos = "[]", string? correo = null, string? oid = null, string hash = "x") =>
        $"INSERT INTO Usuarios(Username,PasswordHash,Nombre,Activo,Rol,PermisosJson,Correo,OidMicrosoft) VALUES('{usuario}','{hash}','{nombre}',{activo},'{rol}','{permisos}',{(correo == null ? "NULL" : $"'{correo}'")},{(oid == null ? "NULL" : $"'{oid}'")})";

    static T Una<T>(string db, string sql) { using var c = new SqliteConnection("Data Source=" + db); c.Open(); using var cmd = c.CreateCommand(); cmd.CommandText = sql; return (T)Convert.ChangeType(cmd.ExecuteScalar()!, typeof(T)); }
    static void Limpiar(string db) { SqliteConnection.ClearAllPools(); if (File.Exists(db)) File.Delete(db); }
    static string Motivo(Func<Task> accion)
    {
        try { accion().GetAwaiter().GetResult(); return ""; }
        catch (InvalidOperationException ex) { return ex.Message; }
    }

    public static void Run(Action<string, Action> test)
    {
        test("Usuarios: el listado incluye a los desactivados y distingue AppHub de los locales", () =>
        {
            var db = NuevaBase(Fila("admin", "Administrador", "Admin"), Fila("baja", "De baja", activo: 0),
                Fila("ana", "Ana López", correo: "ana@alvear.test", oid: "oid-1", hash: "!"),
                Fila("local", "Local con correo", correo: "local@alvear.test", hash: "abc"));
            try
            {
                var lista = new AdministracionUsuarios(db).Listar().GetAwaiter().GetResult();
                if (lista.Count != 4) throw new Exception($"Esperaba 4 usuarios y vinieron {lista.Count}: el listado tiene que incluir a los desactivados");
                var ana = lista.Single(u => u.Username == "ana");
                if (!ana.RolLoManejaAppHub || ana.AdmiteContrasena) throw new Exception("A un usuario de AppHub le maneja el rol AppHub y no tiene contraseña");
                // Regla 11: criterio distinto al del rol, a propósito. Un local con correo tiene el rol bloqueado pero conserva la contraseña.
                var local = lista.Single(u => u.Username == "local");
                if (!local.RolLoManejaAppHub) throw new Exception("Con correo, AppHub lo reconoce y le sincroniza el rol");
                if (!local.AdmiteContrasena) throw new Exception("Un usuario local con contraseña la conserva aunque AppHub lo adopte por correo");
            }
            finally { Limpiar(db); }
        });

        test("Usuarios: guardar deja una fila de auditoría por cada cosa que cambió", () =>
        {
            var db = NuevaBase(Fila("admin", "Administrador", "Admin"), Fila("ana", "Ana", permisos: "[\"ArcaPyR\"]"));
            try
            {
                var admin = new AdministracionUsuarios(db);
                var id = Una<long>(db, "SELECT Id FROM Usuarios WHERE Username='ana'");
                admin.Guardar("admin", id, "Ana López", "Admin", false, new[] { "ArcaPyR", "AgrProcesador" }).GetAwaiter().GetResult();
                if (Una<string>(db, "SELECT Rol FROM Usuarios WHERE Username='ana'") != "Admin") throw new Exception("No guardó el rol");
                if (Una<long>(db, "SELECT Activo FROM Usuarios WHERE Username='ana'") != 0) throw new Exception("No guardó el estado");
                foreach (var accion in new[] { "Nombre", "Rol", "Activo", "Permisos" })
                    if (Una<long>(db, $"SELECT COUNT(*) FROM UsuariosAuditoria WHERE Destino='ana' AND Accion='{accion}'") != 1)
                        throw new Exception($"Falta la fila de auditoría de {accion}");
                if (Una<long>(db, "SELECT COUNT(*) FROM UsuariosAuditoria WHERE Quien<>'admin'") != 0) throw new Exception("La auditoría tiene que registrar quién lo hizo");
            }
            finally { Limpiar(db); }
        });

        test("Usuarios: un permiso que no está en el catálogo no se guarda", () =>
        {
            var db = NuevaBase(Fila("admin", "Administrador", "Admin"), Fila("ana", "Ana"));
            try
            {
                var id = Una<long>(db, "SELECT Id FROM Usuarios WHERE Username='ana'");
                new AdministracionUsuarios(db).Guardar("admin", id, "Ana", "Usuario", true, new[] { "ArcaPyR", "Inventado", Permisos.SoloAdmin }).GetAwaiter().GetResult();
                var json = Una<string>(db, "SELECT PermisosJson FROM Usuarios WHERE Username='ana'");
                if (json.Contains("Inventado") || json.Contains(Permisos.SoloAdmin)) throw new Exception($"Guardó un permiso que no es del catálogo: {json}");
                if (!json.Contains("ArcaPyR")) throw new Exception("Perdió un permiso válido");
            }
            finally { Limpiar(db); }
        });

        test("Usuarios: nadie se quita a sí mismo el rol ni se desactiva (regla 7)", () =>
        {
            var db = NuevaBase(Fila("admin", "Administrador", "Admin"), Fila("otro", "Otro admin", "Admin"));
            try
            {
                var admin = new AdministracionUsuarios(db);
                var id = Una<long>(db, "SELECT Id FROM Usuarios WHERE Username='admin'");
                if (!Motivo(() => admin.Guardar("admin", id, "Administrador", "Usuario", true, Array.Empty<string>())).Contains("a vos mismo")) throw new Exception("Dejó que un administrador se quitara el rol");
                if (!Motivo(() => admin.Guardar("admin", id, "Administrador", "Admin", false, Array.Empty<string>())).Contains("desactivarte")) throw new Exception("Dejó que un administrador se desactivara");
                if (Una<string>(db, "SELECT Rol FROM Usuarios WHERE Username='admin'") != "Admin") throw new Exception("Cambió el rol igual");
            }
            finally { Limpiar(db); }
        });

        test("Usuarios: el único administrador activo no puede quedar sin rol (regla 7)", () =>
        {
            // Lo baja de rol otro administrador: la validación tiene que estar en la transacción, no sólo en la pantalla.
            var db = NuevaBase(Fila("unico", "Único admin", "Admin"), Fila("dormido", "Admin desactivado", "Admin", activo: 0));
            try
            {
                var admin = new AdministracionUsuarios(db);
                var id = Una<long>(db, "SELECT Id FROM Usuarios WHERE Username='unico'");
                if (!Motivo(() => admin.Guardar("otro", id, "Único admin", "Usuario", true, Array.Empty<string>())).Contains("único administrador activo")) throw new Exception("Dejó el sistema sin ningún administrador activo");
                if (!Motivo(() => admin.Guardar("otro", id, "Único admin", "Admin", false, Array.Empty<string>())).Contains("único administrador activo")) throw new Exception("Dejó desactivar al único administrador activo");
                // Con otro admin activo, el mismo cambio sale.
                using (var c = new SqliteConnection("Data Source=" + db)) { c.Open(); using var cmd = c.CreateCommand(); cmd.CommandText = "UPDATE Usuarios SET Activo=1 WHERE Username='dormido'"; cmd.ExecuteNonQuery(); }
                admin.Guardar("otro", id, "Único admin", "Usuario", true, Array.Empty<string>()).GetAwaiter().GetResult();
                if (Una<string>(db, "SELECT Rol FROM Usuarios WHERE Username='unico'") != "Usuario") throw new Exception("No dejó bajarlo de rol habiendo otro administrador activo");
            }
            finally { Limpiar(db); }
        });

        test("Usuarios: alta local con el mismo hash del escritorio, y sus validaciones", () =>
        {
            var db = NuevaBase(Fila("admin", "Administrador", "Admin"));
            try
            {
                var admin = new AdministracionUsuarios(db);
                admin.Crear("admin", "jperez", "Juan Pérez", "contraseña1", "contraseña1", "Usuario", new[] { "ArcaOffline" }).GetAwaiter().GetResult();
                // El escritorio valida con SHA-256 hex en minúscula (AuthService.HashPassword): si no coincide, el usuario no entra ahí.
                if (Una<string>(db, "SELECT PasswordHash FROM Usuarios WHERE Username='jperez'") != Hash("contraseña1")) throw new Exception("El hash no es el que valida el escritorio");
                if (Una<long>(db, "SELECT COUNT(*) FROM UsuariosAuditoria WHERE Destino='jperez' AND Accion='Alta'") != 1) throw new Exception("No auditó el alta");
                if (!Motivo(() => admin.Crear("admin", "jperez", "Otro", "contraseña1", "contraseña1", "Usuario", Array.Empty<string>())).Contains("Ya existe")) throw new Exception("Aceptó un usuario repetido");
                if (!Motivo(() => admin.Crear("admin", "ab", "Corto", "contraseña1", "contraseña1", "Usuario", Array.Empty<string>())).Contains("3 a 32")) throw new Exception("Aceptó un usuario de menos de 3 caracteres");
                if (!Motivo(() => admin.Crear("admin", "con espacio", "Malo", "contraseña1", "contraseña1", "Usuario", Array.Empty<string>())).Contains("3 a 32")) throw new Exception("Aceptó un usuario con espacios");
                if (!Motivo(() => admin.Crear("admin", "corta", "Clave corta", "1234", "1234", "Usuario", Array.Empty<string>())).Contains("al menos")) throw new Exception("Aceptó una contraseña corta");
                if (!Motivo(() => admin.Crear("admin", "distinta", "No coinciden", "contraseña1", "contraseña2", "Usuario", Array.Empty<string>())).Contains("no coinciden")) throw new Exception("Aceptó dos contraseñas distintas");
            }
            finally { Limpiar(db); }
        });

        test("Usuarios: a uno de AppHub no se le pone contraseña (regla 11)", () =>
        {
            var db = NuevaBase(Fila("admin", "Administrador", "Admin"), Fila("ana", "Ana", correo: "ana@alvear.test", oid: "oid-1", hash: "!"), Fila("local", "Local", hash: "abc"));
            try
            {
                var admin = new AdministracionUsuarios(db);
                var ana = Una<long>(db, "SELECT Id FROM Usuarios WHERE Username='ana'");
                if (!Motivo(() => admin.CambiarContrasena("admin", ana, "contraseña1", "contraseña1")).Contains("ingresa por AppHub")) throw new Exception("Le puso contraseña a un usuario de AppHub");
                if (Una<string>(db, "SELECT PasswordHash FROM Usuarios WHERE Username='ana'") != "!") throw new Exception("Le tocó el hash igual");
                var local = Una<long>(db, "SELECT Id FROM Usuarios WHERE Username='local'");
                admin.CambiarContrasena("admin", local, "contraseña1", "contraseña1").GetAwaiter().GetResult();
                if (Una<string>(db, "SELECT PasswordHash FROM Usuarios WHERE Username='local'") != Hash("contraseña1")) throw new Exception("No cambió la contraseña del usuario local");
                // La auditoría no puede guardar ni la contraseña ni el hash.
                var detalle = Una<string>(db, "SELECT Detalle FROM UsuariosAuditoria WHERE Accion='Contrasena'");
                if (detalle.Contains("contraseña1") || detalle.Contains(Hash("contraseña1"))) throw new Exception("La auditoría guardó la contraseña o su hash");
            }
            finally { Limpiar(db); }
        });

        test("Usuarios: el historial se lee aunque la tabla no exista todavía", () =>
        {
            var db = NuevaBase(Fila("admin", "Administrador", "Admin"));
            try
            {
                var historial = new AdministracionUsuarios(db).Historial().GetAwaiter().GetResult();
                if (historial.Count != 0) throw new Exception("Sin cambios registrados el historial tiene que venir vacío, no fallar");
                if (Una<long>(db, "SELECT COUNT(*) FROM sqlite_master WHERE name='UsuariosAuditoria'") != 0) throw new Exception("Leer el historial no tiene que crear la tabla: con la base en sólo lectura fallaría");
            }
            finally { Limpiar(db); }
        });

        test("Usuarios: SoloAdmin exige el rol y no se concede tildándolo", () =>
        {
            var conPermiso = new WebUser("ana", "Ana", "Usuario", new List<string> { Permisos.SoloAdmin, "ArcaPyR" });
            if (conPermiso.Allows(Permisos.SoloAdmin)) throw new Exception("Alcanzó con tener SoloAdmin en PermisosJson");
            if (!conPermiso.Allows("ArcaPyR")) throw new Exception("Rompió un permiso normal");
            if (!new WebUser("jefe", "Jefe", "Admin", new()).Allows(Permisos.SoloAdmin)) throw new Exception("Un Admin tiene que entrar");
            var principal = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Role, "Usuario"), new Claim("permission", Permisos.SoloAdmin) }, "Cookies"));
            if (Permisos.Tiene(principal, Permisos.SoloAdmin)) throw new Exception("El claim «permission» no puede conceder SoloAdmin");
        });

        test("Usuarios: revocar las sesiones de alguien no toca las de los demás", () =>
        {
            var sesiones = new SessionRegistry();
            ClaimsPrincipal P(string usuario) => new(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, usuario), new Claim("session", Guid.NewGuid().ToString()), new Claim("expires", DateTimeOffset.UtcNow.AddHours(8).ToUnixTimeSeconds().ToString()) }, "Cookies"));
            var ana1 = P("ana"); var ana2 = P("ana"); var otro = P("otro");
            foreach (var p in new[] { ana1, ana2, otro }) sesiones.Register(p);
            if (sesiones.RevocarUsuario("ANA") != 2) throw new Exception("Tiene que cortar las dos sesiones de ana, sin importar mayúsculas");
            if (sesiones.IsActive(ana1) || sesiones.IsActive(ana2)) throw new Exception("Quedó viva una sesión de ana");
            if (!sesiones.IsActive(otro)) throw new Exception("Cortó la sesión de otro usuario");
        });

        test("AppHub: el claim «role» se lee y un valor raro se trata como ausente", () =>
        {
            var o = new IdentidadAppHubOptions("conciliador", "clave-compartida-de-prueba-0123456789-ABCDEF", Array.Empty<string>(), 30);
            foreach (var (rol, esperado) in new (string?, bool?)[] { ("admin", true), ("user", false), (null, null), ("jefe", null) })
            {
                var token = IdentidadAppHubTests.EmitirConRol(rol);
                var id = TokenAppHub.Validar(token, o, DateTimeOffset.UtcNow, out var motivo);
                if (id == null) throw new Exception($"Rechazó el token con role={rol ?? "(sin claim)"}: {motivo}");
                if (id.Administrador != esperado) throw new Exception($"role={rol ?? "(sin claim)"} dio {id.Administrador?.ToString() ?? "null"} y esperaba {esperado?.ToString() ?? "null"}");
            }
        });

        test("AppHub: el rol del token se sincroniza en cada ingreso y sólo toca el rol (ítem 10)", () =>
        {
            var db = NuevaBase(Fila("ana", "Ana", correo: "ana@alvear.test", oid: "oid-1", permisos: "[\"ArcaPyR\"]", hash: "!"));
            try
            {
                var users = new UserStorage(db);
                // Sube a Admin.
                users.IngresarMicrosoftAsync("oid-1", "ana@alvear.test", "Ana", false, true).GetAwaiter().GetResult();
                if (Una<string>(db, "SELECT Rol FROM Usuarios WHERE Username='ana'") != "Admin") throw new Exception("No sincronizó el rol de administrador");
                if (Una<long>(db, "SELECT COUNT(*) FROM UsuariosAuditoria WHERE Accion='RolAppHub' AND Quien='AppHub'") != 1) throw new Exception("No auditó la sincronización del rol");
                // Y vuelve a bajar.
                users.IngresarMicrosoftAsync("oid-1", "ana@alvear.test", "Ana", false, false).GetAwaiter().GetResult();
                if (Una<string>(db, "SELECT Rol FROM Usuarios WHERE Username='ana'") != "Usuario") throw new Exception("No bajó el rol cuando AppHub dejó de marcarla como admin");
                // Sin el claim no se cambia nada (regla 3): si no, apagar IdentidadIncluirRol degradaría a todos.
                using (var c = new SqliteConnection("Data Source=" + db)) { c.Open(); using var cmd = c.CreateCommand(); cmd.CommandText = "UPDATE Usuarios SET Rol='Admin' WHERE Username='ana'"; cmd.ExecuteNonQuery(); }
                users.IngresarMicrosoftAsync("oid-1", "ana@alvear.test", "Ana", false, null).GetAwaiter().GetResult();
                if (Una<string>(db, "SELECT Rol FROM Usuarios WHERE Username='ana'") != "Admin") throw new Exception("Sin el claim «role» no tiene que cambiar el rol");
                // Y nunca toca los permisos.
                if (!Una<string>(db, "SELECT PermisosJson FROM Usuarios WHERE Username='ana'").Contains("ArcaPyR")) throw new Exception("La sincronización le tocó los permisos");
            }
            finally { Limpiar(db); }
        });

        test("AppHub: un usuario desactivado sigue desactivado aunque el token lo marque admin (ítem 10)", () =>
        {
            var db = NuevaBase(Fila("ana", "Ana", activo: 0, correo: "ana@alvear.test", oid: "oid-1", hash: "!"));
            try
            {
                var r = new UserStorage(db).IngresarMicrosoftAsync("oid-1", "ana@alvear.test", "Ana", false, true).GetAwaiter().GetResult();
                if (r.User != null) throw new Exception("Dejó entrar a un usuario desactivado");
                if (Una<long>(db, "SELECT Activo FROM Usuarios WHERE Username='ana'") != 0) throw new Exception("La sincronización reactivó al usuario");
                if (Una<string>(db, "SELECT Rol FROM Usuarios WHERE Username='ana'") != "Usuario") throw new Exception("Le cambió el rol a alguien que no puede entrar");
            }
            finally { Limpiar(db); }
        });

        test("AppHub: el alta nueva toma el rol del token y queda en el historial", () =>
        {
            var db = NuevaBase(Fila("admin", "Administrador", "Admin"));
            try
            {
                var r = new UserStorage(db).IngresarMicrosoftAsync("oid-9", "jefa@alvear.test", "Jefa", false, true).GetAwaiter().GetResult();
                if (r.User == null || !r.Creado) throw new Exception("No creó el usuario");
                if (r.User.Role != "Admin") throw new Exception("No le dio el rol que traía el token");
                if (Una<long>(db, "SELECT COUNT(*) FROM UsuariosAuditoria WHERE Accion='Alta' AND Quien='AppHub'") != 1) throw new Exception("No auditó el alta automática");
            }
            finally { Limpiar(db); }
        });
    }
}
