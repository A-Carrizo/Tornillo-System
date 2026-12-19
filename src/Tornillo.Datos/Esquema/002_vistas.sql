-- Tornillo-System · vistas de consulta y disparador del historial de precios
CREATE VIEW dbo.vw_Productos AS
SELECT p.Id, p.Codigo, p.CodigoBarras, p.Nombre, p.Descripcion, p.Marca, p.CategoriaId, c.Nombre AS Categoria,
       p.ProveedorId, pr.Nombre AS Proveedor, p.Unidad, p.AdmiteFraccion, p.Costo, p.MargenPct, p.PrecioVenta,
       p.Stock, p.StockMinimo, p.Ubicacion, p.Activo, p.Version
FROM dbo.Producto p
JOIN dbo.Categoria c ON c.Id = p.CategoriaId
LEFT JOIN dbo.Proveedor pr ON pr.Id = p.ProveedorId;
GO
-- Productos para reponer; sugiere llegar al doble del mínimo
CREATE VIEW dbo.vw_StockBajo AS
SELECT Id, Codigo, Nombre, Categoria, ProveedorId, Proveedor, Unidad, Costo, Stock, StockMinimo,
       StockMinimo * 2 - Stock AS CantidadSugerida
FROM dbo.vw_Productos
WHERE Activo = 1 AND StockMinimo > 0 AND Stock <= StockMinimo;
GO
CREATE VIEW dbo.vw_StockValorizado AS
SELECT Codigo, Nombre, Categoria, Unidad, Stock, Costo, PrecioVenta,
       CAST(Stock * Costo AS DECIMAL(18,2)) AS ValorCosto,
       CAST(Stock * PrecioVenta AS DECIMAL(18,2)) AS ValorVenta
FROM dbo.vw_Productos
WHERE Activo = 1;
GO
-- Cada renglón vendido (sin anuladas), con el descuento de la venta ya aplicado
CREATE VIEW dbo.vw_VentaRenglon AS
SELECT v.Id AS VentaId, v.Fecha, v.UsuarioId, v.ClienteId, d.ProductoId, p.Codigo, p.Nombre, p.CategoriaId, p.Unidad,
       d.Cantidad * d.Factor AS CantidadBase,
       d.Importe * (1 - v.DescuentoPct / 100) AS ImporteNeto,
       d.Cantidad * d.Factor * d.CostoUnitario AS CostoTotal
FROM dbo.Venta v
JOIN dbo.VentaDetalle d ON d.VentaId = v.Id
JOIN dbo.Producto p ON p.Id = d.ProductoId
WHERE v.Anulada = 0;
GO
CREATE VIEW dbo.vw_SaldoCliente AS
SELECT c.Id AS ClienteId, ISNULL(SUM(m.Debe - m.Haber), 0) AS Saldo
FROM dbo.Cliente c
LEFT JOIN dbo.CuentaCorriente m ON m.ClienteId = c.Id
GROUP BY c.Id;
GO
CREATE TRIGGER dbo.tr_Producto_HistorialPrecio ON dbo.Producto AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF NOT (UPDATE(Costo) OR UPDATE(MargenPct)) RETURN;
    INSERT dbo.PrecioHistorial (ProductoId, CostoAnterior, CostoNuevo, PrecioAnterior, PrecioNuevo, UsuarioId)
    SELECT i.Id, d.Costo, i.Costo, d.PrecioVenta, i.PrecioVenta, i.ModificadoPor
    FROM inserted i
    JOIN deleted d ON d.Id = i.Id
    WHERE i.Costo <> d.Costo OR i.PrecioVenta <> d.PrecioVenta;
END;
