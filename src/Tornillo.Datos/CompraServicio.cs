using Dapper;
using Tornillo.Core;

namespace Tornillo.Datos;

public sealed class CompraServicio(Servicios s)
{
    private const string Seleccion = """
        SELECT TOP 1000 c.Id, c.ProveedorId, p.Nombre AS Proveedor, c.Fecha, c.Comprobante, c.Estado, c.Total, u.NombreCompleto AS Usuario, c.FechaRecepcion
        FROM dbo.Compra c JOIN dbo.Proveedor p ON p.Id = c.ProveedorId JOIN dbo.Usuario u ON u.Id = c.UsuarioId
        """;

    public List<Compra> Listar(string? estado = null)
    {
        s.Sesion.ExigirAlguno(Permisos.ComprasGestionar, Permisos.ComprasRecibir);
        return s.Db.Leer(cn => cn.Query<Compra>(Seleccion + " WHERE @estado IS NULL OR c.Estado = @estado ORDER BY c.Id DESC", new { estado }).AsList());
    }

    public Compra Obtener(int id)
    {
        s.Sesion.ExigirAlguno(Permisos.ComprasGestionar, Permisos.ComprasRecibir);
        using var cn = s.Db.Abrir();
        var c = cn.QuerySingleOrDefault<Compra>(Seleccion + " WHERE c.Id = @id", new { id }) ?? throw new ReglaNegocioException("El pedido no existe.");
        c.Lineas = cn.Query<CompraLinea>("SELECT ProductoId, PresentacionId, Descripcion, Cantidad, Factor, CostoUnitario FROM dbo.CompraDetalle WHERE CompraId = @id ORDER BY Id", new { id }).AsList();
        return c;
    }

    /// <summary>Crea o edita un pedido. No toca el stock hasta que se recibe.</summary>
    public int Guardar(Compra c)
    {
        s.Sesion.Exigir(Permisos.ComprasGestionar);
        if (c.ProveedorId == 0) throw new ReglaNegocioException("Elegí un proveedor.");
        if (c.Lineas.Count == 0) throw new ReglaNegocioException("El pedido no tiene productos.");
        return s.Db.Transaccion((cn, tx) =>
        {
            var lineas = c.Lineas.Select(l =>
            {
                var p = ProductoServicio.Cargar(cn, tx, l.ProductoId);
                var x = l.PresentacionId is null ? null : p.Presentaciones.FirstOrDefault(x => x.Id == l.PresentacionId)
                    ?? throw new ReglaNegocioException($"La presentación elegida de «{p.Nombre}» ya no existe.");
                var nombre = x is null ? p.Nombre : $"{p.Nombre} · {x.Nombre}";
                Calculos.ValidarCantidad(l.Cantidad, x is null && p.AdmiteFraccion, nombre);
                if (l.CostoUnitario < 0) throw new ReglaNegocioException($"El costo de «{nombre}» no puede ser negativo.");
                return new CompraLinea { ProductoId = l.ProductoId, PresentacionId = l.PresentacionId, Descripcion = nombre, Cantidad = l.Cantidad, Factor = x?.Factor ?? 1, CostoUnitario = l.CostoUnitario };
            }).ToList();
            var datos = new { c.Id, c.ProveedorId, Comprobante = c.Comprobante.Limpio(), Total = lineas.Sum(l => l.Importe), s.Sesion.UsuarioId };

            var id = c.Id;
            if (id == 0)
                id = cn.ExecuteScalar<int>("INSERT dbo.Compra (ProveedorId, UsuarioId, Comprobante, Estado, Total) OUTPUT inserted.Id VALUES (@ProveedorId, @UsuarioId, @Comprobante, N'Pendiente', @Total)", datos, tx);
            else
            {
                if (cn.Execute("UPDATE dbo.Compra SET ProveedorId = @ProveedorId, Comprobante = @Comprobante, Total = @Total WHERE Id = @Id AND Estado = N'Pendiente'", datos, tx) == 0)
                    throw new ReglaNegocioException("Solo se pueden editar pedidos pendientes.");
                cn.Execute("DELETE dbo.CompraDetalle WHERE CompraId = @id", new { id }, tx);
            }
            cn.Execute("""
                INSERT dbo.CompraDetalle (CompraId, ProductoId, PresentacionId, Descripcion, Cantidad, Factor, CostoUnitario, Importe)
                VALUES (@id, @ProductoId, @PresentacionId, @Descripcion, @Cantidad, @Factor, @CostoUnitario, @Importe)
                """, lineas.Select(l => new { id, l.ProductoId, l.PresentacionId, l.Descripcion, l.Cantidad, l.Factor, l.CostoUnitario, l.Importe }), tx);
            s.Auditar(cn, tx, c.Id == 0 ? "Pedido creado" : "Pedido modificado", $"Pedido {id} por {Guaranies.Texto(datos.Total)}");
            return id;
        });
    }

    /// <summary>Ingresa la mercadería: suma stock y, si se pide, actualiza costos y paga en efectivo desde la caja.</summary>
    public void Recibir(int id, string? comprobante, bool actualizarCostos, bool pagarDeCaja)
    {
        s.Sesion.Exigir(Permisos.ComprasRecibir);
        if (pagarDeCaja) s.Sesion.Exigir(Permisos.CajaOperar);
        s.Db.Transaccion((cn, tx) =>
        {
            var u = s.Sesion.UsuarioId;
            int? caja = pagarDeCaja ? CajaServicio.ExigirAbierta(s, cn, tx) : null;
            if (cn.Execute("""
                    UPDATE dbo.Compra SET Estado = N'Recibida', FechaRecepcion = SYSDATETIME(), UsuarioRecibeId = @u, Comprobante = ISNULL(@comprobante, Comprobante)
                    WHERE Id = @id AND Estado = N'Pendiente'
                    """, new { id, u, comprobante = comprobante.Limpio() }, tx) == 0)
                throw new ReglaNegocioException("El pedido no existe o ya no está pendiente.");

            var lineas = cn.Query<CompraLinea>("SELECT ProductoId, PresentacionId, Descripcion, Cantidad, Factor, CostoUnitario FROM dbo.CompraDetalle WHERE CompraId = @id ORDER BY ProductoId, Id", new { id }, tx).AsList();
            foreach (var l in lineas)
            {
                StockServicio.Aplicar(cn, tx, l.ProductoId, l.Cantidad * l.Factor, TiposMovimiento.Compra, $"Pedido {id}", u, compraId: id);
                if (actualizarCostos && l.CostoUnitario > 0)
                    cn.Execute("UPDATE dbo.Producto SET Costo = @costo, ModificadoPor = @u WHERE Id = @ProductoId AND Costo <> @costo",
                        new { l.ProductoId, costo = Math.Round(l.CostoUnitario / l.Factor, 4, MidpointRounding.AwayFromZero), u }, tx);
            }
            var total = lineas.Sum(l => l.Importe);
            if (caja is int c && total > 0) CajaServicio.Asentar(cn, tx, c, $"Pago de pedido {id}", MediosPago.Efectivo, -total, u, compraId: id);
            s.Auditar(cn, tx, "Pedido recibido", $"Pedido {id} por {Guaranies.Texto(total)}");
        });
    }

    public void Anular(int id)
    {
        s.Sesion.Exigir(Permisos.ComprasGestionar);
        s.Db.Transaccion((cn, tx) =>
        {
            if (cn.Execute("UPDATE dbo.Compra SET Estado = N'Anulada' WHERE Id = @id AND Estado = N'Pendiente'", new { id }, tx) == 0)
                throw new ReglaNegocioException("Solo se pueden anular pedidos pendientes.");
            s.Auditar(cn, tx, "Pedido anulado", $"Pedido {id}");
        });
    }

    /// <summary>Arma los renglones con lo que está en stock mínimo para un proveedor.</summary>
    public List<CompraLinea> SugerirFaltantes(int proveedorId)
    {
        s.Sesion.Exigir(Permisos.ComprasGestionar);
        return s.Db.Leer(cn => cn.Query<CompraLinea>("""
            SELECT Id AS ProductoId, Nombre AS Descripcion, CantidadSugerida AS Cantidad, CAST(1 AS DECIMAL(18,3)) AS Factor, Costo AS CostoUnitario
            FROM dbo.vw_StockBajo WHERE ProveedorId = @proveedorId ORDER BY Nombre
            """, new { proveedorId }).AsList());
    }
}

public sealed record MovimientoCuenta(DateTime Fecha, string Concepto, decimal Debe, decimal Haber, decimal Saldo, string Usuario);

public sealed class ClienteServicio(Servicios s)
{
    public List<Cliente> Listar(string? texto = null, bool incluirInactivos = false)
    {
        s.Sesion.ExigirAlguno(Permisos.ClientesGestionar, Permisos.ClientesCobrar, Permisos.VentasCrear);
        var like = string.IsNullOrWhiteSpace(texto) ? null : texto.Like();
        return s.Db.Leer(cn => cn.Query<Cliente>("""
            SELECT c.*, x.Saldo FROM dbo.Cliente c JOIN dbo.vw_SaldoCliente x ON x.ClienteId = c.Id
            WHERE (@like IS NULL OR c.Nombre LIKE @like OR c.Documento LIKE @like) AND (c.Activo = 1 OR @incluirInactivos = 1) ORDER BY c.Nombre
            """, new { like, incluirInactivos }).AsList());
    }

    public int Guardar(Cliente c)
    {
        s.Sesion.Exigir(Permisos.ClientesGestionar);
        c.Nombre = c.Nombre.Requerido("Nombre");
        if (c.LimiteCredito < 0) throw new ReglaNegocioException("El límite de crédito no puede ser negativo.");
        return s.Db.Transaccion((cn, tx) =>
        {
            var id = c.Id;
            if (id == 0)
                id = cn.ExecuteScalar<int>("INSERT dbo.Cliente (Nombre, Documento, Telefono, Email, Direccion, LimiteCredito, Activo) OUTPUT inserted.Id VALUES (@Nombre, @Documento, @Telefono, @Email, @Direccion, @LimiteCredito, @Activo)", c, tx);
            else
                cn.Execute("UPDATE dbo.Cliente SET Nombre = @Nombre, Documento = @Documento, Telefono = @Telefono, Email = @Email, Direccion = @Direccion, LimiteCredito = @LimiteCredito, Activo = @Activo WHERE Id = @Id", c, tx);
            s.Auditar(cn, tx, "Cliente guardado", $"{c.Nombre}, límite {Guaranies.Texto(c.LimiteCredito)}");
            return id;
        });
    }

    public List<MovimientoCuenta> Cuenta(int clienteId)
    {
        s.Sesion.ExigirAlguno(Permisos.ClientesGestionar, Permisos.ClientesCobrar);
        return s.Db.Leer(cn => cn.Query<MovimientoCuenta>("""
            SELECT m.Fecha, m.Concepto, m.Debe, m.Haber, SUM(m.Debe - m.Haber) OVER (ORDER BY m.Id ROWS UNBOUNDED PRECEDING) AS Saldo, u.NombreCompleto AS Usuario
            FROM dbo.CuentaCorriente m JOIN dbo.Usuario u ON u.Id = m.UsuarioId WHERE m.ClienteId = @clienteId ORDER BY m.Id DESC
            """, new { clienteId }).AsList());
    }

    public void Cobrar(int clienteId, decimal importe, string medio)
    {
        s.Sesion.Exigir(Permisos.ClientesCobrar);
        if (importe <= 0) throw new ReglaNegocioException("Ingresá un importe mayor que cero.");
        if (!MediosPago.DeCaja.Contains(medio)) throw new ReglaNegocioException("Elegí un medio de pago.");
        s.Db.Transaccion((cn, tx) =>
        {
            var caja = CajaServicio.ExigirAbierta(s, cn, tx);
            var c = cn.QuerySingle<Cliente>("SELECT * FROM dbo.Cliente WITH (UPDLOCK, HOLDLOCK) WHERE Id = @clienteId", new { clienteId }, tx);
            var saldo = cn.ExecuteScalar<decimal>("SELECT Saldo FROM dbo.vw_SaldoCliente WHERE ClienteId = @clienteId", new { clienteId }, tx);
            if (importe > saldo) throw new ReglaNegocioException($"{c.Nombre} debe {Guaranies.Texto(saldo)}: no se puede cobrar más que eso.");
            var u = s.Sesion.UsuarioId;
            var mov = cn.ExecuteScalar<int>("INSERT dbo.CuentaCorriente (ClienteId, Concepto, Haber, UsuarioId) OUTPUT inserted.Id VALUES (@clienteId, @concepto, @importe, @u)",
                new { clienteId, concepto = $"Pago en {medio.ToLower()}", importe, u }, tx);
            CajaServicio.Asentar(cn, tx, caja, $"Cobro a {c.Nombre}", medio, importe, u, cuentaCorrienteId: mov);
        });
    }
}

public sealed class ProveedorServicio(Servicios s)
{
    public List<Proveedor> Listar(bool incluirInactivos = false) =>
        s.Db.Leer(cn => cn.Query<Proveedor>("SELECT * FROM dbo.Proveedor WHERE Activo = 1 OR @incluirInactivos = 1 ORDER BY Nombre", new { incluirInactivos }).AsList());

    public int Guardar(Proveedor p)
    {
        s.Sesion.Exigir(Permisos.ProveedoresGestionar);
        p.Nombre = p.Nombre.Requerido("Nombre");
        return s.Db.Transaccion((cn, tx) =>
        {
            if (p.Id == 0)
                return cn.ExecuteScalar<int>("INSERT dbo.Proveedor (Nombre, Ruc, Contacto, Telefono, Email, Direccion, Activo) OUTPUT inserted.Id VALUES (@Nombre, @Ruc, @Contacto, @Telefono, @Email, @Direccion, @Activo)", p, tx);
            cn.Execute("UPDATE dbo.Proveedor SET Nombre = @Nombre, Ruc = @Ruc, Contacto = @Contacto, Telefono = @Telefono, Email = @Email, Direccion = @Direccion, Activo = @Activo WHERE Id = @Id", p, tx);
            return p.Id;
        });
    }
}
