// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 4,5,6 - El circuito de una generación, sin pantalla ni base: cargar el Excel → detectar el tipo → elegir meses → resolver alertas → generar el TXT.
// Lo usa la web (un objeto por circuito de usuario) y se prueba entero acá. Nada se guarda ni se escribe: guardar el archivo y registrar el historial son pasos aparte, que decide quien llama.
namespace AsientosEstudio.Core;

public sealed class ResultadoCarga
{
    public SesionAsientos? Sesion { get; init; }
    /// <summary>El archivo se rechazó antes de abrirlo (extensión, tamaño, macros, contraseña, dañado). Cada uno con dónde, causa y arreglo.</summary>
    public IReadOnlyList<ProblemaArchivo> Problemas { get; init; } = Array.Empty<ProblemaArchivo>();
    public bool Ok => Sesion is not null && Problemas.Count == 0;
}

/// <summary>Fecha: 03/12/2026 - TAREA: 00180 - Linea: 8 - Tope de cargas de Excel abriéndose a la vez en todo el proceso (ver <see cref="SesionAsientos.Cargar"/>).</summary>
public static class LimiteDeCargas
{
    public const int Simultaneas = 2;
    public static TimeSpan Espera { get; set; } = TimeSpan.FromSeconds(30);
    internal static SemaphoreSlim Semaforo { get; } = new(Simultaneas, Simultaneas);
    /// <summary>Solo para pruebas: cuántos permisos libres quedan.</summary>
    public static int Libres => Semaforo.CurrentCount;
    /// <summary>Solo para pruebas: ocupa y libera un cupo sin cargar nada.</summary>
    public static void TomarParaPruebas() => Semaforo.Wait();
    public static void SoltarParaPruebas() => Semaforo.Release();

    internal static ResultadoCarga Ocupado(string nombre) => new()
    {
        Problemas = new[] { new ProblemaArchivo($"archivo subido «{Path.GetFileName(nombre)}»", "hay otras cargas de Excel en proceso y el servidor no puede abrir otra todavía.", "Esperá un momento y volvé a cargarlo.") },
    };
}

public sealed class SesionAsientos
{
    private readonly List<DecisionAceptar> _aceptaciones = new();

    private SesionAsientos(string nombre, long tamano, LibroCrudo crudo, Deteccion deteccion)
    {
        NombreArchivo = nombre; Tamano = tamano; Crudo = crudo; Deteccion = deteccion;
        RangoHabitual = AsientosEstudio.Core.RangoHabitual.DesdeNombre(nombre);
    }

    public string NombreArchivo { get; }
    public long Tamano { get; }
    public LibroCrudo Crudo { get; }
    public string HashExcel => Crudo.HashExcel;
    public Deteccion Deteccion { get; }

    /// <summary>El tipo con el que se leyó el libro, o null si no se reconoció ninguno y el usuario todavía no eligió.</summary>
    public TipoPlanilla? Tipo { get; private set; }
    public LibroLeido? Libro { get; private set; }

    /// <summary>El rango que anuncia el nombre del archivo («… 05-2026 a 08-2026.xlsx»). Un mes fuera de él da la alerta informativa A9.</summary>
    public (Mes Desde, Mes Hasta)? RangoHabitual { get; }

    public IReadOnlyList<ResumenMes> MesesDisponibles { get; private set; } = Array.Empty<ResumenMes>();
    public IReadOnlySet<Mes> MesesElegidos { get; private set; } = new HashSet<Mes>();
    public IReadOnlyList<DecisionAceptar> Aceptaciones => _aceptaciones;
    public ResultadoValidacion? Validacion { get; private set; }

    // ------------------------------------------------------------------ carga
    /// <summary>Valida el archivo, lo lee y detecta el tipo. Si se rechaza, <see cref="ResultadoCarga.Problemas"/> dice por qué y no hay sesión.</summary>
    // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 8 - Cargas simultáneas acotadas (revisión 1 de Codex, hallazgo 5): ClosedXML materializa el libro entero, y el proceso web lo comparten
    // todos los módulos. Con más de LimiteDeCargas.Simultaneas a la vez las demás esperan; si la espera pasa de unos segundos se avisa que hay que reintentar, en vez de agotar la memoria.
    public static ResultadoCarga Cargar(string nombre, byte[] bytes, ConfiguracionAsientos configuracion)
    {
        if (!LimiteDeCargas.Semaforo.Wait(LimiteDeCargas.Espera)) return LimiteDeCargas.Ocupado(nombre);
        try { return CargarSinLimite(nombre, bytes, configuracion); }
        finally { LimiteDeCargas.Semaforo.Release(); }
    }

    // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 8 - Versión asíncrona para la web (revisión 2 de Codex, hallazgo 4): el cupo se pide ANTES de copiar el archivo subido a memoria y se mantiene hasta
    // terminar de leerlo; quien espera no retiene el archivo ni un hilo. <paramref name="obtenerBytes"/> corre ya con el cupo adquirido.
    public static async Task<ResultadoCarga> CargarConCupoAsync(string nombre, Func<Task<byte[]>> obtenerBytes, ConfiguracionAsientos configuracion, CancellationToken ct = default)
    {
        if (!await LimiteDeCargas.Semaforo.WaitAsync(LimiteDeCargas.Espera, ct).ConfigureAwait(false)) return LimiteDeCargas.Ocupado(nombre);
        try
        {
            var bytes = await obtenerBytes().ConfigureAwait(false);
            return await Task.Run(() => CargarSinLimite(nombre, bytes, configuracion), ct).ConfigureAwait(false);
        }
        finally { LimiteDeCargas.Semaforo.Release(); }
    }

    private static ResultadoCarga CargarSinLimite(string nombre, byte[] bytes, ConfiguracionAsientos configuracion)
    {
        var problemas = ArchivoSubido.Validar(nombre, bytes, configuracion.TamanoMaximoBytes);
        if (problemas.Count > 0) return new ResultadoCarga { Problemas = problemas };

        LibroCrudo crudo;
        try { crudo = LectorLibro.Leer(new MemoryStream(bytes, writable: false), Path.GetFileName(nombre)); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // No se vuelca el mensaje técnico de la librería: puede traer rutas o internos que no le sirven al usuario.
            return new ResultadoCarga
            {
                Problemas = new[] { new ProblemaArchivo($"archivo subido «{Path.GetFileName(nombre)}»", "no se pudo leer el libro de Excel.", "Abrilo en Excel; si lo abre, guardalo de nuevo como .xlsx y volvé a cargarlo.") },
            };
        }

        var s = new SesionAsientos(Path.GetFileName(nombre), bytes.LongLength, crudo, DetectorTipo.Detectar(crudo));
        if (s.Deteccion.Tipo is { } t) s.ElegirTipo(t);
        return new ResultadoCarga { Sesion = s };
    }

    /// <summary>El usuario elige (o corrige) el tipo de planilla: se vuelve a leer el libro con ese parser, se eligen todos los meses y se descartan las aceptaciones anteriores.</summary>
    public void ElegirTipo(TipoPlanilla tipo)
    {
        Tipo = tipo;
        Libro = Parsers.Leer(Crudo, tipo);
        _aceptaciones.Clear();
        MesesDisponibles = SeleccionMeses.Resumir(Libro);
        MesesElegidos = SeleccionMeses.Todos(Libro);
        Revalidar();
    }

    /// <summary>Los meses a incluir. Los que no existen en el libro se ignoran.</summary>
    public void ElegirMeses(IEnumerable<Mes> meses)
    {
        EnLibro();
        var existentes = MesesDisponibles.Select(m => m.Mes).ToHashSet();
        MesesElegidos = meses.Where(existentes.Contains).ToHashSet();
        Revalidar();
    }

    // ------------------------------------------------------------------ alertas
    /// <summary>
    /// «Generar igual»: el usuario acepta una alerta bloqueante de un asiento. Solo las que admiten aceptación (no M1 ni A11). Queda registrado quién.
    /// Devuelve false si la alerta no se puede aceptar.
    /// </summary>
    public bool Aceptar(Alerta alerta, string usuario)
    {
        EnLibro();
        if (!alerta.Aceptable || !RegistrarAceptacion(alerta, usuario)) return false;
        Revalidar();
        return true;
    }

    /// <summary>Acepta todas las alertas bloqueantes que admiten aceptación (el botón «Aceptar y generar igual»). Devuelve cuántas quedaron aceptadas.</summary>
    public int AceptarTodas(string usuario)
    {
        EnLibro();
        var n = 0;
        foreach (var a in Validacion!.Alertas.Where(a => a.BloqueaGeneracion && a.Aceptable).ToList())
            if (RegistrarAceptacion(a, usuario)) n++;
        Revalidar();
        return n;
    }

    /// <summary>Anota la aceptación (código + asiento + quién) sin revalidar. Aceptar dos veces la misma alerta no la duplica ni cambia quién la aceptó primero.</summary>
    private bool RegistrarAceptacion(Alerta alerta, string usuario)
    {
        if (alerta.Asiento is not { } clave || string.IsNullOrWhiteSpace(usuario)) return false;
        // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 7 - La aceptación guarda la hora en que se decidió (revisión 1 de Codex, hallazgo 7), a segundos como el resto de las fechas del historial.
        if (!_aceptaciones.Any(a => a.Codigo == alerta.Codigo && a.Asiento == clave))
        {
            var ahora = DateTime.Now;
            _aceptaciones.Add(new DecisionAceptar(alerta.Codigo, clave, usuario.Trim(), new DateTime(ahora.Year, ahora.Month, ahora.Day, ahora.Hour, ahora.Minute, ahora.Second)));
        }
        return true;
    }

    public void QuitarAceptacion(string codigo, ClaveAsiento asiento)
    {
        EnLibro();
        _aceptaciones.RemoveAll(a => a.Codigo == codigo && a.Asiento == asiento);
        Revalidar();
    }

    // ------------------------------------------------------------------ salida
    public ParametrosGeneracion Parametros(OpcionesTxt opciones)
    {
        EnLibro();
        return ParametrosGeneracion.Desde(Tipo!.Value, MesesElegidos, opciones);
    }

    /// <summary>El plan (orden y numeración) con las opciones dadas, sin generar nada. Sirve para mostrar «Nº en el TXT» en la vista previa.</summary>
    public PlanDeSalida Plan(OpcionesTxt opciones)
    {
        EnLibro();
        return PlanDeSalida.Armar(Libro!, Validacion!, opciones.Numeracion);
    }

    /// <summary>Genera el TXT. Se niega si todavía hay alertas bloqueantes sin resolver ni aceptar.</summary>
    public ResultadoTxt Generar(OpcionesTxt opciones)
    {
        EnLibro();
        return GeneradorTxt.Generar(Libro!, Validacion!, opciones);
    }

    /// <summary>«BANCOS FCE 2027 05-2026 a 08-2026.txt», sobre los meses elegidos.</summary>
    public string NombreSugerido()
    {
        EnLibro();
        var meses = MesesElegidos.OrderBy(m => m).ToList();
        return meses.Count == 0 ? GeneradorTxt.NombreSugerido(NombreArchivo, default, default) : GeneradorTxt.NombreSugerido(NombreArchivo, meses[0], meses[^1]);
    }

    /// <summary>
    /// Lo que hay escrito en una celda del Excel de origen: la fórmula con su «=», el error de Excel o el texto/número. Es lo que se le muestra al usuario en la alerta A11 para que
    /// encuentre la celda a corregir (columna 1 = A).
    /// </summary>
    public string ContenidoDeCelda(string hoja, int fila, int columna)
    {
        var c = Crudo.Hojas.FirstOrDefault(h => h.Nombre == hoja)?.Celda(fila, columna);
        if (c is null) return "";
        if (c.Formula is { Length: > 0 } f) return f.StartsWith('=') ? f : "=" + f;
        if (c.Error is not null) return c.Error;
        return c.Texto ?? c.Numero?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "";
    }

    // ------------------------------------------------------------------ internos
    private void Revalidar() =>
        Validacion = Validador.Validar(Libro!, new OpcionesValidacion { Meses = MesesElegidos, RangoHabitual = RangoHabitual, Aceptaciones = _aceptaciones.ToList() });

    private void EnLibro()
    {
        if (Libro is null || Tipo is null) throw new InvalidOperationException("Todavía no se eligió el tipo de planilla.");
    }
}
