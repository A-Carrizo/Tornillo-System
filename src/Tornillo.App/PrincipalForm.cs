using Tornillo.Core;
using Tornillo.Datos;
using static Tornillo.App.Tema;

namespace Tornillo.App;

/// <summary>Ventana principal: menú lateral según permisos y la pantalla elegida a la derecha.</summary>
public sealed class PrincipalForm : Form
{
    private sealed record Opcion(string Titulo, Func<Servicios, Vista> Crear, params string[] Permisos);

    private static readonly Opcion[] Opciones =
    [
        new("Inicio", s => new InicioVista(s)),
        new("Vender", s => new VenderVista(s), Permisos.VentasCrear),
        new("Caja", s => new CajaVista(s), Permisos.CajaOperar),
        new("Productos", s => new ProductosVista(s), Permisos.ProductosVer, Permisos.ProductosEditar),
        new("Movimientos", s => new MovimientosVista(s), Permisos.StockVer),
        new("Ventas", s => new VentasVista(s), Permisos.VentasVer),
        new("Clientes", s => new ClientesVista(s), Permisos.ClientesGestionar, Permisos.ClientesCobrar),
        new("Compras", s => new ComprasVista(s), Permisos.ComprasGestionar, Permisos.ComprasRecibir),
        new("Proveedores", s => new ProveedoresVista(s), Permisos.ProveedoresGestionar),
        new("Reportes", s => new ReportesVista(s), Permisos.ReportesVer),
        new("Usuarios", s => new UsuariosVista(s), Permisos.UsuariosGestionar),
        new("Auditoría", s => new AuditoriaVista(s), Permisos.AuditoriaVer),
        new("Configuración", s => new ConfiguracionVista(s), Permisos.ConfigGestionar),
    ];

    private readonly Servicios _s;
    private readonly Panel _zona = new() { Dock = DockStyle.Fill, BackColor = Fondo };
    private readonly Label _titulo = new() { Dock = DockStyle.Fill, Font = Fuente(16, true), ForeColor = Tinta, BackColor = Superficie, Padding = new(P(20), 0, 0, 0), TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _cotizacion = new() { AutoSize = true, Font = Fuente(10), ForeColor = TintaSuave, Margin = new(0, P(8), P(14), 0), UseMnemonic = false };
    private readonly Dictionary<string, Vista> _vistas = [];
    private readonly Dictionary<string, Button> _botones = [];

    public bool CerroSesion { get; private set; }
    public IEnumerable<string> Disponibles => _botones.Keys;
    public Vista? Actual { get; private set; }

    public PrincipalForm(Servicios s)
    {
        _s = s;
        Text = $"Tornillo-System — {s.Sesion.Nombre}";
        Icon = Program.Icono;
        AutoScaleMode = AutoScaleMode.None;
        Font = Fuente();
        MinimumSize = new(P(1080), P(680));
        Size = new(P(1320), P(800));
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        KeyPreview = true;

        var lateral = new Panel { Dock = DockStyle.Left, Width = P(200), BackColor = Acero };
        var lista = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new(0, P(6), 0, 0) };
        foreach (var op in Opciones.Where(o => o.Permisos.Length == 0 || s.Sesion.TieneAlguno(o.Permisos)))
        {
            var b = BotonMenu(op.Titulo, () => Ir(op.Titulo));
            _botones[op.Titulo] = b;
            lista.Controls.Add(b);
        }

        var logo = new Panel { Dock = DockStyle.Top, Height = P(56) };
        logo.Paint += (_, e) =>
        {
            DibujarLogo(e.Graphics, new(P(16), P(16), P(24), P(24)), Color.FromArgb(240, 130, 50));
            TextRenderer.DrawText(e.Graphics, "Tornillo-System", Fuente(11.5f, true), new Rectangle(P(48), 0, P(150), P(56)), Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        };
        var pie = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Padding = new(0, P(8), 0, P(8)), BackColor = AceroClaro };
        pie.Controls.Add(new Label { Text = $"{s.Sesion.Nombre}\n{s.Sesion.Rol}", ForeColor = Color.White, Font = Fuente(9), AutoSize = true, MaximumSize = new(P(180), 0), Margin = new(P(16), 0, 0, P(4)), UseMnemonic = false });
        pie.Controls.Add(BotonMenu("Cambiar contraseña", () => new CambiarClaveForm(s).Mostrar(this), 9, 28));
        pie.Controls.Add(BotonMenu("Cerrar sesión", () => { CerroSesion = true; Close(); }, 9, 28));

        lateral.Controls.Add(lista);
        lateral.Controls.Add(pie);
        lateral.Controls.Add(logo);
        Controls.Add(_zona);
        var monedas = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = Superficie, Padding = new(0, P(10), P(12), 0) };
        monedas.Controls.Add(_cotizacion);
        monedas.Controls.Add(Boton("Conversor (F8)", Convertir));
        var cabecera = new Panel { Dock = DockStyle.Top, Height = P(56), BackColor = Superficie };
        cabecera.Controls.Add(_titulo);
        cabecera.Controls.Add(monedas);
        Controls.Add(cabecera);
        Controls.Add(lateral);

        FormClosing += (_, e) =>
        {
            if (_vistas.Values.OfType<VenderVista>().Any(v => v.HayVentaEnCurso) && !Confirmar(this, "Hay una venta sin cobrar. ¿Salir y descartarla?"))
                (e.Cancel, CerroSesion) = (true, false);
        };
        Ir("Inicio");
    }

    private Button BotonMenu(string texto, Action accion, float fuente = 10.5f, int alto = 40)
    {
        var b = new Button { Text = texto, Width = P(200), Height = P(alto), FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleLeft, Padding = new(P(12), 0, 0, 0), Margin = new(0), ForeColor = Color.White, BackColor = Color.Transparent, Font = Fuente(fuente), Cursor = Cursors.Hand };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = AceroClaro;
        b.Click += (_, _) => Intentar(this, accion);
        return b;
    }

    public void Ir(string titulo)
    {
        if (!_vistas.TryGetValue(titulo, out var v))
        {
            _vistas[titulo] = v = Opciones.First(m => m.Titulo == titulo).Crear(_s);
            _zona.Controls.Add(v);
        }
        foreach (var (t, b) in _botones) (b.BackColor, b.Font) = t == titulo ? (Naranja, Fuente(10.5f, true)) : (Color.Transparent, Fuente(10.5f));
        _titulo.Text = titulo;
        Actual = v;
        foreach (var otra in _vistas.Values) otra.Visible = otra == v;
        Intentar(this, () =>
        {
            var c = _s.Cotizaciones.Actual();
            _cotizacion.Text = c is null ? "Sin cotización cargada" : $"US$ 1 = {Plata(c.Dolar)}    R$ 1 = {Plata(c.Real)}";
            v.Actualizar();
        });
    }

    private void Convertir()
    {
        var d = new ConversorForm(_s, Actual?.ImporteParaConvertir ?? 0);
        d.Mostrar(this);
        if (d.CambioCotizacion) Ir(_titulo.Text);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys tecla)
    {
        if (tecla == Keys.F1 && _botones.ContainsKey("Vender")) { Ir("Vender"); return true; }
        if (tecla == Keys.F8) { Intentar(this, Convertir); return true; }
        if (Actual is VenderVista venta && venta.Atajo(tecla)) return true;
        return base.ProcessCmdKey(ref msg, tecla);
    }
}
