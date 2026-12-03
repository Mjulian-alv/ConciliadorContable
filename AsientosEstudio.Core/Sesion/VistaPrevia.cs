// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 1,2,3,5 - Lo que muestra la vista previa (maqueta 02): el árbol Mes → Hoja → Asiento con el peor estado de cada rama, y el filtro por estado.
namespace AsientosEstudio.Core;

public sealed record NodoHoja(string Hoja, int Asientos, EstadoVista Peor);
public sealed record NodoMes(Mes? Mes, int Asientos, EstadoVista Peor, IReadOnlyList<NodoHoja> Hojas);

public static class VistaPrevia
{
    /// <summary>
    /// El peor estado de un grupo, para el puntito de la rama: Error pesa más que Advertencia y esa más que OK. Los omitidos no cuentan salvo que todo el grupo esté omitido.
    /// </summary>
    public static EstadoVista Peor(IEnumerable<EstadoVista> estados)
    {
        var lista = estados.ToList();
        if (lista.Contains(EstadoVista.Error)) return EstadoVista.Error;
        if (lista.Contains(EstadoVista.Advertencia)) return EstadoVista.Advertencia;
        if (lista.Contains(EstadoVista.Ok)) return EstadoVista.Ok;
        return EstadoVista.Omitido;
    }

    /// <summary>
    /// Los meses en orden y, dentro de cada uno, las hojas en el orden del Excel (que es el de salida del TXT). El conteo es de asientos a REGISTRAR; los informativos y vacíos
    /// se ven al elegir el filtro «Omitido». Un asiento sin mes (M1) forma su propio grupo, al final, para que el error no quede escondido.
    /// </summary>
    public static IReadOnlyList<NodoMes> Arbol(ResultadoValidacion resultado, LibroLeido libro)
    {
        var ordenHoja = libro.Hojas.ToDictionary(h => h.Nombre, h => h.Orden);
        return resultado.Asientos
            .GroupBy(a => a.Origen.Mes)
            .OrderBy(g => g.Key is null ? 1 : 0).ThenBy(g => g.Key)
            .Select(g => new NodoMes(g.Key, g.Count(a => a.Registra), Peor(g.Select(a => a.Estado)),
                g.GroupBy(a => a.Origen.Hoja).OrderBy(h => ordenHoja.GetValueOrDefault(h.Key))
                    .Select(h => new NodoHoja(h.Key, h.Count(a => a.Registra), Peor(h.Select(a => a.Estado)))).ToList()))
            .ToList();
    }

    /// <summary>
    /// Los asientos de una rama (mes y, si se da, hoja), opcionalmente solo de un estado. SIN reordenar: <see cref="ResultadoValidacion.Asientos"/> ya viene en el orden del Excel (hoja por
    /// hoja y, dentro de cada una, de arriba hacia abajo), que es el orden de salida del TXT. Ordenar por fila los mezclaba entre hojas al ver un mes entero (se vio al probarlo en la web).
    /// </summary>
    public static IReadOnlyList<AsientoCalculado> Asientos(ResultadoValidacion resultado, Mes? mes, string? hoja = null, EstadoVista? estado = null) =>
        resultado.Asientos
            .Where(a => a.Origen.Mes == mes && (hoja is null || a.Origen.Hoja == hoja) && (estado is null || a.Estado == estado)).ToList();

    /// <summary>Cuántos asientos hay por estado (para los chips «OK 136 · Advertencia 4 · Error 0 · Omitido 38»).</summary>
    public static IReadOnlyDictionary<EstadoVista, int> ContarPorEstado(ResultadoValidacion resultado)
    {
        var d = Enum.GetValues<EstadoVista>().ToDictionary(e => e, _ => 0);
        foreach (var a in resultado.Asientos) d[a.Estado]++;
        return d;
    }

    /// <summary>«Nº en el TXT» de cada asiento que sale al archivo.</summary>
    public static IReadOnlyDictionary<ClaveAsiento, int> Numeros(PlanDeSalida plan) =>
        plan.Asientos.ToDictionary(a => a.Asiento.Clave, a => a.Numero);
}
