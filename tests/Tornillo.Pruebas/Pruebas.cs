using ClosedXML.Excel;
using Dapper;
using Microsoft.Data.SqlClient;
using Tornillo.Core;
using Tornillo.Datos;

namespace Tornillo.Pruebas;

/// <summary>
/// Base temporal real en SQL Server: se crea al empezar y se borra al terminar.
/// Se puede apuntar a otro servidor con la variable TORNILLO_PRUEBAS_SERVIDOR.
/// </summary>
public sealed class BaseTemporal : IDisposable
{
    public const string ClaveAdmin = "clave-de-prueba";
    public BaseDatos Db { get; }
    public Servicios Admin { get; }

    public BaseTemporal()
    {
        var servidor = Environment.GetEnvironmentVariable("TORNILLO_PRUEBAS_SERVIDOR") ?? "localhost";
        Db = new BaseDatos($"Server={servidor};Database=Tornillo_Test_{Guid.NewGuid():N};Integrated Security=true;TrustServerCertificate=true");
        Db.Preparar();
        new AccesoServicio(Db).CrearPrimerAdministrador("admin", "Admin de Prueba", ClaveAdmin);
        Admin = new Servicios(Db, new AccesoServicio(Db).Ingresar("admin", ClaveAdmin), "PC-PRUEBA");
        Admin.Caja.Abrir(1000);
    }

    public Servicios Con(params string[] permisos) =>
        new(Db, new Sesion(Admin.Sesion.UsuarioId, "x", "x", "x", false, permisos), "PC-PRUEBA");

    public Producto Producto(decimal costo = 100, decimal margen = 50, decimal stock = 10, string unidad = "Unidad", params Presentacion[] pres)
    {
        var cod = Guid.NewGuid().ToString("N")[..12].ToUpper();
        var cat = Admin.Productos.GuardarCategoria(new Categoria { Nombre = "Cat " + cod });
        var id = Admin.Productos.Guardar(new Producto
        {
            Codigo = cod, Nombre = "Producto " + cod, CategoriaId = cat, Costo = costo, MargenPct = margen, Stock = stock,
            Unidad = unidad, AdmiteFraccion = unidad != "Unidad", Presentaciones = [.. pres]
        });
        return Admin.Productos.Obtener(id);
    }

    public static VentaNueva Venta(decimal total, string medio, params ItemVenta[] items) =>
        new() { TotalEsperado = total, Items = [.. items], Pagos = [new PagoVenta { Medio = medio, Importe = total }] };

    public void Dispose()
    {
        SqlConnection.ClearAllPools();
        var b = new SqlConnectionStringBuilder(Db.Cadena);
        var nombre = b.InitialCatalog;
        b.InitialCatalog = "master";
        using var cn = new SqlConnection(b.ConnectionString);
        cn.Execute($"ALTER DATABASE [{nombre}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{nombre}]");
    }
}

public class ReglasTests
{
    [Theory]
    [InlineData(100, 50, 150)]
    [InlineData(12.345, 10, 14)]
    [InlineData(1, 50, 2)] // 1,5 redondea hacia arriba, igual que SQL Server
    public void Precio_sale_de_costo_y_margen(double costo, double margen, double esperado) =>
        Assert.Equal((decimal)esperado, Calculos.PrecioVenta((decimal)costo, (decimal)margen));

    [Theory]
    [InlineData("1.234,50", 1234.50)]
    [InlineData("1234.50", 1234.50)]
    [InlineData("1,234.50", 1234.50)]
    [InlineData("99,9 %", 99.9)]
    [InlineData("1.234.567", 1234567)]
    public void Numeros_de_planillas(string texto, double esperado) => Assert.Equal((decimal)esperado, ImportacionServicio.Numero(texto));

    [Theory]
    [InlineData("9.800", 9800)]
    [InlineData("Gs. 9.800", 9800)]
    [InlineData("₲ 1.250.000", 1250000)]
    [InlineData("9,800", 9800)]
    [InlineData("9800", 9800)]
    [InlineData("12,5", 12.5)]
    [InlineData("1.200,50", 1200.50)]
    public void En_guaranies_el_punto_es_de_miles(string texto, double esperado) => Assert.Equal((decimal)esperado, ImportacionServicio.Dinero(texto));

    [Fact]
    public void Convierte_a_dolares_y_reales()
    {
        var c = new Cotizacion { Dolar = 7300, Real = 1350 };
        Assert.Equal((100m, 540.74m), (c.ADolares(730_000), c.AReales(730_000)));
    }

    [Fact]
    public void Numero_invalido_da_null() => Assert.Null(ImportacionServicio.Numero("abc"));

    [Fact]
    public void Clave_se_verifica_y_no_se_guarda_en_texto()
    {
        var h = Claves.Hashear("secreta123");
        Assert.DoesNotContain("secreta123", h);
        Assert.True(Claves.Verificar("secreta123", h));
        Assert.False(Claves.Verificar("otra", h));
    }

    [Fact]
    public void Ean13_calcula_el_digito_verificador() => Assert.Equal("4006381333931", DatosEjemplo.Ean13(400638133393));
}

public class AccesoTests(BaseTemporal t) : IClassFixture<BaseTemporal>
{
    private int Rol(string nombre) => t.Admin.Usuarios.Roles().Single(r => r.Nombre == nombre).Id;

    [Fact]
    public void Preparar_dos_veces_no_rompe_nada() => t.Db.Preparar();

    [Fact]
    public void No_se_puede_crear_un_segundo_primer_administrador() =>
        Assert.Throws<ReglaNegocioException>(() => new AccesoServicio(t.Db).CrearPrimerAdministrador("otro", "Otro", "12345678"));

    [Fact]
    public void Vendedor_entra_con_sus_permisos_y_se_bloquea_tras_cinco_errores()
    {
        t.Admin.Usuarios.Guardar(new Usuario { NombreUsuario = "vende", NombreCompleto = "Vende", RolId = Rol("Vendedor") }, "vendedor1");
        var acceso = new AccesoServicio(t.Db);
        var s = acceso.Ingresar("vende", "vendedor1");
        Assert.True(s.Tiene(Permisos.VentasCrear));
        Assert.False(s.Tiene(Permisos.VentasAnular));

        for (var i = 0; i < AccesoServicio.MaximoIntentos; i++)
            Assert.Throws<ReglaNegocioException>(() => acceso.Ingresar("vende", "mal"));
        Assert.Contains("bloqueado", Assert.Throws<ReglaNegocioException>(() => acceso.Ingresar("vende", "vendedor1")).Message);
    }

    [Fact]
    public void Usuario_inactivo_no_entra()
    {
        t.Admin.Usuarios.Guardar(new Usuario { NombreUsuario = "baja", NombreCompleto = "Baja", RolId = Rol("Vendedor"), Activo = false }, "12345678");
        Assert.Throws<ReglaNegocioException>(() => new AccesoServicio(t.Db).Ingresar("baja", "12345678"));
    }

    [Fact]
    public void Siempre_queda_un_administrador()
    {
        var yo = t.Admin.Usuarios.Listar().Single(u => u.NombreUsuario == "admin");
        yo.RolId = Rol("Vendedor");
        Assert.Throws<ReglaNegocioException>(() => t.Admin.Usuarios.Guardar(yo, null));
        Assert.Equal("Administrador", t.Admin.Usuarios.Listar().Single(u => u.NombreUsuario == "admin").Rol);
    }

    [Fact]
    public void Quien_gestiona_usuarios_no_puede_darse_mas_poder()
    {
        var gestor = t.Con(Permisos.UsuariosGestionar);
        Assert.Throws<ReglaNegocioException>(() => gestor.Usuarios.Guardar(new Usuario { NombreUsuario = "h", NombreCompleto = "H", RolId = Rol("Administrador") }, "12345678"));
        Assert.Throws<ReglaNegocioException>(() => gestor.Usuarios.Guardar(new Usuario { NombreUsuario = "h", NombreCompleto = "H", RolId = Rol("Vendedor") }, "12345678"));
        Assert.Throws<ReglaNegocioException>(() => gestor.Usuarios.GuardarRol(new Rol { Nombre = "Super", Permisos = [Permisos.VentasAnular] }));
        Assert.Throws<ReglaNegocioException>(() => gestor.Usuarios.GuardarRol(new Rol { Id = Rol("Vendedor"), Nombre = "Vendedor" }));
    }

    [Fact]
    public void Rol_propio_se_edita_y_el_administrador_no()
    {
        var id = t.Admin.Usuarios.GuardarRol(new Rol { Nombre = "Cajero", Permisos = [Permisos.CajaOperar, "inventado"] });
        Assert.Equal([Permisos.CajaOperar], t.Admin.Usuarios.Roles().Single(r => r.Id == id).Permisos);
        Assert.Throws<ReglaNegocioException>(() => t.Admin.Usuarios.GuardarRol(new Rol { Id = Rol("Administrador"), Nombre = "X" }));
        t.Admin.Usuarios.EliminarRol(id);
    }
}

public class ProductoTests(BaseTemporal t) : IClassFixture<BaseTemporal>
{
    [Fact]
    public void Sin_permiso_el_servicio_rechaza_aunque_la_pantalla_lo_permita()
    {
        var nadie = t.Con();
        Assert.Throws<PermisoDenegadoException>(() => nadie.Productos.Buscar(new()));
        Assert.Throws<PermisoDenegadoException>(() => nadie.Productos.Guardar(new Producto()));
        Assert.Throws<PermisoDenegadoException>(() => nadie.Stock.Registrar(1, TiposMovimiento.Entrada, 1, "x"));
        Assert.Throws<PermisoDenegadoException>(() => nadie.Ventas.Anular(1, "x"));
        Assert.Throws<PermisoDenegadoException>(() => nadie.Reportes.Generar("Ventas por día", DateTime.Today, DateTime.Today));
        Assert.Throws<PermisoDenegadoException>(() => nadie.Configuracion.Respaldar());
    }

    [Fact]
    public void Costos_ocultos_para_quien_no_los_puede_ver()
    {
        var p = t.Producto(costo: 100);
        var visto = t.Con(Permisos.ProductosVer).Productos.Obtener(p.Id);
        Assert.Equal(0, visto.Costo);
        Assert.Equal(150, visto.PrecioVenta);
    }

    [Fact]
    public void Precio_de_la_base_coincide_con_el_calculado()
    {
        foreach (var (c, m) in new[] { (1m, 50m), (0.05m, 50m), (12.345m, 10m), (33.3333m, 33.33m), (999.9999m, 17.5m) })
            Assert.Equal(Calculos.PrecioVenta(c, m), t.Producto(c, m).PrecioVenta);
    }

    [Fact]
    public void Encuentra_por_codigo_de_barras_de_la_caja()
    {
        var p = t.Producto(pres: new Presentacion { Nombre = "Caja x 100", Factor = 100, CodigoBarras = "CAJA-100" });
        var r = t.Admin.Productos.PorCodigo("CAJA-100");
        Assert.Equal(p.Id, r!.Value.Producto.Id);
        Assert.Equal(100, r.Value.Presentacion!.Factor);
        Assert.Null(t.Admin.Productos.PorCodigo("NO-EXISTE"));
    }

    [Fact]
    public void Codigo_de_barras_no_se_repite_entre_productos_y_cajas()
    {
        t.Producto(pres: new Presentacion { Nombre = "Pack", Factor = 5, CodigoBarras = "UNICO-1" });
        var otro = t.Producto();
        otro.CodigoBarras = "UNICO-1";
        Assert.Throws<ReglaNegocioException>(() => t.Admin.Productos.Guardar(otro));
    }

    [Fact]
    public void Dos_personas_editando_el_mismo_producto_no_se_pisan()
    {
        var p = t.Producto();
        var a = t.Admin.Productos.Obtener(p.Id);
        var b = t.Admin.Productos.Obtener(p.Id);
        a.Nombre = "Cambio A";
        t.Admin.Productos.Guardar(a);
        b.Nombre = "Cambio B";
        Assert.Throws<ReglaNegocioException>(() => t.Admin.Productos.Guardar(b));
    }

    [Fact]
    public void Aumento_masivo_sube_precio_y_deja_historial()
    {
        var p = t.Producto(100, 50, pres: new Presentacion { Nombre = "Caja", Factor = 10, PrecioVenta = 1400 });
        Assert.Equal(1, t.Admin.Productos.AumentarCostos(p.CategoriaId, null, 10));
        var d = t.Admin.Productos.Obtener(p.Id);
        Assert.Equal(165, d.PrecioVenta);
        Assert.Equal(1540, d.Presentaciones[0].PrecioVenta);
        var h = Assert.Single(t.Admin.Productos.HistorialPrecios(p.Id));
        Assert.Equal((150m, 165m), (h.PrecioAnterior, h.PrecioNuevo));
    }

    [Fact]
    public void Buscar_filtra_por_palabras_y_no_interpreta_comodines()
    {
        var p = t.Producto();
        p.Nombre = "Llave inglesa 100% acero";
        t.Admin.Productos.Guardar(p);
        Assert.Contains(t.Admin.Productos.Buscar(new("acero llave")), x => x.Id == p.Id);
        Assert.Single(t.Admin.Productos.Buscar(new("100%")), x => x.Id == p.Id);
    }

    [Fact]
    public void Fotos_la_primera_es_principal_y_al_borrarla_pasa_a_la_siguiente()
    {
        var p = t.Producto();
        t.Admin.Productos.AgregarImagen(p.Id, [1], [1]);
        t.Admin.Productos.AgregarImagen(p.Id, [2], [2]);
        var fotos = t.Admin.Productos.Imagenes(p.Id);
        Assert.Equal([true, false], fotos.Select(f => f.EsPrincipal));
        t.Admin.Productos.MarcarPrincipal(p.Id, fotos[1].Id);
        Assert.Equal([2], t.Admin.Productos.Foto(p.Id)!);
        t.Admin.Productos.EliminarImagen(p.Id, fotos[1].Id);
        Assert.Equal([1], t.Admin.Productos.Miniaturas([p.Id])[p.Id]);
    }

    [Fact]
    public void Movimientos_de_stock()
    {
        var p = t.Producto(stock: 10);
        Assert.Equal(15, t.Admin.Stock.Registrar(p.Id, TiposMovimiento.Entrada, 5, "reposición"));
        Assert.Equal(12, t.Admin.Stock.Registrar(p.Id, TiposMovimiento.Salida, 3, "rotura"));
        Assert.Equal(0, t.Admin.Stock.Registrar(p.Id, TiposMovimiento.Recuento, 0, "conteo"));
        Assert.Throws<ReglaNegocioException>(() => t.Admin.Stock.Registrar(p.Id, TiposMovimiento.Salida, 1, "x"));
        Assert.Throws<ReglaNegocioException>(() => t.Admin.Stock.Registrar(p.Id, TiposMovimiento.Entrada, 1.5m, "x"));
        var movs = t.Admin.Stock.Movimientos(DateTime.Today, DateTime.Today, p.Id);
        Assert.Equal(4, movs.Count);
        Assert.Equal(0, movs.Sum(m => m.Cantidad));
    }
}

public class VentaTests(BaseTemporal t) : IClassFixture<BaseTemporal>
{
    private decimal Stock(int id) => t.Admin.Productos.Obtener(id).Stock;
    private decimal Efectivo() => t.Admin.Caja.Detalle(t.Admin.Caja.Abierta()!.Id).Efectivo;

    [Fact]
    public void Venta_de_caja_y_sueltos_descuenta_y_al_anular_vuelve_todo()
    {
        var p = t.Producto(10, 100, 500, pres: new Presentacion { Nombre = "Caja x 100", Factor = 100, PrecioVenta = 1800 });
        var antes = Efectivo();
        var id = t.Admin.Ventas.Registrar(BaseTemporal.Venta(1800 + 60, MediosPago.Efectivo,
            new ItemVenta { ProductoId = p.Id, PresentacionId = p.Presentaciones[0].Id, Cantidad = 1 }, new ItemVenta { ProductoId = p.Id, Cantidad = 3 }));
        Assert.Equal(397, Stock(p.Id));
        Assert.Equal(antes + 1860, Efectivo());
        Assert.Equal(2, t.Admin.Ventas.Obtener(id).Lineas.Count);

        t.Admin.Ventas.Anular(id, "devolución");
        Assert.Equal(500, Stock(p.Id));
        Assert.Equal(antes, Efectivo());
        Assert.Throws<ReglaNegocioException>(() => t.Admin.Ventas.Anular(id, "otra vez"));
    }

    [Fact]
    public void Fraccionado_por_metro_si_y_unidad_con_decimales_no()
    {
        var cable = t.Producto(100, 50, 20, "Metro");
        t.Admin.Ventas.Registrar(BaseTemporal.Venta(375, "Débito", new ItemVenta { ProductoId = cable.Id, Cantidad = 2.5m }));
        Assert.Equal(17.5m, Stock(cable.Id));
        var u = t.Producto();
        Assert.Throws<ReglaNegocioException>(() => t.Admin.Ventas.Registrar(BaseTemporal.Venta(225, MediosPago.Efectivo, new ItemVenta { ProductoId = u.Id, Cantidad = 1.5m })));
    }

    [Fact]
    public void Si_un_producto_no_alcanza_no_se_vende_ninguno()
    {
        var a = t.Producto(stock: 10);
        var b = t.Producto(stock: 1);
        var caja = Efectivo();
        Assert.Throws<ReglaNegocioException>(() => t.Admin.Ventas.Registrar(BaseTemporal.Venta(1050, MediosPago.Efectivo,
            new ItemVenta { ProductoId = a.Id, Cantidad = 5 }, new ItemVenta { ProductoId = b.Id, Cantidad = 2 })));
        Assert.Equal(10, Stock(a.Id));
        Assert.Equal(caja, Efectivo());
    }

    [Fact]
    public void Precio_viejo_en_pantalla_frena_la_venta()
    {
        var p = t.Producto();
        Assert.Contains("Cambió el precio", Assert.Throws<ReglaNegocioException>(() =>
            t.Admin.Ventas.Registrar(BaseTemporal.Venta(1, MediosPago.Efectivo, new ItemVenta { ProductoId = p.Id, Cantidad = 1 }))).Message);
    }

    [Fact]
    public void Descuento_pide_permiso_y_pagos_mixtos_deben_sumar()
    {
        var p = t.Producto();
        var v = new VentaNueva { DescuentoPct = 10, TotalEsperado = 135, Items = [new() { ProductoId = p.Id, Cantidad = 1 }], Pagos = [new() { Importe = 100 }, new() { Medio = "Débito", Importe = 35 }] };
        Assert.Throws<PermisoDenegadoException>(() => t.Con(Permisos.VentasCrear).Ventas.Registrar(v));
        v.Pagos[1].Importe = 30;
        Assert.Throws<ReglaNegocioException>(() => t.Admin.Ventas.Registrar(v));
        v.Pagos[1].Importe = 35;
        Assert.Equal(135, t.Admin.Ventas.Obtener(t.Admin.Ventas.Registrar(v)).Total);
    }

    [Fact]
    public void Cuenta_corriente_respeta_limite_y_se_cobra()
    {
        var p = t.Producto();
        var c = t.Admin.Clientes.Guardar(new Cliente { Nombre = "Fiado", LimiteCredito = 200 });
        VentaNueva V() { var v = BaseTemporal.Venta(150, MediosPago.CuentaCorriente, new ItemVenta { ProductoId = p.Id, Cantidad = 1 }); v.ClienteId = c; return v; }
        t.Admin.Ventas.Registrar(V());
        Assert.Contains("límite", Assert.Throws<ReglaNegocioException>(() => t.Admin.Ventas.Registrar(V())).Message);
        Assert.Throws<ReglaNegocioException>(() => t.Admin.Clientes.Cobrar(c, 151, MediosPago.Efectivo));
        var antes = Efectivo();
        t.Admin.Clientes.Cobrar(c, 100, MediosPago.Efectivo);
        Assert.Equal(antes + 100, Efectivo());
        Assert.Equal(50, t.Admin.Clientes.Listar("Fiado").Single().Saldo);
        Assert.Equal(50, t.Admin.Clientes.Cuenta(c)[0].Saldo);
    }

    [Fact]
    public void Ventas_simultaneas_nunca_venden_de_mas()
    {
        var p = t.Producto(stock: 10);
        var ok = 0;
        Parallel.For(0, 25, i =>
        {
            try
            {
                t.Admin.Ventas.Registrar(BaseTemporal.Venta(150, "Débito", new ItemVenta { ProductoId = p.Id, Cantidad = 1 }));
                Interlocked.Increment(ref ok);
            }
            catch (ReglaNegocioException) { }
        });
        Assert.Equal(10, ok);
        Assert.Equal(0, Stock(p.Id));
    }
}

public class CompraYCajaTests(BaseTemporal t) : IClassFixture<BaseTemporal>
{
    [Fact]
    public void Recibir_una_caja_suma_unidades_y_actualiza_costo_una_sola_vez()
    {
        var p = t.Producto(10, 50, 0, pres: new Presentacion { Nombre = "Caja x 100", Factor = 100 });
        var prov = t.Admin.Proveedores.Guardar(new Proveedor { Nombre = "P " + p.Codigo });
        var id = t.Admin.Compras.Guardar(new Compra { ProveedorId = prov, Lineas = [new() { ProductoId = p.Id, PresentacionId = p.Presentaciones[0].Id, Cantidad = 2, CostoUnitario = 1200 }] });
        Assert.Equal(0, t.Admin.Productos.Obtener(p.Id).Stock);
        Assert.Throws<ReglaNegocioException>(() => { t.Admin.Compras.Recibir(id, "F-1", true, true); t.Admin.Caja.Mover(-1_000_000, "sin fondos"); });
        var d = t.Admin.Productos.Obtener(p.Id);
        Assert.Equal((200m, 12m, 18m), (d.Stock, d.Costo, d.PrecioVenta));
        Assert.Throws<ReglaNegocioException>(() => t.Admin.Compras.Recibir(id, null, true, false));
        Assert.Throws<ReglaNegocioException>(() => t.Admin.Compras.Anular(id));
    }

    [Fact]
    public void Caja_calcula_diferencia_y_cerrada_no_vende()
    {
        var pc2 = new Servicios(t.Db, t.Admin.Sesion, "PC-2");
        pc2.Caja.Abrir(500);
        Assert.Throws<ReglaNegocioException>(() => pc2.Caja.Abrir(1));
        pc2.Caja.Mover(-200, "flete");
        Assert.Equal(-50, pc2.Caja.Cerrar(250));
        var p = t.Producto();
        Assert.Contains("caja", Assert.Throws<ReglaNegocioException>(() =>
            pc2.Ventas.Registrar(BaseTemporal.Venta(150, MediosPago.Efectivo, new ItemVenta { ProductoId = p.Id, Cantidad = 1 }))).Message);
        Assert.Equal(-50, pc2.Caja.Historial().First(c => c.Equipo == "PC-2").Diferencia);
    }

    [Fact]
    public void Importa_excel_nuevo_existente_e_informa_errores()
    {
        var existente = t.Producto(stock: 7);
        var ruta = Path.Combine(Path.GetTempPath(), $"tornillo_{Guid.NewGuid():N}.xlsx");
        try
        {
            using (var libro = new XLWorkbook())
            {
                var h = libro.AddWorksheet();
                string[][] filas = [["Código", "Nombre", "Categoría", "Unidad", "Costo", "Margen", "Stock"], ["IMP-1", "Importado", "Nueva", "kg", "1.200,50", "20", "3,5"],
                    [existente.Codigo, "", "", "", "200", "", "999"], ["IMP-2", "Malo", "", "", "abc", "", ""]];
                for (var i = 0; i < filas.Length; i++) for (var j = 0; j < filas[i].Length; j++) h.Cell(i + 1, j + 1).Value = filas[i][j];
                libro.SaveAs(ruta);
            }
            var analisis = t.Admin.Importacion.Analizar(ruta);
            Assert.Equal([true, true, false], analisis.Select(f => f.Valida));
            Assert.Equal((1, 1), t.Admin.Importacion.Aplicar(analisis));
            var nuevo = t.Admin.Productos.PorCodigo("IMP-1")!.Value.Producto;
            Assert.Equal((3.5m, 1441m, "Kilo"), (nuevo.Stock, nuevo.PrecioVenta, nuevo.Unidad));
            var viejo = t.Admin.Productos.Obtener(existente.Id);
            Assert.Equal((7m, 300m, existente.Nombre), (viejo.Stock, viejo.PrecioVenta, viejo.Nombre));
        }
        finally { File.Delete(ruta); }
    }
}

public class MonedaTests(BaseTemporal t) : IClassFixture<BaseTemporal>
{
    [Fact]
    public void Cotizacion_pide_permiso_guarda_historial_y_no_toca_los_precios()
    {
        Assert.Null(t.Admin.Cotizaciones.Actual());
        var p = t.Producto(10000, 50);
        Assert.Throws<PermisoDenegadoException>(() => t.Con(Permisos.VentasCrear).Cotizaciones.Guardar(7300, 1350));
        Assert.Throws<ReglaNegocioException>(() => t.Admin.Cotizaciones.Guardar(7300, 0));
        t.Admin.Cotizaciones.Guardar(7300, 1350);
        t.Admin.Cotizaciones.Guardar(7500, 1400);
        var c = t.Con().Cotizaciones.Actual()!;
        Assert.Equal((7500m, 1400m), (c.Dolar, c.Real));
        Assert.Equal(2, t.Admin.Cotizaciones.Historial().Count);
        Assert.Equal(15000, t.Admin.Productos.Obtener(p.Id).PrecioVenta);
    }

    [Fact]
    public void Importes_de_una_venta_fraccionada_quedan_en_guaranies_enteros()
    {
        var p = t.Producto(333, 33, 20, "Metro"); // precio 443
        Assert.Equal(443, p.PrecioVenta);
        var total = Calculos.Importe(2.333m, 443); // 1033,519
        Assert.Equal(1034, total);
        var id = t.Admin.Ventas.Registrar(BaseTemporal.Venta(total, MediosPago.Efectivo, new ItemVenta { ProductoId = p.Id, Cantidad = 2.333m }));
        Assert.Equal(1034, t.Admin.Ventas.Obtener(id).Total);
    }
}

public class EjemploYReportesTests(BaseTemporal t) : IClassFixture<BaseTemporal>
{
    [Fact]
    public void Datos_de_ejemplo_reportes_configuracion_y_exportacion()
    {
        DatosEjemplo.Cargar(t.Db, t.Admin.Sesion);
        Assert.Throws<ReglaNegocioException>(() => DatosEjemplo.Cargar(t.Db, t.Admin.Sesion));

        // El stock de cada producto tiene que ser igual a la suma de sus movimientos
        Assert.Equal(0, t.Db.Leer(cn => cn.ExecuteScalar<int>("SELECT COUNT(*) FROM dbo.Producto p WHERE p.Stock <> (SELECT ISNULL(SUM(Cantidad), 0) FROM dbo.MovimientoStock WHERE ProductoId = p.Id)")));

        var total = t.Db.Leer(cn => cn.ExecuteScalar<decimal>("SELECT SUM(Total) FROM dbo.Venta WHERE Anulada = 0"));
        foreach (var r in ReporteServicio.Disponibles)
        {
            var d = t.Admin.Reportes.Generar(r.Nombre, DateTime.Today.AddDays(-40), DateTime.Today);
            Assert.NotEmpty(d.Columns);
            if (r.Nombre.StartsWith("Ventas por")) Assert.Equal(total, d.Rows.Cast<System.Data.DataRow>().Sum(f => (decimal)f["Total Gs."]));
            var ruta = Path.Combine(Path.GetTempPath(), $"tornillo_{Guid.NewGuid():N}.xlsx");
            try { ExportadorExcel.Guardar(d, r.Nombre, ruta); Assert.True(new FileInfo(ruta).Length > 0); }
            finally { File.Delete(ruta); }
        }

        var inicio = t.Admin.Reportes.Inicio();
        Assert.Equal(14, inicio.UltimosDias.Count);
        Assert.True(inicio.StockBajo > 0);
        Assert.Equal(0, t.Con(Permisos.ProductosVer).Reportes.Inicio().VentasMes);

        t.Admin.Configuracion.Guardar(new DatosComercio { Nombre = "Ferretería X", AnchoTicketMm = 58 });
        Assert.Equal(("Ferretería X", 58), (t.Admin.Configuracion.Leer().Nombre, t.Admin.Configuracion.Leer().AnchoTicketMm));
        Assert.NotEmpty(t.Admin.Configuracion.Auditoria(DateTime.Today, DateTime.Today, "configuración"));
    }

    [Fact]
    public void Copia_de_seguridad_es_restaurable()
    {
        var ruta = t.Admin.Configuracion.Respaldar();
        t.Db.Leer(cn => cn.Execute("RESTORE VERIFYONLY FROM DISK = @ruta WITH CHECKSUM; EXEC master.sys.xp_delete_file 0, @ruta", new { ruta }));
    }
}
