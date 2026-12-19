using Tornillo.Core;
using Tornillo.Datos;
using static Tornillo.App.Tema;

namespace Tornillo.App;

public sealed class MovimientosVista : Vista
{
    private readonly DateTimePicker _desde, _hasta;
    private readonly TextBox _buscar;
    private readonly Tabla<MovimientoStock> _tabla = new() { TextoVacio = "No hay movimientos en esas fechas" };

    public MovimientosVista(Servicios s) : base(s)
    {
        (_desde, _hasta) = Fechas(Actualizar, 7);
        _buscar = Buscador("Filtrar por producto", Actualizar, 240);
        _tabla.ColFecha("Fecha", m => m.Fecha).Col("Código", m => m.Codigo, 90).Col("Producto", m => m.Producto, -200).Col("Tipo", m => m.Tipo, 150)
            .Col("Cantidad", m => m.Cantidad, 90, "+#,0.###;-#,0.###;0", true).Col("Quedó", m => m.StockResultante, 90, "#,0.###", true).Col("Motivo", m => m.Motivo, -130).Col("Usuario", m => m.Usuario, 140);
        Contenido.Controls.Add(Tarjeta(_tabla));
    }

    public override void Actualizar() => _tabla.Cargar(S.Stock.Movimientos(_desde.Value, _hasta.Value, texto: _buscar.Text));
}

public sealed class VentasVista : Vista
{
    private readonly DateTimePicker _desde, _hasta;
    private readonly TextBox _buscar;
    private readonly Tabla<Venta> _ventas = new() { TextoVacio = "No hay ventas en esas fechas" };
    private readonly Tabla<VentaLinea> _detalle = new() { TextoVacio = "Elegí una venta" };
    private readonly Label _pie = new() { Dock = DockStyle.Bottom, Height = P(92), Font = Fuente(), Padding = new(P(12), P(8), P(12), 0), UseMnemonic = false };

    public VentasVista(Servicios s) : base(s)
    {
        (_desde, _hasta) = Fechas(Actualizar);
        _buscar = Buscador("Número, cliente o vendedor", Actualizar, 220);
        Accion("Ticket", () => Comprobantes.Imprimir(this, S, _ventas.Exigir("una venta").Id));
        Accion("PDF", () => Comprobantes.Pdf(S, _ventas.Exigir("una venta").Id));
        Accion("Anular", Anular, Estilo.Peligro, Permisos.VentasAnular);
        _ventas.Col("N.º", v => v.Id, 55).ColFecha("Fecha", v => v.Fecha).Col("Cliente", v => v.Cliente ?? "Consumidor final").Col("Vendedor", v => v.Usuario).Col("Estado", v => v.Estado, 90).ColPlata("Total Gs.", v => v.Total, 105);
        _ventas.Resaltar = v => v.Anulada ? (TintaSuave, Fondo) : null;
        _ventas.SelectionChanged += (_, _) => Intentar(this, Detalle);
        _detalle.Col("Producto", l => l.Descripcion, -200).Col("Cantidad", l => Cant(l.Cantidad, l.Unidad), 90, derecha: true).ColPlata("Importe Gs.", l => l.Importe, 110);
        var lado = new Panel();
        _detalle.Dock = DockStyle.Fill;
        lado.Controls.Add(_detalle);
        lado.Controls.Add(_pie);
        Contenido.Controls.Add(Columnas((Tarjeta(_ventas), 62), (Tarjeta(lado, "Detalle"), 38)));
    }

    public override void Actualizar() { _ventas.Cargar(S.Ventas.Listar(_desde.Value, _hasta.Value, _buscar.Text)); Detalle(); }

    private void Detalle()
    {
        var v = _ventas.Actual is Venta x ? S.Ventas.Obtener(x.Id) : null;
        _detalle.Cargar(v?.Lineas ?? []);
        _pie.Text = v is null ? "" : $"{(v.DescuentoPct > 0 ? $"Descuento {v.DescuentoPct:0.##} %   " : "")}Total {Plata(v.Total)}\n{string.Join("   ", v.Pagos.Select(p => $"{p.Medio}: {Plata(p.Importe)}"))}{(v.Anulada ? $"\nAnulada: {v.MotivoAnulacion}" : "")}";
    }

    private void Anular()
    {
        var v = _ventas.Exigir("una venta");
        var d = new Dialogo($"Anular venta {v.Id}");
        d.Nota($"Total {Plata(v.Total)}. Se devuelve el stock y se descuenta el pago de la caja abierta. No se puede deshacer.");
        var motivo = d.Entrada("Motivo", "", 200);
        d.Aceptar("Anular venta", () => S.Ventas.Anular(v.Id, motivo.Text));
        if (d.Mostrar(this)) Actualizar();
    }
}

public sealed class CajaVista : Vista
{
    private readonly Label _resumen = new() { Dock = DockStyle.Fill, Font = Fuente(11), Padding = new(P(14), P(10), P(14), 0), UseMnemonic = false };
    private readonly Tabla<CajaMovimiento> _movs = new() { TextoVacio = "Sin movimientos todavía" };
    private readonly Tabla<CajaSesion> _historial = new() { TextoVacio = "Todavía no se cerró ninguna caja" };
    private readonly Button _abrir, _ingreso, _retiro, _cerrar;

    public CajaVista(Servicios s) : base(s)
    {
        _abrir = Accion("Abrir caja", Abrir, Estilo.Primario)!;
        _ingreso = Accion("Ingresar efectivo", () => Mover(1))!;
        _retiro = Accion("Retirar efectivo", () => Mover(-1))!;
        _cerrar = Accion("Cerrar caja", Cerrar, Estilo.Primario)!;
        _movs.ColFecha("Fecha", m => m.Fecha).Col("Concepto", m => m.Concepto, -200).Col("Medio", m => m.Medio, 120).ColPlata("Importe Gs.", m => m.Importe).Col("Usuario", m => m.Usuario, 140);
        _movs.Resaltar = m => m.Importe < 0 ? (Rojo, Superficie) : null;
        _historial.ColFecha("Apertura", c => c.Apertura).ColFecha("Cierre", c => c.Cierre).Col("Equipo", c => c.Equipo, -100).ColPlata("Esperado Gs.", c => c.EfectivoEsperado, 110).ColPlata("Contado Gs.", c => c.EfectivoContado, 110).ColPlata("Diferencia Gs.", c => c.Diferencia, 110);
        _historial.Resaltar = c => c.Diferencia < 0 ? (Rojo, Superficie) : null;
        Contenido.Controls.Add(Filas((Tarjeta(_resumen), SizeType.Absolute, 104), (Tarjeta(_movs, "Movimientos de la caja abierta"), SizeType.Percent, 55), (Tarjeta(_historial, "Cajas cerradas"), SizeType.Percent, 45)));
    }

    public override void Actualizar()
    {
        var c = S.Caja.Abierta();
        _abrir.Visible = c is null;
        _ingreso.Visible = _retiro.Visible = _cerrar.Visible = c is not null;
        _historial.Cargar(S.Caja.Historial());
        if (c is null) { _resumen.Text = "La caja de esta computadora está cerrada."; _movs.Cargar([]); return; }
        var (movs, medios, efectivo) = S.Caja.Detalle(c.Id);
        _movs.Cargar(movs);
        var otros = medios.Where(m => m.Key != MediosPago.Efectivo).Select(m => $"{m.Key}: {Plata(m.Value)}").ToList();
        _resumen.Text = $"Abierta por {c.Usuario} el {c.Apertura:dd/MM/yyyy 'a las' HH:mm}, con {Plata(c.MontoInicial)}\nEfectivo que debería haber: {Plata(efectivo)}\n{(otros.Count == 0 ? "Sin cobros con otros medios" : string.Join("     ", otros))}";
    }

    private void Abrir()
    {
        var d = new Dialogo("Abrir caja");
        d.Nota("Contá el efectivo que hay para dar vuelto.");
        var n = d.Campo("Efectivo inicial Gs.", new Numero());
        d.Aceptar("Abrir", () => S.Caja.Abrir(n.Value));
        if (d.Mostrar(this)) Actualizar();
    }

    private void Mover(int signo)
    {
        var d = new Dialogo(signo > 0 ? "Ingresar efectivo" : "Retirar efectivo");
        var n = d.Campo("Importe Gs.", new Numero());
        var concepto = d.Entrada("Concepto", "", 200);
        d.Aceptar("Registrar", () => S.Caja.Mover(signo * n.Value, concepto.Text));
        if (d.Mostrar(this)) Actualizar();
    }

    private void Cerrar()
    {
        var d = new Dialogo("Cerrar caja");
        d.Nota("Contá el efectivo del cajón. Después de confirmar, el sistema te muestra si sobra o falta.");
        var n = d.Campo("Efectivo contado Gs.", new Numero());
        var dif = 0m;
        d.Aceptar("Cerrar caja", () => dif = S.Caja.Cerrar(n.Value));
        if (!d.Mostrar(this)) return;
        Avisar(FindForm(), dif == 0 ? "Caja cerrada. El efectivo coincide." : $"Caja cerrada. {(dif > 0 ? "Sobran" : "Faltan")} {Plata(Math.Abs(dif))}.", dif == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        Actualizar();
    }
}

public sealed class ClientesVista : Vista
{
    private readonly TextBox _buscar;
    private readonly CheckBox _inactivos;
    private readonly Tabla<Cliente> _tabla = new() { TextoVacio = "No hay clientes" };
    private readonly Tabla<MovimientoCuenta> _cuenta = new() { TextoVacio = "Sin movimientos en cuenta corriente" };

    public ClientesVista(Servicios s) : base(s)
    {
        _buscar = Buscador("Buscar por nombre o documento", Actualizar);
        _inactivos = Filtro(new CheckBox { Text = "Ver dados de baja", AutoSize = true }, 140);
        _inactivos.CheckedChanged += (_, _) => Intentar(this, Actualizar);
        Accion("Nuevo cliente", () => Editar(new Cliente()), Estilo.Primario, Permisos.ClientesGestionar);
        Accion("Editar", () => Editar(_tabla.Exigir("un cliente")), permiso: Permisos.ClientesGestionar);
        Accion("Cobrar deuda", Cobrar, permiso: Permisos.ClientesCobrar);
        _tabla.Col("Cliente", c => c.Nombre, -200).Col("Teléfono", c => c.Telefono, 120).ColPlata("Límite Gs.", c => c.LimiteCredito).ColPlata("Debe Gs.", c => c.Saldo);
        _tabla.Resaltar = c => !c.Activo ? (TintaSuave, Fondo) : null;
        if (Puede(Permisos.ClientesGestionar)) _tabla.Elegido += Editar;
        _tabla.SelectionChanged += (_, _) => Intentar(this, VerCuenta);
        _cuenta.ColFecha("Fecha", m => m.Fecha).Col("Concepto", m => m.Concepto).ColPlata("Compra Gs.", m => m.Debe, 100).ColPlata("Pago Gs.", m => m.Haber, 100).ColPlata("Saldo Gs.", m => m.Saldo, 110);
        Contenido.Controls.Add(Columnas((Tarjeta(_tabla), 48), (Tarjeta(_cuenta, "Cuenta corriente"), 52)));
    }

    public override void Actualizar() { _tabla.Cargar(S.Clientes.Listar(_buscar.Text, _inactivos.Checked)); VerCuenta(); }
    private void VerCuenta() => _cuenta.Cargar(_tabla.Actual is Cliente c ? S.Clientes.Cuenta(c.Id) : []);

    private void Editar(Cliente c)
    {
        var d = new Dialogo(c.Id == 0 ? "Nuevo cliente" : "Cliente");
        var nombre = d.Entrada("Nombre *", c.Nombre, 120);
        var doc = d.Entrada("CI o RUC", c.Documento, 20);
        var tel = d.Entrada("Teléfono", c.Telefono, 40);
        var mail = d.Entrada("Email", c.Email, 120);
        var dir = d.Entrada("Dirección", c.Direccion, 200);
        var lim = d.Campo("Límite de crédito Gs.", new Numero { Value = c.LimiteCredito });
        d.Nota("Es lo máximo que puede deber en cuenta corriente. Con 0 no se le fía.");
        var act = d.Casilla("Activo", c.Activo);
        d.Aceptar("Guardar", () => S.Clientes.Guardar(new Cliente { Id = c.Id, Nombre = nombre.Text, Documento = doc.Text, Telefono = tel.Text, Email = mail.Text, Direccion = dir.Text, LimiteCredito = lim.Value, Activo = act.Checked }));
        if (d.Mostrar(this)) Actualizar();
    }

    private void Cobrar()
    {
        var c = _tabla.Exigir("un cliente");
        if (c.Saldo <= 0) throw new ReglaNegocioException($"{c.Nombre} no tiene deuda.");
        var d = new Dialogo("Cobrar deuda");
        d.Nota($"{c.Nombre} debe {Plata(c.Saldo)}. El cobro entra en la caja abierta.");
        var n = d.Campo("Importe Gs.", new Numero { Value = c.Saldo });
        var medio = d.Campo("Medio", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
        medio.Items.AddRange(MediosPago.DeCaja);
        medio.SelectedIndex = 0;
        d.Aceptar("Cobrar", () => S.Clientes.Cobrar(c.Id, n.Value, (string)medio.SelectedItem!));
        if (d.Mostrar(this)) Actualizar();
    }
}

public sealed class ProveedoresVista : Vista
{
    private readonly CheckBox _inactivos;
    private readonly Tabla<Proveedor> _tabla = new() { TextoVacio = "No hay proveedores" };

    public ProveedoresVista(Servicios s) : base(s)
    {
        Accion("Nuevo proveedor", () => Editar(new Proveedor()), Estilo.Primario);
        Accion("Editar", () => Editar(_tabla.Exigir("un proveedor")));
        _inactivos = Filtro(new CheckBox { Text = "Ver dados de baja", AutoSize = true }, 140);
        _inactivos.CheckedChanged += (_, _) => Intentar(this, Actualizar);
        _tabla.Col("Proveedor", p => p.Nombre, -160).Col("RUC", p => p.Ruc, 130).Col("Contacto", p => p.Contacto).Col("Teléfono", p => p.Telefono, 130).Col("Email", p => p.Email).Col("Dirección", p => p.Direccion);
        _tabla.Resaltar = p => p.Activo ? null : (TintaSuave, Fondo);
        _tabla.Elegido += Editar;
        Contenido.Controls.Add(Tarjeta(_tabla));
    }

    public override void Actualizar() => _tabla.Cargar(S.Proveedores.Listar(_inactivos.Checked));

    private void Editar(Proveedor p)
    {
        var d = new Dialogo(p.Id == 0 ? "Nuevo proveedor" : "Proveedor");
        var nombre = d.Entrada("Nombre *", p.Nombre, 120);
        var ruc = d.Entrada("RUC", p.Ruc, 20);
        var con = d.Entrada("Contacto", p.Contacto);
        var tel = d.Entrada("Teléfono", p.Telefono, 40);
        var mail = d.Entrada("Email", p.Email, 120);
        var dir = d.Entrada("Dirección", p.Direccion, 200);
        var act = d.Casilla("Activo", p.Activo);
        d.Aceptar("Guardar", () => S.Proveedores.Guardar(new Proveedor { Id = p.Id, Nombre = nombre.Text, Ruc = ruc.Text, Contacto = con.Text, Telefono = tel.Text, Email = mail.Text, Direccion = dir.Text, Activo = act.Checked }));
        if (d.Mostrar(this)) Actualizar();
    }
}

public sealed class ComprasVista : Vista
{
    private readonly ComboBox _estado;
    private readonly Tabla<Compra> _tabla = new() { TextoVacio = "No hay pedidos" };
    private readonly Tabla<CompraLinea> _detalle = new() { TextoVacio = "Elegí un pedido" };

    public ComprasVista(Servicios s) : base(s)
    {
        _estado = Filtro(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, 150);
        _estado.Items.AddRange(["Todos", EstadosCompra.Pendiente, EstadosCompra.Recibida, EstadosCompra.Anulada]);
        _estado.SelectedIndex = 0;
        _estado.SelectedIndexChanged += (_, _) => Intentar(this, Actualizar);
        Accion("Nuevo pedido", () => Editar(null), Estilo.Primario, Permisos.ComprasGestionar);
        Accion("Editar", () => Editar(_tabla.Exigir("un pedido")), permiso: Permisos.ComprasGestionar);
        Accion("Recibir mercadería", Recibir, permiso: Permisos.ComprasRecibir);
        Accion("PDF", () =>
        {
            var c = S.Compras.Obtener(_tabla.Exigir("un pedido").Id);
            if (ElegirDestino($"Pedido {c.Id}.pdf", "PDF|*.pdf") is not string ruta) return;
            Pdf.Pedido(c, S.Configuracion.Leer(), ruta);
            AbrirArchivo(ruta);
        });
        Accion("Anular", Anular, Estilo.Peligro, Permisos.ComprasGestionar);
        _tabla.Col("N.º", c => c.Id, 50).Col("Fecha", c => c.Fecha, 90, "dd/MM/yyyy").Col("Proveedor", c => c.Proveedor).Col("Comprobante", c => c.Comprobante, 105).Col("Estado", c => c.Estado, 85).ColPlata("Total Gs.", c => c.Total, 105);
        _tabla.Resaltar = c => c.Estado == EstadosCompra.Pendiente ? (Naranja, Superficie) : c.Estado == EstadosCompra.Anulada ? (TintaSuave, Fondo) : null;
        _tabla.SelectionChanged += (_, _) => Intentar(this, Detalle);
        _detalle.Col("Producto", l => l.Descripcion, -200).Col("Cantidad", l => l.Cantidad, 85, "#,0.###", true).ColCosto("Costo Gs.", l => l.CostoUnitario, 105).ColPlata("Importe Gs.", l => l.Importe, 115);
        Contenido.Controls.Add(Columnas((Tarjeta(_tabla), 55), (Tarjeta(_detalle, "Detalle"), 45)));
    }

    public override void Actualizar() { _tabla.Cargar(S.Compras.Listar(_estado.SelectedIndex == 0 ? null : (string)_estado.SelectedItem!)); Detalle(); }
    private void Detalle() => _detalle.Cargar(_tabla.Actual is Compra c ? S.Compras.Obtener(c.Id).Lineas : []);

    private void Editar(Compra? c)
    {
        if (c is not null && c.Estado != EstadosCompra.Pendiente) throw new ReglaNegocioException("Solo se pueden editar pedidos pendientes.");
        if (new CompraForm(S, c is null ? new Compra() : S.Compras.Obtener(c.Id)).Mostrar(this)) Actualizar();
    }

    private void Recibir()
    {
        var c = _tabla.Exigir("un pedido");
        if (c.Estado != EstadosCompra.Pendiente) throw new ReglaNegocioException("Ese pedido ya no está pendiente.");
        var d = new Dialogo($"Recibir pedido {c.Id}");
        d.Nota($"{c.Proveedor} · {Plata(c.Total)}. Se suma al stock todo lo pedido. Si llegó otra cantidad, cancelá y editá el pedido antes.");
        var comp = d.Entrada("Factura o remito", c.Comprobante, 50);
        var costos = d.Casilla("Actualizar costos y precios con los de este pedido", true);
        var caja = d.Casilla("Pagar ahora en efectivo desde la caja", false);
        caja.Enabled = Puede(Permisos.CajaOperar);
        d.Aceptar("Recibir", () => S.Compras.Recibir(c.Id, comp.Text, costos.Checked, caja.Checked));
        if (d.Mostrar(this)) Actualizar();
    }

    private void Anular()
    {
        var c = _tabla.Exigir("un pedido");
        if (Confirmar(FindForm(), $"¿Anular el pedido {c.Id} a {c.Proveedor}?")) { S.Compras.Anular(c.Id); Actualizar(); }
    }
}

public sealed class CompraForm : Dialogo
{
    public CompraForm(Servicios s, Compra c) : base(c.Id == 0 ? "Nuevo pedido" : $"Pedido {c.Id}", 320)
    {
        var prov = Campo("Proveedor", new Selector<Proveedor>());
        prov.Cargar(s.Proveedores.Listar(true).Where(p => p.Activo || p.Id == c.ProveedorId), "Elegir...", p => p.Id == c.ProveedorId);
        var comp = Entrada("Comprobante", c.Comprobante, 50);
        var total = Texto("", 14, true);
        var t = new Tabla<CompraLinea> { TextoVacio = "Agregá productos o usá «Sugerir faltantes»" };
        decimal Leer(string x) => ImportacionServicio.Numero(x) is decimal n and >= 0 ? n : throw new ReglaNegocioException("Ingresá un número válido.");
        decimal LeerDinero(string x) => ImportacionServicio.Dinero(x) is decimal n and >= 0 ? n : throw new ReglaNegocioException("Ingresá un número válido.");
        t.Col("Producto", l => l.Descripcion, -220).Col("Cantidad", l => l.Cantidad, 100, "#,0.###", true, (l, x) => l.Cantidad = Leer(x)).ColCosto("Costo Gs.", l => l.CostoUnitario, 130, (l, x) => l.CostoUnitario = LeerDinero(x)).ColPlata("Importe Gs.", l => l.Importe, 130);
        t.Dock = DockStyle.None;
        t.Size = new(P(760), P(320));
        void Refrescar() { t.Cargar(c.Lineas); total.Text = "Total " + Plata(c.Lineas.Sum(l => l.Importe)); }
        t.Cambio += Refrescar;

        var acciones = new FlowLayoutPanel { AutoSize = true, Margin = new(0, P(6), 0, 0) };
        acciones.Controls.AddRange([
            Boton("Agregar producto", () =>
            {
                var d = new ElegirProductoForm(s);
                if (!d.Mostrar(this)) return;
                c.Lineas.Add(d.Linea!);
                Refrescar();
            }, Estilo.Primario),
            Boton("Sugerir faltantes", () =>
            {
                if (prov.Valor is not Proveedor p) throw new ReglaNegocioException("Elegí primero el proveedor.");
                var nuevas = s.Compras.SugerirFaltantes(p.Id).Where(l => c.Lineas.All(x => x.ProductoId != l.ProductoId)).ToList();
                if (nuevas.Count == 0) throw new ReglaNegocioException("No hay más productos de este proveedor para reponer.");
                c.Lineas.AddRange(nuevas);
                Refrescar();
            }),
            Boton("Quitar", () => { c.Lineas.Remove(t.Exigir("un producto")); Refrescar(); }, Estilo.Peligro)]);
        foreach (var x in new Control[] { acciones, t, total }) { Cuerpo.Controls.Add(x); Cuerpo.SetColumnSpan(x, 2); }
        total.Anchor = AnchorStyles.Right;
        Nota("La cantidad y el costo se editan directamente en la lista. El costo es por la presentación comprada.");
        Aceptar("Guardar pedido", () => { t.EndEdit(); c.ProveedorId = prov.Valor?.Id ?? 0; c.Comprobante = comp.Text; s.Compras.Guardar(c); });
        AcceptButton = null;
        Load += (_, _) => Refrescar();
    }
}

public sealed class ElegirProductoForm : Dialogo
{
    public CompraLinea? Linea { get; private set; }

    public ElegirProductoForm(Servicios s) : base("Agregar producto", 420)
    {
        var buscar = Entrada("Buscar");
        var t = new Tabla<Producto> { TextoVacio = "No se encontraron productos" }.Col("Código", p => p.Codigo, 90).Col("Producto", p => p.Nombre).Col("Stock", p => Cant(p.Stock, p.Unidad), 100, derecha: true);
        t.Dock = DockStyle.None;
        t.Size = new(P(560), P(260));
        Cuerpo.Controls.Add(t);
        Cuerpo.SetColumnSpan(t, 2);
        var forma = Campo("Comprar por", new Selector<Presentacion>());
        var cant = Campo("Cantidad", new Numero(3) { Value = 1 });
        var costo = Campo("Costo Gs.", new Numero());
        Producto? p = null;
        void Elegir()
        {
            if (t.Actual?.Id == p?.Id) return;
            p = t.Actual is null ? null : s.Productos.Obtener(t.Actual.Id);
            forma.Cargar(p?.Presentaciones ?? [], p?.Unidad ?? "");
            Costo();
        }
        void Costo() => costo.Value = p is null ? 0 : Math.Min(costo.Maximum, p.Costo * (forma.Valor?.Factor ?? 1));
        t.SelectionChanged += (_, _) => Intentar(this, Elegir);
        forma.SelectedIndexChanged += (_, _) => Costo();
        buscar.TextChanged += (_, _) => Intentar(this, () => t.Cargar(s.Productos.Buscar(new(buscar.Text))));
        Aceptar("Agregar", () =>
        {
            if (p is null) throw new ReglaNegocioException("Elegí un producto.");
            var x = forma.Valor;
            var nombre = x is null ? p.Nombre : $"{p.Nombre} · {x.Nombre}";
            Calculos.ValidarCantidad(cant.Value, x is null && p.AdmiteFraccion, nombre);
            Linea = new CompraLinea { ProductoId = p.Id, PresentacionId = x?.Id, Descripcion = nombre, Cantidad = cant.Value, Factor = x?.Factor ?? 1, CostoUnitario = costo.Value };
        });
        Load += (_, _) => t.Cargar(s.Productos.Buscar(new()));
    }
}
