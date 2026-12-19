-- Tornillo-System · estructura principal
CREATE TABLE dbo.Rol (
    Id INT IDENTITY CONSTRAINT PK_Rol PRIMARY KEY,
    Nombre NVARCHAR(50) NOT NULL CONSTRAINT UQ_Rol_Nombre UNIQUE,
    EsAdministrador BIT NOT NULL CONSTRAINT DF_Rol_EsAdm DEFAULT 0
);
CREATE TABLE dbo.RolPermiso (
    RolId INT NOT NULL CONSTRAINT FK_RolPermiso_Rol REFERENCES dbo.Rol(Id) ON DELETE CASCADE,
    Permiso VARCHAR(50) NOT NULL,
    CONSTRAINT PK_RolPermiso PRIMARY KEY (RolId, Permiso)
);
CREATE TABLE dbo.Usuario (
    Id INT IDENTITY CONSTRAINT PK_Usuario PRIMARY KEY,
    NombreUsuario NVARCHAR(50) NOT NULL CONSTRAINT UQ_Usuario_Nombre UNIQUE,
    NombreCompleto NVARCHAR(100) NOT NULL,
    ClaveHash VARCHAR(200) NOT NULL,
    RolId INT NOT NULL CONSTRAINT FK_Usuario_Rol REFERENCES dbo.Rol(Id),
    Activo BIT NOT NULL CONSTRAINT DF_Usuario_Activo DEFAULT 1,
    IntentosFallidos INT NOT NULL CONSTRAINT DF_Usuario_Intentos DEFAULT 0,
    BloqueadoHasta DATETIME2(0) NULL,
    UltimoAcceso DATETIME2(0) NULL,
    Creado DATETIME2(0) NOT NULL CONSTRAINT DF_Usuario_Creado DEFAULT SYSDATETIME()
);
CREATE TABLE dbo.Categoria (
    Id INT IDENTITY CONSTRAINT PK_Categoria PRIMARY KEY,
    Nombre NVARCHAR(80) NOT NULL CONSTRAINT UQ_Categoria_Nombre UNIQUE,
    Activo BIT NOT NULL CONSTRAINT DF_Categoria_Activo DEFAULT 1
);
CREATE TABLE dbo.Proveedor (
    Id INT IDENTITY CONSTRAINT PK_Proveedor PRIMARY KEY,
    Nombre NVARCHAR(120) NOT NULL CONSTRAINT UQ_Proveedor_Nombre UNIQUE,
    Cuit NVARCHAR(20) NULL,
    Contacto NVARCHAR(100) NULL,
    Telefono NVARCHAR(40) NULL,
    Email NVARCHAR(120) NULL,
    Direccion NVARCHAR(200) NULL,
    Activo BIT NOT NULL CONSTRAINT DF_Proveedor_Activo DEFAULT 1
);
CREATE TABLE dbo.Cliente (
    Id INT IDENTITY CONSTRAINT PK_Cliente PRIMARY KEY,
    Nombre NVARCHAR(120) NOT NULL,
    Documento NVARCHAR(20) NULL,
    Telefono NVARCHAR(40) NULL,
    Email NVARCHAR(120) NULL,
    Direccion NVARCHAR(200) NULL,
    LimiteCredito DECIMAL(18,2) NOT NULL CONSTRAINT DF_Cliente_Limite DEFAULT 0
        CONSTRAINT CK_Cliente_Limite CHECK (LimiteCredito >= 0),
    Activo BIT NOT NULL CONSTRAINT DF_Cliente_Activo DEFAULT 1
);

CREATE TABLE dbo.Producto (
    Id INT IDENTITY CONSTRAINT PK_Producto PRIMARY KEY,
    Codigo NVARCHAR(30) NOT NULL CONSTRAINT UQ_Producto_Codigo UNIQUE,
    CodigoBarras NVARCHAR(50) NULL,
    Nombre NVARCHAR(150) NOT NULL,
    Descripcion NVARCHAR(1000) NULL,
    Marca NVARCHAR(80) NULL,
    CategoriaId INT NOT NULL CONSTRAINT FK_Producto_Categoria REFERENCES dbo.Categoria(Id),
    ProveedorId INT NULL CONSTRAINT FK_Producto_Proveedor REFERENCES dbo.Proveedor(Id),
    Unidad NVARCHAR(20) NOT NULL CONSTRAINT DF_Producto_Unidad DEFAULT N'Unidad',
    AdmiteFraccion BIT NOT NULL CONSTRAINT DF_Producto_Fraccion DEFAULT 0,
    Costo DECIMAL(18,4) NOT NULL CONSTRAINT CK_Producto_Costo CHECK (Costo >= 0),
    MargenPct DECIMAL(9,2) NOT NULL CONSTRAINT CK_Producto_Margen CHECK (MargenPct >= 0),
    -- El precio siempre sale de costo + margen: no se puede desincronizar
    PrecioVenta AS CAST(ROUND(Costo * (1 + MargenPct / 100), 2) AS DECIMAL(18,2)) PERSISTED,
    Stock DECIMAL(18,3) NOT NULL CONSTRAINT DF_Producto_Stock DEFAULT 0
        CONSTRAINT CK_Producto_Stock CHECK (Stock >= 0),
    StockMinimo DECIMAL(18,3) NOT NULL CONSTRAINT DF_Producto_Minimo DEFAULT 0
        CONSTRAINT CK_Producto_Minimo CHECK (StockMinimo >= 0),
    Ubicacion NVARCHAR(50) NULL,
    Activo BIT NOT NULL CONSTRAINT DF_Producto_Activo DEFAULT 1,
    ModificadoPor INT NULL CONSTRAINT FK_Producto_Usuario REFERENCES dbo.Usuario(Id),
    Version ROWVERSION
);
CREATE UNIQUE INDEX UX_Producto_Barras ON dbo.Producto(CodigoBarras) WHERE CodigoBarras IS NOT NULL;
CREATE INDEX IX_Producto_Nombre ON dbo.Producto(Nombre);
CREATE INDEX IX_Producto_Categoria ON dbo.Producto(CategoriaId);
CREATE INDEX IX_Producto_Proveedor ON dbo.Producto(ProveedorId);

CREATE TABLE dbo.ProductoPresentacion (
    Id INT IDENTITY CONSTRAINT PK_Presentacion PRIMARY KEY,
    ProductoId INT NOT NULL CONSTRAINT FK_Presentacion_Producto REFERENCES dbo.Producto(Id),
    Nombre NVARCHAR(60) NOT NULL,
    Factor DECIMAL(18,3) NOT NULL CONSTRAINT CK_Presentacion_Factor CHECK (Factor > 0),
    CodigoBarras NVARCHAR(50) NULL,
    PrecioVenta DECIMAL(18,2) NULL CONSTRAINT CK_Presentacion_Precio CHECK (PrecioVenta >= 0),
    Activo BIT NOT NULL CONSTRAINT DF_Presentacion_Activo DEFAULT 1
);
CREATE INDEX IX_Presentacion_Producto ON dbo.ProductoPresentacion(ProductoId);
CREATE UNIQUE INDEX UX_Presentacion_Barras ON dbo.ProductoPresentacion(CodigoBarras)
    WHERE CodigoBarras IS NOT NULL AND Activo = 1;

CREATE TABLE dbo.ProductoImagen (
    Id INT IDENTITY CONSTRAINT PK_ProductoImagen PRIMARY KEY,
    ProductoId INT NOT NULL CONSTRAINT FK_Imagen_Producto REFERENCES dbo.Producto(Id),
    Imagen VARBINARY(MAX) NOT NULL,
    Miniatura VARBINARY(MAX) NOT NULL,
    EsPrincipal BIT NOT NULL CONSTRAINT DF_Imagen_Principal DEFAULT 0
);
CREATE INDEX IX_Imagen_Producto ON dbo.ProductoImagen(ProductoId);
CREATE UNIQUE INDEX UX_Imagen_Principal ON dbo.ProductoImagen(ProductoId) WHERE EsPrincipal = 1;

CREATE TABLE dbo.PrecioHistorial (
    Id INT IDENTITY CONSTRAINT PK_PrecioHistorial PRIMARY KEY,
    ProductoId INT NOT NULL CONSTRAINT FK_PrecioHist_Producto REFERENCES dbo.Producto(Id),
    Fecha DATETIME2(0) NOT NULL CONSTRAINT DF_PrecioHist_Fecha DEFAULT SYSDATETIME(),
    CostoAnterior DECIMAL(18,4) NOT NULL,
    CostoNuevo DECIMAL(18,4) NOT NULL,
    PrecioAnterior DECIMAL(18,2) NOT NULL,
    PrecioNuevo DECIMAL(18,2) NOT NULL,
    UsuarioId INT NULL CONSTRAINT FK_PrecioHist_Usuario REFERENCES dbo.Usuario(Id)
);
CREATE INDEX IX_PrecioHist_Producto ON dbo.PrecioHistorial(ProductoId, Fecha);

CREATE TABLE dbo.CajaSesion (
    Id INT IDENTITY CONSTRAINT PK_CajaSesion PRIMARY KEY,
    Equipo NVARCHAR(64) NOT NULL,
    UsuarioId INT NOT NULL CONSTRAINT FK_Caja_Usuario REFERENCES dbo.Usuario(Id),
    Apertura DATETIME2(0) NOT NULL CONSTRAINT DF_Caja_Apertura DEFAULT SYSDATETIME(),
    MontoInicial DECIMAL(18,2) NOT NULL CONSTRAINT CK_Caja_Inicial CHECK (MontoInicial >= 0),
    Cierre DATETIME2(0) NULL,
    UsuarioCierreId INT NULL CONSTRAINT FK_Caja_UsuarioCierre REFERENCES dbo.Usuario(Id),
    EfectivoEsperado DECIMAL(18,2) NULL,
    EfectivoContado DECIMAL(18,2) NULL
);
-- Una sola caja abierta por computadora
CREATE UNIQUE INDEX UX_Caja_Abierta ON dbo.CajaSesion(Equipo) WHERE Cierre IS NULL;

CREATE TABLE dbo.Venta (
    Id INT IDENTITY CONSTRAINT PK_Venta PRIMARY KEY,
    Fecha DATETIME2(0) NOT NULL CONSTRAINT DF_Venta_Fecha DEFAULT SYSDATETIME(),
    ClienteId INT NULL CONSTRAINT FK_Venta_Cliente REFERENCES dbo.Cliente(Id),
    UsuarioId INT NOT NULL CONSTRAINT FK_Venta_Usuario REFERENCES dbo.Usuario(Id),
    CajaSesionId INT NOT NULL CONSTRAINT FK_Venta_Caja REFERENCES dbo.CajaSesion(Id),
    Subtotal DECIMAL(18,2) NOT NULL,
    DescuentoPct DECIMAL(5,2) NOT NULL CONSTRAINT CK_Venta_Descuento CHECK (DescuentoPct BETWEEN 0 AND 100),
    Total DECIMAL(18,2) NOT NULL,
    Anulada BIT NOT NULL CONSTRAINT DF_Venta_Anulada DEFAULT 0,
    MotivoAnulacion NVARCHAR(200) NULL,
    UsuarioAnulaId INT NULL CONSTRAINT FK_Venta_UsuarioAnula REFERENCES dbo.Usuario(Id),
    FechaAnulacion DATETIME2(0) NULL
);
CREATE INDEX IX_Venta_Fecha ON dbo.Venta(Fecha);
CREATE INDEX IX_Venta_Cliente ON dbo.Venta(ClienteId);

CREATE TABLE dbo.VentaDetalle (
    Id INT IDENTITY CONSTRAINT PK_VentaDetalle PRIMARY KEY,
    VentaId INT NOT NULL CONSTRAINT FK_VentaDet_Venta REFERENCES dbo.Venta(Id),
    ProductoId INT NOT NULL CONSTRAINT FK_VentaDet_Producto REFERENCES dbo.Producto(Id),
    PresentacionId INT NULL CONSTRAINT FK_VentaDet_Presentacion REFERENCES dbo.ProductoPresentacion(Id),
    Descripcion NVARCHAR(220) NOT NULL,
    Cantidad DECIMAL(18,3) NOT NULL CONSTRAINT CK_VentaDet_Cantidad CHECK (Cantidad > 0),
    Factor DECIMAL(18,3) NOT NULL,
    PrecioUnitario DECIMAL(18,2) NOT NULL,
    CostoUnitario DECIMAL(18,4) NOT NULL, -- costo por unidad base al momento de vender
    Importe DECIMAL(18,2) NOT NULL
);
CREATE INDEX IX_VentaDet_Venta ON dbo.VentaDetalle(VentaId);
CREATE INDEX IX_VentaDet_Producto ON dbo.VentaDetalle(ProductoId);

CREATE TABLE dbo.VentaPago (
    Id INT IDENTITY CONSTRAINT PK_VentaPago PRIMARY KEY,
    VentaId INT NOT NULL CONSTRAINT FK_VentaPago_Venta REFERENCES dbo.Venta(Id),
    Medio NVARCHAR(30) NOT NULL,
    Importe DECIMAL(18,2) NOT NULL CONSTRAINT CK_VentaPago_Importe CHECK (Importe > 0)
);
CREATE INDEX IX_VentaPago_Venta ON dbo.VentaPago(VentaId);

CREATE TABLE dbo.Compra (
    Id INT IDENTITY CONSTRAINT PK_Compra PRIMARY KEY,
    ProveedorId INT NOT NULL CONSTRAINT FK_Compra_Proveedor REFERENCES dbo.Proveedor(Id),
    UsuarioId INT NOT NULL CONSTRAINT FK_Compra_Usuario REFERENCES dbo.Usuario(Id),
    Fecha DATETIME2(0) NOT NULL CONSTRAINT DF_Compra_Fecha DEFAULT SYSDATETIME(),
    Comprobante NVARCHAR(50) NULL,
    Estado NVARCHAR(20) NOT NULL CONSTRAINT CK_Compra_Estado CHECK (Estado IN (N'Pendiente', N'Recibida', N'Anulada')),
    Total DECIMAL(18,2) NOT NULL,
    FechaRecepcion DATETIME2(0) NULL,
    UsuarioRecibeId INT NULL CONSTRAINT FK_Compra_UsuarioRecibe REFERENCES dbo.Usuario(Id)
);
CREATE INDEX IX_Compra_Proveedor ON dbo.Compra(ProveedorId);

CREATE TABLE dbo.CompraDetalle (
    Id INT IDENTITY CONSTRAINT PK_CompraDetalle PRIMARY KEY,
    CompraId INT NOT NULL CONSTRAINT FK_CompraDet_Compra REFERENCES dbo.Compra(Id),
    ProductoId INT NOT NULL CONSTRAINT FK_CompraDet_Producto REFERENCES dbo.Producto(Id),
    PresentacionId INT NULL CONSTRAINT FK_CompraDet_Presentacion REFERENCES dbo.ProductoPresentacion(Id),
    Descripcion NVARCHAR(220) NOT NULL,
    Cantidad DECIMAL(18,3) NOT NULL CONSTRAINT CK_CompraDet_Cantidad CHECK (Cantidad > 0),
    Factor DECIMAL(18,3) NOT NULL,
    CostoUnitario DECIMAL(18,4) NOT NULL CONSTRAINT CK_CompraDet_Costo CHECK (CostoUnitario >= 0),
    Importe DECIMAL(18,2) NOT NULL
);
CREATE INDEX IX_CompraDet_Compra ON dbo.CompraDetalle(CompraId);

CREATE TABLE dbo.CuentaCorriente (
    Id INT IDENTITY CONSTRAINT PK_CuentaCorriente PRIMARY KEY,
    ClienteId INT NOT NULL CONSTRAINT FK_CtaCte_Cliente REFERENCES dbo.Cliente(Id),
    Fecha DATETIME2(0) NOT NULL CONSTRAINT DF_CtaCte_Fecha DEFAULT SYSDATETIME(),
    Concepto NVARCHAR(200) NOT NULL,
    Debe DECIMAL(18,2) NOT NULL CONSTRAINT DF_CtaCte_Debe DEFAULT 0,
    Haber DECIMAL(18,2) NOT NULL CONSTRAINT DF_CtaCte_Haber DEFAULT 0,
    VentaId INT NULL CONSTRAINT FK_CtaCte_Venta REFERENCES dbo.Venta(Id),
    UsuarioId INT NOT NULL CONSTRAINT FK_CtaCte_Usuario REFERENCES dbo.Usuario(Id),
    CONSTRAINT CK_CtaCte_Importes CHECK (Debe >= 0 AND Haber >= 0)
);
CREATE INDEX IX_CtaCte_Cliente ON dbo.CuentaCorriente(ClienteId, Id);

CREATE TABLE dbo.CajaMovimiento (
    Id INT IDENTITY CONSTRAINT PK_CajaMovimiento PRIMARY KEY,
    CajaSesionId INT NOT NULL CONSTRAINT FK_CajaMov_Sesion REFERENCES dbo.CajaSesion(Id),
    Fecha DATETIME2(0) NOT NULL CONSTRAINT DF_CajaMov_Fecha DEFAULT SYSDATETIME(),
    Concepto NVARCHAR(200) NOT NULL,
    Medio NVARCHAR(30) NOT NULL,
    Importe DECIMAL(18,2) NOT NULL, -- positivo entra, negativo sale
    VentaId INT NULL CONSTRAINT FK_CajaMov_Venta REFERENCES dbo.Venta(Id),
    CompraId INT NULL CONSTRAINT FK_CajaMov_Compra REFERENCES dbo.Compra(Id),
    CuentaCorrienteId INT NULL CONSTRAINT FK_CajaMov_CtaCte REFERENCES dbo.CuentaCorriente(Id),
    UsuarioId INT NOT NULL CONSTRAINT FK_CajaMov_Usuario REFERENCES dbo.Usuario(Id)
);
CREATE INDEX IX_CajaMov_Sesion ON dbo.CajaMovimiento(CajaSesionId);

CREATE TABLE dbo.MovimientoStock (
    Id INT IDENTITY CONSTRAINT PK_MovimientoStock PRIMARY KEY,
    Fecha DATETIME2(0) NOT NULL CONSTRAINT DF_MovStock_Fecha DEFAULT SYSDATETIME(),
    ProductoId INT NOT NULL CONSTRAINT FK_MovStock_Producto REFERENCES dbo.Producto(Id),
    Tipo NVARCHAR(30) NOT NULL,
    Cantidad DECIMAL(18,3) NOT NULL, -- positivo entra, negativo sale
    StockResultante DECIMAL(18,3) NOT NULL,
    Motivo NVARCHAR(200) NULL,
    VentaId INT NULL CONSTRAINT FK_MovStock_Venta REFERENCES dbo.Venta(Id),
    CompraId INT NULL CONSTRAINT FK_MovStock_Compra REFERENCES dbo.Compra(Id),
    UsuarioId INT NOT NULL CONSTRAINT FK_MovStock_Usuario REFERENCES dbo.Usuario(Id)
);
CREATE INDEX IX_MovStock_Producto ON dbo.MovimientoStock(ProductoId, Id);
CREATE INDEX IX_MovStock_Fecha ON dbo.MovimientoStock(Fecha);

CREATE TABLE dbo.Configuracion (
    Clave VARCHAR(50) CONSTRAINT PK_Configuracion PRIMARY KEY,
    Valor NVARCHAR(500) NOT NULL
);
CREATE TABLE dbo.Auditoria (
    Id INT IDENTITY CONSTRAINT PK_Auditoria PRIMARY KEY,
    Fecha DATETIME2(0) NOT NULL CONSTRAINT DF_Auditoria_Fecha DEFAULT SYSDATETIME(),
    UsuarioId INT NULL CONSTRAINT FK_Auditoria_Usuario REFERENCES dbo.Usuario(Id),
    Equipo NVARCHAR(64) NOT NULL,
    Accion NVARCHAR(60) NOT NULL,
    Detalle NVARCHAR(500) NULL
);
CREATE INDEX IX_Auditoria_Fecha ON dbo.Auditoria(Fecha);
