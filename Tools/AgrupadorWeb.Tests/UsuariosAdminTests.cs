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
    /// <summary>La huella que la pantalla manda al guardar: la de la fila tal como está ahora.</summary>
    static string Version(string db, string usuario) => new AdministracionUsuarios(db).Listar().GetAwaiter().GetResult().Single(u => u.Username == usuario).Version;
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
                admin.Guardar("admin", id, Version(db, "ana"), "Ana López", "Admin", false, new[] { "ArcaPyR", "AgrProcesador" }).GetAwaiter().GetResult();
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
                new AdministracionUsuarios(db).Guardar("admin", id, Version(db, "ana"), "Ana", "Usuario", true, new[] { "ArcaPyR", "Inventado", Permisos.SoloAdmin }).GetAwaiter().GetResult();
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
                if (!Motivo(() => admin.Guardar("admin", id, Version(db, "admin"), "Administrador", "Usuario", true, Array.Empty<string>())).Contains("a vos mismo")) throw new Exception("Dejó que un administrador se quitara el rol");
                if (!Motivo(() => admin.Guardar("admin", id, Version(db, "admin"), "Administrador", "Admin", false, Array.Empty<string>())).Contains("desactivarte")) throw new Exception("Dejó que un administrador se desactivara");
                if (Una<string>(db, "SELECT Rol FROM Usuarios WHERE Username='admin'") != "Admin") throw new Exception("Cambió el rol igual");
            }
            finally { Limpiar(db); }
        });

        test("Usuarios: el sistema no puede quedarse sin ningún administrador activo (regla 7)", () =>
        {
            // Desde que el actor se revalida dentro de la transacción (revisión 1, hallazgo 4), quien guarda es
            // siempre un Admin activo. Entonces la única vía para dejar el sistema sin administradores es sobre
            // uno mismo, y la autoprotección la corta. La comprobación del «último Admin» queda igual, como red:
            // esta prueba fija las tres salidas, que es lo que importa.
            var db = NuevaBase(Fila("unico", "Único admin", "Admin"), Fila("dormido", "Admin desactivado", "Admin", activo: 0), Fila("ana", "Ana"));
            try
            {
                var admin = new AdministracionUsuarios(db);
                var yo = Una<long>(db, "SELECT Id FROM Usuarios WHERE Username='unico'");
                if (!Motivo(() => admin.Guardar("unico", yo, Version(db, "unico"), "Único admin", "Usuario", true, Array.Empty<string>())).Contains("a vos mismo")) throw new Exception("El único administrador se quitó el rol");
                if (!Motivo(() => admin.Guardar("unico", yo, Version(db, "unico"), "Único admin", "Admin", false, Array.Empty<string>())).Contains("desactivarte")) throw new Exception("El único administrador se desactivó");
                // Y nadie que no sea administrador activo puede hacerlo por él.
                foreach (var actor in new[] { "dormido", "ana", "" })
                    if (!Motivo(() => admin.Guardar(actor, yo, Version(db, "unico"), "Único admin", "Usuario", true, Array.Empty<string>())).Contains("administrador activo"))
                        throw new Exception($"«{actor}» pudo bajar de rol al único administrador");
                if (Una<long>(db, "SELECT COUNT(*) FROM Usuarios WHERE Rol='Admin' AND Activo=1") != 1) throw new Exception("El sistema quedó sin ningún administrador activo");
                // Con dos administradores activos, bajar a uno sí se puede: queda el otro.
                using (var c = new SqliteConnection("Data Source=" + db)) { c.Open(); using var cmd = c.CreateCommand(); cmd.CommandText = "UPDATE Usuarios SET Activo=1 WHERE Username='dormido'"; cmd.ExecuteNonQuery(); }
                admin.Guardar("dormido", yo, Version(db, "unico"), "Único admin", "Usuario", true, Array.Empty<string>()).GetAwaiter().GetResult();
                if (Una<long>(db, "SELECT COUNT(*) FROM Usuarios WHERE Rol='Admin' AND Activo=1") != 1) throw new Exception("Habiendo dos administradores activos tenía que poder bajar a uno");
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

        // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 3,4,5 - Revisión 1 de Codex (hallazgo 2): dos administradores sobre la misma ficha.
        test("Usuarios: un guardado sobre una ficha vieja se rechaza y no deshace lo que hizo el otro", () =>
        {
            var db = NuevaBase(Fila("admin", "Administrador", "Admin"), Fila("otro", "Otro admin", "Admin"), Fila("ana", "Ana", permisos: "[\"ArcaPyR\",\"AgrProcesador\"]"));
            try
            {
                var admin = new AdministracionUsuarios(db);
                var id = Una<long>(db, "SELECT Id FROM Usuarios WHERE Username='ana'");
                var fichaVieja = Version(db, "ana");
                // El primero le saca un permiso.
                admin.Guardar("admin", id, fichaVieja, "Ana", "Usuario", true, new[] { "ArcaPyR" }).GetAwaiter().GetResult();
                // El segundo tenía la ficha abierta de antes y sólo cambia el nombre: no puede devolver el permiso revocado.
                var motivo = Motivo(() => admin.Guardar("otro", id, fichaVieja, "Ana López", "Usuario", true, new[] { "ArcaPyR", "AgrProcesador" }));
                if (!motivo.Contains("Recargá la ficha")) throw new Exception("Dejó guardar sobre una ficha vieja: " + motivo);
                if (Una<string>(db, "SELECT PermisosJson FROM Usuarios WHERE Username='ana'").Contains("AgrProcesador")) throw new Exception("Restauró un permiso que otro administrador acababa de revocar");
                // Con la ficha recargada sí guarda.
                admin.Guardar("otro", id, Version(db, "ana"), "Ana López", "Usuario", true, new[] { "ArcaPyR" }).GetAwaiter().GetResult();
                if (Una<string>(db, "SELECT Nombre FROM Usuarios WHERE Username='ana'") != "Ana López") throw new Exception("No guardó con la ficha recargada");
            }
            finally { Limpiar(db); }
        });

        // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 1 - Revisión 1 de Codex (hallazgo 4): entre autorizar y escribir pueden sacarle el rol al actor.
        test("Usuarios: quien dejó de ser administrador activo no puede guardar", () =>
        {
            var db = NuevaBase(Fila("admin", "Administrador", "Admin"), Fila("caido", "Ex admin", activo: 0), Fila("ana", "Ana"));
            try
            {
                var admin = new AdministracionUsuarios(db);
                var id = Una<long>(db, "SELECT Id FROM Usuarios WHERE Username='ana'");
                foreach (var actor in new[] { "caido", "ana", "fantasma", "" })
                    if (!Motivo(() => admin.Guardar(actor, id, Version(db, "ana"), "Ana", "Usuario", true, new[] { "ArcaPyR" })).Contains("administrador activo"))
                        throw new Exception($"Dejó guardar a «{actor}»");
                if (Una<string>(db, "SELECT PermisosJson FROM Usuarios WHERE Username='ana'") != "[]") throw new Exception("Guardó igual");
                if (!Motivo(() => admin.Crear("ana", "nuevo", "Nuevo", "contraseña1", "contraseña1", "Usuario", Array.Empty<string>())).Contains("administrador activo")) throw new Exception("Dejó crear un usuario a quien no es administrador");
            }
            finally { Limpiar(db); }
        });

        // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 3,10 - Revisión 1 de Codex (hallazgo 3): la regla 4 se decide con la base, no con lo que la ficha creía.
        test("Usuarios: el rol de un usuario de AppHub no se pisa aunque la ficha mande uno", () =>
        {
            var db = NuevaBase(Fila("admin", "Administrador", "Admin"), Fila("ana", "Ana", correo: "ana@alvear.test", oid: "oid-1", hash: "!"));
            try
            {
                var admin = new AdministracionUsuarios(db);
                var id = Una<long>(db, "SELECT Id FROM Usuarios WHERE Username='ana'");
                if (!Motivo(() => admin.Guardar("admin", id, Version(db, "ana"), "Ana", "Admin", true, Array.Empty<string>())).Contains("lo maneja AppHub")) throw new Exception("Dejó cambiarle el rol a un usuario de AppHub");
                if (Una<string>(db, "SELECT Rol FROM Usuarios WHERE Username='ana'") != "Usuario") throw new Exception("Le cambió el rol igual");
                // Mandando el mismo rol (o null, como hace la pantalla) sí se puede editar el resto.
                var r = admin.Guardar("admin", id, Version(db, "ana"), "Ana López", null, true, new[] { "ArcaPyR" }).GetAwaiter().GetResult();
                if (!r.CambioAcceso) throw new Exception("Cambiaron los permisos: hay que cortarle las sesiones");
                if (Una<string>(db, "SELECT Nombre FROM Usuarios WHERE Username='ana'") != "Ana López") throw new Exception("No guardó el nombre");
            }
            finally { Limpiar(db); }
        });

        // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 1 - Revisión 1 de Codex (hallazgo 5): una instalación que nunca entró por AppHub no tiene las columnas Correo ni OidMicrosoft.
        test("Usuarios: la pantalla funciona con una base anterior a las columnas de AppHub", () =>
        {
            var db = Path.Combine(Path.GetTempPath(), "agr-admin-viejo-" + Guid.NewGuid() + ".db");
            using (var c = new SqliteConnection("Data Source=" + db))
            {
                c.Open(); using var cmd = c.CreateCommand();
                cmd.CommandText = "CREATE TABLE Usuarios(Id INTEGER PRIMARY KEY AUTOINCREMENT,Username TEXT NOT NULL UNIQUE COLLATE NOCASE,PasswordHash TEXT NOT NULL,Nombre TEXT NOT NULL DEFAULT '',Activo INTEGER NOT NULL DEFAULT 1,Rol TEXT NOT NULL DEFAULT 'Usuario',PermisosJson TEXT NOT NULL DEFAULT '[]');"
                    + "INSERT INTO Usuarios(Username,PasswordHash,Nombre,Activo,Rol,PermisosJson) VALUES('admin','x','Administrador',1,'Admin','[]')";
                cmd.ExecuteNonQuery();
            }
            try
            {
                var admin = new AdministracionUsuarios(db);
                var lista = admin.Listar().GetAwaiter().GetResult();
                if (lista.Count != 1) throw new Exception("No pudo listar con el esquema anterior");
                if (lista[0].RolLoManejaAppHub) throw new Exception("Sin columnas de AppHub nadie puede estar gestionado por AppHub");
                // Al escribir se agregan las columnas, igual que hace UserStorage al primer ingreso por AppHub.
                admin.Crear("admin", "jperez", "Juan Pérez", "contraseña1", "contraseña1", "Usuario", Array.Empty<string>()).GetAwaiter().GetResult();
                using var c2 = new SqliteConnection("Data Source=" + db); c2.Open(); using var q = c2.CreateCommand();
                q.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Usuarios') WHERE name IN ('Correo','OidMicrosoft')";
                if (Convert.ToInt64(q.ExecuteScalar()) != 2) throw new Exception("No agregó las columnas al escribir");
                if (admin.Listar().GetAwaiter().GetResult().Count != 2) throw new Exception("No lista al usuario recién creado");
            }
            finally { Limpiar(db); }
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
