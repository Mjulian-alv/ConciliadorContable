// Fecha: 09/12/2026 - TAREA: 00268 - Linea: 3 - Elegir el concepto estándar que pasa a ser el concepto final de los movimientos seleccionados (maqueta 05-externa-escritorio-dialogo)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using AgrupadorConceptos.Models;

namespace AgrupadorConceptos
{
    /// <summary>
    /// Pide el concepto estándar de destino y muestra, antes de aplicar, la cuenta final que va a quedar en los movimientos.
    /// Sin Designer, como <see cref="NombreSesionDialog"/>: son cuatro controles.
    /// </summary>
    public class CambiarConceptoDialog : Form
    {
        private readonly ComboBox _cmbConcepto;
        private readonly Label _lblCuenta;
        private readonly Label _lblSesion;
        private readonly Button _btnAplicar;
        private readonly Func<ConceptoEstandarListado, bool> _enSesion;

        /// <summary>Concepto elegido; sólo es válido si el diálogo cerró con OK.</summary>
        public ConceptoEstandarListado Concepto => _cmbConcepto.SelectedItem as ConceptoEstandarListado;

        public CambiarConceptoDialog(int cantidad, IReadOnlyList<ConceptoEstandarListado> conceptos,
            Func<ConceptoEstandarListado, bool> enSesion)
        {
            _enSesion = enSesion;
            Text            = "Cambiar concepto…";
            ClientSize      = new Size(520, 250);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox     = false;
            MinimizeBox     = false;
            StartPosition   = FormStartPosition.CenterParent;

            var lblCantidad = new Label
            {
                Text = $"{cantidad} movimiento(s) pendiente(s) del extracto.",
                Location = new Point(12, 12), AutoSize = true
            };
            var lbl = new Label { Text = "Concepto estándar existente:", Location = new Point(12, 40), AutoSize = true };
            _cmbConcepto = new ComboBox
            {
                Location = new Point(12, 60), Width = 496, DropDownStyle = ComboBoxStyle.DropDownList,
                DisplayMember = nameof(ConceptoEstandarListado.Nombre)
            };
            _lblCuenta = new Label
            {
                Location = new Point(12, 96), Size = new Size(496, 80), BorderStyle = BorderStyle.FixedSingle,
                Padding = new Padding(6), BackColor = Color.FromArgb(237, 245, 247)
            };
            _lblSesion = new Label { Location = new Point(12, 182), Size = new Size(496, 30), ForeColor = Color.DimGray };
            _btnAplicar = new Button
            { Text = "Aplicar", Location = new Point(352, 215), Size = new Size(75, 26), Enabled = false,
              DialogResult = DialogResult.OK };
            var btnCancelar = new Button
            { Text = "Cancelar", Location = new Point(433, 215), Size = new Size(75, 26), DialogResult = DialogResult.Cancel };

            // Se agrega al final del enlace para que el cambio de selección ya vea los controles de arriba.
            _cmbConcepto.Items.AddRange(conceptos.Cast<object>().ToArray());
            _cmbConcepto.SelectedIndexChanged += (s, e) => ActualizarVista();
            ActualizarVista();

            AcceptButton = _btnAplicar;
            CancelButton = btnCancelar;
            Controls.AddRange(new Control[] { lblCantidad, lbl, _cmbConcepto, _lblCuenta, _lblSesion, _btnAplicar, btnCancelar });
        }

        private void ActualizarVista()
        {
            var c = Concepto;
            _btnAplicar.Enabled = c != null;
            if (c == null)
            {
                _lblCuenta.Text = "Elegí un concepto para ver la cuenta final que queda.";
                _lblSesion.Text = "";
                return;
            }
            string cuenta = c.RequiereValidacion ? "(vacía: el concepto requiere validación)"
                : c.IdCuentaContable.HasValue ? $"{c.Cuenta} · {c.DescripcionCuenta}"
                : "(vacía: el concepto no tiene cuenta)";
            _lblCuenta.Text = $"Cuenta final al aplicar: {cuenta}\r\n" +
                "La cuenta elegida reemplaza la cuenta anterior. Si estaba vacía, se completa.\r\n" +
                "Si el concepto elegido requiere validación o no tiene cuenta, la cuenta final queda vacía.";
            _lblSesion.Text = _enSesion(c) ? ""
                : $"«{c.Nombre}» no está entre los conceptos de esta sesión. Los movimientos pasarán a «Resto del extracto».";
        }
    }
}
