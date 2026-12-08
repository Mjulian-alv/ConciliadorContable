// Fecha: 08/12/2026 - TAREA: 00265 - Linea: 2 - El match de texto libre arranca donde arranca una palabra
// El caso que las motiva: la regla «Iva» de GALICIA pegó dentro de «COOPERATIVA AGRICOLA MIXTA DE».
// No usan base: el matcher recibe el diccionario armado.
using AgrupadorConceptos.Services;

static class HomologacionMatcherTests
{
    static void Check(bool ok, string mensaje = "Condición falsa") { if (!ok) throw new Exception(mensaje); }

    // El diccionario real viene ordenado por ValorOriginal DESC (ver HomologacionStorage.ObtenerDiccionario):
    // con varias claves candidatas gana la primera, así que las pruebas lo arman igual.
    static Dictionary<string, string> Dic(params (string Clave, string Concepto)[] reglas) =>
        reglas.OrderByDescending(r => r.Clave, StringComparer.Ordinal)
              .ToDictionary(r => r.Clave, r => r.Concepto, StringComparer.OrdinalIgnoreCase);

    public static void Run(Action<string, Action> test)
    {
        test("Matcher: una clave no homologa por adentro de una palabra", () =>
        {
            var dic = Dic(("Iva", "IVA 21"), ("Transf. A Proveedores", "PROVEEDORES"));
            Check(HomologacionMatcher.Resolver(dic, "COOPERATIVA AGRICOLA MIXTA DE", false) == null, "«Iva» pegó dentro de «COOPERATIVA»");
            Check(HomologacionMatcher.Resolver(dic, "Rivadavia 1234", false) == null, "«Iva» pegó dentro de «Rivadavia»");
            Check(HomologacionMatcher.Resolver(dic, "Transf. A Proveedores", false) == "PROVEEDORES", "La regla que sí corresponde");
        });

        test("Matcher: la clave sigue homologando cuando arranca palabra", () =>
        {
            var dic = Dic(("Iva", "IVA 21"), ("Percep. Iva", "IVA PERCEPCION"));
            Check(HomologacionMatcher.Resolver(dic, "Iva", false) == "IVA 21", "Texto igual a la clave");
            Check(HomologacionMatcher.Resolver(dic, "Iva 21 s/comisiones", false) == "IVA 21", "Clave al principio");
            Check(HomologacionMatcher.Resolver(dic, "Debito Iva", false) == "IVA 21", "Clave después de un espacio");
            Check(HomologacionMatcher.Resolver(dic, "Percep. Iva", false) == "IVA PERCEPCION", "Gana la clave más específica por el orden del diccionario");
        });

        test("Matcher: el borde se exige sólo al principio, no al final", () =>
        {
            // SANTANDER tiene «Antoniaz» como prefijo deliberado de «ANTONIAZZI».
            var dic = Dic(("Antoniaz", "TRANSF ANTONIAZZI"), ("Comision", "COMISIONES"));
            Check(HomologacionMatcher.Resolver(dic, "Credito ANTONIAZZI HNOS S. A.", false) == "TRANSF ANTONIAZZI", "Prefijo de palabra");
            Check(HomologacionMatcher.Resolver(dic, "Comisiones varias", false) == "COMISIONES", "Clave que es prefijo del texto");
        });

        test("Matcher: cambiar de clase es borde, para que la clave pegada a un número siga resolviendo", () =>
        {
            // SANTANDER pega la razón social justo después del número de operación, sin separador.
            var dic = Dic(("american express arge", "TARJETA CORPORATIVA"), ("10401", "SELLADO"));
            Check(HomologacionMatcher.Resolver(dic, "Servicios de pago - 260428078american express arge", false) == "TARJETA CORPORATIVA", "Letra pegada a dígito");
            Check(HomologacionMatcher.Resolver(dic, "Imp. 10401 ley", false) == "SELLADO", "Clave numérica separada");
            Check(HomologacionMatcher.Resolver(dic, "Imp. 110401 ley", false) == null, "Clave numérica adentro de otro número");
        });

        test("Matcher: una clave que arranca con separador no exige borde", () =>
        {
            // Los CUIT de MACRO se cargaron con el guion adelante: «-30554188989».
            var dic = Dic(("-30554188989", "PROVEEDORES"));
            Check(HomologacionMatcher.Resolver(dic, "Pago 123-30554188989", false) == "PROVEEDORES", "Clave con guion adelante");
        });

        // Fecha: 08/12/2026 - TAREA: 00265 - Linea: 2 - Revisión 1, hallazgo 3
        test("Matcher: el acento descompuesto no abre un borde donde no lo hay", () =>
        {
            var dic = Dic(("VA", "IVA 21"));
            Check(HomologacionMatcher.Resolver(dic, "COOPERATÍVA AGRICOLA", false) == null, "La tilde combinante dejó entrar la clave");
            Check(HomologacionMatcher.Resolver(dic, "COOPERATÍVA AGRICOLA", false) == null, "La misma palabra con la letra compuesta");
            Check(HomologacionMatcher.Resolver(dic, "Pago VA 100", false) == "IVA 21", "La clave separada sigue resolviendo");
        });

        // Fecha: 08/12/2026 - TAREA: 00265 - Linea: 1 - Revisión 1, hallazgo 2
        test("Matcher: una regla que apunta al sentinela no cuenta como match", () =>
        {
            var mov = new AgrupadorConceptos.Models.MovimientoProcesado
            {
                ConceptoOriginal = "Transf. A Proveedores",
                ConceptoEstandar = AgrupadorConceptos.Models.ConceptosBancarios.PendienteHomologar,
                ConceptoFinal = "",
                CuentaFinal = ""
            };
            var dic = Dic(("Transf. A Proveedores", AgrupadorConceptos.Models.ConceptosBancarios.PendienteHomologar));
            var cuentas = new Dictionary<string, string> { [AgrupadorConceptos.Models.ConceptosBancarios.PendienteHomologar] = "9.99.99.999" };

            Check(!HomologacionMatcher.AplicarA(mov, false, dic, cuentas), "No hay nada que escribir");
            Check(mov.ConceptoEstandar == AgrupadorConceptos.Models.ConceptosBancarios.PendienteHomologar, "El estándar no cambia");
            Check(mov.ConceptoFinal == "", "El final no se llena con el sentinela");
            Check(mov.CuentaFinal == "", "Tampoco se le asigna cuenta");
        });

        test("Matcher: el perfil de código sigue exigiendo igualdad exacta", () =>
        {
            var dic = Dic(("154", "COMISIONES"));
            Check(HomologacionMatcher.Resolver(dic, "154", true) == "COMISIONES", "Código exacto");
            Check(HomologacionMatcher.Resolver(dic, "1541", true) == null, "Código que contiene a otro");
        });
    }
}
