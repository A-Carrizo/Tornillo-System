using static Tornillo.App.Tema;

namespace Tornillo.App;

/// <summary>Ventana base: campos en columna, botones abajo. Aceptar solo cierra si la acción salió bien.</summary>
public class Dialogo : Form
{
    protected readonly TableLayoutPanel Cuerpo = new() { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new(P(20), P(16), P(20), P(8)) };
    protected readonly FlowLayoutPanel Botones = new() { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new(P(12), P(10), P(12), P(8)), BackColor = Fondo };
    private readonly int _anchoCampo;

    public Dialogo(string titulo, int anchoCampo = 300)
    {
        _anchoCampo = anchoCampo;
        Text = titulo;
        AutoScaleMode = AutoScaleMode.None;
        Font = Fuente();
        BackColor = Superficie;
        ForeColor = Tinta;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Cuerpo.ColumnStyles.Add(new(SizeType.AutoSize));
        Cuerpo.ColumnStyles.Add(new(SizeType.Percent, 100));
        Controls.Add(Cuerpo);
        Controls.Add(Botones);
    }

    public C Campo<C>(string etiqueta, C control) where C : Control
    {
        control.Width = control is CheckBox ? control.Width : P(_anchoCampo);
        control.Margin = new(0, P(5), 0, P(5));
        control.Font = Fuente();
        if (control is CheckBox c) c.AutoSize = true;
        var l = Texto(etiqueta);
        l.Anchor = AnchorStyles.Left;
        l.Margin = new(0, P(5), P(14), P(5));
        Cuerpo.Controls.Add(l);
        Cuerpo.Controls.Add(control);
        return control;
    }

    public TextBox Entrada(string etiqueta, string? valor = "", int maximo = 100, bool clave = false) =>
        Campo(etiqueta, new TextBox { Text = valor, MaxLength = maximo, UseSystemPasswordChar = clave });

    public CheckBox Casilla(string texto, bool valor) => Campo("", new CheckBox { Text = texto, Checked = valor });

    public void Nota(string texto, Color? color = null)
    {
        var l = Texto(texto, 9, color: color ?? TintaSuave);
        l.MaximumSize = new(P(_anchoCampo + 130), 0);
        Cuerpo.Controls.Add(l);
        Cuerpo.SetColumnSpan(l, 2);
    }

    public Button Aceptar(string texto, Action accion)
    {
        var ok = Boton(texto, () => { accion(); DialogResult = DialogResult.OK; }, Estilo.Primario);
        var no = Boton("Cancelar", () => DialogResult = DialogResult.Cancel);
        Botones.Controls.Add(ok);
        Botones.Controls.Add(no);
        AcceptButton = ok;
        CancelButton = no;
        return ok;
    }

    /// <summary>Muestra la ventana y la libera. Devuelve true si se aceptó.</summary>
    public bool Mostrar(IWin32Window? dueño)
    {
        using (this) return ShowDialog(dueño) == DialogResult.OK;
    }
}

/// <summary>Base de las pantallas del menú: barra de acciones arriba y contenido abajo.</summary>
public class Vista : UserControl
{
    protected readonly Tornillo.Datos.Servicios S;
    protected readonly FlowLayoutPanel Barra = new() { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new(0, 0, 0, P(8)) };
    protected readonly Panel Contenido = new() { Dock = DockStyle.Fill };

    public Vista(Tornillo.Datos.Servicios s)
    {
        S = s;
        AutoScaleMode = AutoScaleMode.None;
        Font = Fuente();
        BackColor = Fondo;
        Dock = DockStyle.Fill;
        Padding = new(P(20), P(16), P(20), P(16));
        Controls.Add(Contenido);
        Controls.Add(Barra);
    }

    /// <summary>Se llama cada vez que la pantalla se muestra.</summary>
    public virtual void Actualizar() { }

    /// <summary>Importe que el conversor muestra al abrirse desde esta pantalla.</summary>
    public virtual decimal ImporteParaConvertir => 0;

    protected bool Puede(string permiso) => S.Sesion.Tiene(permiso);

    protected Button? Accion(string texto, Action accion, Estilo estilo = Estilo.Normal, string? permiso = null)
    {
        if (permiso is not null && !Puede(permiso)) return null;
        var b = Boton(texto, accion, estilo);
        Barra.Controls.Add(b);
        return b;
    }

    protected C Filtro<C>(C control, int ancho) where C : Control
    {
        control.Width = P(ancho);
        control.Font = Fuente();
        control.Margin = new(0, P(5), P(10), P(4));
        Barra.Controls.Add(control);
        return control;
    }

    /// <summary>Buscador que espera a que se deje de escribir antes de consultar.</summary>
    protected TextBox Buscador(string ayuda, Action buscar, int ancho = 280)
    {
        var t = Filtro(new TextBox { PlaceholderText = ayuda }, ancho);
        var reloj = new System.Windows.Forms.Timer { Interval = 250 };
        reloj.Tick += (_, _) => { reloj.Stop(); Intentar(this, buscar); };
        t.TextChanged += (_, _) => { reloj.Stop(); reloj.Start(); };
        Disposed += (_, _) => reloj.Dispose();
        return t;
    }

    protected (DateTimePicker Desde, DateTimePicker Hasta) Fechas(Action buscar, int diasAtras = 30)
    {
        Barra.Controls.Add(Etiqueta("Desde"));
        var d = Filtro(new DateTimePicker { Format = DateTimePickerFormat.Short, Value = DateTime.Today.AddDays(-diasAtras) }, 120);
        Barra.Controls.Add(Etiqueta("Hasta"));
        var h = Filtro(new DateTimePicker { Format = DateTimePickerFormat.Short, Value = DateTime.Today }, 120);
        d.ValueChanged += (_, _) => Intentar(this, buscar);
        h.ValueChanged += (_, _) => Intentar(this, buscar);
        return (d, h);
    }

    protected static Label Etiqueta(string t) { var l = Texto(t, color: TintaSuave); l.Margin = new(0, P(8), P(6), 0); return l; }

    /// <summary>Marco blanco con borde fino y título opcional.</summary>
    public static Panel Tarjeta(Control contenido, string? titulo = null)
    {
        var p = new Panel { Dock = DockStyle.Fill, BackColor = Superficie, Padding = new(P(1)), Margin = new(0) };
        p.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, p.ClientRectangle, Borde, ButtonBorderStyle.Solid);
        p.Resize += (_, _) => p.Invalidate();
        contenido.Dock = DockStyle.Fill;
        p.Controls.Add(contenido);
        if (titulo is not null)
            p.Controls.Add(new Label { Text = titulo, Dock = DockStyle.Top, Height = P(38), Padding = new(P(10), 0, 0, 0), TextAlign = ContentAlignment.MiddleLeft, Font = Fuente(10.5f, true), UseMnemonic = false });
        return p;
    }

    /// <summary>Reparte controles en columnas con proporciones.</summary>
    public static TableLayoutPanel Columnas(params (Control Control, float Peso)[] partes)
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = partes.Length, RowCount = 1 };
        t.RowStyles.Add(new(SizeType.Percent, 100));
        for (var i = 0; i < partes.Length; i++)
        {
            t.ColumnStyles.Add(new(SizeType.Percent, partes[i].Peso));
            partes[i].Control.Dock = DockStyle.Fill;
            partes[i].Control.Margin = new(i == 0 ? 0 : P(12), 0, 0, 0);
            t.Controls.Add(partes[i].Control, i, 0);
        }
        return t;
    }

    public static TableLayoutPanel Filas(params (Control Control, SizeType Tipo, float Alto)[] partes)
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = partes.Length };
        t.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (var i = 0; i < partes.Length; i++)
        {
            t.RowStyles.Add(new(partes[i].Tipo, partes[i].Tipo == SizeType.Absolute ? P((int)partes[i].Alto) : partes[i].Alto));
            partes[i].Control.Dock = DockStyle.Fill;
            partes[i].Control.Margin = new(0, i == 0 ? 0 : P(12), 0, 0);
            t.Controls.Add(partes[i].Control, 0, i);
        }
        return t;
    }

    protected static string? ElegirDestino(string nombre, string filtro)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) nombre = nombre.Replace(c, '-');
        using var d = new SaveFileDialog { FileName = nombre, Filter = filtro };
        return d.ShowDialog() == DialogResult.OK ? d.FileName : null;
    }

    public static void AbrirArchivo(string ruta) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ruta) { UseShellExecute = true })?.Dispose();
}
