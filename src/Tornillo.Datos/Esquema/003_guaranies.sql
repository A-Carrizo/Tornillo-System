-- Tornillo-System · moneda en guaraníes (sin centavos), RUC y cotizaciones
ALTER TABLE dbo.Producto DROP COLUMN PrecioVenta;
GO
ALTER TABLE dbo.Producto ADD PrecioVenta AS CAST(ROUND(Costo * (1 + MargenPct / 100), 0) AS DECIMAL(18,2)) PERSISTED;
GO
UPDATE dbo.ProductoPresentacion SET PrecioVenta = ROUND(PrecioVenta, 0) WHERE PrecioVenta <> ROUND(PrecioVenta, 0);
GO
EXEC sp_rename 'dbo.Proveedor.Cuit', 'Ruc', 'COLUMN';
UPDATE dbo.Configuracion SET Clave = 'comercio.ruc' WHERE Clave = 'comercio.cuit';
GO
-- Cada cambio agrega una fila: la última es la vigente y las demás son el historial
CREATE TABLE dbo.Cotizacion (
    Id INT IDENTITY CONSTRAINT PK_Cotizacion PRIMARY KEY,
    Fecha DATETIME2(0) NOT NULL CONSTRAINT DF_Cotizacion_Fecha DEFAULT SYSDATETIME(),
    Dolar DECIMAL(18,4) NOT NULL CONSTRAINT CK_Cotizacion_Dolar CHECK (Dolar > 0), -- guaraníes por dólar
    Real DECIMAL(18,4) NOT NULL CONSTRAINT CK_Cotizacion_Real CHECK (Real > 0),    -- guaraníes por real
    UsuarioId INT NOT NULL CONSTRAINT FK_Cotizacion_Usuario REFERENCES dbo.Usuario(Id)
);
