// Fecha: 14/11/2026 - TAREA: 00180 - Linea: 6 - Plan de salida (§3): qué asientos van al TXT, en qué orden y con qué número.
// Orden: por mes, luego por hoja (en el orden de las hojas del Excel), luego por orden de aparición del asiento. La numeración sigue ese mismo orden,
// no se reinicia entre meses ni hojas (salvo que se configure «reinicia por fecha») y no tiene huecos: solo consumen número los asientos que se registran.
namespace AsientosEstudio.Core;

public enum NumeracionAsientos
{
    /// <summary>0001, 0002… en todo el archivo. Es lo que se usó hasta ahora y lo que piden los criterios de aceptación.</summary>
    CorrelativoGlobal,
    /// <summary>El layout de Holistor dice «número de orden dentro de la fecha»: reinicia en cada fecha (cada mes). A confirmar con el estudio (D2).</summary>
    ReiniciaPorFecha,
}

public sealed record ResumenSalidaMes(DateTime Fecha, int Asientos, int Lineas, int NumeroDesde, int NumeroHasta);

public sealed record AsientoSalida(int Numero, DateTime Fecha, AsientoCalculado Asiento)
{
    public string Concepto => Asiento.Origen.Concepto;
}

public sealed class PlanDeSalida
{
    public required IReadOnlyList<AsientoSalida> Asientos { get; init; }

    public int CantidadLineas => Asientos.Sum(a => a.Asiento.Lineas.Count);
    public decimal TotalDebe => Asientos.Sum(a => a.Asiento.TotalDebe);
    public decimal TotalHaber => Asientos.Sum(a => a.Asiento.TotalHaber);
    /// <summary>Debe − Haber de todo el archivo. Puede ser de centavos: los descuadres de un centavo se informan, no se ajustan.</summary>
    public decimal Diferencia => TotalDebe - TotalHaber;

    // Fecha: 03/12/2026 - TAREA: 00180 - Linea: 6 - Lo que muestra la tabla «Qué va a contener el TXT» (maqueta 04): por mes, la fecha, los asientos, las líneas y el rango de numeración.
    public IReadOnlyList<ResumenSalidaMes> PorMes() =>
        Asientos.GroupBy(a => a.Fecha).OrderBy(g => g.Key)
            .Select(g => new ResumenSalidaMes(g.Key, g.Count(), g.Sum(a => a.Asiento.Lineas.Count), g.Min(a => a.Numero), g.Max(a => a.Numero))).ToList();

    public static PlanDeSalida Armar(LibroLeido libro, ResultadoValidacion resultado, NumeracionAsientos numeracion = NumeracionAsientos.CorrelativoGlobal)
    {
        var ordenHoja = libro.Hojas.ToDictionary(h => h.Nombre, h => h.Orden);
        // Posición de cada asiento dentro de su hoja: el desempate que respeta el orden de aparición.
        var aparicion = libro.Hojas.SelectMany(h => h.Asientos.Select((a, i) => (Clave: new ClaveAsiento(h.Nombre, a.FilaEncabezado), Indice: i))).ToDictionary(t => t.Clave, t => t.Indice);

        var ordenados = resultado.Asientos
            .Where(a => a.Registra && a.Lineas.Count > 0 && a.Origen.Mes is not null)
            .OrderBy(a => a.Origen.Mes!.Value)
            .ThenBy(a => ordenHoja[a.Origen.Hoja])
            .ThenBy(a => aparicion[a.Clave])
            .ToList();

        var salida = new List<AsientoSalida>(ordenados.Count);
        var contadores = new Dictionary<DateTime, int>();
        var global = 0;
        foreach (var a in ordenados)
        {
            var fecha = a.Origen.Mes!.Value.UltimoDia;
            int numero;
            if (numeracion == NumeracionAsientos.CorrelativoGlobal) numero = ++global;
            else { contadores.TryGetValue(fecha, out var n); contadores[fecha] = numero = n + 1; }
            salida.Add(new AsientoSalida(numero, fecha, a));
        }
        return new PlanDeSalida { Asientos = salida };
    }
}
