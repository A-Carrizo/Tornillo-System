using System.Data;
using System.Drawing.Imaging;
using Dapper;
using Microsoft.Data.SqlClient;
using Tornillo.App;
using Tornillo.Core;
using Tornillo.Datos;

// Recorre la aplicación real con datos ficticios, prueba los flujos principales y guarda las capturas del manual.
// Uso: dotnet run --project tools/Tornillo.Capturas -- <carpeta de salida>
// Trabaja sobre una base temporal propia, que borra al terminar.
internal static class Capturas
{
    private static string _salida = "";
    private static int _fallas;

    [STAThread]
    private static int Main(string[] args)
    {
        _salida = Path.GetFullPath(args.Length > 0 ? args[0] : "docs/capturas");
        Directory.CreateDirectory(_salida);
        Tornillo.App.Program.Iniciar();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);

        var db = new BaseDatos($"Server=localhost;Database=Tornillo_Capturas_{Guid.NewGuid():N};Integrated Security=true;TrustServerCertificate=true");
        try { db.Preparar(); Recorrer(db); }
        catch (Exception e) { Console.WriteLine("ERROR " + e); _fallas++; }
        finally
        {
            SqlConnection.ClearAllPools();
            var b = new SqlConnectionStringBuilder(db.Cadena) { InitialCatalog = "master" };
            using var cn = new SqlConnection(b.ConnectionString);
            cn.Execute($"ALTER DATABASE [{db.Nombre}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{db.Nombre}]");
        }
        Console.WriteLine(_fallas == 0 ? "Todo bien" : $"{_fallas} fallas");
        return _fallas;
    }

    private static void Recorrer(BaseDatos db)
    {
        using (var f = new PrimerInicioForm(db)) Capturar(f, "02-primer-inicio");
        using (var f = new ConexionForm(new AjustesLocales())) Capturar(f, "01-conexion");

        var acceso = new AccesoServicio(db);
        acceso.CrearPrimerAdministrador("admin", "Administrador Ejemplo", "clave-de-ejemplo");
        var sesion = acceso.Ingresar("admin", "clave-de-ejemplo");
        DatosEjemplo.Cargar(db, sesion, Imagenes.Ilustrar);
        var s = new Servicios(db, sesion, "MOSTRADOR-1");
        s.Configuracion.Guardar(new DatosComercio { Nombre = "Ferretería Ejemplo", Direccion = "Calle Falsa 123", Telefono = "000-0000" });
        var vendedor = s.Usuarios.Roles().Single(r => r.Nombre == "Vendedor");
        s.Usuarios.Guardar(new Usuario { NombreUsuario = "vendedor", NombreCompleto = "Vendedor Ejemplo", RolId = vendedor.Id }, "clave-de-ejemplo");
        var sesionVendedor = acceso.Ingresar("vendedor", "clave-de-ejemplo");
        db.Leer(cn => cn.Execute("UPDATE dbo.Auditoria SET Equipo = N'MOSTRADOR-1'"));

        using (var f = new LoginForm(db, "Ferretería Ejemplo"))
        {
            f.Show();
            var cajas = Todos<TextBox>(f).ToList();
            var usuario = cajas.Single(c => !c.UseSystemPasswordChar);
            var clave = cajas.Single(c => c.UseSystemPasswordChar);
            usuario.Text = "admin";
            clave.Text = "incorrecta";
            Apretar(f, "Ingresar");
            Verificar(f.Sesion is null && Todos<Label>(f).Any(l => l.Text.Contains("incorrectos")), "el login rechaza una contraseña mala");
            clave.Text = "clave-de-ejemplo";
            Todos<Label>(f).Single(l => l.Text.Contains("incorrectos")).Text = "";
            Capturar(f, "03-login");
            Apretar(f, "Ingresar");
            Verificar(f.Sesion?.Usuario == "admin", "el login acepta la correcta");
        }

        // Las capturas son públicas: que no aparezca el nombre real de la computadora
        db.Leer(cn => cn.Execute("UPDATE dbo.Auditoria SET Equipo = N'MOSTRADOR-1'"));

        using var p = new PrincipalForm(s) { WindowState = FormWindowState.Normal, Size = new(Tema.P(1320), Tema.P(800)) };
        p.Show();
        Capturar(p, "04-inicio");

        p.Ir("Caja");
        s.Caja.Abrir(50000);
        p.Ir("Vender");
        var vender = (VenderVista)p.Actual!;
        Producto Prod(string c) => s.Productos.PorCodigo(c)!.Value.Producto;
        var (tornillo, cable) = (Prod("TOR-001"), Prod("ELE-001"));
        vender.Sumar(tornillo, tornillo.Presentaciones[0], 2);
        vender.Sumar(tornillo, null, 15);
        vender.Sumar(cable, null, 12.5m);
        vender.Sumar(Prod("HMA-001"), null, 1);
        Capturar(p, "05-vender");
        Verificar(Falla(() => vender.Sumar(Prod("HMA-003"), null, 999)), "el carrito avisa si no alcanza el stock");
        using (var f = new ConversorForm(s, 730_000))
        {
            f.Show();
            var n = Todos<Numero>(f).ToList();
            Verificar(n[1].Value == 100 && n[2].Value == 540.74m, "el conversor pasa de guaraníes a dólares y reales");
            n[1].Value = 50;
            Verificar(n[0].Value == 365_000, "y de dólares a guaraníes");
            Capturar(f, "24-conversor");
            Teclear(n[0], "10.000");
            Verificar(n[1].Value == 1.37m && n[0].Value == 10_000, $"escribir 10.000 da diez mil ({n[0].Value})");
            Teclear(n[1], "12.5");
            Verificar(n[0].Value == 91_250 && n[1].Value == 12.5m, $"en dólares, 12.5 son doce y medio ({n[1].Value})");
        }
        using (var f = new CotizacionForm(s)) Capturar(f, "25-cotizacion");
        using (var f = new CantidadForm(tornillo)) Capturar(f, "06-cantidad");

        var pv = tornillo.PrecioVenta;
        var total = 2 * 17400 + Calculos.Importe(15, pv) + Calculos.Importe(12.5m, cable.PrecioVenta) + Prod("HMA-001").PrecioVenta;
        var venta = new VentaNueva
        {
            TotalEsperado = total,
            Items = [new() { ProductoId = tornillo.Id, PresentacionId = tornillo.Presentaciones[0].Id, Cantidad = 2 }, new() { ProductoId = tornillo.Id, Cantidad = 15 },
                new() { ProductoId = cable.Id, Cantidad = 12.5m }, new() { ProductoId = Prod("HMA-001").Id, Cantidad = 1 }]
        };
        int ventaId;
        using (var f = new CobroForm(s, venta, null))
        {
            f.Show();
            Teclear(Todos<Numero>(f).First(), (total + 1000).ToString("N0"));
            Verificar(Todos<Label>(f).Any(l => l.Text == "Vuelto Gs. 1.000"), "el vuelto se calcula mientras se escribe");
            Capturar(f, "07-cobrar");
            Apretar(f, "Confirmar venta");
            Verificar(f.VentaId > 0 && f.Vuelto == 1000, "el cobro registra la venta y calcula el vuelto");
            ventaId = f.VentaId;
        }
        Verificar(s.Ventas.Obtener(ventaId).Pagos.Single().Importe == total, "en caja entra el total, sin el vuelto");

        foreach (var (menu, archivo) in new[] { ("Caja", "08-caja"), ("Productos", "09-productos"), ("Movimientos", "12-movimientos"), ("Ventas", "13-ventas"), ("Clientes", "14-clientes"),
            ("Compras", "15-compras"), ("Proveedores", "17-proveedores"), ("Reportes", "18-reportes"), ("Usuarios", "19-usuarios"), ("Auditoría", "20-auditoria"), ("Configuración", "21-configuracion") })
        {
            p.Ir(menu);
            if (menu == "Usuarios") { var l = Todos<ListBox>(p.Actual!).First(x => x is not CheckedListBox); l.SelectedIndex = l.FindStringExact("Vendedor"); }
            if (menu == "Reportes")
            {
                var combo = Todos<ComboBox>(p.Actual!).First();
                for (var i = combo.Items.Count - 1; i >= 0; i--) { combo.SelectedIndex = i; Application.DoEvents(); }
                combo.SelectedIndex = 1;
            }
            Capturar(p, archivo);
        }

        using (var f = new ProductoForm(s, tornillo.Id))
        {
            f.Show();
            for (var i = 0; i < f.Fichas.TabPages.Count; i++)
            {
                f.Fichas.SelectedIndex = i;
                var nombre = f.Fichas.TabPages[i].Text;
                if (nombre == "Datos") Capturar(f, "10-producto-datos");
                if (nombre == "Cajas y packs") Capturar(f, "10-producto-cajas");
                if (nombre == "Fotos") Capturar(f, "11-producto-fotos");
                Application.DoEvents();
            }
        }
        using (var f = new ProductoForm(s, null))
        {
            f.Show();
            Todos<TextBox>(f).First(t => t.MaxLength == 150).Text = "Producto creado desde la pantalla";
            var cat = Todos<Selector<Categoria>>(f).Single();
            cat.SelectedIndex = 1;
            Apretar(f, "Guardar");
            Verificar(s.Productos.Buscar(new("creado pantalla")).Count == 1, "la ficha guarda un producto nuevo");
        }
        using (var f = new CompraForm(s, s.Compras.Obtener(s.Compras.Listar()[0].Id))) Capturar(f, "16-pedido");
        using (var f = new ElegirProductoForm(s)) Capturar(f, "16-elegir-producto");
        foreach (var f in new Form[] { new MovimientoForm(s, tornillo), new PresentacionForm(tornillo.Presentaciones[0]), new AumentoForm(s), new CategoriasForm(s), new ImportarForm(s), new EtiquetasForm(tornillo, 25), new VentaListaForm(s, ventaId, 1000), new CambiarClaveForm(s) })
            using (f) Capturar(f, "x-" + f.GetType().Name);

        // Impresos
        var comercio = s.Configuracion.Leer();
        var v = s.Ventas.Obtener(ventaId);
        using (var bmp = new Bitmap(630, 1000))
        {
            bmp.SetResolution(100, 100);
            using var g = Graphics.FromImage(bmp);
            g.Clear(Color.White);
            g.ScaleTransform(2, 2);
            Ticket.Dibujar(g, v, comercio, 315, true);
            bmp.Save(Path.Combine(_salida, "22-ticket.png"), ImageFormat.Png);
        }
        Pdf.Comprobante(v, comercio, Path.Combine(_salida, "x-comprobante.pdf"));
        Pdf.Pedido(s.Compras.Obtener(s.Compras.Listar()[0].Id), comercio, Path.Combine(_salida, "x-pedido.pdf"));
        Pdf.Reporte(s.Reportes.Generar("Stock valorizado", DateTime.Today, DateTime.Today), comercio, "Hoy", Path.Combine(_salida, "x-reporte.pdf"));
        Etiquetas.Generar([.. s.Productos.Buscar(new()).Select(x => new Etiquetas.Dato(x.Nombre, $"{x.Codigo} · por {x.Unidad.ToLower()}", x.CodigoBarras ?? x.Codigo, x.PrecioVenta))], Path.Combine(_salida, "x-etiquetas.pdf"));

        using var pv2 = new PrincipalForm(new Servicios(db, sesionVendedor, "MOSTRADOR-1")) { WindowState = FormWindowState.Normal, Size = new(Tema.P(1320), Tema.P(800)) };
        pv2.Show();
        Verificar(!pv2.Disponibles.Intersect(["Usuarios", "Configuración", "Compras", "Reportes", "Auditoría"]).Any() && pv2.Disponibles.Contains("Vender"), "el vendedor solo ve su menú");
        Capturar(pv2, "23-menu-vendedor");
        vender.Dispose();
    }

    private static bool Falla(Action a) { try { a(); return false; } catch (ReglaNegocioException) { return true; } }

    private static void Verificar(bool ok, string que) { Console.WriteLine($"{(ok ? "OK  " : "FALLA ")} {que}"); if (!ok) _fallas++; }

    private static IEnumerable<C> Todos<C>(Control raiz) where C : Control =>
        raiz.Controls.Cast<Control>().SelectMany(c => (c is C x ? new[] { x } : []).Concat(Todos<C>(c)));

    /// <summary>Escribe tecla por tecla en el campo, sin tocar el teclado real.</summary>
    private static void Teclear(Numero n, string texto)
    {
        var caja = Todos<TextBox>(n).Single();
        caja.SelectAll();
        foreach (var c in texto)
        {
            SendMessage(caja.Handle, 0x0102, c, 0); // WM_CHAR
            SendMessage(caja.Handle, 0x0101, char.IsAsciiDigit(c) ? c : 0xBE, 0); // WM_KEYUP
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern nint SendMessage(nint ventana, int mensaje, nint w, nint l);

    private static void Apretar(Form f, string texto) { Todos<Button>(f).Single(b => b.Text == texto).PerformClick(); Application.DoEvents(); }

    private static void Capturar(Form f, string nombre)
    {
        f.ShowInTaskbar = false;
        if (!f.Visible) f.Show();
        for (var i = 0; i < 3; i++) { Application.DoEvents(); Thread.Sleep(30); }
        using var bmp = new Bitmap(f.Width, f.Height);
        f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size));
        bmp.Save(Path.Combine(_salida, nombre + ".png"), ImageFormat.Png);
    }
}
