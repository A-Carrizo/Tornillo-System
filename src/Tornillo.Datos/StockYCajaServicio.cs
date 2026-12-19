using Dapper;
using Microsoft.Data.SqlClient;
using Tornillo.Core;

namespace Tornillo.Datos;

public sealed record MovimientoStock(DateTime Fecha, string Codigo, string Producto, string Tipo, decimal Cantidad,
    decimal StockResultante, string Unidad, string? Motivo, string Usuario);

public sealed class StockServicio(Servicios s)
{
    /// <summary>Único lugar del sistema que cambia el stock. Suma o resta de forma atómica y deja el movimiento asentado.</summary>
    internal static decimal Aplicar(SqlConnection cn, SqlTransaction tx, int productoId, decimal cantidad, string tipo, string? motivo,
        int usuarioId, int? ventaId = null, int? compraId = null)
    {
        var stock = cn.QuerySingleOrDefault<decimal?>("""
            DECLARE @r TABLE (Stock DECIMAL(18,3));
            UPDATE dbo.Producto SET Stock = Stock + @cantidad OUTPUT inserted.Stock INTO @r WHERE Id = @productoId AND Stock + @cantidad >= 0;
            SELECT Stock FROM @r;
            """, new { productoId, cantidad }, tx);
        if (stock is null)
        {
            var p = cn.QuerySingle<Producto>("SELECT * FROM dbo.vw_Productos WHERE Id = @productoId", new { productoId }, tx);
            throw new ReglaNegocioException($"No alcanza el stock de «{p.Nombre}»: hay {p.Stock:0.###} {Unidades.Abreviar(p.Unidad)} y se necesitan {-cantidad:0.###}.");
        }
        cn.Execute("""
            INSERT dbo.MovimientoStock (ProductoId, Tipo, Cantidad, StockResultante, Motivo, VentaId, CompraId, UsuarioId)
            VALUES (@productoId, @tipo, @cantidad, @stock, @motivo, @ventaId, @compraId, @usuarioId)
            """, new { productoId, tipo, cantidad, stock, motivo, ventaId, compraId, usuarioId }, tx);
        return stock.Value;
    }

    /// <summary>Entrada y Salida suman o restan; Recuento fija el stock en lo que se contó en la estantería.</summary>
    public decimal Registrar(int productoId, string tipo, decimal cantidad, string motivo)
    {
        s.Sesion.Exigir(Permisos.StockMover);
        motivo = motivo.Requerido("Motivo");
        return s.Db.Transaccion((cn, tx) =>
        {
            cn.Execute("SELECT Id FROM dbo.Producto WITH (UPDLOCK, HOLDLOCK) WHERE Id = @productoId", new { productoId }, tx);
            var p = ProductoServicio.Cargar(cn, tx, productoId);
            if (tipo != TiposMovimiento.Recuento || cantidad != 0) Calculos.ValidarCantidad(cantidad, p.AdmiteFraccion, p.Nombre);
            var delta = tipo switch
            {
                TiposMovimiento.Entrada => cantidad,
                TiposMovimiento.Salida => -cantidad,
                TiposMovimiento.Recuento => cantidad - p.Stock,
                _ => throw new ReglaNegocioException("Elegí el tipo de movimiento.")
            };
            return Aplicar(cn, tx, productoId, delta, tipo, motivo, s.Sesion.UsuarioId);
        });
    }

    public List<MovimientoStock> Movimientos(DateTime desde, DateTime hasta, int? productoId = null, string? texto = null)
    {
        s.Sesion.Exigir(Permisos.StockVer);
        var like = string.IsNullOrWhiteSpace(texto) ? null : texto.Like();
        return s.Db.Leer(cn => cn.Query<MovimientoStock>("""
            SELECT TOP 2000 m.Fecha, p.Codigo, p.Nombre AS Producto, m.Tipo, m.Cantidad, m.StockResultante, p.Unidad, m.Motivo, u.NombreCompleto AS Usuario
            FROM dbo.MovimientoStock m JOIN dbo.Producto p ON p.Id = m.ProductoId JOIN dbo.Usuario u ON u.Id = m.UsuarioId
            WHERE m.Fecha >= @desde AND m.Fecha < @hasta AND (@productoId IS NULL OR m.ProductoId = @productoId)
              AND (@like IS NULL OR p.Nombre LIKE @like OR p.Codigo LIKE @like)
            ORDER BY m.Id DESC
            """, new { desde = desde.Date, hasta = hasta.Date.AddDays(1), productoId, like }).AsList());
    }
}

public sealed record CajaMovimiento(DateTime Fecha, string Concepto, string Medio, decimal Importe, string Usuario);

public sealed class CajaServicio(Servicios s)
{
    private const string Seleccion = """
        SELECT c.Id, c.Equipo, u.NombreCompleto AS Usuario, c.Apertura, c.MontoInicial, c.Cierre, c.EfectivoEsperado, c.EfectivoContado
        FROM dbo.CajaSesion c JOIN dbo.Usuario u ON u.Id = c.UsuarioId
        """;

    /// <summary>Caja abierta en esta computadora, si hay.</summary>
    public CajaSesion? Abierta() =>
        s.Db.Leer(cn => cn.QuerySingleOrDefault<CajaSesion>(Seleccion + " WHERE c.Equipo = @Equipo AND c.Cierre IS NULL", new { s.Equipo }));

    /// <summary>Id de la caja abierta, bloqueada hasta el fin de la transacción para que nadie la cierre en el medio.</summary>
    internal static int ExigirAbierta(Servicios s, SqlConnection cn, SqlTransaction tx) =>
        cn.QuerySingleOrDefault<int?>("SELECT Id FROM dbo.CajaSesion WITH (UPDLOCK, HOLDLOCK) WHERE Equipo = @Equipo AND Cierre IS NULL", new { s.Equipo }, tx)
        ?? throw new ReglaNegocioException("La caja está cerrada. Abrila desde la pantalla Caja para continuar.");

    internal static void Asentar(SqlConnection cn, SqlTransaction tx, int cajaId, string concepto, string medio, decimal importe, int usuarioId,
        int? ventaId = null, int? compraId = null, int? cuentaCorrienteId = null) =>
        cn.Execute("""
            INSERT dbo.CajaMovimiento (CajaSesionId, Concepto, Medio, Importe, VentaId, CompraId, CuentaCorrienteId, UsuarioId)
            VALUES (@cajaId, @concepto, @medio, @importe, @ventaId, @compraId, @cuentaCorrienteId, @usuarioId)
            """, new { cajaId, concepto, medio, importe, ventaId, compraId, cuentaCorrienteId, usuarioId }, tx);

    private static decimal EfectivoEsperado(SqlConnection cn, SqlTransaction? tx, int cajaId) =>
        cn.ExecuteScalar<decimal>("""
            SELECT MontoInicial + ISNULL((SELECT SUM(Importe) FROM dbo.CajaMovimiento WHERE CajaSesionId = @cajaId AND Medio = N'Efectivo'), 0)
            FROM dbo.CajaSesion WHERE Id = @cajaId
            """, new { cajaId }, tx);

    public void Abrir(decimal montoInicial)
    {
        s.Sesion.Exigir(Permisos.CajaOperar);
        if (montoInicial < 0) throw new ReglaNegocioException("El monto inicial no puede ser negativo.");
        if (Abierta() is not null) throw new ReglaNegocioException("Ya hay una caja abierta en esta computadora.");
        s.Db.Transaccion((cn, tx) =>
        {
            cn.Execute("INSERT dbo.CajaSesion (Equipo, UsuarioId, MontoInicial) VALUES (@Equipo, @UsuarioId, @montoInicial)", new { s.Equipo, s.Sesion.UsuarioId, montoInicial }, tx);
            s.Auditar(cn, tx, "Caja abierta", $"Inicial {Guaranies.Texto(montoInicial)}");
        });
    }

    /// <returns>Diferencia entre lo contado y lo esperado (negativo = falta plata).</returns>
    public decimal Cerrar(decimal contado)
    {
        s.Sesion.Exigir(Permisos.CajaOperar);
        if (contado < 0) throw new ReglaNegocioException("El efectivo contado no puede ser negativo.");
        return s.Db.Transaccion((cn, tx) =>
        {
            var id = ExigirAbierta(s, cn, tx);
            var esperado = EfectivoEsperado(cn, tx, id);
            cn.Execute("UPDATE dbo.CajaSesion SET Cierre = SYSDATETIME(), UsuarioCierreId = @UsuarioId, EfectivoEsperado = @esperado, EfectivoContado = @contado WHERE Id = @id",
                new { id, s.Sesion.UsuarioId, esperado, contado }, tx);
            s.Auditar(cn, tx, "Caja cerrada", $"Esperado {Guaranies.Texto(esperado)}, contado {Guaranies.Texto(contado)}");
            return contado - esperado;
        });
    }

    /// <summary>Ingreso (positivo) o retiro (negativo) manual de efectivo.</summary>
    public void Mover(decimal importe, string concepto)
    {
        s.Sesion.Exigir(Permisos.CajaOperar);
        concepto = concepto.Requerido("Concepto");
        if (importe == 0) throw new ReglaNegocioException("Ingresá un importe.");
        s.Db.Transaccion((cn, tx) =>
        {
            var id = ExigirAbierta(s, cn, tx);
            if (importe < 0 && EfectivoEsperado(cn, tx, id) + importe < 0) throw new ReglaNegocioException("No hay tanto efectivo en la caja.");
            Asentar(cn, tx, id, concepto, MediosPago.Efectivo, importe, s.Sesion.UsuarioId);
            s.Auditar(cn, tx, importe > 0 ? "Ingreso de caja" : "Retiro de caja", $"{Guaranies.Texto(importe)} · {concepto}");
        });
    }

    public (List<CajaMovimiento> Movimientos, Dictionary<string, decimal> PorMedio, decimal Efectivo) Detalle(int cajaId)
    {
        s.Sesion.Exigir(Permisos.CajaOperar);
        using var cn = s.Db.Abrir();
        var movs = cn.Query<CajaMovimiento>("""
            SELECT m.Fecha, m.Concepto, m.Medio, m.Importe, u.NombreCompleto AS Usuario
            FROM dbo.CajaMovimiento m JOIN dbo.Usuario u ON u.Id = m.UsuarioId WHERE m.CajaSesionId = @cajaId ORDER BY m.Id DESC
            """, new { cajaId }).AsList();
        return (movs, movs.GroupBy(m => m.Medio).ToDictionary(g => g.Key, g => g.Sum(m => m.Importe)), EfectivoEsperado(cn, null, cajaId));
    }

    public List<CajaSesion> Historial()
    {
        s.Sesion.Exigir(Permisos.CajaOperar);
        return s.Db.Leer(cn => cn.Query<CajaSesion>(Seleccion.Replace("SELECT c.Id", "SELECT TOP 200 c.Id") + " WHERE c.Cierre IS NOT NULL ORDER BY c.Id DESC").AsList());
    }
}
