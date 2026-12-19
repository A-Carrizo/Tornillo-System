using System.Globalization;
using Microsoft.Data.SqlClient;
using Tornillo.Core;
using Tornillo.Datos;

namespace Tornillo.App;

public static class Program
{
    public static readonly Icon Icono = new(typeof(Program).Assembly.GetManifestResourceStream("tornillo.ico")!);

    /// <summary>Configuración común de la interfaz; también la usa la herramienta de capturas.</summary>
    public static void Iniciar()
    {
        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var cultura = CultureInfo.GetCultureInfo("es-PY");
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = cultura;
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = cultura;
    }

    [STAThread]
    private static void Main()
    {
        Iniciar();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Tema.Avisar(null, $"Ocurrió un error inesperado.\n\nDetalle: {e.Exception.Message}", MessageBoxIcon.Error);

        if (Conectar() is not BaseDatos db) return;
        if (!new AccesoServicio(db).HayUsuarios() && !new PrimerInicioForm(db).Mostrar(null)) return;

        while (true)
        {
            Sesion? sesion;
            var comercio = new Servicios(db, new Sesion(0, "", "", "", false, [])).Configuracion.Leer().Nombre;
            using (var login = new LoginForm(db, comercio))
            {
                if (login.ShowDialog() != DialogResult.OK) return;
                sesion = login.Sesion;
            }
            using var principal = new PrincipalForm(new Servicios(db, sesion!));
            Application.Run(principal);
            if (!principal.CerroSesion) return;
        }
    }

    private static BaseDatos? Conectar()
    {
        var ajustes = AjustesLocales.Leer();
        string? error = null;
        if (ajustes is not null)
        {
            try
            {
                var db = new BaseDatos(ajustes.Cadena());
                db.Preparar();
                return db;
            }
            catch (Exception e) when (e is SqlException or ReglaNegocioException) { error = $"No se pudo conectar: {e.Message}"; }
        }
        var f = new ConexionForm(ajustes ?? new AjustesLocales(), error);
        return f.Mostrar(null) ? f.Db : null;
    }
}
