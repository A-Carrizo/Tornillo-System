namespace Tornillo.Core;

public static class Unidades
{
    public static readonly string[] Todas = ["Unidad", "Metro", "Kilo", "Litro", "Metro²"];
    public static string Abreviar(string unidad) => unidad switch
    {
        "Metro" => "m", "Kilo" => "kg", "Litro" => "l", "Metro²" => "m²", _ => "u"
    };
}

public static class MediosPago
{
    public const string Efectivo = "Efectivo";
    public const string CuentaCorriente = "Cuenta corriente";
    public static readonly string[] DeCaja = [Efectivo, "Débito", "Crédito", "Transferencia"];
    public static readonly string[] Todos = [.. DeCaja, CuentaCorriente];
}

public static class TiposMovimiento
{
    public const string Inicial = "Stock inicial", Entrada = "Entrada", Salida = "Salida", Recuento = "Recuento",
        Venta = "Venta", AnulacionVenta = "Anulación de venta", Compra = "Compra";
}

public static class EstadosCompra
{
    public const string Pendiente = "Pendiente", Recibida = "Recibida", Anulada = "Anulada";
}

public class Categoria
{
    public int Id { get; set; }
    public string Nombre { get; set; } = "";
    public bool Activo { get; set; } = true;
    public override string ToString() => Nombre;
}

public class Proveedor
{
    public int Id { get; set; }
    public string Nombre { get; set; } = "";
    public string? Cuit { get; set; }
    public string? Contacto { get; set; }
    public string? Telefono { get; set; }
    public string? Email { get; set; }
    public string? Direccion { get; set; }
    public bool Activo { get; set; } = true;
    public override string ToString() => Nombre;
}

public class Cliente
{
    public int Id { get; set; }
    public string Nombre { get; set; } = "";
    public string? Documento { get; set; }
    public string? Telefono { get; set; }
    public string? Email { get; set; }
    public string? Direccion { get; set; }
    public decimal LimiteCredito { get; set; }
    public bool Activo { get; set; } = true;
    public decimal Saldo { get; set; }
    public override string ToString() => Nombre;
}

/// <summary>Forma alternativa de comprar o vender un producto, por ejemplo «Caja x 100».</summary>
public class Presentacion
{
    public int Id { get; set; }
    public int ProductoId { get; set; }
    public string Nombre { get; set; } = "";
    public decimal Factor { get; set; } = 1;
    public string? CodigoBarras { get; set; }
    public decimal? PrecioVenta { get; set; }
    public override string ToString() => Nombre;
}

public class Producto
{
    public int Id { get; set; }
    public string Codigo { get; set; } = "";
    public string? CodigoBarras { get; set; }
    public string Nombre { get; set; } = "";
    public string? Descripcion { get; set; }
    public string? Marca { get; set; }
    public int CategoriaId { get; set; }
    public int? ProveedorId { get; set; }
    public string Unidad { get; set; } = "Unidad";
    public bool AdmiteFraccion { get; set; }
    public decimal Costo { get; set; }
    public decimal MargenPct { get; set; }
    public decimal PrecioVenta { get; set; }
    public decimal Stock { get; set; }
    public decimal StockMinimo { get; set; }
    public string? Ubicacion { get; set; }
    public bool Activo { get; set; } = true;
    public byte[]? Version { get; set; }
    public string Categoria { get; set; } = "";
    public string? Proveedor { get; set; }
    public List<Presentacion> Presentaciones { get; set; } = [];
    public bool BajoStock => StockMinimo > 0 && Stock <= StockMinimo;
    public override string ToString() => $"{Codigo} · {Nombre}";
}

public class ImagenProducto
{
    public int Id { get; set; }
    public byte[] Miniatura { get; set; } = [];
    public bool EsPrincipal { get; set; }
}

public class ItemVenta
{
    public int ProductoId { get; set; }
    public int? PresentacionId { get; set; }
    public decimal Cantidad { get; set; }
}

public class PagoVenta
{
    public string Medio { get; set; } = MediosPago.Efectivo;
    public decimal Importe { get; set; }
}

public class VentaNueva
{
    public int? ClienteId { get; set; }
    public decimal DescuentoPct { get; set; }
    /// <summary>Total que vio el vendedor. Si un precio cambió mientras tanto, la venta se frena.</summary>
    public decimal TotalEsperado { get; set; }
    public List<ItemVenta> Items { get; set; } = [];
    public List<PagoVenta> Pagos { get; set; } = [];
}

public class Venta
{
    public int Id { get; set; }
    public DateTime Fecha { get; set; }
    public string? Cliente { get; set; }
    public string Usuario { get; set; } = "";
    public decimal Subtotal { get; set; }
    public decimal DescuentoPct { get; set; }
    public decimal Total { get; set; }
    public bool Anulada { get; set; }
    public string? MotivoAnulacion { get; set; }
    public string Estado => Anulada ? "Anulada" : "Confirmada";
    public List<VentaLinea> Lineas { get; set; } = [];
    public List<PagoVenta> Pagos { get; set; } = [];
}

public class VentaLinea
{
    public string Descripcion { get; set; } = "";
    public string Unidad { get; set; } = "";
    public decimal Cantidad { get; set; }
    public decimal PrecioUnitario { get; set; }
    public decimal Importe { get; set; }
}

public class Compra
{
    public int Id { get; set; }
    public int ProveedorId { get; set; }
    public string Proveedor { get; set; } = "";
    public DateTime Fecha { get; set; }
    public string? Comprobante { get; set; }
    public string Estado { get; set; } = EstadosCompra.Pendiente;
    public decimal Total { get; set; }
    public string Usuario { get; set; } = "";
    public DateTime? FechaRecepcion { get; set; }
    public List<CompraLinea> Lineas { get; set; } = [];
}

public class CompraLinea
{
    public int ProductoId { get; set; }
    public int? PresentacionId { get; set; }
    public string Descripcion { get; set; } = "";
    public decimal Cantidad { get; set; }
    public decimal Factor { get; set; } = 1;
    /// <summary>Costo de la presentación comprada (la caja entera, no cada tornillo).</summary>
    public decimal CostoUnitario { get; set; }
    public decimal Importe => Calculos.Importe(Cantidad, CostoUnitario);
}

public class CajaSesion
{
    public int Id { get; set; }
    public string Equipo { get; set; } = "";
    public string Usuario { get; set; } = "";
    public DateTime Apertura { get; set; }
    public decimal MontoInicial { get; set; }
    public DateTime? Cierre { get; set; }
    public decimal? EfectivoEsperado { get; set; }
    public decimal? EfectivoContado { get; set; }
    public decimal? Diferencia => EfectivoContado - EfectivoEsperado;
}

public class Usuario
{
    public int Id { get; set; }
    public string NombreUsuario { get; set; } = "";
    public string NombreCompleto { get; set; } = "";
    public int RolId { get; set; }
    public string Rol { get; set; } = "";
    public bool Activo { get; set; } = true;
    public DateTime? UltimoAcceso { get; set; }
}

public class Rol
{
    public int Id { get; set; }
    public string Nombre { get; set; } = "";
    public bool EsAdministrador { get; set; }
    public List<string> Permisos { get; set; } = [];
    public override string ToString() => Nombre;
}
