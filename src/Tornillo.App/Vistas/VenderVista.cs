using Tornillo.Core;
using Tornillo.Datos;
using static Tornillo.App.Tema;

namespace Tornillo.App;

public sealed class LineaCarrito
{
    public required Producto Producto { get; init; }
    public Presentacion? Presentacion { get; init; }
    public decimal Cantidad { get; set; }
    public decimal Precio => Presentacion is null ? Producto.PrecioVenta : Calculos.PrecioPresentacion(Producto.PrecioVenta, Presentacion.Factor, Presentacion.PrecioVenta);
    public decimal Importe => Calculos.Importe(Cantidad, Precio);
    public string Descripcion => Presentacion is null ? Producto.Nombre : $"{Producto.Nombre} · {Presentacion.Nombre}";
    public bool AdmiteFraccion => Presentacion is null && Producto.AdmiteFraccion;
}

/// <summary>Mostrador: se busca o se escanea, se arma la venta y se cobra.</summary>
public sealed class VenderVista : Vista
{
    private readonly TextBox _buscar = new() { Font = Fuente(13), PlaceholderText = "Escaneá el código o escribí el producto (F2)", Dock = DockStyle.Fill };
    private readonly Tabla<Producto> _resultados = new() { TextoVacio = "No se encontraron productos" };
    private readonly Tabla<LineaCarrito> _carrito = new() { TextoVacio = "Agregá productos con doble clic, Enter o el lector de códigos" };
    private readonly Selector<Cliente> _cliente = new() { Dock = DockStyle.Fill };
    private readonly Numero _descuento = new(2, 100) { Dock = DockStyle.Fill };
    private readonly Label _total = new() { Dock = DockStyle.Fill, Font = Fuente(24, true), TextAlign = ContentAlignment.MiddleRight, ForeColor = Tinta, BackColor = Superficie, Padding = new(0, 0, P(10), 0) };
    private readonly Label _equivale = new() { Dock = DockStyle.Fill, Font = Fuente(11), TextAlign = ContentAlignment.MiddleRight, ForeColor = TintaSuave, BackColor = Superficie, Padding = new(0, 0, P(12), P(6)), UseMnemonic = false };
    private readonly Label _elegido = new() { Dock = DockStyle.Fill, Font = Fuente(), TextAlign = ContentAlignment.MiddleLeft, ForeColor = Tinta, BackColor = Superficie, Padding = new(P(8), 0, 0, 0), AutoEllipsis = true, UseMnemonic = false };
    private Cotizacion? _cotizacion;
    private readonly Label _caja = new() { Dock = DockStyle.Top, Height = P(36), BackColor = FondoAlerta, ForeColor = Rojo, TextAlign = ContentAlignment.MiddleCenter, Font = Fuente(10, true), Text = "La caja está cerrada: abrila desde la pantalla Caja para poder cobrar", Visible = false };
    private readonly List<LineaCarrito> _lineas = [];
    private readonly System.Windows.Forms.Timer _reloj = new() { Interval = 250 };
    private Dictionary<int, Image?> _miniaturas = [];

    public bool HayVentaEnCurso => _lineas.Count > 0;
    public override decimal ImporteParaConvertir => Total > 0 ? Total : _resultados.Actual?.PrecioVenta ?? 0;

    public VenderVista(Servicios s) : base(s)
    {
        _resultados.ColImagen(p => _miniaturas.GetValueOrDefault(p.Id)).Col("Producto", p => p.Nombre, -220)
            .Col("Stock", p => Cant(p.Stock, p.Unidad), 95, derecha: true).ColPlata("Precio Gs.", p => p.PrecioVenta, 105);
        _resultados.Resaltar = p => p.Stock <= 0 ? (Rojo, Superficie) : null;
        _resultados.Elegido += Agregar;
        _resultados.SelectionChanged += (_, _) => MostrarElegido();

        _carrito.Col("Producto", l => l.Descripcion, -220)
            .Col("Cantidad", l => l.Cantidad, 80, "#,0.###", true, CambiarCantidad).ColPlata("Precio Gs.", l => l.Precio, 95).ColPlata("Importe Gs.", l => l.Importe, 105);
        _carrito.Cambio += Refrescar;
        _carrito.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) Quitar(); };

        _buscar.TextChanged += (_, _) => { _reloj.Stop(); _reloj.Start(); };
        _buscar.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Intentar(this, Escanear); }
            if (e.KeyCode == Keys.Down) { e.SuppressKeyPress = true; _resultados.Focus(); }
        };
        _reloj.Tick += (_, _) => { _reloj.Stop(); Intentar(this, Buscar); };
        Disposed += (_, _) => { _reloj.Dispose(); foreach (var i in _miniaturas.Values) i?.Dispose(); };
        _descuento.ValueChanged += (_, _) => Refrescar();
        _descuento.Enabled = Puede(Permisos.VentasDescuento);

        var izquierda = Filas((_buscar, SizeType.Absolute, 36), (Tarjeta(_resultados), SizeType.Percent, 100), (_elegido, SizeType.Absolute, 34));

        var datos = new TableLayoutPanel { ColumnCount = 4, RowCount = 1, BackColor = Superficie, Padding = new(P(10), P(8), P(10), 0) };
        datos.ColumnStyles.Add(new(SizeType.AutoSize));
        datos.ColumnStyles.Add(new(SizeType.Percent, 100));
        datos.ColumnStyles.Add(new(SizeType.AutoSize));
        datos.ColumnStyles.Add(new(SizeType.Absolute, P(80)));
        datos.Controls.AddRange([Texto("Cliente"), _cliente, Texto("Descuento %"), _descuento]);

        var cobrar = Boton("Cobrar (F5)", Cobrar, Estilo.Primario);
        cobrar.Font = Fuente(13, true);
        cobrar.MinimumSize = new(P(170), P(52));
        var pie = new TableLayoutPanel { ColumnCount = 4, RowCount = 1, BackColor = Superficie, Padding = new(P(10), P(4), P(10), P(4)) };
        pie.ColumnStyles.Add(new(SizeType.AutoSize));
        pie.ColumnStyles.Add(new(SizeType.AutoSize));
        pie.ColumnStyles.Add(new(SizeType.Percent, 100));
        pie.ColumnStyles.Add(new(SizeType.AutoSize));
        pie.Controls.AddRange([Boton("Quitar", Quitar), Boton("Vaciar", Vaciar, Estilo.Peligro), new Label(), cobrar]);
        foreach (Control c in pie.Controls) if (c is Button) c.Anchor = AnchorStyles.None;

        var totales = new Panel { BackColor = Superficie };
        _equivale.Dock = DockStyle.Bottom;
        _equivale.Height = P(30);
        totales.Controls.Add(_total);
        totales.Controls.Add(_equivale);
        var derecha = Filas((Tarjeta(_carrito, "Venta actual"), SizeType.Percent, 100), (datos, SizeType.Absolute, 62), (totales, SizeType.Absolute, 92), (pie, SizeType.Absolute, 78));
        Contenido.Controls.Add(Columnas((izquierda, 45), (derecha, 55)));
        Contenido.Controls.Add(_caja);
        Barra.Visible = false;
    }

    public override void Actualizar()
    {
        _caja.Visible = S.Caja.Abierta() is null;
        _cotizacion = S.Cotizaciones.Actual();
        var id = _cliente.Valor?.Id;
        _cliente.Cargar(S.Clientes.Listar(), "Consumidor final", c => c.Id == id);
        // Los precios y el stock pudieron cambiar mientras la venta estaba abierta
        for (var i = 0; i < _lineas.Count; i++)
        {
            var p = S.Productos.Obtener(_lineas[i].Producto.Id);
            _lineas[i] = new LineaCarrito { Producto = p, Presentacion = p.Presentaciones.FirstOrDefault(x => x.Id == _lineas[i].Presentacion?.Id), Cantidad = _lineas[i].Cantidad };
        }
        Buscar();
        Refrescar();
        BeginInvokeSiSePuede(() => _buscar.Focus());
    }

    private void BeginInvokeSiSePuede(Action a) { if (IsHandleCreated) BeginInvoke(a); }

    public bool Atajo(Keys t)
    {
        if (t == Keys.F2) { _buscar.Focus(); _buscar.SelectAll(); return true; }
        if (t == Keys.F5) { Intentar(this, Cobrar); return true; }
        return false;
    }

    private void Buscar()
    {
        var lista = S.Productos.Buscar(new(_buscar.Text)).Take(200).ToList();
        var fotos = S.Productos.Miniaturas(lista.Select(p => p.Id));
        foreach (var i in _miniaturas.Values) i?.Dispose();
        _miniaturas = fotos.ToDictionary(f => f.Key, f => Imagenes.Desde(f.Value));
        _resultados.Cargar(lista);
        MostrarElegido();
    }

    private void MostrarElegido() =>
        _elegido.Text = _resultados.Actual is Producto p ? $"{Plata(p.PrecioVenta)}{(_cotizacion is null ? "" : "   =   " + _cotizacion.Equivalencia(p.PrecioVenta))}   ·   {p.Nombre}" : "";

    /// <summary>Enter en el buscador: primero código exacto; si no, el único (o el primer) resultado.</summary>
    private void Escanear()
    {
        _reloj.Stop();
        var texto = _buscar.Text.Trim();
        if (texto == "") return;
        if (S.Productos.PorCodigo(texto) is var (p, x))
        {
            if (p.AdmiteFraccion && x is null) Agregar(p); else Sumar(p, x, 1);
        }
        else
        {
            Buscar();
            if (_resultados.Filas.Count == 0) throw new ReglaNegocioException($"No hay ningún producto con «{texto}».");
            if (_resultados.Filas.Count > 1) { _resultados.Focus(); return; }
            Agregar(_resultados.Filas[0]);
        }
        _buscar.Clear();
        _buscar.Focus();
    }

    private void Agregar(Producto elegido)
    {
        var p = S.Productos.Obtener(elegido.Id);
        if (!p.AdmiteFraccion && p.Presentaciones.Count == 0) { Sumar(p, null, 1); return; }
        var d = new CantidadForm(p);
        if (d.Mostrar(this)) Sumar(p, d.Presentacion, d.Cantidad);
    }

    public void Sumar(Producto p, Presentacion? x, decimal cantidad)
    {
        var linea = _lineas.FirstOrDefault(l => l.Producto.Id == p.Id && l.Presentacion?.Id == x?.Id);
        Controlar(p, cantidad * (x?.Factor ?? 1));
        if (linea is null) _lineas.Add(new LineaCarrito { Producto = p, Presentacion = x, Cantidad = cantidad }); else linea.Cantidad += cantidad;
        Refrescar();
    }

    /// <summary>Aviso temprano; el control definitivo lo hace el servicio al registrar la venta.</summary>
    private void Controlar(Producto p, decimal extra)
    {
        var enCarrito = _lineas.Where(l => l.Producto.Id == p.Id).Sum(l => l.Cantidad * (l.Presentacion?.Factor ?? 1));
        if (enCarrito + extra > p.Stock) throw new ReglaNegocioException($"No alcanza el stock de «{p.Nombre}»: hay {Cant(p.Stock, p.Unidad)}.");
    }

    private void CambiarCantidad(LineaCarrito l, string texto)
    {
        var n = ImportacionServicio.Numero(texto) ?? throw new ReglaNegocioException("Ingresá una cantidad válida.");
        Calculos.ValidarCantidad(n, l.AdmiteFraccion, l.Descripcion);
        Controlar(l.Producto, (n - l.Cantidad) * (l.Presentacion?.Factor ?? 1));
        l.Cantidad = n;
    }

    private void Quitar() { if (_carrito.Actual is LineaCarrito l) { _lineas.Remove(l); Refrescar(); } }

    private void Vaciar()
    {
        if (_lineas.Count == 0 || !Confirmar(FindForm(), "¿Vaciar la venta actual?")) return;
        Limpiar();
    }

    private void Limpiar()
    {
        _lineas.Clear();
        _descuento.Value = 0;
        _cliente.SelectedIndex = 0;
        Refrescar();
    }

    private decimal Total => Calculos.Total(_lineas.Sum(l => l.Importe), _descuento.Value);

    private void Refrescar()
    {
        _carrito.Cargar(_lineas);
        _total.Text = "Total  " + Plata(Total);
        _equivale.Text = _cotizacion?.Equivalencia(Total) ?? "Cargá la cotización para ver el total en dólares y reales";
    }

    private void Cobrar()
    {
        if (_lineas.Count == 0) throw new ReglaNegocioException("Agregá productos antes de cobrar.");
        if (S.Caja.Abierta() is null) throw new ReglaNegocioException("La caja está cerrada. Abrila desde la pantalla Caja para continuar.");
        var venta = new VentaNueva
        {
            ClienteId = _cliente.Valor?.Id, DescuentoPct = _descuento.Value, TotalEsperado = Total,
            Items = [.. _lineas.Select(l => new ItemVenta { ProductoId = l.Producto.Id, PresentacionId = l.Presentacion?.Id, Cantidad = l.Cantidad })]
        };
        var d = new CobroForm(S, venta, _cliente.Valor);
        var cobrado = d.Mostrar(this);
        if (cobrado)
        {
            Limpiar();
            new VentaListaForm(S, d.VentaId, d.Vuelto).Mostrar(this);
        }
        Actualizar();
    }
}

public sealed class CantidadForm : Dialogo
{
    public decimal Cantidad { get; private set; }
    public Presentacion? Presentacion { get; private set; }

    public CantidadForm(Producto p) : base("Cantidad", 240)
    {
        Nota($"{p.Nombre}\nStock: {Cant(p.Stock, p.Unidad)}");
        var forma = Campo("Vender por", new Selector<Presentacion>());
        forma.Cargar(p.Presentaciones, $"{p.Unidad} — {Plata(p.PrecioVenta)}");
        var cant = Campo("Cantidad", new Numero(p.AdmiteFraccion ? 3 : 0) { Value = 1 });
        var importe = Campo("Importe", new Label { Font = Fuente(13, true), Height = P(28) });
        void Ver()
        {
            var x = forma.Valor;
            var decimales = x is null && p.AdmiteFraccion ? 3 : 0;
            if (cant.DecimalPlaces != decimales) cant.DecimalPlaces = decimales; // asignarlo reformatea lo que se está escribiendo
            var precio = x is null ? p.PrecioVenta : Calculos.PrecioPresentacion(p.PrecioVenta, x.Factor, x.PrecioVenta);
            importe.Text = Plata(Calculos.Importe(cant.Escrito, precio));
        }
        forma.SelectedIndexChanged += (_, _) => Ver();
        cant.AlEscribir(Ver);
        importe.Font = Fuente(13, true);
        Ver();
        Aceptar("Agregar", () =>
        {
            Calculos.ValidarCantidad(cant.Value, forma.Valor is null && p.AdmiteFraccion, p.Nombre);
            (Cantidad, Presentacion) = (cant.Value, forma.Valor);
        });
        Shown += (_, _) => cant.Focus();
    }
}

/// <summary>Reparte el total entre uno o varios medios de pago y calcula el vuelto.</summary>
public sealed class CobroForm : Dialogo
{
    public int VentaId { get; private set; }
    public decimal Vuelto { get; private set; }

    public CobroForm(Servicios s, VentaNueva venta, Cliente? cliente) : base("Cobrar", 200)
    {
        var total = venta.TotalEsperado;
        var titulo = Texto("Total " + Plata(total), 20, true);
        Cuerpo.Controls.Add(titulo);
        Cuerpo.SetColumnSpan(titulo, 2);
        if (s.Cotizaciones.Actual() is Cotizacion cot) Nota(cot.Equivalencia(total), Tinta);
        Nota(cliente is null ? "Consumidor final. Para cuenta corriente, elegí antes un cliente."
            : $"{cliente.Nombre} · debe {Plata(cliente.Saldo)} · límite {Plata(cliente.LimiteCredito)}");
        var campos = new Dictionary<string, Numero>();
        foreach (var medio in MediosPago.Todos)
        {
            var fila = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new(0) };
            var n = new Numero { Enabled = medio != MediosPago.CuentaCorriente || cliente is not null, Margin = new(0, P(5), P(8), P(5)), Width = P(170) };
            campos[medio] = n;
            var todo = Boton("Todo", () => { foreach (var c in campos.Values) c.Value = 0; n.Value = total; n.Focus(); });
            todo.Enabled = n.Enabled;
            todo.MinimumSize = new(P(60), P(30));
            fila.Controls.AddRange([n, todo]);
            var l = Texto(medio);
            l.Anchor = AnchorStyles.Left;
            Cuerpo.Controls.AddRange([l, fila]);
        }
        campos[MediosPago.Efectivo].Value = total;
        var estado = Texto("", 14, true);
        Cuerpo.Controls.Add(estado);
        Cuerpo.SetColumnSpan(estado, 2);
        void Ver()
        {
            var dif = campos.Values.Sum(c => c.Escrito) - total;
            (estado.Text, estado.ForeColor) = dif < 0 ? ($"Falta {Plata(-dif)}", Rojo) : dif > 0 ? ($"Vuelto {Plata(dif)}", Verde) : ("Importe exacto", Verde);
        }
        foreach (var c in campos.Values) c.AlEscribir(Ver);
        Ver();
        Aceptar("Confirmar venta", () =>
        {
            var vuelto = campos.Values.Sum(c => c.Value) - total;
            if (vuelto < 0) throw new ReglaNegocioException($"Falta cobrar {Plata(-vuelto)}.");
            if (vuelto > campos[MediosPago.Efectivo].Value) throw new ReglaNegocioException("Solo se puede dar vuelto del efectivo. Revisá los importes.");
            venta.Pagos = [.. campos.Select(c => new PagoVenta { Medio = c.Key, Importe = c.Value.Value - (c.Key == MediosPago.Efectivo ? vuelto : 0) }).Where(p => p.Importe > 0)];
            VentaId = s.Ventas.Registrar(venta);
            Vuelto = vuelto;
        });
        Shown += (_, _) => campos[MediosPago.Efectivo].Focus();
    }
}

public sealed class VentaListaForm : Dialogo
{
    public VentaListaForm(Servicios s, int ventaId, decimal vuelto) : base($"Venta {ventaId} registrada", 260)
    {
        var t = Texto(vuelto > 0 ? $"Vuelto {Plata(vuelto)}" : "Venta registrada", 20, true, Verde);
        Cuerpo.MinimumSize = new(P(460), P(80));
        Botones.WrapContents = false;
        Cuerpo.Controls.Add(t);
        Cuerpo.SetColumnSpan(t, 2);
        Botones.Controls.Add(Boton("Nueva venta", () => DialogResult = DialogResult.OK, Estilo.Primario));
        Botones.Controls.Add(Boton("Guardar PDF", () => Comprobantes.Pdf(s, ventaId)));
        Botones.Controls.Add(Boton("Imprimir ticket", () => Comprobantes.Imprimir(this, s, ventaId)));
        AcceptButton = CancelButton = (Button)Botones.Controls[0];
    }
}

/// <summary>Salidas de una venta, compartidas por el mostrador y el historial.</summary>
public static class Comprobantes
{
    public static void Imprimir(IWin32Window? dueño, Servicios s, int ventaId)
    {
        var v = s.Ventas.Obtener(ventaId);
        var impresora = AjustesLocales.Leer()?.Impresora ?? "";
        try
        {
            using var doc = Ticket.Crear(v, s.Configuracion.Leer(), impresora);
            using var previa = new PrintPreviewDialog { Document = doc, Width = P(520), Height = P(720), StartPosition = FormStartPosition.CenterParent, Text = $"Ticket de la venta {ventaId}", ShowIcon = false };
            previa.PrintPreviewControl.Zoom = 1.3;
            previa.ShowDialog(dueño);
        }
        catch (System.Drawing.Printing.InvalidPrinterException) { throw new ReglaNegocioException("No se encontró la impresora. Elegí otra en Configuración."); }
    }

    public static void Pdf(Servicios s, int ventaId)
    {
        using var d = new SaveFileDialog { FileName = $"Venta {ventaId}.pdf", Filter = "PDF|*.pdf" };
        if (d.ShowDialog() != DialogResult.OK) return;
        App.Pdf.Comprobante(s.Ventas.Obtener(ventaId), s.Configuracion.Leer(), d.FileName);
        Vista.AbrirArchivo(d.FileName);
    }
}
