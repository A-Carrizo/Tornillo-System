using Dapper;
using Tornillo.Core;

namespace Tornillo.Datos;

/// <summary>Catálogo ficticio para probar o mostrar el sistema. Usa los mismos servicios que las pantallas.</summary>
public static class DatosEjemplo
{
    /// <param name="dibujar">Genera (foto, miniatura) a partir del nombre y la categoría; null para no cargar fotos.</param>
    public static void Cargar(BaseDatos db, Sesion sesion, Func<string, string, (byte[], byte[])>? dibujar = null)
    {
        var s = new Servicios(db, sesion, "DATOS-EJEMPLO");
        if (db.Leer(cn => cn.ExecuteScalar<int>("SELECT COUNT(*) FROM dbo.Producto")) > 0)
            throw new ReglaNegocioException("Los datos de ejemplo solo se cargan en una base sin productos.");

        var cat = new[] { "Tornillería", "Herramientas manuales", "Herramientas eléctricas", "Electricidad", "Plomería", "Pinturería", "Construcción" }
            .ToDictionary(n => n, n => s.Productos.GuardarCategoria(new Categoria { Nombre = n }));
        var prov = new[]
        {
            new Proveedor { Nombre = "Distribuidora Ejemplo Norte", Contacto = "Ventas", Telefono = "000-0001" },
            new Proveedor { Nombre = "Mayorista Ejemplo Sur", Contacto = "Pedidos", Telefono = "000-0002" },
            new Proveedor { Nombre = "Pinturas Ejemplo", Contacto = "Mostrador", Telefono = "000-0003" },
        }.Select(s.Proveedores.Guardar).ToArray();

        (string Cod, string Nom, string Cat, int Prov, string Uni, decimal Costo, decimal Margen, decimal Stock, decimal Min, string Ubi, (string, decimal, decimal?)[] Pres)[] lista =
        [
            ("TOR-001", "Tornillo autoperforante 8 x 1\"", "Tornillería", 0, "Unidad", 108, 80, 4200, 1000, "A-01", [("Caja x 100", 100, 17400), ("Caja x 500", 500, 81000)]),
            ("TOR-002", "Tornillo para madera 6 x 2\"", "Tornillería", 0, "Unidad", 156, 80, 2600, 800, "A-02", [("Caja x 100", 100, 25200)]),
            ("TOR-003", "Tarugo plástico 8 mm", "Tornillería", 0, "Unidad", 84, 90, 350, 500, "A-03", [("Bolsa x 50", 50, 7200)]),
            ("TOR-004", "Clavo punta París 2\"", "Tornillería", 0, "Kilo", 14400, 55, 38.5m, 10, "A-04", []),
            ("TOR-005", "Tuerca hexagonal 1/4\"", "Tornillería", 0, "Unidad", 132, 85, 1800, 400, "A-05", [("Bolsa x 100", 100, null)]),
            ("HMA-001", "Martillo carpintero 500 g", "Herramientas manuales", 1, "Unidad", 58800, 45, 14, 5, "B-01", []),
            ("HMA-002", "Destornillador Phillips PH2", "Herramientas manuales", 1, "Unidad", 19200, 50, 22, 8, "B-02", []),
            ("HMA-003", "Pinza universal 8\"", "Herramientas manuales", 1, "Unidad", 52200, 45, 4, 6, "B-03", []),
            ("HMA-004", "Llave francesa 10\"", "Herramientas manuales", 1, "Unidad", 75000, 45, 9, 4, "B-04", []),
            ("HMA-005", "Cinta métrica 5 m", "Herramientas manuales", 1, "Unidad", 24600, 55, 31, 10, "B-05", []),
            ("HEL-001", "Taladro percutor 13 mm 750 W", "Herramientas eléctricas", 1, "Unidad", 408000, 35, 6, 3, "C-01", []),
            ("HEL-002", "Amoladora angular 115 mm", "Herramientas eléctricas", 1, "Unidad", 354000, 35, 5, 2, "C-02", []),
            ("HEL-003", "Disco de corte 115 mm", "Herramientas eléctricas", 1, "Unidad", 6600, 70, 85, 30, "C-03", [("Pack x 10", 10, 99000)]),
            ("ELE-001", "Cable unipolar 2,5 mm²", "Electricidad", 0, "Metro", 3120, 50, 640, 200, "D-01", [("Rollo x 100 m", 100, 432000)]),
            ("ELE-002", "Llave térmica 2 x 20 A", "Electricidad", 0, "Unidad", 45600, 45, 12, 6, "D-02", []),
            ("ELE-003", "Lámpara LED 9 W", "Electricidad", 0, "Unidad", 7500, 60, 8, 20, "D-03", [("Pack x 5", 5, 55200)]),
            ("ELE-004", "Cinta aisladora 20 m", "Electricidad", 0, "Unidad", 5880, 70, 54, 15, "D-04", []),
            ("PLO-001", "Caño PVC 110 mm x 4 m", "Plomería", 1, "Unidad", 88800, 40, 18, 6, "E-01", []),
            ("PLO-002", "Cinta de teflón 3/4\"", "Plomería", 1, "Unidad", 3720, 80, 76, 20, "E-02", []),
            ("PLO-003", "Manguera cristal 1/2\"", "Plomería", 1, "Metro", 4740, 60, 95, 25, "E-03", []),
            ("PIN-001", "Látex interior blanco 20 l", "Pinturería", 2, "Unidad", 288000, 38, 7, 4, "F-01", []),
            ("PIN-002", "Rodillo lana 22 cm", "Pinturería", 2, "Unidad", 23400, 55, 16, 6, "F-02", []),
            ("PIN-003", "Aguarrás a granel", "Pinturería", 2, "Litro", 11400, 50, 42.5m, 15, "F-03", []),
            ("CON-001", "Cemento x 50 kg", "Construcción", 1, "Unidad", 53400, 28, 60, 20, "Patio", []),
            ("CON-002", "Arena a granel", "Construcción", 1, "Kilo", 210, 60, 1500, 400, "Patio", []),
        ];

        var ids = new List<int>();
        var barra = 784000000001L;
        foreach (var x in lista)
        {
            var p = new Producto
            {
                Codigo = x.Cod, Nombre = x.Nom, CategoriaId = cat[x.Cat], ProveedorId = prov[x.Prov], Unidad = x.Uni, AdmiteFraccion = x.Uni != "Unidad",
                Costo = x.Costo, MargenPct = x.Margen, Stock = x.Stock, StockMinimo = x.Min, Ubicacion = x.Ubi, CodigoBarras = Ean13(barra++),
                Presentaciones = [.. x.Pres.Select(z => new Presentacion { Nombre = z.Item1, Factor = z.Item2, PrecioVenta = z.Item3, CodigoBarras = Ean13(barra++) })]
            };
            ids.Add(s.Productos.Guardar(p));
            if (dibujar is not null)
            {
                var (foto, mini) = dibujar(x.Nom, x.Cat);
                s.Productos.AgregarImagen(p.Id, foto, mini);
            }
        }

        var clientes = new[]
        {
            new Cliente { Nombre = "Cliente Ejemplo Uno", Telefono = "000-1001", LimiteCredito = 2500000 },
            new Cliente { Nombre = "Constructora Ejemplo", Telefono = "000-1002", LimiteCredito = 9000000 },
            new Cliente { Nombre = "Electricista Ejemplo", Telefono = "000-1003", LimiteCredito = 1500000 },
        }.Select(s.Clientes.Guardar).ToArray();

        // Un mes de ventas: se registran con el servicio y después se les corre la fecha
        var azar = new Random(7);
        s.Caja.Abrir(300000);
        for (var dia = 29; dia >= 0; dia--)
        {
            if (DateTime.Today.AddDays(-dia).DayOfWeek == DayOfWeek.Sunday) continue;
            for (int n = 0, cuantas = azar.Next(2, 5); n < cuantas; n++)
            {
                var v = new VentaNueva();
                foreach (var i in Enumerable.Range(0, lista.Length).OrderBy(_ => azar.Next()).Take(azar.Next(1, 4)))
                {
                    var p = s.Productos.Obtener(ids[i]);
                    decimal cant = p.PrecioVenta switch { < 600 => azar.Next(4, 25), < 9000 => azar.Next(1, 7), < 60000 => azar.Next(1, 3), _ => 1 };
                    if (p.Stock - cant < p.StockMinimo * 0.4m) continue;
                    v.Items.Add(new ItemVenta { ProductoId = p.Id, Cantidad = cant });
                    v.TotalEsperado += Calculos.Importe(cant, p.PrecioVenta);
                }
                if (v.Items.Count == 0) continue;
                var fiado = azar.Next(9) == 0 && v.TotalEsperado < 720000;
                if (fiado) v.ClienteId = clientes[azar.Next(clientes.Length)];
                v.Pagos.Add(new PagoVenta { Medio = fiado ? MediosPago.CuentaCorriente : MediosPago.DeCaja[azar.Next(4)], Importe = v.TotalEsperado });
                var id = s.Ventas.Registrar(v);
                // Las de hoy quedan con la hora actual: nunca en el futuro
                if (dia > 0)
                    db.Leer(cn => cn.Execute("""
                        UPDATE dbo.Venta SET Fecha = @f WHERE Id = @id; UPDATE dbo.MovimientoStock SET Fecha = @f WHERE VentaId = @id;
                        UPDATE dbo.CajaMovimiento SET Fecha = @f WHERE VentaId = @id; UPDATE dbo.CuentaCorriente SET Fecha = @f WHERE VentaId = @id;
                        """, new { id, f = DateTime.Today.AddDays(-dia).AddHours(9 + 2 * n).AddMinutes(azar.Next(110)) }));
            }
        }
        db.Leer(cn => cn.Execute("""
            UPDATE dbo.CajaSesion SET Apertura = @a WHERE Equipo = 'DATOS-EJEMPLO';
            UPDATE dbo.MovimientoStock SET Fecha = @a WHERE Tipo = N'Stock inicial';
            """, new { a = DateTime.Today.AddDays(-30).AddHours(8) }));
        s.Caja.Cerrar(s.Caja.Detalle(s.Caja.Abierta()!.Id).Efectivo);

        s.Cotizaciones.Guardar(7300, 1350);
        s.Compras.Guardar(new Compra { ProveedorId = prov[0], Lineas = s.Compras.SugerirFaltantes(prov[0]) });
    }

    public static string Ean13(long base12)
    {
        var d = base12.ToString("D12");
        var suma = d.Select((c, i) => (c - '0') * (i % 2 == 0 ? 1 : 3)).Sum();
        return d + (10 - suma % 10) % 10;
    }
}
