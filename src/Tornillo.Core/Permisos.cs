namespace Tornillo.Core;

public sealed record PermisoInfo(string Clave, string Grupo, string Descripcion);

/// <summary>
/// Catálogo de permisos. La clave se guarda en la tabla RolPermiso;
/// si se agrega uno nuevo acá, aparece solo en la pantalla de roles.
/// </summary>
public static class Permisos
{
    public const string ProductosVer = "productos.ver";
    public const string ProductosEditar = "productos.editar";
    public const string ProductosCostos = "productos.costos";
    public const string ProductosPrecios = "productos.precios";
    public const string ProductosImportar = "productos.importar";
    public const string StockVer = "stock.ver";
    public const string StockMover = "stock.mover";
    public const string VentasCrear = "ventas.crear";
    public const string VentasDescuento = "ventas.descuento";
    public const string VentasVer = "ventas.ver";
    public const string VentasAnular = "ventas.anular";
    public const string CotizacionesEditar = "cotizaciones.editar";
    public const string CajaOperar = "caja.operar";
    public const string ClientesGestionar = "clientes.gestionar";
    public const string ClientesCobrar = "clientes.cobrar";
    public const string ProveedoresGestionar = "proveedores.gestionar";
    public const string ComprasGestionar = "compras.gestionar";
    public const string ComprasRecibir = "compras.recibir";
    public const string ReportesVer = "reportes.ver";
    public const string UsuariosGestionar = "usuarios.gestionar";
    public const string ConfigGestionar = "config.gestionar";
    public const string AuditoriaVer = "auditoria.ver";

    public static readonly IReadOnlyList<PermisoInfo> Todos =
    [
        new(ProductosVer, "Productos", "Ver productos"),
        new(ProductosEditar, "Productos", "Crear y editar productos, costos, categorías y fotos"),
        new(ProductosCostos, "Productos", "Ver costos y márgenes"),
        new(ProductosPrecios, "Productos", "Aumentar precios en forma masiva"),
        new(ProductosImportar, "Productos", "Importar productos desde Excel"),
        new(StockVer, "Stock", "Ver movimientos de stock"),
        new(StockMover, "Stock", "Registrar entradas, salidas y recuentos"),
        new(VentasCrear, "Ventas", "Vender en el mostrador"),
        new(VentasDescuento, "Ventas", "Aplicar descuentos"),
        new(VentasVer, "Ventas", "Ver historial de ventas"),
        new(VentasAnular, "Ventas", "Anular ventas"),
        new(CajaOperar, "Caja", "Abrir, cerrar y mover la caja"),
        new(CotizacionesEditar, "Caja", "Cambiar la cotización del dólar y el real"),
        new(ClientesGestionar, "Clientes", "Crear y editar clientes"),
        new(ClientesCobrar, "Clientes", "Cobrar cuentas corrientes"),
        new(ProveedoresGestionar, "Compras", "Crear y editar proveedores"),
        new(ComprasGestionar, "Compras", "Crear y anular pedidos"),
        new(ComprasRecibir, "Compras", "Recibir mercadería"),
        new(ReportesVer, "Reportes", "Ver y exportar reportes"),
        new(UsuariosGestionar, "Sistema", "Administrar usuarios y roles"),
        new(ConfigGestionar, "Sistema", "Cambiar la configuración y hacer copias de seguridad"),
        new(AuditoriaVer, "Sistema", "Ver la auditoría"),
    ];

    public static readonly IReadOnlyList<string> Vendedor =
        [ProductosVer, VentasCrear, VentasVer, CajaOperar, ClientesGestionar, ClientesCobrar];

    public static readonly IReadOnlyList<string> Deposito =
        [ProductosVer, ProductosEditar, ProductosCostos, StockVer, StockMover, ProveedoresGestionar, ComprasGestionar, ComprasRecibir];

    public static string Descripcion(string clave) =>
        Todos.FirstOrDefault(p => p.Clave == clave)?.Descripcion ?? clave;
}

/// <summary>Error esperable que se le muestra tal cual al usuario (stock insuficiente, permiso faltante, etc.).</summary>
public class ReglaNegocioException(string mensaje) : Exception(mensaje);

/// <summary>El usuario intentó algo que su rol no permite.</summary>
public sealed class PermisoDenegadoException(string permiso)
    : ReglaNegocioException($"Tu rol no tiene permiso para esta acción ({Permisos.Descripcion(permiso)}).");

/// <summary>Usuario conectado y lo que puede hacer. Los servicios llaman a <see cref="Exigir"/> antes de actuar.</summary>
public sealed class Sesion(int usuarioId, string usuario, string nombre, string rol, bool esAdministrador, IEnumerable<string> permisos)
{
    private readonly HashSet<string> _permisos = [.. permisos];

    public int UsuarioId { get; } = usuarioId;
    public string Usuario { get; } = usuario;
    public string Nombre { get; } = nombre;
    public string Rol { get; } = rol;
    public bool EsAdministrador { get; } = esAdministrador;

    public bool Tiene(string permiso) => EsAdministrador || _permisos.Contains(permiso);
    public bool TieneAlguno(params string[] permisos) => permisos.Any(Tiene);

    public void Exigir(string permiso)
    {
        if (!Tiene(permiso)) throw new PermisoDenegadoException(permiso);
    }

    public void ExigirAlguno(params string[] permisos)
    {
        if (!TieneAlguno(permisos)) throw new PermisoDenegadoException(permisos[0]);
    }
}
