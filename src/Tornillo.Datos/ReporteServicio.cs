using System.Data;
using Dapper;
using Tornillo.Core;

namespace Tornillo.Datos;

public sealed record VentaDia(DateTime Dia, decimal Total);
public sealed record ProductoVendido(string Nombre, decimal Importe);

public sealed class Resumen
{
    public decimal VentasHoy { get; set; }
    public int CantidadHoy { get; set; }
    public decimal VentasMes { get; set; }
    public decimal GananciaMes { get; set; }
    public int StockBajo { get; set; }
    public int PedidosPendientes { get; set; }
    public decimal DeudaClientes { get; set; }
    public List<VentaDia> UltimosDias { get; set; } = [];
    public List<ProductoVendido> MasVendidos { get; set; } = [];
    public List<Producto> Faltantes { get; set; } = [];
}

public sealed class ReporteServicio(Servicios s)
{
    /// <summary>Reportes disponibles. UsaFechas = false cuando el reporte es una foto del momento.</summary>
    public static readonly (string Nombre, bool UsaFechas, string Sql)[] Disponibles =
    [
        ("Ventas por día", true, """
            SELECT CAST(Fecha AS DATE) AS Día, COUNT(DISTINCT VentaId) AS Ventas, CAST(SUM(ImporteNeto) AS DECIMAL(18,2)) AS [Total Gs.],
                   CAST(SUM(ImporteNeto - CostoTotal) AS DECIMAL(18,2)) AS [Ganancia Gs.]
            FROM dbo.vw_VentaRenglon WHERE Fecha >= @desde AND Fecha < @hasta GROUP BY CAST(Fecha AS DATE) ORDER BY 1 DESC
            """),
        ("Productos más vendidos", true, """
            SELECT Codigo AS Código, Nombre AS Producto, SUM(CantidadBase) AS Cantidad, Unidad, CAST(SUM(ImporteNeto) AS DECIMAL(18,2)) AS [Total Gs.],
                   CAST(SUM(ImporteNeto - CostoTotal) AS DECIMAL(18,2)) AS [Ganancia Gs.]
            FROM dbo.vw_VentaRenglon WHERE Fecha >= @desde AND Fecha < @hasta GROUP BY Codigo, Nombre, Unidad ORDER BY 5 DESC
            """),
        ("Ventas por categoría", true, """
            SELECT c.Nombre AS Categoría, CAST(SUM(r.ImporteNeto) AS DECIMAL(18,2)) AS [Total Gs.], CAST(SUM(r.ImporteNeto - r.CostoTotal) AS DECIMAL(18,2)) AS [Ganancia Gs.]
            FROM dbo.vw_VentaRenglon r JOIN dbo.Categoria c ON c.Id = r.CategoriaId
            WHERE r.Fecha >= @desde AND r.Fecha < @hasta GROUP BY c.Nombre ORDER BY 2 DESC
            """),
        ("Ventas por vendedor", true, """
            SELECT u.NombreCompleto AS Vendedor, COUNT(*) AS Ventas, SUM(v.Total) AS [Total Gs.], CAST(AVG(v.Total) AS DECIMAL(18,2)) AS [Promedio Gs.]
            FROM dbo.Venta v JOIN dbo.Usuario u ON u.Id = v.UsuarioId
            WHERE v.Anulada = 0 AND v.Fecha >= @desde AND v.Fecha < @hasta GROUP BY u.NombreCompleto ORDER BY 3 DESC
            """),
        ("Ventas por medio de pago", true, """
            SELECT p.Medio, COUNT(*) AS Pagos, SUM(p.Importe) AS [Total Gs.] FROM dbo.VentaPago p JOIN dbo.Venta v ON v.Id = p.VentaId
            WHERE v.Anulada = 0 AND v.Fecha >= @desde AND v.Fecha < @hasta GROUP BY p.Medio ORDER BY 3 DESC
            """),
        ("Stock valorizado", false, """
            SELECT Codigo AS Código, Nombre AS Producto, Categoria AS Categoría, Stock, Unidad, Costo AS [Costo Gs.], PrecioVenta AS [Precio Gs.],
                   ValorCosto AS [Valor a costo Gs.], ValorVenta AS [Valor a precio Gs.]
            FROM dbo.vw_StockValorizado ORDER BY ValorCosto DESC
            """),
        ("Productos para reponer", false, """
            SELECT Codigo AS Código, Nombre AS Producto, Proveedor, Stock, StockMinimo AS Mínimo, Unidad, CantidadSugerida AS [Pedir (sugerido)]
            FROM dbo.vw_StockBajo ORDER BY Proveedor, Nombre
            """),
        ("Productos sin ventas en el período", true, """
            SELECT p.Codigo AS Código, p.Nombre AS Producto, p.Categoria AS Categoría, p.Stock, p.Unidad, CAST(p.Stock * p.Costo AS DECIMAL(18,2)) AS [Valor a costo Gs.]
            FROM dbo.vw_Productos p WHERE p.Activo = 1 AND p.Stock > 0
              AND NOT EXISTS (SELECT 1 FROM dbo.vw_VentaRenglon r WHERE r.ProductoId = p.Id AND r.Fecha >= @desde AND r.Fecha < @hasta) ORDER BY 6 DESC
            """),
        ("Deuda de clientes", false, """
            SELECT c.Nombre AS Cliente, c.Telefono AS Teléfono, x.Saldo AS [Debe Gs.], c.LimiteCredito AS [Límite Gs.]
            FROM dbo.Cliente c JOIN dbo.vw_SaldoCliente x ON x.ClienteId = c.Id WHERE x.Saldo > 0 ORDER BY x.Saldo DESC
            """),
    ];

    public DataTable Generar(string nombre, DateTime desde, DateTime hasta)
    {
        s.Sesion.Exigir(Permisos.ReportesVer);
        var sql = Disponibles.First(r => r.Nombre == nombre).Sql;
        using var cn = s.Db.Abrir();
        using var lector = cn.ExecuteReader(sql, new { desde = desde.Date, hasta = hasta.Date.AddDays(1) });
        var t = new DataTable(nombre);
        t.Load(lector);
        return t;
    }

    /// <summary>Datos de la pantalla de inicio. Las ventas solo viajan si el rol puede verlas.</summary>
    public Resumen Inicio()
    {
        var verVentas = s.Sesion.TieneAlguno(Permisos.ReportesVer, Permisos.VentasVer);
        using var cn = s.Db.Abrir();
        var r = new Resumen();
        if (verVentas)
        {
            r = cn.QuerySingle<Resumen>("""
                DECLARE @hoy DATE = SYSDATETIME(), @mes DATE = DATEFROMPARTS(YEAR(SYSDATETIME()), MONTH(SYSDATETIME()), 1);
                SELECT (SELECT ISNULL(SUM(Total), 0) FROM dbo.Venta WHERE Anulada = 0 AND Fecha >= @hoy) AS VentasHoy,
                       (SELECT COUNT(*) FROM dbo.Venta WHERE Anulada = 0 AND Fecha >= @hoy) AS CantidadHoy,
                       (SELECT ISNULL(SUM(Total), 0) FROM dbo.Venta WHERE Anulada = 0 AND Fecha >= @mes) AS VentasMes
                """);
            var ventas = cn.Query<VentaDia>("SELECT CAST(Fecha AS DATE) AS Dia, SUM(Total) AS Total FROM dbo.Venta WHERE Anulada = 0 AND Fecha >= DATEADD(DAY, -13, CAST(SYSDATETIME() AS DATE)) GROUP BY CAST(Fecha AS DATE)")
                .ToDictionary(v => v.Dia.Date, v => v.Total);
            r.UltimosDias = [.. Enumerable.Range(-13, 14).Select(i => DateTime.Today.AddDays(i)).Select(d => new VentaDia(d, ventas.GetValueOrDefault(d)))];
            r.MasVendidos = cn.Query<ProductoVendido>("SELECT TOP 5 Nombre, CAST(SUM(ImporteNeto) AS DECIMAL(18,2)) AS Importe FROM dbo.vw_VentaRenglon WHERE Fecha >= DATEADD(DAY, -30, SYSDATETIME()) GROUP BY Nombre ORDER BY 2 DESC").AsList();
        }
        if (s.Sesion.Tiene(Permisos.ReportesVer))
        {
            r.GananciaMes = cn.ExecuteScalar<decimal>("SELECT CAST(ISNULL(SUM(ImporteNeto - CostoTotal), 0) AS DECIMAL(18,2)) FROM dbo.vw_VentaRenglon WHERE Fecha >= DATEFROMPARTS(YEAR(SYSDATETIME()), MONTH(SYSDATETIME()), 1)");
            r.DeudaClientes = cn.ExecuteScalar<decimal>("SELECT ISNULL(SUM(Saldo), 0) FROM dbo.vw_SaldoCliente");
        }
        r.StockBajo = cn.ExecuteScalar<int>("SELECT COUNT(*) FROM dbo.vw_StockBajo");
        r.PedidosPendientes = cn.ExecuteScalar<int>("SELECT COUNT(*) FROM dbo.Compra WHERE Estado = N'Pendiente'");
        r.Faltantes = cn.Query<Producto>("SELECT TOP 12 Id, Codigo, Nombre, Unidad, Stock, StockMinimo FROM dbo.vw_StockBajo ORDER BY Stock / StockMinimo, Nombre").AsList();
        return r;
    }
}

public sealed record RegistroAuditoria(DateTime Fecha, string? Usuario, string Equipo, string Accion, string? Detalle);

public sealed class DatosComercio
{
    public string Nombre { get; set; } = "Mi ferretería";
    public string Direccion { get; set; } = "";
    public string Telefono { get; set; } = "";
    public string Ruc { get; set; } = "";
    public string PieTicket { get; set; } = "¡Gracias por su compra!";
    public int AnchoTicketMm { get; set; } = 80;
}

public sealed class ConfiguracionServicio(Servicios s)
{
    public DatosComercio Leer()
    {
        var v = s.Db.Leer(cn => cn.Query<(string, string)>("SELECT Clave, Valor FROM dbo.Configuracion").ToDictionary(x => x.Item1, x => x.Item2));
        var d = new DatosComercio();
        d.Nombre = v.GetValueOrDefault("comercio.nombre", d.Nombre);
        d.Direccion = v.GetValueOrDefault("comercio.direccion", d.Direccion);
        d.Telefono = v.GetValueOrDefault("comercio.telefono", d.Telefono);
        d.Ruc = v.GetValueOrDefault("comercio.ruc", d.Ruc);
        d.PieTicket = v.GetValueOrDefault("ticket.pie", d.PieTicket);
        d.AnchoTicketMm = int.TryParse(v.GetValueOrDefault("ticket.ancho"), out var a) ? a : d.AnchoTicketMm;
        return d;
    }

    public void Guardar(DatosComercio d)
    {
        s.Sesion.Exigir(Permisos.ConfigGestionar);
        var valores = new Dictionary<string, string>
        {
            ["comercio.nombre"] = d.Nombre.Requerido("Nombre del comercio"), ["comercio.direccion"] = d.Direccion, ["comercio.telefono"] = d.Telefono,
            ["comercio.ruc"] = d.Ruc, ["ticket.pie"] = d.PieTicket, ["ticket.ancho"] = d.AnchoTicketMm.ToString()
        };
        s.Db.Transaccion((cn, tx) =>
        {
            cn.Execute("""
                UPDATE dbo.Configuracion SET Valor = @Value WHERE Clave = @Key;
                IF @@ROWCOUNT = 0 INSERT dbo.Configuracion (Clave, Valor) VALUES (@Key, @Value);
                """, valores.Select(v => new { v.Key, v.Value }), tx);
            s.Auditar(cn, tx, "Configuración modificada", null);
        });
    }

    /// <summary>Copia completa en la carpeta de respaldos del servidor SQL. Devuelve la ruta del archivo.</summary>
    public string Respaldar()
    {
        s.Sesion.Exigir(Permisos.ConfigGestionar);
        using var cn = s.Db.Abrir();
        var carpeta = cn.ExecuteScalar<string>("SELECT CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS NVARCHAR(400))")!;
        var ruta = carpeta.TrimEnd('\\') + $"\\{s.Db.Nombre}_{DateTime.Now:yyyyMMdd_HHmmss}.bak";
        cn.Execute("DECLARE @b SYSNAME = DB_NAME(); BACKUP DATABASE @b TO DISK = @ruta WITH CHECKSUM", new { ruta }, commandTimeout: 600);
        s.Auditar(cn, null, "Copia de seguridad", ruta);
        return ruta;
    }

    public List<RegistroAuditoria> Auditoria(DateTime desde, DateTime hasta, string? texto)
    {
        s.Sesion.Exigir(Permisos.AuditoriaVer);
        var like = string.IsNullOrWhiteSpace(texto) ? null : texto.Like();
        return s.Db.Leer(cn => cn.Query<RegistroAuditoria>("""
            SELECT TOP 2000 a.Fecha, u.NombreCompleto AS Usuario, a.Equipo, a.Accion, a.Detalle FROM dbo.Auditoria a LEFT JOIN dbo.Usuario u ON u.Id = a.UsuarioId
            WHERE a.Fecha >= @desde AND a.Fecha < @hasta AND (@like IS NULL OR a.Accion LIKE @like OR a.Detalle LIKE @like OR u.NombreCompleto LIKE @like)
            ORDER BY a.Id DESC
            """, new { desde = desde.Date, hasta = hasta.Date.AddDays(1), like }).AsList());
    }
}
