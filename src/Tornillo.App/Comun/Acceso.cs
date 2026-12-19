using Microsoft.Data.SqlClient;
using Tornillo.Core;
using Tornillo.Datos;
using static Tornillo.App.Tema;

namespace Tornillo.App;

/// <summary>Datos del servidor SQL. Prueba la conexión y prepara la base antes de aceptar.</summary>
public sealed class ConexionForm : Dialogo
{
    public BaseDatos? Db { get; private set; }

    public ConexionForm(AjustesLocales a, string? error = null) : base("Conexión a la base de datos")
    {
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        Nota("Indicá dónde está SQL Server. Si es esta misma computadora, dejá «localhost». Si la base no existe, se crea sola.");
        if (error is not null) Nota(error, Rojo);
        var servidor = Entrada("Servidor", a.Servidor);
        var nombre = Entrada("Base de datos", a.Base);
        var windows = Casilla("Usar mi cuenta de Windows", a.UsuarioSql == "");
        var usuario = Entrada("Usuario SQL", a.UsuarioSql);
        var clave = Entrada("Contraseña SQL", "", clave: true);
        void Habilitar() => usuario.Enabled = clave.Enabled = !windows.Checked;
        windows.CheckedChanged += (_, _) => Habilitar();
        Habilitar();
        Aceptar("Conectar", () =>
        {
            if (servidor.Text.Trim() == "" || nombre.Text.Trim() == "") throw new ReglaNegocioException("Completá el servidor y la base de datos.");
            if (!windows.Checked && usuario.Text.Trim() == "") throw new ReglaNegocioException("Completá el usuario SQL.");
            a.Servidor = servidor.Text.Trim();
            a.Base = nombre.Text.Trim();
            a.UsuarioSql = windows.Checked ? "" : usuario.Text.Trim();
            if (windows.Checked) a.PonerClave("");
            else if (clave.Text != "") a.PonerClave(clave.Text);
            var db = new BaseDatos(a.Cadena());
            try { db.Preparar(); }
            catch (SqlException e) { throw new ReglaNegocioException($"No se pudo conectar a «{a.Servidor}». Revisá el nombre, que SQL Server esté iniciado y los datos de acceso.\n\nDetalle: {e.Message}"); }
            a.Guardar();
            Db = db;
        });
    }
}

/// <summary>Primer arranque: se elige la contraseña del administrador (no hay una de fábrica).</summary>
public sealed class PrimerInicioForm : Dialogo
{
    public PrimerInicioForm(BaseDatos db) : base("Bienvenido a Tornillo-System")
    {
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        Nota("Es la primera vez que se usa esta base. Creá el usuario administrador: va a poder hacer todo y crear a los demás usuarios.");
        var nombre = Entrada("Nombre completo");
        var usuario = Entrada("Usuario", "admin", 50);
        var clave = Entrada("Contraseña", clave: true);
        var repetir = Entrada("Repetir contraseña", clave: true);
        var ejemplo = Casilla("Cargar productos y ventas de ejemplo", false);
        Nota("Los datos de ejemplo sirven para conocer el sistema. Para trabajar en serio, dejá la casilla sin marcar.");
        Aceptar("Crear y entrar", () =>
        {
            if (clave.Text != repetir.Text) throw new ReglaNegocioException("Las contraseñas no coinciden.");
            var acceso = new AccesoServicio(db);
            if (!acceso.HayUsuarios()) acceso.CrearPrimerAdministrador(usuario.Text, nombre.Text, clave.Text);
            if (ejemplo.Checked) DatosEjemplo.Cargar(db, acceso.Ingresar(usuario.Text, clave.Text), Imagenes.Ilustrar);
        });
    }
}

public sealed class LoginForm : Form
{
    public Sesion? Sesion { get; private set; }

    public LoginForm(BaseDatos db, string comercio)
    {
        Text = "Tornillo-System";
        Icon = Program.Icono;
        AutoScaleMode = AutoScaleMode.None;
        Font = Fuente();
        BackColor = Superficie;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new(P(720), P(430));

        var marca = new Panel { Dock = DockStyle.Left, Width = P(300), BackColor = Acero };
        marca.Paint += (_, e) =>
        {
            DibujarLogo(e.Graphics, new(P(105), P(105), P(90), P(90)), Color.FromArgb(240, 130, 50));
            var f = TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak;
            TextRenderer.DrawText(e.Graphics, "Tornillo-System", Fuente(18, true), new Rectangle(0, P(215), marca.Width, P(40)), Color.White, f);
            TextRenderer.DrawText(e.Graphics, comercio, Fuente(10.5f), new Rectangle(P(16), P(255), marca.Width - P(32), P(60)), Color.FromArgb(209, 213, 219), f);
        };

        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new(P(50), P(60), P(50), P(20)) };
        var usuario = new TextBox { Dock = DockStyle.Top, Font = Fuente(12), MaxLength = 50, Margin = new(0, 0, 0, P(12)) };
        var clave = new TextBox { Dock = DockStyle.Top, Font = Fuente(12), UseSystemPasswordChar = true, MaxLength = 100, Margin = new(0, 0, 0, P(6)) };
        var error = new Label { Dock = DockStyle.Top, Height = P(44), ForeColor = Rojo, Font = Fuente(9.5f) };
        var entrar = Boton("Ingresar", () =>
        {
            error.Text = "";
            try { Sesion = new AccesoServicio(db).Ingresar(usuario.Text, clave.Text); DialogResult = DialogResult.OK; }
            catch (ReglaNegocioException e) { error.Text = e.Message; clave.SelectAll(); clave.Focus(); }
        }, Estilo.Primario);
        entrar.AutoSize = false;
        entrar.Dock = DockStyle.Top;
        entrar.Height = P(42);
        entrar.Margin = new(0);
        var titulo = Texto("Iniciar sesión", 16, true);
        titulo.Margin = new(0, 0, 0, P(16));
        panel.Controls.AddRange([titulo, Texto("Usuario", color: TintaSuave), usuario, Texto("Contraseña", color: TintaSuave), clave, error, entrar]);
        foreach (Control c in panel.Controls) if (c is Label l && l != titulo && l != error) l.Margin = new(0, 0, 0, P(2));
        Controls.Add(panel);
        Controls.Add(marca);
        AcceptButton = entrar;
        Shown += (_, _) => usuario.Focus();
    }
}

public sealed class CambiarClaveForm : Dialogo
{
    public CambiarClaveForm(Servicios s) : base("Cambiar mi contraseña")
    {
        var actual = Entrada("Contraseña actual", clave: true);
        var nueva = Entrada("Contraseña nueva", clave: true);
        var repetir = Entrada("Repetir nueva", clave: true);
        Aceptar("Cambiar", () =>
        {
            if (nueva.Text != repetir.Text) throw new ReglaNegocioException("Las contraseñas nuevas no coinciden.");
            s.Usuarios.CambiarMiClave(actual.Text, nueva.Text);
            Avisar(this, "Contraseña cambiada.");
        });
    }
}
