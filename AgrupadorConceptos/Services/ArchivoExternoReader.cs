using Conciliador.Comun.Services;
// Fecha: 13/10/2026 - TAREA: 00083 - Linea: 1 - Operar sobre días tipados evita reinterpretaciones culturales.
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using AgrupadorConceptos.Models;
using ExcelDataReader;

namespace AgrupadorConceptos.Services
{
    /// <summary>
    /// Lectura del archivo externo (el listado del sistema propio) que se concilia
    /// contra el extracto bancario. Acepta Excel o CSV; las columnas se ubican por
    /// nombre aproximado (contiene "fecha" / "importe" / "concepto").
    /// </summary>
    public static class ArchivoExternoReader
    {
        /// <exception cref="InvalidOperationException">
        /// Falta alguna de las columnas Fecha, Importe o Concepto.
        /// </exception>
        public static List<ConciliacionItemExterno> Leer(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            // Fecha: 10/12/2026 - TAREA: 00268 - Linea: 8 - El CSV se decodifica detectando la codificación (UTF-8 o Windows-1252), no siempre como UTF-8
            if (ext == ".csv") return LeerCsv(LineasCsv(File.ReadAllBytes(path)), path);
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read);
            return LeerExcel(stream, path);
        }

        // Fecha: 14/10/2026 - TAREA: 00097 - Linea: 4 - El archivo que llega del navegador se lee desde un flujo; el nombre sólo se usa para informar las filas con fecha inválida.
        public static List<ConciliacionItemExterno> Leer(Stream contenido, string extension, string nombreArchivo)
        {
            if (string.Equals(extension, ".csv", StringComparison.OrdinalIgnoreCase))
            {
                // Fecha: 10/12/2026 - TAREA: 00268 - Linea: 8 - Mismo criterio de codificación que el archivo en disco
                using var copia = new MemoryStream(); contenido.CopyTo(copia);
                return LeerCsv(LineasCsv(copia.ToArray()), nombreArchivo);
            }
            return LeerExcel(contenido, nombreArchivo);
        }

        // Fecha: 10/12/2026 - TAREA: 00268 - Linea: 8 - Un CSV exportado por Excel o por el ERP suele venir en Windows-1252: leído como UTF-8 rompía eñes y acentos (p. ej. MONTAÑO salía con un carácter roto).
        // Se prueba UTF-8 estricto (con o sin BOM) y, si los bytes no lo son, se decodifica como Windows-1252.
        private static string[] LineasCsv(byte[] bytes)
        {
            string texto;
            try { texto = new System.Text.UTF8Encoding(false, true).GetString(bytes); }
            catch (System.Text.DecoderFallbackException)
            {
                System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
                texto = System.Text.Encoding.GetEncoding(1252).GetString(bytes);
            }
            texto = texto.TrimStart((char)0xFEFF);
            var lineas = texto.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None).ToList();
            if (lineas.Count > 0 && lineas[^1].Length == 0) lineas.RemoveAt(lineas.Count - 1); // como ReadLine: el salto final no genera una línea vacía
            return lineas.ToArray();
        }

        private static List<ConciliacionItemExterno> LeerExcel(Stream stream, string path)
        {
            var result = new List<ConciliacionItemExterno>();
            var incidencias = new List<IncidenciaFechaImportacion>();

            using var reader = ExcelReaderFactory.CreateReader(stream);
            var ds = reader.AsDataSet(new ExcelDataSetConfiguration
            { ConfigureDataTable = _ => new ExcelDataTableConfiguration { UseHeaderRow = true } });

            var table = ds.Tables[0];
            int iF = BuscarColumna(table, "fecha");
            int iI = BuscarColumna(table, "importe");
            int iD = BuscarColumna(table, "concepto");
            // Fecha: 10/12/2026 - TAREA: 00268 - Linea: 9 - Columna opcional «Usuario» del ERP: se guarda y se exporta con el resultado
            int iU = BuscarColumna(table, "usuario");

            if (iF < 0 || iI < 0 || iD < 0)
                throw new InvalidOperationException("El archivo debe tener columnas Fecha, Importe y Concepto.");

            int fila=1;
            foreach (DataRow row in table.Rows)
            {
                fila++;
                if (row[iI] == DBNull.Value) continue;
                if (!FechaBancariaParser.TryParse(row[iF],out var fecha)) { incidencias.Add(FechasImportacionException.Incidencia(path,table.TableName,fila,row[iF])); continue; }
                result.Add(new ConciliacionItemExterno
                {
                    // Fecha: 08/10/2026 - TAREA: 00076 - Linea: 2, 3, 4 - Las celdas tipadas no deben pasar por la cultura de Windows antes de conciliar.
                    Fecha   = fecha,
                    Importe = row[iI] is double or float or decimal or int or long
                        ? Math.Abs(Convert.ToDecimal(row[iI], CultureInfo.InvariantCulture))
                        : ParseImporte(row[iI]?.ToString()),
                    Detalle = row[iD]?.ToString()?.Trim(),
                    Usuario = iU < 0 || row[iU] == DBNull.Value ? null : row[iU]?.ToString()?.Trim()
                });
            }
            if(incidencias.Count>0) throw new FechasImportacionException(incidencias);
            return result;
        }

        private static List<ConciliacionItemExterno> LeerCsv(string[] lines, string path)
        {
            var result = new List<ConciliacionItemExterno>();
            var incidencias = new List<IncidenciaFechaImportacion>();
            if (lines.Length < 2) return result;

            char sep = lines[0].Contains(';') ? ';' : ',';
            var headers = lines[0].Split(sep);
            int iF = BuscarColumnaArr(headers, "fecha");
            int iI = BuscarColumnaArr(headers, "importe");
            int iD = BuscarColumnaArr(headers, "concepto");
            // Fecha: 10/12/2026 - TAREA: 00268 - Linea: 9 - Columna opcional «Usuario» del ERP
            int iU = BuscarColumnaArr(headers, "usuario");

            if (iF < 0 || iI < 0 || iD < 0)
                throw new InvalidOperationException("El archivo CSV debe tener columnas Fecha, Importe y Concepto.");

            for (int i = 1; i < lines.Length; i++)
            {
                if(string.IsNullOrWhiteSpace(lines[i])) continue;
                var cols = lines[i].Split(sep);
                if (cols.Length <= Math.Max(iF, Math.Max(iI, iD))) continue;
                if (!FechaBancariaParser.TryParse(cols[iF],out var fecha)) { incidencias.Add(FechasImportacionException.Incidencia(path,null,i+1,cols[iF])); continue; }
                result.Add(new ConciliacionItemExterno
                {
                    Fecha   = fecha,
                    Importe = ParseImporte(cols[iI]),
                    Detalle = cols[iD].Trim(),
                    Usuario = iU < 0 || iU >= cols.Length ? null : cols[iU].Trim()
                });
            }
            if(incidencias.Count>0) throw new FechasImportacionException(incidencias);
            return result;
        }

        private static int BuscarColumna(DataTable table, string nombre) =>
            Enumerable.Range(0, table.Columns.Count)
                .FirstOrDefault(i => table.Columns[i].ColumnName.Trim()
                    .IndexOf(nombre, StringComparison.OrdinalIgnoreCase) >= 0, -1);

        private static int BuscarColumnaArr(string[] headers, string nombre) =>
            Array.FindIndex(headers, h => h.Trim().IndexOf(nombre, StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>
        /// Devuelve el importe en valor absoluto: el signo lo aporta el movimiento del
        /// extracto, acá solo interesa la magnitud para emparejar.
        /// Ojo: no es intercambiable con el parseo de importes de la importación de
        /// extractos, que sí conserva el signo.
        /// </summary>
        // Fecha: 08/10/2026 - TAREA: 00076 - Linea: 2, 3 - Una coma argentina es decimal aun si la cultura del equipo es inglesa.
        private static decimal ParseImporte(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return 0;
            s = s.Replace("$", "").Replace(" ", "").Trim();
            var cultura = s.Contains(',') ? new CultureInfo("es-AR") : CultureInfo.InvariantCulture;
            if (decimal.TryParse(s, NumberStyles.Number | NumberStyles.AllowLeadingSign, cultura, out var v)) return Math.Abs(v);
            throw new FormatException($"Importe externo no válido: '{s}'.");
        }
    }
}
