using System;
using System.Windows.Forms;
using ConciliadorContable.Data;
using ConciliadorContable.Forms;

namespace ConciliadorContable
{
    internal static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            DatabaseHelper.InitializeDatabase();

            using var login = new FormLogin();
            if (login.ShowDialog() != DialogResult.OK)
                return;

            // Fecha: 03/12/2026 - TAREA: 00252 - Linea: 1 - Ya con el esquema inicializado y el usuario dentro, se registra la versión del programa en la base; si la base está más nueva se avisa antes de abrir el menú.
            Conciliador.Comun.VersionSistema.Registrar("Escritorio");
            if (Conciliador.Comun.VersionSistema.Aviso != null)
                MessageBox.Show(Conciliador.Comun.VersionSistema.Aviso, "Versión del sistema", MessageBoxButtons.OK, MessageBoxIcon.Warning);

            Application.Run(new FormMenuPrincipal());
        }
    }
}