// Fecha: 05/09/2026 - TAREA: 00021 - Linea: 3 - Mantenimiento de la cuenta de cada concepto estandar
using System;
using System.Drawing;
using System.Windows.Forms;
using AgrupadorConceptos.Data;
using AgrupadorConceptos.Models;
using Telerik.WinControls.UI;

namespace AgrupadorConceptos
{
    /// <summary>
    /// Único mantenimiento de bancos.ConceptosEstandar que existe: sólo asigna/cambia/quita
    /// la cuenta contable. Renombrar o borrar conceptos sigue fuera de alcance (se crean al
    /// vuelo desde HomologarForm, como siempre).
    /// </summary>
    public partial class GestionConceptosEstandarForm : Form
    {
        // Fecha: 09/12/2026 - TAREA: 00268 - Linea: 1 - Revisión 1 (hallazgo 1): marcar o desmarcar es una decisión de cuentas, no de homologaciones
        // El módulo no conoce a los usuarios: el host informa si el usuario actual puede cambiar la marca. Sin host que lo diga, se niega (falla cerrado).
        public static Func<bool>? PuedeCambiarMarcaValidacion { get; set; }

        public GestionConceptosEstandarForm()
        {
            InitializeComponent();
            Icon = AppIcon.GetIcon();
            Load += (s, e) => CargarDatos();
        }

        private void CargarDatos()
        {
            dgvConceptos.DataSource = null;
            dgvConceptos.DataSource = HomologacionStorage.ObtenerListadoConceptosEstandar();
            ConfigurarGrilla();
        }

        private void ConfigurarGrilla()
        {
            OcultarColumna("Id");
            OcultarColumna("IdCuentaContable");
            OcultarColumna("Cuenta");
            OcultarColumna("DescripcionCuenta");

            RenombrarColumna("Nombre", "Concepto estándar");
            RenombrarColumna("CuentaDisplay", "Cuenta contable");
            RenombrarColumna("Movimientos", "Movimientos");
            // Fecha: 09/12/2026 - TAREA: 00268 - Linea: 1 - Columna «Requiere validación» (maqueta 02-conceptos-estandar-escritorio)
            // Va entre la cuenta y los movimientos (la cuenta se mueve delante de la marca). La grilla es de sólo lectura: el cambio lo hace dgvConceptos_CellClick.
            RenombrarColumna("RequiereValidacion", "Requiere validación");
            var colValidacion = dgvConceptos.Columns["RequiereValidacion"];
            var colCuenta = dgvConceptos.Columns["CuentaDisplay"];
            if (colValidacion != null && colCuenta != null)
                dgvConceptos.Columns.Move(colCuenta.Index, colValidacion.Index);

            var colMovimientos = dgvConceptos.Columns["Movimientos"];
            if (colMovimientos != null)
            {
                colMovimientos.TextAlignment = ContentAlignment.MiddleRight;
                colMovimientos.MaxWidth = 120;
            }
        }

        private void OcultarColumna(string nombre)
        {
            var col = dgvConceptos.Columns[nombre];
            if (col != null) col.IsVisible = false;
        }

        private void RenombrarColumna(string nombre, string titulo)
        {
            var col = dgvConceptos.Columns[nombre];
            if (col != null) col.HeaderText = titulo;
        }

        private void btnAsignarCuenta_Click(object sender, EventArgs e) => AsignarCuentaAFilaSeleccionada();

        private void dgvConceptos_DoubleClick(object sender, EventArgs e)
        {
            // Fecha: 09/12/2026 - TAREA: 00268 - Linea: 1 - Doble clic sobre el check no abre «Asignar cuenta»: son dos clics de marca
            if (dgvConceptos.CurrentColumn?.Name == "RequiereValidacion") return;
            AsignarCuentaAFilaSeleccionada();
        }

        // Fecha: 09/12/2026 - TAREA: 00268 - Linea: 1 - Marcar o desmarcar «requiere validación»
        /// <summary>
        /// Un clic en el check invierte la marca y la guarda. No toca los movimientos ya importados: rige de ahora en más.
        /// El historial de conceptos lo escribe el trigger (origen «Concepto estándar» y el usuario del proceso).
        /// </summary>
        private void dgvConceptos_CellClick(object sender, GridViewCellEventArgs e)
        {
            if (e.Column?.Name != "RequiereValidacion" || e.Row?.DataBoundItem is not ConceptoEstandarListado fila) return;
            // Fecha: 09/12/2026 - TAREA: 00268 - Linea: 1 - Revisión 1 (hallazgo 1): exige el permiso de cuentas contables, igual que la web
            if (PuedeCambiarMarcaValidacion?.Invoke() != true)
            {
                MessageBox.Show("Cambiar la marca «Requiere validación» necesita el permiso de Cuentas Contables.", "Atención", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try
            {
                HomologacionStorage.ActualizarRequiereValidacion(fila.Id, !fila.RequiereValidacion);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"No se pudo guardar la marca de «{fila.Nombre}»: {ex.Message}", "Atención",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            int id = fila.Id;
            CargarDatos();
            // El rebind pierde la fila actual: se vuelve a posicionar para que se vea cuál cambió.
            foreach (var row in dgvConceptos.Rows)
                if (row.DataBoundItem is ConceptoEstandarListado f && f.Id == id) { row.IsCurrent = true; break; }
        }

        private void AsignarCuentaAFilaSeleccionada()
        {
            if (dgvConceptos.CurrentRow?.DataBoundItem is not ConceptoEstandarListado fila)
            {
                MessageBox.Show("Seleccione un concepto.", "Atención", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using var dlg = new AsignarCuentaConceptoDialog(fila);
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            HomologacionStorage.ActualizarCuentaConcepto(fila.Id, dlg.IdCuentaContable);
            CargarDatos();
        }
    }
}
