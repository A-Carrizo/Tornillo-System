using Dapper;
using Tornillo.Core;

namespace Tornillo.Datos;

public sealed class VentaServicio(Servicios s)
{
    /// <summary>
    /// Registra la venta completa en una sola transacción: detalle, pagos, stock, caja y cuenta corriente.
    /// Los precios se leen de la base; nunca se confía en los que manda la pantalla.
    /// </summary>
    public int Registrar(VentaNueva v)
    {
        s.Sesion.Exigir(Permisos.VentasCrear);
        if (v.Items.Count == 0) throw new ReglaNegocioException("La venta no tiene productos.");
        if (v.DescuentoPct is < 0 or > 100) throw new ReglaNegocioException("El descuento debe estar entre 0 y 100 %.");
        if (v.DescuentoPct > 0) s.Sesion.Exigir(Permisos.VentasDescuento);
        if (v.Pagos.Any(p => p.Importe <= 0 || !MediosPago.Todos.Contains(p.Medio))) throw new ReglaNegocioException("Revisá los pagos.");
        var fiado = v.Pagos.Where(p => p.Medio == MediosPago.CuentaCorriente).Sum(p => p.Importe);
        if (fiado > 0 && v.ClienteId is null) throw new ReglaNegocioException("Para vender en cuenta corriente elegí un cliente.");

        return s.Db.Transaccion((cn, tx) =>
        {
            var u = s.Sesion.UsuarioId;
            var caja = CajaServicio.ExigirAbierta(s, cn, tx);
            // Orden fijo por producto: evita que dos ventas simultáneas se bloqueen entre sí
            var lineas = v.Items.OrderBy(i => i.ProductoId).Select(i =>
            {
                cn.Execute("SELECT Id FROM dbo.Producto WITH (UPDLOCK, ROWLOCK) WHERE Id = @ProductoId", i, tx);
                var p = ProductoServicio.Cargar(cn, tx, i.ProductoId);
                if (!p.Activo) throw new ReglaNegocioException($"«{p.Nombre}» está dado de baja.");
                var x = i.PresentacionId is null ? null : p.Presentaciones.FirstOrDefault(x => x.Id == i.PresentacionId)
                    ?? throw new ReglaNegocioException($"La presentación elegida de «{p.Nombre}» ya no existe.");
                Calculos.ValidarCantidad(i.Cantidad, x is null && p.AdmiteFraccion, x is null ? p.Nombre : $"{p.Nombre} · {x.Nombre}");
                var precio = x is null ? p.PrecioVenta : Calculos.PrecioPresentacion(p.PrecioVenta, x.Factor, x.PrecioVenta);
                return new
                {
                    i.ProductoId, i.PresentacionId, Descripcion = x is null ? p.Nombre : $"{p.Nombre} · {x.Nombre}",
                    i.Cantidad, Factor = x?.Factor ?? 1m, PrecioUnitario = precio, CostoUnitario = p.Costo, Importe = Calculos.Importe(i.Cantidad, precio)
                };
            }).ToList();

            var subtotal = lineas.Sum(l => l.Importe);
            var total = Calculos.Total(subtotal, v.DescuentoPct);
            if (total != v.TotalEsperado)
                throw new ReglaNegocioException($"Cambió el precio de algún producto: el total ahora es {Guaranies.Texto(total)}. Revisá la venta antes de cobrar.");
            if (v.Pagos.Sum(p => p.Importe) != total) throw new ReglaNegocioException("Los pagos no suman el total de la venta.");

            if (fiado > 0)
            {
                var c = cn.QuerySingle<Cliente>("SELECT * FROM dbo.Cliente WITH (UPDLOCK, HOLDLOCK) WHERE Id = @ClienteId", new { v.ClienteId }, tx);
                var saldo = cn.ExecuteScalar<decimal>("SELECT Saldo FROM dbo.vw_SaldoCliente WHERE ClienteId = @ClienteId", new { v.ClienteId }, tx);
                if (!c.Activo) throw new ReglaNegocioException("El cliente está dado de baja.");
                if (saldo + fiado > c.LimiteCredito)
                    throw new ReglaNegocioException($"{c.Nombre} supera su límite de crédito: debe {Guaranies.Texto(saldo)} y su límite es {Guaranies.Texto(c.LimiteCredito)}.");
            }

            var id = cn.ExecuteScalar<int>("""
                INSERT dbo.Venta (ClienteId, UsuarioId, CajaSesionId, Subtotal, DescuentoPct, Total) OUTPUT inserted.Id
                VALUES (@ClienteId, @u, @caja, @subtotal, @DescuentoPct, @total)
                """, new { v.ClienteId, u, caja, subtotal, v.DescuentoPct, total }, tx);
            foreach (var l in lineas)
            {
                cn.Execute("""
                    INSERT dbo.VentaDetalle (VentaId, ProductoId, PresentacionId, Descripcion, Cantidad, Factor, PrecioUnitario, CostoUnitario, Importe)
                    VALUES (@id, @ProductoId, @PresentacionId, @Descripcion, @Cantidad, @Factor, @PrecioUnitario, @CostoUnitario, @Importe)
                    """, new { id, l.ProductoId, l.PresentacionId, l.Descripcion, l.Cantidad, l.Factor, l.PrecioUnitario, l.CostoUnitario, l.Importe }, tx);
                StockServicio.Aplicar(cn, tx, l.ProductoId, -l.Cantidad * l.Factor, TiposMovimiento.Venta, $"Venta {id}", u, ventaId: id);
            }
            foreach (var p in v.Pagos)
            {
                cn.Execute("INSERT dbo.VentaPago (VentaId, Medio, Importe) VALUES (@id, @Medio, @Importe)", new { id, p.Medio, p.Importe }, tx);
                if (p.Medio == MediosPago.CuentaCorriente)
                    cn.Execute("INSERT dbo.CuentaCorriente (ClienteId, Concepto, Debe, VentaId, UsuarioId) VALUES (@ClienteId, @c, @Importe, @id, @u)",
                        new { v.ClienteId, c = $"Venta {id}", p.Importe, id, u }, tx);
                else
                    CajaServicio.Asentar(cn, tx, caja, $"Venta {id}", p.Medio, p.Importe, u, ventaId: id);
            }
            return id;
        });
    }

    /// <summary>Anula sin borrar: devuelve el stock, saca la plata de la caja actual y revierte la cuenta corriente.</summary>
    public void Anular(int id, string motivo)
    {
        s.Sesion.Exigir(Permisos.VentasAnular);
        motivo = motivo.Requerido("Motivo");
        s.Db.Transaccion((cn, tx) =>
        {
            var u = s.Sesion.UsuarioId;
            var pagos = cn.Query<PagoVenta>("SELECT Medio, Importe FROM dbo.VentaPago WHERE VentaId = @id", new { id }, tx).AsList();
            int? caja = pagos.Any(p => p.Medio != MediosPago.CuentaCorriente) ? CajaServicio.ExigirAbierta(s, cn, tx) : null;
            if (cn.Execute("UPDATE dbo.Venta SET Anulada = 1, MotivoAnulacion = @motivo, UsuarioAnulaId = @u, FechaAnulacion = SYSDATETIME() WHERE Id = @id AND Anulada = 0", new { id, motivo, u }, tx) == 0)
                throw new ReglaNegocioException("La venta no existe o ya estaba anulada.");

            foreach (var (producto, cantidad) in cn.Query<(int, decimal)>("SELECT ProductoId, SUM(Cantidad * Factor) FROM dbo.VentaDetalle WHERE VentaId = @id GROUP BY ProductoId ORDER BY ProductoId", new { id }, tx).AsList())
                StockServicio.Aplicar(cn, tx, producto, cantidad, TiposMovimiento.AnulacionVenta, $"Venta {id}: {motivo}", u, ventaId: id);
            foreach (var p in pagos)
            {
                if (p.Medio == MediosPago.CuentaCorriente)
                    cn.Execute("INSERT dbo.CuentaCorriente (ClienteId, Concepto, Haber, VentaId, UsuarioId) SELECT ClienteId, @c, @Importe, Id, @u FROM dbo.Venta WHERE Id = @id",
                        new { c = $"Anulación de venta {id}", p.Importe, u, id }, tx);
                else
                    CajaServicio.Asentar(cn, tx, caja!.Value, $"Anulación de venta {id}", p.Medio, -p.Importe, u, ventaId: id);
            }
            s.Auditar(cn, tx, "Venta anulada", $"Venta {id}: {motivo}");
        });
    }

    private const string Seleccion = """
        SELECT TOP 2000 v.Id, v.Fecha, c.Nombre AS Cliente, u.NombreCompleto AS Usuario, v.Subtotal, v.DescuentoPct, v.Total, v.Anulada, v.MotivoAnulacion
        FROM dbo.Venta v JOIN dbo.Usuario u ON u.Id = v.UsuarioId LEFT JOIN dbo.Cliente c ON c.Id = v.ClienteId
        """;

    public List<Venta> Listar(DateTime desde, DateTime hasta, string? texto = null)
    {
        s.Sesion.Exigir(Permisos.VentasVer);
        var like = string.IsNullOrWhiteSpace(texto) ? null : texto.Like();
        return s.Db.Leer(cn => cn.Query<Venta>(Seleccion + """
             WHERE v.Fecha >= @desde AND v.Fecha < @hasta
               AND (@like IS NULL OR c.Nombre LIKE @like OR u.NombreCompleto LIKE @like OR CAST(v.Id AS VARCHAR(12)) LIKE @like)
             ORDER BY v.Id DESC
            """, new { desde = desde.Date, hasta = hasta.Date.AddDays(1), like }).AsList());
    }

    public Venta Obtener(int id)
    {
        s.Sesion.ExigirAlguno(Permisos.VentasVer, Permisos.VentasCrear);
        using var cn = s.Db.Abrir();
        var v = cn.QuerySingleOrDefault<Venta>(Seleccion + " WHERE v.Id = @id", new { id }) ?? throw new ReglaNegocioException("La venta no existe.");
        v.Lineas = cn.Query<VentaLinea>("""
            SELECT d.Descripcion, CASE WHEN d.PresentacionId IS NULL THEN p.Unidad ELSE N'Unidad' END AS Unidad, d.Cantidad, d.PrecioUnitario, d.Importe
            FROM dbo.VentaDetalle d JOIN dbo.Producto p ON p.Id = d.ProductoId WHERE d.VentaId = @id ORDER BY d.Id
            """, new { id }).AsList();
        v.Pagos = cn.Query<PagoVenta>("SELECT Medio, Importe FROM dbo.VentaPago WHERE VentaId = @id ORDER BY Id", new { id }).AsList();
        return v;
    }
}
