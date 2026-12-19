using System.Data;
using Tornillo.Core;
using Tornillo.Datos;
using static Tornillo.App.Tema;

namespace Tornillo.App;

public sealed class ProductosVista : Vista
{
    private readonly TextBox _buscar;
    private readonly Selector<Categoria> _categoria;
    private readonly Selector<Proveedor> _proveedor;
    private readonly CheckBox _bajo, _inactivos;
    private readonly Tabla<Producto> _tabla = new() { TextoVacio = "No hay productos con ese filtro" };
    private readonly PictureBox _foto = new() { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Superficie, Dock = DockStyle.Fill };
    private readonly Label _ficha = new() { Dock = DockStyle.Fill, Font = Fuente(), Padding = new(P(12)), UseMnemonic = false };
    private Dictionary<int, Image?> _miniaturas = [];
    private bool _cargando;

    public ProductosVista(Servicios s) : base(s)
    {
        _buscar = Buscador("Buscar por nombre, código, marca o barras", Buscar);
        _categoria = Filtro(new Selector<Categoria>(), 190);
        _proveedor = Filtro(new Selector<Proveedor>(), 190);
        _bajo = Filtro(new CheckBox { Text = "Para reponer", AutoSize = true }, 110);
        _inactivos = Filtro(new CheckBox { Text = "Ver dados de baja", AutoSize = true }, 140);
        _categoria.SelectedIndexChanged += (_, _) => { if (!_cargando) Intentar(this, Buscar); };
        _proveedor.SelectedIndexChanged += (_, _) => { if (!_cargando) Intentar(this, Buscar); };
        _bajo.CheckedChanged += (_, _) => Intentar(this, Buscar);
        _inactivos.CheckedChanged += (_, _) => Intentar(this, Buscar);
        Barra.SetFlowBreak(_inactivos, true);

        Accion("Nuevo producto", () => Abrir(null), Estilo.Primario, Permisos.ProductosEditar);
        Accion(Puede(Permisos.ProductosEditar) ? "Editar" : "Ver ficha", () => Abrir(_tabla.Exigir("un producto")));
        Accion("Mover stock", MoverStock, permiso: Permisos.StockMover);
        Accion("Etiquetas", Etiquetar);
        Accion("Aumentar precios", () => { if (new AumentoForm(S).Mostrar(this)) Buscar(); }, permiso: Permisos.ProductosPrecios);
        Accion("Categorías", () => { new CategoriasForm(S).Mostrar(this); Actualizar(); }, permiso: Permisos.ProductosEditar);
        Accion("Importar Excel", () => { if (new ImportarForm(S).Mostrar(this)) Actualizar(); }, permiso: Permisos.ProductosImportar);
        Accion("Exportar Excel", Exportar);

        _tabla.ColImagen(p => _miniaturas.GetValueOrDefault(p.Id)).Col("Código", p => p.Codigo, 78).Col("Producto", p => p.Nombre, -230).Col("Categoría", p => p.Categoria, -90)
            .Col("Stock", p => p.Stock, 62, "#,0.###", true).Col("", p => Unidades.Abreviar(p.Unidad), 32).Col("Estado", Estado, 72).ColPlata("Precio Gs.", p => p.PrecioVenta, 88)
            .ColExtranjera("US$", p => _cotizacion?.ADolares(p.PrecioVenta), 70).ColExtranjera("R$", p => _cotizacion?.AReales(p.PrecioVenta), 75);
        _tabla.Resaltar = p => !p.Activo ? (TintaSuave, Fondo) : p.BajoStock ? (Rojo, FondoAlerta) : null;
        _tabla.Elegido += p => Abrir(p);
        _tabla.SelectionChanged += (_, _) => MostrarFicha();
        Disposed += (_, _) => { _foto.Image?.Dispose(); foreach (var i in _miniaturas.Values) i?.Dispose(); };

        Contenido.Controls.Add(Columnas((Tarjeta(_tabla), 77), (Tarjeta(Filas((_foto, SizeType.Percent, 50), (_ficha, SizeType.Percent, 50))), 23)));
    }

    private Cotizacion? _cotizacion;
    public override decimal ImporteParaConvertir => _tabla.Actual?.PrecioVenta ?? 0;

    private static string Estado(Producto p) => !p.Activo ? "De baja" : p.Stock <= 0 ? "Sin stock" : p.BajoStock ? "Reponer" : "Bien";

    public override void Actualizar()
    {
        _cargando = true;
        _cotizacion = S.Cotizaciones.Actual();
        int? c = _categoria.Valor?.Id, p = _proveedor.Valor?.Id;
        _categoria.Cargar(S.Productos.Categorias(), "Todas las categorías", x => x.Id == c);
        _proveedor.Cargar(S.Proveedores.Listar(), "Todos los proveedores", x => x.Id == p);
        _cargando = false;
        Buscar();
    }

    private void Buscar()
    {
        var lista = S.Productos.Buscar(new(_buscar.Text, _categoria.Valor?.Id, _proveedor.Valor?.Id, _bajo.Checked, _inactivos.Checked));
        var viejas = _miniaturas;
        _miniaturas = S.Productos.Miniaturas(lista.Select(p => p.Id)).ToDictionary(f => f.Key, f => Imagenes.Desde(f.Value));
        _tabla.Cargar(lista);
        foreach (var i in viejas.Values) i?.Dispose();
        MostrarFicha();
    }

    private int _fichaId = -1;
    private void MostrarFicha()
    {
        var p = _tabla.Actual;
        _ficha.Text = p is null ? "" : string.Join("\n", new[]
        {
            p.Nombre, $"{p.Codigo}{(p.Marca is null ? "" : " · " + p.Marca)}", "", $"Precio: {Plata(p.PrecioVenta)} por {p.Unidad.ToLower()}", _cotizacion?.Equivalencia(p.PrecioVenta) ?? "",
            $"Stock: {Cant(p.Stock, p.Unidad)} (mínimo {Cant(p.StockMinimo, p.Unidad)})", p.Ubicacion is null ? "" : $"Ubicación: {p.Ubicacion}",
            p.Proveedor is null ? "" : $"Proveedor: {p.Proveedor}", p.Descripcion ?? ""
        }.Where((t, i) => i == 2 || t != ""));
        if (p?.Id == _fichaId) return;
        _fichaId = p?.Id ?? -1;
        _foto.Image?.Dispose();
        _foto.Image = null;
        if (p is not null) Intentar(this, () => _foto.Image = Imagenes.Desde(S.Productos.Foto(p.Id)));
    }

    private void Abrir(Producto? p)
    {
        new ProductoForm(S, p?.Id).Mostrar(this);
        _fichaId = -1;
        Buscar();
    }

    private void MoverStock()
    {
        var p = _tabla.Exigir("un producto");
        if (new MovimientoForm(S, p).Mostrar(this)) Buscar();
    }

    private void Etiquetar()
    {
        if (_tabla.Filas.Count == 0) throw new ReglaNegocioException("No hay productos en la lista.");
        var f = new EtiquetasForm(_tabla.Actual!, _tabla.Filas.Count);
        if (!f.Mostrar(this)) return;
        var elegidos = f.Todos ? _tabla.Filas : [_tabla.Actual!];
        var etiquetas = elegidos.SelectMany(p => Enumerable.Repeat(new Etiquetas.Dato(p.Nombre, $"{p.Codigo} · por {p.Unidad.ToLower()}", p.CodigoBarras ?? p.Codigo, p.PrecioVenta), f.Copias)).ToList();
        if (ElegirDestino("Etiquetas.pdf", "PDF|*.pdf") is not string ruta) return;
        Etiquetas.Generar(etiquetas, ruta);
        AbrirArchivo(ruta);
    }

    private void Exportar()
    {
        if (ElegirDestino($"Productos {DateTime.Today:yyyy-MM-dd}.xlsx", "Excel|*.xlsx") is not string ruta) return;
        var verCostos = S.Sesion.TieneAlguno(Permisos.ProductosCostos, Permisos.ProductosEditar);
        var t = new DataTable();
        foreach (var c in new[] { "Codigo", "Nombre", "Categoria", "Marca", "Proveedor", "Unidad" }) t.Columns.Add(c);
        if (verCostos) { t.Columns.Add("Costo", typeof(decimal)); t.Columns.Add("Margen", typeof(decimal)); }
        t.Columns.Add("Precio Gs.", typeof(decimal));
        t.Columns.Add("Stock", typeof(decimal));
        t.Columns.Add("StockMinimo", typeof(decimal));
        t.Columns.Add("CodigoBarras");
        t.Columns.Add("Ubicacion");
        foreach (var p in _tabla.Filas)
        {
            var f = new List<object?> { p.Codigo, p.Nombre, p.Categoria, p.Marca, p.Proveedor, p.Unidad };
            if (verCostos) f.AddRange([p.Costo, p.MargenPct]);
            f.AddRange([p.PrecioVenta, p.Stock, p.StockMinimo, p.CodigoBarras, p.Ubicacion]);
            t.Rows.Add([.. f]);
        }
        ExportadorExcel.Guardar(t, "Productos", ruta);
        AbrirArchivo(ruta);
    }
}

/// <summary>Ficha del producto: datos, presentaciones, fotos e historial.</summary>
public sealed class ProductoForm : Dialogo
{
    private readonly Servicios _s;
    private readonly Producto _p;
    private readonly bool _puede;
    private readonly FlowLayoutPanel _fotos = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Fondo, AllowDrop = true, Padding = new(P(8)) };
    // En un producto nuevo las fotos esperan en memoria hasta que se guarde
    private readonly List<(byte[] Foto, byte[] Mini)> _pendientes = [];

    public ProductoForm(Servicios s, int? id) : base(id is null ? "Nuevo producto" : "Producto")
    {
        _s = s;
        _puede = s.Sesion.Tiene(Permisos.ProductosEditar);
        _p = id is null ? new Producto { Codigo = s.Productos.SugerirCodigo(), MargenPct = 50 } : s.Productos.Obtener(id.Value);
        var nuevo = id is null;
        Cuerpo.Dispose();
        AutoSize = false;
        ClientSize = new(P(860), P(600));

        var fichas = new TabControl { Dock = DockStyle.Fill, Font = Fuente(), Padding = new(P(14), P(6)) };
        TabPage Pagina(string t, Control c) { var x = new TabPage(t) { BackColor = Superficie, Padding = new(P(10)) }; c.Dock = DockStyle.Fill; x.Controls.Add(c); fichas.TabPages.Add(x); return x; }

        // ---- Datos ----
        var g = new TableLayoutPanel { ColumnCount = 4, Padding = new(P(6)), AutoScroll = true };
        g.ColumnStyles.Add(new(SizeType.AutoSize)); g.ColumnStyles.Add(new(SizeType.Percent, 50)); g.ColumnStyles.Add(new(SizeType.AutoSize)); g.ColumnStyles.Add(new(SizeType.Percent, 50));
        C Poner<C>(string etiqueta, C control, bool ancho = false) where C : Control
        {
            var l = Texto(etiqueta);
            l.Anchor = AnchorStyles.Left;
            control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            control.Margin = new(0, P(6), P(16), P(6));
            control.Font = Fuente();
            if (!_puede && control is not Label) control.Enabled = false;
            g.Controls.Add(l);
            g.Controls.Add(control);
            if (ancho) g.SetColumnSpan(control, 3);
            return control;
        }
        var codigo = Poner("Código *", new TextBox { Text = _p.Codigo, MaxLength = 30 });
        var barras = Poner("Código de barras", new TextBox { Text = _p.CodigoBarras, MaxLength = 50 });
        var nombre = Poner("Nombre *", new TextBox { Text = _p.Nombre, MaxLength = 150 }, true);
        var categoria = Poner("Categoría *", new Selector<Categoria>());
        categoria.Cargar(s.Productos.Categorias(true).Where(c => c.Activo || c.Id == _p.CategoriaId), nuevo ? "Elegir..." : null, c => c.Id == _p.CategoriaId);
        var marca = Poner("Marca", new TextBox { Text = _p.Marca, MaxLength = 80 });
        var proveedor = Poner("Proveedor", new Selector<Proveedor>());
        proveedor.Cargar(s.Proveedores.Listar(true).Where(x => x.Activo || x.Id == _p.ProveedorId), "Sin proveedor", x => x.Id == _p.ProveedorId);
        var ubicacion = Poner("Ubicación", new TextBox { Text = _p.Ubicacion, MaxLength = 50 });
        var unidad = Poner("Se vende por", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
        unidad.Items.AddRange(Unidades.Todas);
        unidad.SelectedItem = _p.Unidad;
        var fraccion = Poner("", new CheckBox { Text = "Permite decimales (2,5 m)", Checked = _p.AdmiteFraccion, AutoSize = true });
        if (_puede) unidad.SelectedIndexChanged += (_, _) => fraccion.Checked = (string)unidad.SelectedItem! != "Unidad";
        var verCostos = _puede || s.Sesion.Tiene(Permisos.ProductosCostos);
        var costo = new Numero { Value = _p.Costo };
        var margen = new Numero(2, 100000) { Value = _p.MargenPct };
        var cotizacion = s.Cotizaciones.Actual();
        string ConEquivalencia(decimal gs) => Plata(gs) + (cotizacion is null ? "" : "\n" + cotizacion.Equivalencia(gs));
        var precio = new Label { AutoSize = true, Text = ConEquivalencia(_p.PrecioVenta) };
        if (verCostos) { Poner("Costo Gs.", costo); Poner("Margen %", margen); }
        Poner("Precio de venta", precio);
        precio.Font = Fuente(11, true);
        void Calcular() => precio.Text = ConEquivalencia(Calculos.PrecioVenta(costo.Escrito, margen.Escrito));
        if (verCostos) foreach (var n in new[] { costo, margen }) n.AlEscribir(Calcular);
        var activo = Poner("", new CheckBox { Text = "Activo", Checked = _p.Activo, AutoSize = true });
        var stock = Poner(nuevo ? "Stock inicial" : "Stock actual", new Numero(_p.AdmiteFraccion ? 3 : 0) { Value = _p.Stock });
        stock.Enabled = nuevo && _puede;
        var minimo = Poner("Stock mínimo", new Numero(_p.AdmiteFraccion ? 3 : 0) { Value = _p.StockMinimo });
        fraccion.CheckedChanged += (_, _) => stock.DecimalPlaces = minimo.DecimalPlaces = fraccion.Checked ? 3 : 0;
        var desc = Poner("Descripción", new TextBox { Text = _p.Descripcion, MaxLength = 1000, Multiline = true, Height = P(64), ScrollBars = ScrollBars.Vertical }, true);
        g.Controls.Add(new Label { Height = 0 }); // absorbe el alto sobrante
        Pagina("Datos", g);

        // ---- Presentaciones ----
        var pres = new Tabla<Presentacion> { TextoVacio = "Sin presentaciones. Agregá una si lo comprás o vendés por caja, rollo o pack." }
            .Col("Presentación", x => x.Nombre, -150).Col("Contiene", x => x.Factor, 110, "#,0.###", true).Col("Código de barras", x => x.CodigoBarras, 160)
            .Col("Precio Gs.", x => Calculos.PrecioPresentacion(Calculos.PrecioVenta(costo.Value, margen.Value) is var pv && verCostos ? pv : _p.PrecioVenta, x.Factor, x.PrecioVenta), 120, "N0", true).Col("Tipo de precio", x => x.PrecioVenta is null ? "Automático" : "Fijo", 120);
        void Editar(Presentacion? x)
        {
            var copia = x ?? new Presentacion();
            if (!new PresentacionForm(copia).Mostrar(this)) return;
            if (x is null) _p.Presentaciones.Add(copia);
            pres.Cargar(_p.Presentaciones);
        }
        if (_puede) pres.Elegido += x => Editar(x);
        var acciones = new FlowLayoutPanel { AutoSize = true };
        if (_puede) acciones.Controls.AddRange([Boton("Agregar", () => Editar(null)), Boton("Editar", () => Editar(pres.Exigir("una presentación"))), Boton("Quitar", () => { _p.Presentaciones.Remove(pres.Exigir("una presentación")); pres.Cargar(_p.Presentaciones); }, Estilo.Peligro)]);
        var pagPres = Pagina("Cajas y packs", Vista.Filas((acciones, SizeType.AutoSize, 0), (pres, SizeType.Percent, 100)));
        pres.Cargar(_p.Presentaciones);
        pagPres.Enter += (_, _) => pres.Invalidate();

        // ---- Fotos ----
        var botFotos = new FlowLayoutPanel { AutoSize = true };
        if (_puede)
        {
            botFotos.Controls.AddRange([Boton("Elegir fotos...", ElegirFotos, Estilo.Primario), Boton("Pegar", PegarFoto), Texto("También podés arrastrar archivos acá.", 9, color: TintaSuave)]);
            _fotos.DragEnter += (_, e) => e.Effect = e.Data!.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            _fotos.DragDrop += (_, e) => Intentar(this, () => { foreach (var r in (string[])e.Data!.GetData(DataFormats.FileDrop)!) AgregarFoto(Imagenes.PrepararArchivo(r)); });
        }
        Pagina("Fotos", Vista.Filas((botFotos, SizeType.AutoSize, 0), (_fotos, SizeType.Percent, 100)));
        MostrarFotos();

        // ---- Historial ----
        if (!nuevo && verCostos)
        {
            var h = new Tabla<CambioPrecio> { TextoVacio = "El precio todavía no cambió" }.ColFecha("Fecha", x => x.Fecha).ColCosto("Costo anterior Gs.", x => x.CostoAnterior, 130).ColCosto("Costo nuevo Gs.", x => x.CostoNuevo, 120)
                .ColPlata("Precio anterior Gs.", x => x.PrecioAnterior, 130).ColPlata("Precio nuevo Gs.", x => x.PrecioNuevo, 120).Col("Usuario", x => x.Usuario);
            Pagina("Historial de precios", h);
            h.Cargar(s.Productos.HistorialPrecios(_p.Id));
        }
        if (!nuevo && s.Sesion.Tiene(Permisos.StockVer))
        {
            var m = new Tabla<MovimientoStock>().ColFecha("Fecha", x => x.Fecha).Col("Tipo", x => x.Tipo, 140).Col("Cantidad", x => x.Cantidad, 90, "+#,0.###;-#,0.###;0", true).Col("Quedó", x => x.StockResultante, 90, "#,0.###", true).Col("Motivo", x => x.Motivo).Col("Usuario", x => x.Usuario, 130);
            Pagina("Movimientos", m);
            m.Cargar(s.Stock.Movimientos(DateTime.Today.AddYears(-1), DateTime.Today, _p.Id));
        }

        Controls.Add(fichas);
        fichas.BringToFront();
        Fichas = fichas;
        if (!_puede) { Botones.Controls.Add(Boton("Cerrar", () => DialogResult = DialogResult.Cancel)); return; }
        Aceptar("Guardar", () =>
        {
            _p.Codigo = codigo.Text; _p.CodigoBarras = barras.Text; _p.Nombre = nombre.Text; _p.CategoriaId = categoria.Valor?.Id ?? 0; _p.Marca = marca.Text;
            _p.ProveedorId = proveedor.Valor?.Id; _p.Ubicacion = ubicacion.Text; _p.Unidad = (string)unidad.SelectedItem!; _p.AdmiteFraccion = fraccion.Checked;
            _p.Costo = costo.Value; _p.MargenPct = margen.Value; _p.StockMinimo = minimo.Value; _p.Descripcion = desc.Text; _p.Activo = activo.Checked;
            if (nuevo) _p.Stock = stock.Value;
            var eraNuevo = _p.Id == 0;
            try { _p.Id = s.Productos.Guardar(_p); }
            catch { if (eraNuevo) _p.Id = 0; foreach (var x in _p.Presentaciones.Where(x => eraNuevo)) x.Id = 0; throw; }
            foreach (var (foto, mini) in _pendientes) s.Productos.AgregarImagen(_p.Id, foto, mini);
        });
        // Enter en la descripción baja de renglón en vez de guardar
        desc.AcceptsReturn = true;
    }

    public TabControl Fichas { get; }

    private void ElegirFotos()
    {
        using var d = new OpenFileDialog { Multiselect = true, Filter = "Imágenes|*.jpg;*.jpeg;*.png;*.bmp;*.gif" };
        if (d.ShowDialog(this) == DialogResult.OK) foreach (var r in d.FileNames) AgregarFoto(Imagenes.PrepararArchivo(r));
    }

    private void PegarFoto()
    {
        using var img = Clipboard.GetImage() ?? throw new ReglaNegocioException("No hay ninguna imagen copiada.");
        AgregarFoto(Imagenes.Preparar(img));
    }

    private void AgregarFoto((byte[] Foto, byte[] Mini) f)
    {
        if (_p.Id == 0) _pendientes.Add(f); else _s.Productos.AgregarImagen(_p.Id, f.Foto, f.Mini);
        MostrarFotos();
    }

    private void MostrarFotos()
    {
        while (_fotos.Controls.Count > 0) _fotos.Controls[0].Dispose();
        if (_p.Id == 0)
            foreach (var f in _pendientes.ToList()) Mostrar(f.Mini, "Se guarda con el producto", null, () => _pendientes.Remove(f), null);
        else
            foreach (var f in _s.Productos.Imagenes(_p.Id))
                Mostrar(f.Miniatura, f.EsPrincipal ? "Principal" : "", f.EsPrincipal ? null : () => _s.Productos.MarcarPrincipal(_p.Id, f.Id), () => _s.Productos.EliminarImagen(_p.Id, f.Id), () => VerGrande(f.Id));
        if (_fotos.Controls.Count == 0) _fotos.Controls.Add(Texto("Sin fotos todavía.", color: TintaSuave));

        void Mostrar(byte[] mini, string pie, Action? principal, Action eliminar, Action? ver)
        {
            var caja = new TableLayoutPanel { Width = P(176), Height = P(230), BackColor = Superficie, Margin = new(P(6)), Padding = new(P(6)), ColumnCount = 1 };
            var pic = new PictureBox { Image = Imagenes.Desde(mini), SizeMode = PictureBoxSizeMode.Zoom, Width = P(162), Height = P(140), Margin = new(0), Cursor = ver is null ? Cursors.Default : Cursors.Hand };
            pic.Disposed += (_, _) => pic.Image?.Dispose();
            if (ver is not null) pic.Click += (_, _) => Intentar(this, ver);
            caja.Controls.Add(pic);
            caja.Controls.Add(Texto(pie == "" ? " " : pie, 9, true, Verde));
            var b = new FlowLayoutPanel { AutoSize = true, Margin = new(0) };
            if (_puede && principal is not null) b.Controls.Add(Chico("Principal", principal));
            if (_puede) b.Controls.Add(Chico("Eliminar", eliminar));
            caja.Controls.Add(b);
            _fotos.Controls.Add(caja);
        }
        LinkLabel Chico(string t, Action a)
        {
            var l = new LinkLabel { Text = t, AutoSize = true, Font = Fuente(9), LinkColor = Naranja };
            l.LinkClicked += (_, _) => { if (Intentar(this, a)) BeginInvoke(MostrarFotos); };
            return l;
        }
    }

    private void VerGrande(int imagenId)
    {
        using var img = Imagenes.Desde(_s.Productos.Foto(_p.Id, imagenId));
        using var f = new Form { Text = _p.Nombre, Size = new(P(800), P(700)), StartPosition = FormStartPosition.CenterParent, ShowIcon = false, MinimizeBox = false, BackColor = Superficie };
        f.Controls.Add(new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, Image = img });
        f.ShowDialog(this);
    }
}

public sealed class PresentacionForm : Dialogo
{
    public PresentacionForm(Presentacion x) : base("Presentación", 240)
    {
        var nombre = Entrada("Nombre", x.Nombre, 60);
        nombre.PlaceholderText = "Caja x 100";
        var factor = Campo("Contiene", new Numero(3, minimo: 0) { Value = x.Factor });
        var barras = Entrada("Código de barras", x.CodigoBarras, 50);
        var auto = Casilla("Precio automático (precio unitario x contenido)", x.PrecioVenta is null);
        var precio = Campo("Precio fijo Gs.", new Numero { Value = x.PrecioVenta ?? 0, Enabled = x.PrecioVenta is not null });
        auto.CheckedChanged += (_, _) => precio.Enabled = !auto.Checked;
        Aceptar("Aceptar", () =>
        {
            if (nombre.Text.Trim() == "") throw new ReglaNegocioException("Completá el nombre, por ejemplo «Caja x 100».");
            if (factor.Value <= 0) throw new ReglaNegocioException("El contenido debe ser mayor que cero.");
            if (!auto.Checked && precio.Value <= 0) throw new ReglaNegocioException("Ingresá el precio fijo o elegí el automático.");
            (x.Nombre, x.Factor, x.CodigoBarras, x.PrecioVenta) = (nombre.Text.Trim(), factor.Value, barras.Text, auto.Checked ? null : precio.Value);
        });
    }
}

public sealed class MovimientoForm : Dialogo
{
    public MovimientoForm(Servicios s, Producto p) : base("Mover stock")
    {
        Nota($"{p.Nombre}\nStock actual: {Cant(p.Stock, p.Unidad)}");
        var tipo = Campo("Tipo", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
        tipo.Items.AddRange(["Entrada (suma)", "Salida (resta)", "Recuento (fija el total contado)"]);
        tipo.SelectedIndex = 0;
        var cant = Campo("Cantidad", new Numero(p.AdmiteFraccion ? 3 : 0));
        var motivo = Entrada("Motivo", "", 200);
        motivo.PlaceholderText = "Rotura, uso interno, inventario...";
        Aceptar("Registrar", () => s.Stock.Registrar(p.Id, new[] { TiposMovimiento.Entrada, TiposMovimiento.Salida, TiposMovimiento.Recuento }[tipo.SelectedIndex], cant.Value, motivo.Text));
    }
}

public sealed class EtiquetasForm : Dialogo
{
    public bool Todos { get; private set; }
    public int Copias { get; private set; }

    public EtiquetasForm(Producto p, int enLista) : base("Etiquetas con código de barras")
    {
        Nota("Se genera un PDF A4 con 24 etiquetas por hoja: nombre, precio y código de barras.");
        var uno = Campo("", new RadioButton { Text = p.Nombre, Checked = true, AutoSize = true, UseMnemonic = false });
        var todos = Campo("", new RadioButton { Text = $"Los {enLista} productos de la lista", AutoSize = true });
        uno.Parent = todos.Parent = Cuerpo;
        var n = Campo("Copias de cada una", new Numero(0, 500, 1) { Value = 1 });
        Aceptar("Generar", () => (Todos, Copias) = (todos.Checked, (int)n.Value));
    }
}

public sealed class AumentoForm : Dialogo
{
    public AumentoForm(Servicios s) : base("Aumentar precios")
    {
        Nota("Cambia el costo y el precio de venta en el mismo porcentaje. El margen no se modifica. Para bajar, usá un número negativo.");
        var cat = Campo("Categoría", new Selector<Categoria>());
        cat.Cargar(s.Productos.Categorias(), "Todas");
        var prov = Campo("Proveedor", new Selector<Proveedor>());
        prov.Cargar(s.Proveedores.Listar(), "Todos");
        var pct = Campo("Porcentaje", new Numero(2, 1000, -99));
        Aceptar("Aplicar", () =>
        {
            var n = s.Productos.ContarAumento(cat.Valor?.Id, prov.Valor?.Id);
            if (n == 0) throw new ReglaNegocioException("Ningún producto coincide con el filtro.");
            if (pct.Value == 0) throw new ReglaNegocioException("Ingresá un porcentaje distinto de cero.");
            if (!Confirmar(this, $"Se van a cambiar {n} productos en un {pct.Value:0.##} %. ¿Continuar?")) throw new ReglaNegocioException("No se cambió ningún precio.");
            s.Productos.AumentarCostos(cat.Valor?.Id, prov.Valor?.Id, pct.Value);
        });
    }
}

public sealed class CategoriasForm : Dialogo
{
    public CategoriasForm(Servicios s) : base("Categorías")
    {
        var t = new Tabla<Categoria>().Col("Nombre", c => c.Nombre).Col("Estado", c => c.Activo ? "Activa" : "De baja", 90);
        t.Dock = DockStyle.None;
        t.Size = new(P(420), P(320));
        Cuerpo.Controls.Add(t);
        Cuerpo.SetColumnSpan(t, 2);
        void Cargar() => t.Cargar(s.Productos.Categorias(true));
        void Editar(Categoria c)
        {
            var d = new Dialogo(c.Id == 0 ? "Nueva categoría" : "Categoría");
            var nombre = d.Entrada("Nombre", c.Nombre, 80);
            var activo = d.Casilla("Activa", c.Activo);
            d.Aceptar("Guardar", () => s.Productos.GuardarCategoria(new Categoria { Id = c.Id, Nombre = nombre.Text, Activo = activo.Checked }));
            if (d.Mostrar(this)) Cargar();
        }
        t.Elegido += Editar;
        Botones.Controls.AddRange([Boton("Cerrar", () => DialogResult = DialogResult.Cancel), Boton("Editar", () => Editar(t.Exigir("una categoría"))), Boton("Nueva", () => Editar(new Categoria()), Estilo.Primario)]);
        Load += (_, _) => Cargar();
    }
}

public sealed class ImportarForm : Dialogo
{
    public ImportarForm(Servicios s) : base("Importar productos desde Excel")
    {
        Nota("1. Descargá la plantilla y completala.   2. Elegí el archivo.   3. Revisá la lista y confirmá.\nSi el código ya existe, se actualizan los datos pero no el stock. Las celdas vacías no cambian nada.");
        var t = new Tabla<FilaImportada> { TextoVacio = "Todavía no elegiste un archivo" }.Col("Fila", f => f.Fila, 60).Col("Código", f => f.Codigo, 120).Col("Nombre", f => f.Nombre).Col("Resultado", f => f.Resultado, 260);
        t.Resaltar = f => f.Valida ? null : (Rojo, FondoAlerta);
        t.Dock = DockStyle.None;
        t.Size = new(P(820), P(380));
        Cuerpo.Controls.Add(t);
        Cuerpo.SetColumnSpan(t, 2);
        var ok = Aceptar("Importar", () =>
        {
            var (n, a) = s.Importacion.Aplicar(t.Filas);
            Avisar(this, $"Listo: {n} productos nuevos y {a} actualizados.");
        });
        ok.Enabled = false;
        Botones.Controls.Add(Boton("Elegir archivo...", () =>
        {
            using var d = new OpenFileDialog { Filter = "Excel|*.xlsx" };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            t.Cargar(s.Importacion.Analizar(d.FileName));
            var v = t.Filas.Count(f => f.Valida);
            ok.Enabled = v > 0;
            ok.Text = v == t.Filas.Count ? $"Importar {v}" : $"Importar {v} (omitir {t.Filas.Count - v} con error)";
        }));
        Botones.Controls.Add(Boton("Descargar plantilla", () =>
        {
            using var d = new SaveFileDialog { FileName = "Plantilla de productos.xlsx", Filter = "Excel|*.xlsx" };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            ImportacionServicio.GuardarPlantilla(d.FileName);
            Vista.AbrirArchivo(d.FileName);
        }));
    }
}
