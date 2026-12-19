using Dapper;
using Microsoft.Data.SqlClient;
using Tornillo.Core;

namespace Tornillo.Datos;

public sealed record FiltroProductos(string? Texto = null, int? CategoriaId = null, int? ProveedorId = null,
    bool SoloBajoStock = false, bool IncluirInactivos = false);

public sealed record CambioPrecio(DateTime Fecha, decimal CostoAnterior, decimal CostoNuevo, decimal PrecioAnterior, decimal PrecioNuevo, string? Usuario);

public sealed class ProductoServicio(Servicios s)
{
    private bool VeCostos => s.Sesion.TieneAlguno(Permisos.ProductosCostos, Permisos.ProductosEditar);

    private static readonly string[] QuienesConsultan =
        [Permisos.ProductosVer, Permisos.ProductosEditar, Permisos.VentasCrear, Permisos.ComprasGestionar, Permisos.StockMover];

    public List<Producto> Buscar(FiltroProductos f)
    {
        s.Sesion.ExigirAlguno(QuienesConsultan);
        var palabras = (f.Texto ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(6).ToList();
        var p = new DynamicParameters(new { f.CategoriaId, f.ProveedorId, f.SoloBajoStock, f.IncluirInactivos });
        var sql = """
            SELECT TOP 1000 * FROM dbo.vw_Productos v
            WHERE (@CategoriaId IS NULL OR CategoriaId = @CategoriaId)
              AND (@ProveedorId IS NULL OR ProveedorId = @ProveedorId)
              AND (@SoloBajoStock = 0 OR (StockMinimo > 0 AND Stock <= StockMinimo))
              AND (@IncluirInactivos = 1 OR Activo = 1)
            """;
        for (var i = 0; i < palabras.Count; i++)
        {
            p.Add($"t{i}", palabras[i].Like());
            sql += $"""

                AND (Codigo LIKE @t{i} OR Nombre LIKE @t{i} OR Marca LIKE @t{i} OR CodigoBarras LIKE @t{i}
                     OR EXISTS (SELECT 1 FROM dbo.ProductoPresentacion x WHERE x.ProductoId = v.Id AND x.Activo = 1 AND x.CodigoBarras LIKE @t{i}))
                """;
        }
        var lista = s.Db.Leer(cn => cn.Query<Producto>(sql + " ORDER BY Nombre", p).AsList());
        if (!VeCostos) lista.ForEach(OcultarCostos);
        return lista;
    }

    public Producto Obtener(int id)
    {
        s.Sesion.ExigirAlguno(QuienesConsultan);
        using var cn = s.Db.Abrir();
        var p = Cargar(cn, null, id);
        if (!VeCostos) OcultarCostos(p);
        return p;
    }

    private static void OcultarCostos(Producto p) => p.Costo = p.MargenPct = 0;

    internal static Producto Cargar(SqlConnection cn, SqlTransaction? tx, int id)
    {
        var p = cn.QuerySingleOrDefault<Producto>("SELECT * FROM dbo.vw_Productos WHERE Id = @id", new { id }, tx)
            ?? throw new ReglaNegocioException("El producto ya no existe.");
        p.Presentaciones = cn.Query<Presentacion>("SELECT * FROM dbo.ProductoPresentacion WHERE ProductoId = @id AND Activo = 1 ORDER BY Factor", new { id }, tx).AsList();
        return p;
    }

    /// <summary>Busca por código exacto (interno o de barras). La presentación viene si el código es el de una caja.</summary>
    public (Producto Producto, Presentacion? Presentacion)? PorCodigo(string codigo)
    {
        s.Sesion.ExigirAlguno(QuienesConsultan);
        using var cn = s.Db.Abrir();
        var f = cn.QueryFirstOrDefault<(int Id, int? PresentacionId)?>("""
            SELECT Id, CAST(NULL AS INT) FROM dbo.Producto WHERE Activo = 1 AND (CodigoBarras = @c OR Codigo = @c)
            UNION ALL
            SELECT x.ProductoId, x.Id FROM dbo.ProductoPresentacion x JOIN dbo.Producto p ON p.Id = x.ProductoId
            WHERE x.Activo = 1 AND p.Activo = 1 AND x.CodigoBarras = @c
            """, new { c = codigo.Trim() });
        if (f is null) return null;
        var p = Cargar(cn, null, f.Value.Id);
        if (!VeCostos) OcultarCostos(p);
        return (p, p.Presentaciones.FirstOrDefault(x => x.Id == f.Value.PresentacionId));
    }

    public string SugerirCodigo() => s.Db.Leer(SugerirCodigo);

    internal static string SugerirCodigo(SqlConnection cn) =>
        "P" + cn.ExecuteScalar<int>("SELECT ISNULL(MAX(TRY_CAST(SUBSTRING(Codigo, 2, 20) AS INT)), 0) + 1 FROM dbo.Producto WHERE Codigo LIKE 'P[0-9]%'").ToString("00000");

    /// <summary>Crea o edita. El stock solo se toma al crear; después cambia únicamente con movimientos.</summary>
    public int Guardar(Producto p)
    {
        s.Sesion.Exigir(Permisos.ProductosEditar);
        return s.Db.Transaccion((cn, tx) => GuardarEn(cn, tx, p));
    }

    internal int GuardarEn(SqlConnection cn, SqlTransaction tx, Producto p)
    {
        p.Codigo = p.Codigo.Requerido("Código").ToUpperInvariant();
        p.Nombre = p.Nombre.Requerido("Nombre");
        p.CodigoBarras = p.CodigoBarras.Limpio();
        p.Marca = p.Marca.Limpio();
        p.Descripcion = p.Descripcion.Limpio();
        p.Ubicacion = p.Ubicacion.Limpio();
        if (p.CategoriaId == 0) throw new ReglaNegocioException("Elegí una categoría.");
        if (p.Costo < 0 || p.MargenPct < 0 || p.StockMinimo < 0 || p.Stock < 0) throw new ReglaNegocioException("Costo, margen y stock no pueden ser negativos.");
        if (!p.AdmiteFraccion && (p.Stock != decimal.Truncate(p.Stock) || p.StockMinimo != decimal.Truncate(p.StockMinimo)))
            throw new ReglaNegocioException("El producto se maneja por unidad entera: el stock no puede tener decimales.");
        foreach (var x in p.Presentaciones)
        {
            x.Nombre = x.Nombre.Requerido("Nombre de la presentación");
            x.CodigoBarras = x.CodigoBarras.Limpio();
            if (x.Factor <= 0) throw new ReglaNegocioException($"El contenido de «{x.Nombre}» debe ser mayor que cero.");
            if (!p.AdmiteFraccion && x.Factor != decimal.Truncate(x.Factor))
                throw new ReglaNegocioException($"El contenido de «{x.Nombre}» debe ser un número entero.");
        }
        ValidarBarras(cn, tx, p);

        var nuevo = p.Id == 0;
        var datos = new
        {
            p.Id, p.Codigo, p.CodigoBarras, p.Nombre, p.Descripcion, p.Marca, p.CategoriaId, p.ProveedorId, p.Unidad, p.AdmiteFraccion,
            p.Costo, p.MargenPct, p.StockMinimo, p.Ubicacion, p.Activo, p.Version, Usr = s.Sesion.UsuarioId
        };
        if (nuevo)
        {
            p.Id = cn.ExecuteScalar<int>("""
                INSERT dbo.Producto (Codigo, CodigoBarras, Nombre, Descripcion, Marca, CategoriaId, ProveedorId, Unidad, AdmiteFraccion, Costo, MargenPct, StockMinimo, Ubicacion, Activo, ModificadoPor)
                VALUES (@Codigo, @CodigoBarras, @Nombre, @Descripcion, @Marca, @CategoriaId, @ProveedorId, @Unidad, @AdmiteFraccion, @Costo, @MargenPct, @StockMinimo, @Ubicacion, @Activo, @Usr);
                SELECT CAST(SCOPE_IDENTITY() AS INT);
                """, datos, tx);
            if (p.Stock > 0) StockServicio.Aplicar(cn, tx, p.Id, p.Stock, TiposMovimiento.Inicial, null, s.Sesion.UsuarioId);
        }
        else if (cn.Execute("""
                UPDATE dbo.Producto SET Codigo = @Codigo, CodigoBarras = @CodigoBarras, Nombre = @Nombre, Descripcion = @Descripcion, Marca = @Marca,
                    CategoriaId = @CategoriaId, ProveedorId = @ProveedorId, Unidad = @Unidad, AdmiteFraccion = @AdmiteFraccion, Costo = @Costo,
                    MargenPct = @MargenPct, StockMinimo = @StockMinimo, Ubicacion = @Ubicacion, Activo = @Activo, ModificadoPor = @Usr
                WHERE Id = @Id AND Version = @Version
                """, datos, tx) == 0)
            throw new ReglaNegocioException("El producto cambió mientras lo editabas (otra persona lo modificó o hubo un movimiento de stock). Abrilo de nuevo.");

        cn.Execute("UPDATE dbo.ProductoPresentacion SET Activo = 0 WHERE ProductoId = @Id AND Activo = 1 AND Id NOT IN @ids",
            new { p.Id, ids = p.Presentaciones.Select(x => x.Id).Append(0) }, tx);
        foreach (var x in p.Presentaciones)
        {
            x.ProductoId = p.Id;
            if (x.Id == 0)
                x.Id = cn.ExecuteScalar<int>("INSERT dbo.ProductoPresentacion (ProductoId, Nombre, Factor, CodigoBarras, PrecioVenta) OUTPUT inserted.Id VALUES (@ProductoId, @Nombre, @Factor, @CodigoBarras, @PrecioVenta)", x, tx);
            else
                cn.Execute("UPDATE dbo.ProductoPresentacion SET Nombre = @Nombre, Factor = @Factor, CodigoBarras = @CodigoBarras, PrecioVenta = @PrecioVenta WHERE Id = @Id AND ProductoId = @ProductoId", x, tx);
        }
        s.Auditar(cn, tx, nuevo ? "Producto creado" : "Producto modificado", $"{p.Codigo} {p.Nombre}");
        return p.Id;
    }

    private static void ValidarBarras(SqlConnection cn, SqlTransaction tx, Producto p)
    {
        var codigos = p.Presentaciones.Select(x => x.CodigoBarras).Append(p.CodigoBarras).OfType<string>().ToList();
        if (codigos.Distinct(StringComparer.OrdinalIgnoreCase).Count() != codigos.Count)
            throw new ReglaNegocioException("El producto y sus presentaciones no pueden repetir el código de barras.");
        // También se compara con los códigos internos: en el mostrador se busca por cualquiera de los dos
        var repetido = cn.QueryFirstOrDefault<string>("""
            SELECT Nombre FROM dbo.Producto WHERE Id <> @Id AND (CodigoBarras IN @todos OR Codigo IN @todos)
            UNION ALL
            SELECT p.Nombre FROM dbo.ProductoPresentacion x JOIN dbo.Producto p ON p.Id = x.ProductoId
            WHERE x.ProductoId <> @Id AND x.Activo = 1 AND x.CodigoBarras IN @todos
            """, new { p.Id, todos = codigos.Append(p.Codigo) }, tx);
        if (repetido is not null) throw new ReglaNegocioException($"Ese código ya lo usa «{repetido}».");
    }

    private const string FiltroAumento = """
        FROM dbo.Producto WHERE Activo = 1 AND (@categoriaId IS NULL OR CategoriaId = @categoriaId)
            AND (@proveedorId IS NULL OR ProveedorId = @proveedorId)
        """;

    public int ContarAumento(int? categoriaId, int? proveedorId)
    {
        s.Sesion.Exigir(Permisos.ProductosPrecios);
        return s.Db.Leer(cn => cn.ExecuteScalar<int>("SELECT COUNT(*) " + FiltroAumento, new { categoriaId, proveedorId }));
    }

    /// <summary>Cambia el costo un porcentaje; el precio acompaña porque el margen no se toca.</summary>
    public int AumentarCostos(int? categoriaId, int? proveedorId, decimal porcentaje)
    {
        s.Sesion.Exigir(Permisos.ProductosPrecios);
        if (porcentaje is <= -100 or 0 or > 1000) throw new ReglaNegocioException("Ingresá un porcentaje entre -99 y 1000, distinto de cero.");
        return s.Db.Transaccion((cn, tx) =>
        {
            var args = new { categoriaId, proveedorId, factor = 1 + porcentaje / 100m, u = s.Sesion.UsuarioId };
            // Los precios propios de las presentaciones (cajas con precio fijado) también se actualizan
            cn.Execute($"UPDATE dbo.ProductoPresentacion SET PrecioVenta = ROUND(PrecioVenta * @factor, 2) WHERE PrecioVenta IS NOT NULL AND Activo = 1 AND ProductoId IN (SELECT Id {FiltroAumento})", args, tx);
            var n = cn.Execute($"UPDATE dbo.Producto SET Costo = ROUND(Costo * @factor, 4), ModificadoPor = @u {FiltroAumento}", args, tx);
            s.Auditar(cn, tx, "Aumento masivo", $"{porcentaje:0.##}% a {n} productos");
            return n;
        });
    }

    public List<CambioPrecio> HistorialPrecios(int productoId)
    {
        s.Sesion.ExigirAlguno(Permisos.ProductosCostos, Permisos.ProductosEditar);
        return s.Db.Leer(cn => cn.Query<CambioPrecio>("""
            SELECT TOP 200 h.Fecha, h.CostoAnterior, h.CostoNuevo, h.PrecioAnterior, h.PrecioNuevo, u.NombreCompleto AS Usuario
            FROM dbo.PrecioHistorial h LEFT JOIN dbo.Usuario u ON u.Id = h.UsuarioId WHERE h.ProductoId = @productoId ORDER BY h.Id DESC
            """, new { productoId }).AsList());
    }

    // ---- Fotos ----

    public List<ImagenProducto> Imagenes(int productoId)
    {
        s.Sesion.ExigirAlguno(QuienesConsultan);
        return s.Db.Leer(cn => cn.Query<ImagenProducto>("SELECT Id, Miniatura, EsPrincipal FROM dbo.ProductoImagen WHERE ProductoId = @productoId ORDER BY EsPrincipal DESC, Id", new { productoId }).AsList());
    }

    /// <summary>Foto completa: la indicada, o la principal del producto.</summary>
    public byte[]? Foto(int productoId, int? imagenId = null)
    {
        s.Sesion.ExigirAlguno(QuienesConsultan);
        return s.Db.Leer(cn => cn.ExecuteScalar<byte[]>("SELECT TOP 1 Imagen FROM dbo.ProductoImagen WHERE ProductoId = @productoId AND (@imagenId IS NULL OR Id = @imagenId) ORDER BY EsPrincipal DESC, Id", new { productoId, imagenId }));
    }

    public Dictionary<int, byte[]> Miniaturas(IEnumerable<int> productos)
    {
        s.Sesion.ExigirAlguno(QuienesConsultan);
        var r = new Dictionary<int, byte[]>();
        using var cn = s.Db.Abrir();
        foreach (var grupo in productos.Distinct().Chunk(1000))
            foreach (var (id, mini) in cn.Query<(int, byte[])>("SELECT ProductoId, Miniatura FROM dbo.ProductoImagen WHERE EsPrincipal = 1 AND ProductoId IN @grupo", new { grupo }))
                r[id] = mini;
        return r;
    }

    public void AgregarImagen(int productoId, byte[] imagen, byte[] miniatura)
    {
        s.Sesion.Exigir(Permisos.ProductosEditar);
        s.Db.Transaccion((cn, tx) => cn.Execute("""
            INSERT dbo.ProductoImagen (ProductoId, Imagen, Miniatura, EsPrincipal)
            SELECT @productoId, @imagen, @miniatura, CASE WHEN EXISTS (SELECT 1 FROM dbo.ProductoImagen WITH (UPDLOCK, HOLDLOCK) WHERE ProductoId = @productoId) THEN 0 ELSE 1 END
            """, new { productoId, imagen, miniatura }, tx));
    }

    public void MarcarPrincipal(int productoId, int imagenId)
    {
        s.Sesion.Exigir(Permisos.ProductosEditar);
        s.Db.Transaccion((cn, tx) => cn.Execute("""
            UPDATE dbo.ProductoImagen SET EsPrincipal = 0 WHERE ProductoId = @productoId AND EsPrincipal = 1;
            UPDATE dbo.ProductoImagen SET EsPrincipal = 1 WHERE ProductoId = @productoId AND Id = @imagenId;
            """, new { productoId, imagenId }, tx));
    }

    public void EliminarImagen(int productoId, int imagenId)
    {
        s.Sesion.Exigir(Permisos.ProductosEditar);
        s.Db.Transaccion((cn, tx) => cn.Execute("""
            DELETE dbo.ProductoImagen WHERE ProductoId = @productoId AND Id = @imagenId;
            IF NOT EXISTS (SELECT 1 FROM dbo.ProductoImagen WHERE ProductoId = @productoId AND EsPrincipal = 1)
                UPDATE dbo.ProductoImagen SET EsPrincipal = 1 WHERE Id = (SELECT MIN(Id) FROM dbo.ProductoImagen WHERE ProductoId = @productoId);
            """, new { productoId, imagenId }, tx));
    }

    // ---- Categorías ----

    public List<Categoria> Categorias(bool incluirInactivas = false) =>
        s.Db.Leer(cn => cn.Query<Categoria>("SELECT * FROM dbo.Categoria WHERE Activo = 1 OR @incluirInactivas = 1 ORDER BY Nombre", new { incluirInactivas }).AsList());

    public int GuardarCategoria(Categoria c)
    {
        s.Sesion.Exigir(Permisos.ProductosEditar);
        c.Nombre = c.Nombre.Requerido("Nombre");
        return s.Db.Transaccion((cn, tx) => c.Id == 0
            ? cn.ExecuteScalar<int>("INSERT dbo.Categoria (Nombre, Activo) OUTPUT inserted.Id VALUES (@Nombre, @Activo)", c, tx)
            : cn.Execute("UPDATE dbo.Categoria SET Nombre = @Nombre, Activo = @Activo WHERE Id = @Id", c, tx) * 0 + c.Id);
    }
}
