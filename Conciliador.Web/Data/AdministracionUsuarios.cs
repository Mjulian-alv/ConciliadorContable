// Fecha: 07/12/2026 - TAREA: 00263 - Linea: 1,2,3,4,5,6,7,9 - Administración de usuarios y permisos desde la web.
// Va aparte de UserStorage a propósito: el camino de login y el de AppHub se mantienen chicos y fáciles de auditar,
// y las escrituras nuevas no se mezclan con la validación de credenciales.
using Conciliador.Web.Security;
using Microsoft.Data.Sqlite;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace Conciliador.Web.Data;

/// <summary>Un usuario como lo ve la pantalla de administración: a diferencia de <see cref="WebUser"/> incluye los desactivados.</summary>
public sealed record UsuarioAdmin(long Id, string Username, string Nombre, string Rol, bool Activo, List<string> Permisos, string Correo, string Oid, bool TieneContrasena)
{
    public bool EsAdmin => Rol == "Admin";
    // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 3,10 - Regla 4: a quien AppHub reconoce (por id o por correo) le sincroniza el rol en cada ingreso, así que editarlo acá duraría hasta su próximo pedido.
    public bool RolLoManejaAppHub => Oid.Length > 0 || Correo.Length > 0;
    // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 6,7 - Regla 11: criterio distinto al del rol, a propósito. Un usuario local con contraseña a quien AppHub adoptó por correo tiene el rol bloqueado pero conserva la contraseña, que le sirve para el escritorio.
    public bool AdmiteContrasena => Oid.Length == 0 && TieneContrasena;
    // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 3,4,5 - Revisión 1 de Codex (hallazgo 2): huella de lo que la ficha puede editar. Se manda al guardar y se compara dentro de la transacción, así un guardado hecho sobre una ficha vieja no deshace lo que otro administrador acaba de cambiar.
    public string Version => string.Join("\u0001", Nombre, Rol, Activo ? "1" : "0", string.Join(",", Permisos.OrderBy(x => x, StringComparer.Ordinal)));
}

/// <summary>Una fila del historial de cambios (ítem 9).</summary>
public sealed record CambioUsuario(DateTimeOffset Fecha, string Quien, string Destino, string Accion, string Detalle);

/// <summary>Resultado de un guardado: a quién afectó y si cambió algo que afecte el acceso (para cortarle las sesiones).</summary>
// Fecha: 07/12/2026 - TAREA: 00263 - Linea: 3,4,5 - Revisión 1 de Codex (hallazgo 2): quién decide si hay que revocar sesiones es la transacción, no la ficha de la pantalla, que puede estar vieja.
public sealed record ResultadoGuardado(string Usuario, bool CambioAcceso);

// Fecha: 07/12/2026 - TAREA: 00263 - Linea: 9 - La tabla se crea antes de la primera escritura, no al abrir la pantalla: así el historial se puede leer con la base en sólo lectura y muestra el estado vacío en vez de fallar.
public static class AuditoriaUsuarios
{
    public static async Task Asegurar(SqliteConnection c, SqliteTransaction? tx = null)
    {
        using var cmd = c.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = @"CREATE TABLE IF NOT EXISTS UsuariosAuditoria(
            Id      INTEGER PRIMARY KEY AUTOINCREMENT,
            Fecha   TEXT NOT NULL,
            Quien   TEXT NOT NULL,
            Destino TEXT NOT NULL,
            Accion  TEXT NOT NULL,
            Detalle TEXT NOT NULL DEFAULT '')";
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>Escribe una fila. Va siempre dentro de la transacción del cambio: o queda todo o no queda nada.</summary>
    public static async Task Registrar(SqliteConnection c, SqliteTransaction tx, string quien, string destino, string accion, string detalle)
    {
        using var cmd = c.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO UsuariosAuditoria(Fecha,Quien,Destino,Accion,Detalle) VALUES(@f,@q,@d,@a,@t)";
        cmd.Parameters.AddWithValue("@f", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("@q", quien);
        cmd.Parameters.AddWithValue("@d", destino);
        cmd.Parameters.AddWithValue("@a", accion);
        cmd.Parameters.AddWithValue("@t", detalle);
        await cmd.ExecuteNonQueryAsync();
    }
}

public sealed class AdministracionUsuarios(string path)
{
    public const int ClaveMinima = 8;
    const int MaximoHistorial = 500;
    static readonly Regex UsuarioValido = new("^[A-Za-z0-9._-]{3,32}$", RegexOptions.Compiled);
    /// <summary>Marca de «esta cuenta no tiene contraseña usable»; la pone el alta por AppHub (TAREA 00140). Nunca coincide con un SHA-256.</summary>
    const string SinContrasena = "!";
    /// <summary>Lo que ve la pantalla cuando otro administrador se adelantó. La UI lo muestra tal cual.</summary>
    public const string Conflicto = "Otro administrador cambió este usuario mientras lo tenías abierto. Recargá la ficha y revisá antes de volver a guardar.";

    static string Hash(string clave) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(clave))).ToLowerInvariant();

    async Task<SqliteConnection> Abrir(bool escritura)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) throw new InvalidOperationException("No hay base de usuarios configurada.");
        var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = escritura ? SqliteOpenMode.ReadWrite : SqliteOpenMode.ReadOnly }.ToString());
        await c.OpenAsync();
        return c;
    }

    // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 1 - Revisión 1 de Codex (hallazgo 5): las columnas de AppHub (Correo, OidMicrosoft) las agrega UserStorage al primer ingreso por AppHub. En una instalación que nunca lo usó todavía no existen, y la pantalla no puede romperse por eso.
    static async Task<bool> ColumnasAppHub(SqliteConnection c, SqliteTransaction? tx = null)
    {
        using var q = c.CreateCommand(); q.Transaction = tx;
        q.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Usuarios') WHERE name IN ('Correo','OidMicrosoft')";
        return Convert.ToInt64(await q.ExecuteScalarAsync()) == 2;
    }

    /// <summary>Con escritura disponible se agregan, igual que hace UserStorage, para que la pantalla y el ingreso por AppHub vean el mismo esquema.</summary>
    static async Task AsegurarColumnas(SqliteConnection c)
    {
        if (await ColumnasAppHub(c)) return;
        foreach (var col in new[] { "Correo", "OidMicrosoft" })
        {
            using var q = c.CreateCommand();
            q.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Usuarios') WHERE name=@n"; q.Parameters.AddWithValue("@n", col);
            if (Convert.ToInt64(await q.ExecuteScalarAsync()) > 0) continue;
            using var a = c.CreateCommand(); a.CommandText = $"ALTER TABLE Usuarios ADD COLUMN {col} TEXT NULL";
            try { await a.ExecuteNonQueryAsync(); } catch (SqliteException) { /* otro proceso la agregó primero */ }
        }
    }

    // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 1 - Regla 16: con la base de sólo lectura el listado se muestra igual y las acciones quedan deshabilitadas con el motivo, en vez de fallar a mitad de camino.
    /// <summary>Devuelve null si se puede escribir, o el motivo por el que no.</summary>
    public async Task<string?> MotivoSoloLectura()
    {
        try
        {
            await using var c = await Abrir(true);
            // Una transacción diferida no toma el candado de escritura: BEGIN IMMEDIATE sí, y por eso detecta tanto el archivo de sólo lectura como la carpeta sin permiso (WAL escribe -wal y -shm).
            using (var inicio = c.CreateCommand()) { inicio.CommandText = "BEGIN IMMEDIATE"; await inicio.ExecuteNonQueryAsync(); }
            using (var fin = c.CreateCommand()) { fin.CommandText = "ROLLBACK"; await fin.ExecuteNonQueryAsync(); }
            return null;
        }
        catch (InvalidOperationException ex) { return ex.Message; }
        catch (SqliteException) { return "La base de usuarios está en sólo lectura o la carpeta no permite escribir."; }
        catch (IOException) { return "No se pudo abrir la base de usuarios."; }
    }

    static List<string> Permisos(string json)
    {
        try { return JsonSerializer.Deserialize<List<string>>(json) ?? new(); }
        catch (JsonException) { return new(); }
    }

    static string Columnas(bool conAppHub) =>
        "SELECT Id,Username,Nombre,Rol,Activo,PermisosJson," + (conAppHub ? "COALESCE(Correo,''),COALESCE(OidMicrosoft,'')" : "'',''") + ",PasswordHash FROM Usuarios";

    static UsuarioAdmin Fila(SqliteDataReader r) =>
        new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt64(4) == 1, Permisos(r.GetString(5)), r.GetString(6), r.GetString(7), r.GetString(8) != SinContrasena);

    // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 1 - El listado incluye los desactivados: UserStorage filtra Activo=1 porque es el camino de login, acá hay que poder reactivarlos.
    public async Task<List<UsuarioAdmin>> Listar()
    {
        await using var c = await Abrir(false);
        using var cmd = c.CreateCommand(); cmd.CommandText = Columnas(await ColumnasAppHub(c)) + " ORDER BY Activo DESC, Nombre COLLATE NOCASE";
        using var r = await cmd.ExecuteReaderAsync();
        var lista = new List<UsuarioAdmin>();
        while (await r.ReadAsync()) lista.Add(Fila((SqliteDataReader)r));
        return lista;
    }

    static async Task<UsuarioAdmin?> Leer(SqliteConnection c, SqliteTransaction? tx, long id, bool conAppHub)
    {
        using var cmd = c.CreateCommand(); cmd.Transaction = tx; cmd.CommandText = Columnas(conAppHub) + " WHERE Id=@i";
        cmd.Parameters.AddWithValue("@i", id);
        using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? Fila((SqliteDataReader)r) : null;
    }

    // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 1 - Revisión 1 de Codex (hallazgo 4): entre que la pantalla autoriza al actor y que la escritura toma el candado de SQLite pueden desactivarlo o bajarlo de rol. Se revalida adentro de la transacción, que es donde el cambio realmente ocurre.
    static async Task ValidarActor(SqliteConnection c, SqliteTransaction tx, string actor)
    {
        using var cmd = c.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "SELECT COUNT(*) FROM Usuarios WHERE Username=@u AND Activo=1 AND Rol='Admin'";
        cmd.Parameters.AddWithValue("@u", actor ?? "");
        if (Convert.ToInt64(await cmd.ExecuteScalarAsync()) == 0)
            throw new InvalidOperationException("Tu usuario ya no es administrador activo: el cambio no se guardó.");
    }

    /// <summary>Cuántos administradores activos hay, sin contar a <paramref name="exceptoId"/>.</summary>
    static async Task<long> OtrosAdminsActivos(SqliteConnection c, SqliteTransaction tx, long exceptoId)
    {
        using var cmd = c.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "SELECT COUNT(*) FROM Usuarios WHERE Rol='Admin' AND Activo=1 AND Id<>@i";
        cmd.Parameters.AddWithValue("@i", exceptoId);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync());
    }

    static void ValidarNombre(string nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre)) throw new InvalidOperationException("El nombre visible no puede quedar vacío.");
        if (nombre.Trim().Length > 80) throw new InvalidOperationException("El nombre visible no puede pasar de 80 caracteres.");
    }

    static void ValidarClave(string clave, string repetida)
    {
        if (clave.Length < ClaveMinima) throw new InvalidOperationException($"La contraseña necesita al menos {ClaveMinima} caracteres.");
        if (clave != repetida) throw new InvalidOperationException("Las dos contraseñas no coinciden.");
    }

    // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 4 - Lo que llega del navegador se valida contra el catálogo: un permiso inventado no se guarda.
    static string PermisosJson(IEnumerable<string> permisos)
    {
        var limpios = permisos.Where(p => Security.Permisos.Todos.Contains(p)).Distinct().OrderBy(p => p, StringComparer.Ordinal).ToList();
        return JsonSerializer.Serialize(limpios);
    }

    static string Lista(IEnumerable<string> permisos)
    {
        var p = permisos.OrderBy(x => x, StringComparer.Ordinal).ToList();
        return p.Count == 0 ? "(ninguno)" : string.Join(", ", p);
    }

    // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 3,4,5,9 - Guardado del nombre, el rol, el estado y los permisos. Todo lo que decide se comprueba DENTRO de la transacción: dos administradores pueden guardar a la vez y lo que vio la pantalla puede haber quedado viejo.
    /// <param name="versionEsperada">La <see cref="UsuarioAdmin.Version"/> que tenía la ficha al cargarse.</param>
    /// <param name="rol">null cuando la pantalla sabe que lo maneja AppHub (regla 4); igual se revalida acá.</param>
    public async Task<ResultadoGuardado> Guardar(string actor, long id, string versionEsperada, string nombre, string? rol, bool activo, IEnumerable<string> permisos)
    {
        ValidarNombre(nombre);
        if (rol != null && rol != "Admin" && rol != "Usuario") throw new InvalidOperationException("El rol tiene que ser Usuario o Admin.");
        nombre = nombre.Trim();
        var json = PermisosJson(permisos);

        await using var c = await Abrir(true);
        await AsegurarColumnas(c);
        await AuditoriaUsuarios.Asegurar(c);
        await using var tx = (SqliteTransaction)await c.BeginTransactionAsync();
        await ValidarActor(c, tx, actor);
        var antes = await Leer(c, tx, id, await ColumnasAppHub(c, tx)) ?? throw new InvalidOperationException("El usuario ya no existe.");

        // Revisión 1 de Codex (hallazgo 2): si cambió algo de lo que la ficha podía editar, no se pisa; se pide recargar.
        if (antes.Version != versionEsperada) throw new InvalidOperationException(Conflicto);

        // Revisión 1 de Codex (hallazgo 3): la regla 4 se decide con lo que dice la base ahora, no con lo que la ficha creía. Si la cuenta se vinculó a AppHub mientras estaba abierta, un cambio de rol no puede pasar.
        if (antes.RolLoManejaAppHub && rol != null && rol != antes.Rol) throw new InvalidOperationException("El rol de este usuario lo maneja AppHub y no se cambia desde acá. Recargá la ficha.");
        var rolFinal = antes.RolLoManejaAppHub ? antes.Rol : (rol ?? antes.Rol);

        // Regla 7: nadie se saca a sí mismo el rol ni se desactiva, y el sistema no se queda sin ningún Admin activo.
        var propio = string.Equals(antes.Username, actor, StringComparison.OrdinalIgnoreCase);
        if (propio && antes.EsAdmin && rolFinal != "Admin") throw new InvalidOperationException("No podés quitarte a vos mismo el rol de administrador.");
        if (propio && !activo) throw new InvalidOperationException("No podés desactivarte a vos mismo.");
        // Red de seguridad: desde que el actor se revalida acá adentro (revisión 1, hallazgo 4) quien guarda es siempre
        // un Admin activo, así que la única vía para dejar el sistema sin administradores es sobre uno mismo, y las dos
        // líneas de arriba ya la cortan. Se deja igual: si mañana se afloja ValidarActor, el invariante sigue protegido.
        var dejaDeSerAdminActivo = antes.EsAdmin && antes.Activo && (rolFinal != "Admin" || !activo);
        if (dejaDeSerAdminActivo && await OtrosAdminsActivos(c, tx, id) == 0)
            throw new InvalidOperationException("Es el único administrador activo: el sistema quedaría sin nadie que pueda administrar usuarios.");

        using (var cmd = c.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE Usuarios SET Nombre=@n, Rol=@r, Activo=@a, PermisosJson=@p WHERE Id=@i";
            cmd.Parameters.AddWithValue("@n", nombre);
            cmd.Parameters.AddWithValue("@r", rolFinal);
            cmd.Parameters.AddWithValue("@a", activo ? 1 : 0);
            cmd.Parameters.AddWithValue("@p", json);
            cmd.Parameters.AddWithValue("@i", id);
            await cmd.ExecuteNonQueryAsync();
        }

        // Una fila por acción: el historial tiene que decir qué cambió, no sólo que se guardó.
        var ahora = Permisos(json);
        var cambioPermisos = !antes.Permisos.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(ahora);
        if (antes.Nombre != nombre) await AuditoriaUsuarios.Registrar(c, tx, actor, antes.Username, "Nombre", $"{antes.Nombre} → {nombre}");
        if (antes.Rol != rolFinal) await AuditoriaUsuarios.Registrar(c, tx, actor, antes.Username, "Rol", $"{antes.Rol} → {rolFinal}");
        if (antes.Activo != activo) await AuditoriaUsuarios.Registrar(c, tx, actor, antes.Username, "Activo", antes.Activo ? "Activo → Desactivado" : "Desactivado → Activo");
        if (cambioPermisos) await AuditoriaUsuarios.Registrar(c, tx, actor, antes.Username, "Permisos", $"{Lista(antes.Permisos)} → {Lista(ahora)}");

        await tx.CommitAsync();
        // Lo que decide si hay que cortarle las sesiones es este diff, no el de la pantalla.
        return new(antes.Username, antes.Rol != rolFinal || antes.Activo != activo || cambioPermisos);
    }

    // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 6 - Alta de usuario local. El hash es el mismo SHA-256 del escritorio (AuthService.HashPassword): si no, el usuario no podría entrar ahí.
    public async Task<long> Crear(string actor, string username, string nombre, string clave, string claveRepetida, string rol, IEnumerable<string> permisos)
    {
        username = (username ?? "").Trim();
        if (!UsuarioValido.IsMatch(username)) throw new InvalidOperationException("El usuario va de 3 a 32 caracteres, con letras, números, punto, guion y guion bajo.");
        ValidarNombre(nombre);
        ValidarClave(clave, claveRepetida);
        if (rol != "Admin" && rol != "Usuario") throw new InvalidOperationException("El rol tiene que ser Usuario o Admin.");
        nombre = nombre.Trim();
        var json = PermisosJson(permisos);

        await using var c = await Abrir(true);
        await AsegurarColumnas(c);
        await AuditoriaUsuarios.Asegurar(c);
        await using var tx = (SqliteTransaction)await c.BeginTransactionAsync();
        await ValidarActor(c, tx, actor);
        using (var existe = c.CreateCommand())
        {
            existe.Transaction = tx;
            existe.CommandText = "SELECT COUNT(*) FROM Usuarios WHERE Username=@u";
            existe.Parameters.AddWithValue("@u", username);
            if (Convert.ToInt64(await existe.ExecuteScalarAsync()) > 0) throw new InvalidOperationException($"Ya existe un usuario «{username}».");
        }
        long id;
        using (var ins = c.CreateCommand())
        {
            ins.Transaction = tx;
            // Correo y OidMicrosoft quedan nulos: es un usuario local, no uno de AppHub.
            ins.CommandText = "INSERT INTO Usuarios(Username,PasswordHash,Nombre,Activo,Rol,PermisosJson) VALUES(@u,@h,@n,1,@r,@p); SELECT last_insert_rowid()";
            ins.Parameters.AddWithValue("@u", username);
            ins.Parameters.AddWithValue("@h", Hash(clave));
            ins.Parameters.AddWithValue("@n", nombre);
            ins.Parameters.AddWithValue("@r", rol);
            ins.Parameters.AddWithValue("@p", json);
            id = Convert.ToInt64(await ins.ExecuteScalarAsync());
        }
        await AuditoriaUsuarios.Registrar(c, tx, actor, username, "Alta", $"Rol {rol}, permisos: {Lista(Permisos(json))}");
        await tx.CommitAsync();
        return id;
    }

    // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 7 - Blanqueo de contraseña. La auditoría registra que se cambió, nunca el valor ni el hash.
    public async Task<string> CambiarContrasena(string actor, long id, string clave, string claveRepetida)
    {
        ValidarClave(clave, claveRepetida);
        await using var c = await Abrir(true);
        await AsegurarColumnas(c);
        await AuditoriaUsuarios.Asegurar(c);
        await using var tx = (SqliteTransaction)await c.BeginTransactionAsync();
        await ValidarActor(c, tx, actor);
        var usuario = await Leer(c, tx, id, await ColumnasAppHub(c, tx)) ?? throw new InvalidOperationException("El usuario ya no existe.");
        // Regla 11: a un usuario de AppHub no se le pone contraseña, que sería una segunda puerta de entrada.
        if (!usuario.AdmiteContrasena) throw new InvalidOperationException("Este usuario ingresa por AppHub: no tiene contraseña.");
        using (var cmd = c.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE Usuarios SET PasswordHash=@h WHERE Id=@i";
            cmd.Parameters.AddWithValue("@h", Hash(clave));
            cmd.Parameters.AddWithValue("@i", id);
            await cmd.ExecuteNonQueryAsync();
        }
        await AuditoriaUsuarios.Registrar(c, tx, actor, usuario.Username, "Contrasena", "Contraseña cambiada por un administrador");
        await tx.CommitAsync();
        return usuario.Username;
    }

    // Fecha: 07/12/2026 - TAREA: 00263 - Linea: 9 - El historial se lee sin escribir: si la tabla todavía no existe (nunca se cambió nada, o la base está en sólo lectura) devuelve vacío en vez de fallar.
    public async Task<List<CambioUsuario>> Historial()
    {
        await using var c = await Abrir(false);
        using (var existe = c.CreateCommand())
        {
            existe.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='UsuariosAuditoria'";
            if (Convert.ToInt64(await existe.ExecuteScalarAsync()) == 0) return new();
        }
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"SELECT Fecha,Quien,Destino,Accion,Detalle FROM UsuariosAuditoria ORDER BY Id DESC LIMIT {MaximoHistorial}";
        using var r = await cmd.ExecuteReaderAsync();
        var lista = new List<CambioUsuario>();
        while (await r.ReadAsync())
        {
            var fecha = DateTimeOffset.TryParse(r.GetString(0), null, System.Globalization.DateTimeStyles.RoundtripKind, out var f) ? f : DateTimeOffset.MinValue;
            lista.Add(new(fecha, r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4)));
        }
        return lista;
    }
}
