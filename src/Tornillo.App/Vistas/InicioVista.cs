using System.Drawing.Drawing2D;
using Tornillo.Core;
using Tornillo.Datos;
using static Tornillo.App.Tema;

namespace Tornillo.App;

public sealed class InicioVista(Servicios s) : Vista(s)
{
    public override void Actualizar()
    {
        var r = S.Reportes.Inicio();
        var verVentas = S.Sesion.TieneAlguno(Permisos.ReportesVer, Permisos.VentasVer);
        while (Contenido.Controls.Count > 0) Contenido.Controls[0].Dispose();

        var datos = new List<(string, string, string)>();
        if (verVentas)
        {
            datos.Add(("Ventas de hoy", Plata(r.VentasHoy), r.CantidadHoy == 1 ? "1 venta" : $"{r.CantidadHoy} ventas"));
            datos.Add(("Ventas del mes", Plata(r.VentasMes), DateTime.Today.ToString("MMMM yyyy")));
        }
        if (Puede(Permisos.ReportesVer))
        {
            datos.Add(("Ganancia del mes", Plata(r.GananciaMes), "venta menos costo"));
            datos.Add(("Deuda de clientes", Plata(r.DeudaClientes), "cuentas corrientes"));
        }
        datos.Add(("Para reponer", r.StockBajo.ToString(), r.PedidosPendientes == 1 ? "1 pedido pendiente" : $"{r.PedidosPendientes} pedidos pendientes"));

        var tarjetas = Columnas([.. datos.Select(d => ((Control)Indicador(d.Item1, d.Item2, d.Item3), 1f))]);
        var faltantes = new Tabla<Producto> { TextoVacio = "Todo el stock está por encima del mínimo" }
            .Col("Producto", p => p.Nombre, -200).Col("Hay", p => Cant(p.Stock, p.Unidad), 90, derecha: true).Col("Mínimo", p => Cant(p.StockMinimo, p.Unidad), 90, derecha: true);
        var bajo = Tarjeta(faltantes, "Productos para reponer");
        Control cuerpo = bajo;
        if (verVentas)
        {
            var top = new Tabla<ProductoVendido> { TextoVacio = "Todavía no hay ventas" }.Col("Producto", p => p.Nombre, -200).ColPlata("Vendido Gs.", p => p.Importe);
            cuerpo = Columnas((Filas((Tarjeta(new GraficoBarras(r.UltimosDias), "Ventas de los últimos 14 días"), SizeType.Percent, 50), (Tarjeta(top, "Más vendidos en 30 días"), SizeType.Percent, 50)), 60), (bajo, 40));
            Contenido.Controls.Add(Filas((tarjetas, SizeType.Absolute, 104), (cuerpo, SizeType.Percent, 100)));
            top.Cargar(r.MasVendidos);
        }
        else Contenido.Controls.Add(Filas((tarjetas, SizeType.Absolute, 104), (cuerpo, SizeType.Percent, 100)));
        faltantes.Cargar(r.Faltantes);
    }

    private static Panel Indicador(string titulo, string valor, string nota)
    {
        var p = new Panel { BackColor = Superficie };
        p.Paint += (_, e) =>
        {
            ControlPaint.DrawBorder(e.Graphics, p.ClientRectangle, Borde, ButtonBorderStyle.Solid);
            var f = TextFormatFlags.EndEllipsis | TextFormatFlags.Left;
            var ancho = p.Width - P(24);
            TextRenderer.DrawText(e.Graphics, titulo, Fuente(9.5f), new Rectangle(P(12), P(10), ancho, P(22)), TintaSuave, f);
            var puntos = 17f;
            while (puntos > 10 && TextRenderer.MeasureText(valor, Fuente(puntos, true)).Width > ancho) puntos -= .5f;
            TextRenderer.DrawText(e.Graphics, valor, Fuente(puntos, true), new Rectangle(P(12), P(32), ancho, P(36)), Tinta, f);
            TextRenderer.DrawText(e.Graphics, nota, Fuente(9), new Rectangle(P(12), P(72), ancho, P(22)), TintaSuave, f);
        };
        p.Resize += (_, _) => p.Invalidate();
        return p;
    }
}

/// <summary>Barras diarias de una sola serie, con valor al pasar el mouse.</summary>
public sealed class GraficoBarras : Control
{
    private static readonly Color Serie = Color.FromArgb(42, 120, 214);
    private readonly List<VentaDia> _datos;
    private readonly ToolTip _ayuda = new() { InitialDelay = 0, ReshowDelay = 0 };
    private int _encima = -1;

    public GraficoBarras(List<VentaDia> datos)
    {
        _datos = datos;
        DoubleBuffered = ResizeRedraw = true;
        BackColor = Superficie;
        AccessibleName = "Ventas por día";
        AccessibleDescription = string.Join("; ", datos.Select(d => $"{d.Dia:dd/MM}: {Plata(d.Total)}"));
        Disposed += (_, _) => _ayuda.Dispose();
    }

    private Rectangle Area => new(P(64), P(12), Math.Max(1, Width - P(80)), Math.Max(1, Height - P(44)));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var i = Area.Contains(Math.Clamp(e.X, Area.Left, Area.Right - 1), e.Y) && e.X >= Area.Left && e.X < Area.Right ? (e.X - Area.Left) * _datos.Count / Area.Width : -1;
        if (i == _encima) return;
        _encima = i;
        if (i >= 0) _ayuda.Show($"{_datos[i].Dia:dddd d/M}\n{Plata(_datos[i].Total)}", this, e.X + P(14), e.Y - P(44)); else _ayuda.Hide(this);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _encima = -1; _ayuda.Hide(this); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var a = Area;
        var max = _datos.Count == 0 ? 0 : _datos.Max(d => d.Total);
        if (max == 0) { TextRenderer.DrawText(g, "Sin ventas en estos días", Fuente(), ClientRectangle, TintaSuave, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); return; }
        // Tope redondo para que el eje se lea bien
        var paso = (decimal)Math.Pow(10, Math.Floor(Math.Log10((double)max / 3)));
        paso = new[] { 1m, 2m, 5m, 10m }.Select(x => x * paso).First(x => x * 4 >= max);
        var tope = Math.Ceiling(max / paso) * paso;
        using var guia = new Pen(Color.FromArgb(232, 234, 238));
        for (var v = 0m; v <= tope; v += paso)
        {
            var y = a.Bottom - (int)(a.Height * v / tope);
            g.DrawLine(guia, a.Left, y, a.Right, y);
            TextRenderer.DrawText(g, v >= 1_000_000 ? $"{v / 1_000_000:#,0.##} mill." : v >= 1000 ? $"{v / 1000:#,0.#} mil" : v.ToString("0"), Fuente(8.5f), new Rectangle(0, y - P(9), a.Left - P(6), P(18)), TintaSuave, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }
        var celda = (float)a.Width / _datos.Count;
        var ancho = Math.Min(celda * .62f, P(28));
        for (var i = 0; i < _datos.Count; i++)
        {
            var alto = (float)(a.Height * _datos[i].Total / tope);
            var r = new RectangleF(a.Left + celda * i + (celda - ancho) / 2, a.Bottom - alto, ancho, alto);
            if (alto >= 1)
            {
                using var b = new SolidBrush(i == _encima ? ControlPaint.Dark(Serie, .05f) : Serie);
                float d = Math.Min(P(8), alto * 2);
                using var forma = new GraphicsPath();
                forma.AddArc(r.X, r.Y, d, d, 180, 90);
                forma.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                forma.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
                g.FillPath(b, forma);
            }
            TextRenderer.DrawText(g, _datos[i].Dia.ToString("d/M"), Fuente(8.5f), new Rectangle((int)(a.Left + celda * i), a.Bottom + P(4), (int)celda, P(20)), TintaSuave, TextFormatFlags.HorizontalCenter);
        }
    }
}
