# Manual de Tornillo-System

Cómo se instala, cómo se usa cada pantalla y cómo está hecho por dentro: las relaciones de la base de datos, sus vistas y los permisos.

**Contenido**

1. [Instalación y primer arranque](#1-instalación-y-primer-arranque)
2. [Las pantallas](#2-las-pantallas)
3. [Permisos](#3-permisos)
4. [Cómo está organizado el código](#4-cómo-está-organizado-el-código)
5. [Relaciones de la base de datos](#5-relaciones-de-la-base-de-datos)
6. [Vistas y disparador de SQL Server](#6-vistas-y-disparador-de-sql-server)
7. [Qué pasa en cada operación](#7-qué-pasa-en-cada-operación)
8. [Usarlo en varias computadoras](#8-usarlo-en-varias-computadoras)
9. [Mantenimiento y límites](#9-mantenimiento-y-límites)

---

## 1. Instalación y primer arranque

**Hace falta:** Windows 10 u 11 de 64 bits y SQL Server (alcanza con la edición gratuita Express). El `.exe` ya incluye .NET: no hay que instalar nada más.

1. Abrí `Tornillo-System.exe`.
2. Indicá el servidor. Si SQL Server está en la misma computadora, dejá `localhost` (en algunas instalaciones Express es `localhost\SQLEXPRESS`). La base se crea sola.

   ![Conexión](capturas/01-conexion.png)

3. Creá el administrador. No existe una contraseña de fábrica: la elegís vos, de 8 caracteres o más. Para conocer el sistema podés marcar la carga de datos de ejemplo.

   ![Primer inicio](capturas/02-primer-inicio.png)

4. Entrá con ese usuario. Después de 5 contraseñas equivocadas, el usuario se bloquea 10 minutos.

   ![Ingreso](capturas/03-login.png)

**Primeros pasos recomendados:** completar *Configuración*, cargar la cotización del día (F8), crear los usuarios, cargar proveedores y productos (a mano o desde Excel) y abrir la caja.

---

## 2. Las pantallas

El menú muestra solo lo que permite el rol de cada usuario.

### Inicio

Resumen del día y del mes, ventas de los últimos 14 días, lo más vendido y lo que hay que reponer.

![Inicio](capturas/04-inicio.png)

### Vender

1. Escaneá el código de barras, o escribí parte del nombre y presioná Enter.
2. Si el producto se vende fraccionado o por caja, se pregunta la cantidad y la forma.
3. La cantidad se corrige directamente en la lista, en la columna amarilla.
4. **Cobrar**: se puede repartir entre varios medios de pago. Si el efectivo supera el total, calcula el vuelto.
5. Al terminar se puede imprimir el ticket o guardar un PDF.

| Tecla | Acción |
|---|---|
| F1 | Ir a Vender desde cualquier pantalla |
| F2 | Ir al buscador |
| F5 | Cobrar |
| F8 | Abrir el conversor desde cualquier pantalla |
| Supr | Quitar el renglón elegido |

![Vender](capturas/05-vender.png)

| Cantidad o caja | Cobro | Ticket |
|---|---|---|
| ![Cantidad](capturas/06-cantidad.png) | ![Cobrar](capturas/07-cobrar.png) | ![Ticket](capturas/22-ticket.png) |

### Monedas y conversor

Todo se guarda y se cobra en **guaraníes**, sin centavos. Los dólares y los reales son una equivalencia que el sistema calcula con la cotización cargada.

- **Dónde se ve:** en la lista y la ficha de productos, en el producto elegido y el total de *Vender*, y al cobrar. La cotización vigente está siempre arriba a la derecha.
- **Conversor (F8):** escribí en cualquiera de las tres monedas y las otras dos se calculan solas. Se abre con el precio del producto elegido o con el total de la venta.
- **Cambiar la cotización:** desde el conversor, con el permiso correspondiente. Se carga a mano, porque cada comercio usa la suya. Las anteriores quedan guardadas.

Cambiar la cotización no modifica ningún precio en guaraníes ni las ventas ya hechas.

| Conversor | Cotización |
|---|---|
| ![Conversor](capturas/24-conversor.png) | ![Cotización](capturas/25-cotizacion.png) |

En los campos en guaraníes se puede escribir `10000` o `10.000`. En los de dólares y reales, el punto y la coma separan los centavos.

### Caja

Hay que abrirla para poder vender. Cada computadora tiene la suya. Al cerrar se escribe el efectivo contado y recién ahí el sistema informa si sobra o falta.

![Caja](capturas/08-caja.png)

### Productos

Buscador, filtros y foto del producto elegido. En rojo, lo que llegó al stock mínimo. Desde acá también se mueve stock, se aumentan precios, se generan etiquetas con código de barras y se importa o exporta Excel.

![Productos](capturas/09-productos.png)

La ficha tiene cinco solapas:

- **Datos.** El precio de venta se calcula solo con costo y margen.
- **Cajas y packs.** Otras formas de comprar o vender el mismo producto, como «Caja x 100». Pueden tener su propio código de barras y un precio fijo o automático.
- **Fotos.** Se eligen, se pegan o se arrastran. Se achican al guardarse.
- **Historial de precios** y **Movimientos**.

![Datos del producto](capturas/10-producto-datos.png)
![Cajas y packs](capturas/10-producto-cajas.png)
![Fotos](capturas/11-producto-fotos.png)

**Importar desde Excel:** se descarga la plantilla, se completa y se revisa la vista previa antes de confirmar. Si el código ya existe, se actualizan sus datos pero nunca su stock. Los costos van en guaraníes: «9.800» se lee como nueve mil ochocientos.

### Movimientos

Todo lo que entró o salió del stock: cuándo, cuánto, por qué y quién.

![Movimientos](capturas/12-movimientos.png)

### Ventas

Historial con reimpresión y anulación. Una venta anulada no se borra: queda marcada con su motivo, el stock vuelve y el dinero sale de la caja.

![Ventas](capturas/13-ventas.png)

### Clientes

Datos, límite de crédito y cuenta corriente. Con límite 0 no se le puede fiar.

![Clientes](capturas/14-clientes.png)

### Compras y proveedores

1. Se crea el pedido. **Sugerir faltantes** agrega lo que está en el mínimo para ese proveedor.
2. Cuando llega, **Recibir mercadería** suma el stock. Opcionalmente actualiza los costos (y con ellos los precios) y paga desde la caja.

![Compras](capturas/15-compras.png)
![Pedido](capturas/16-pedido.png)
![Proveedores](capturas/17-proveedores.png)

### Reportes

Nueve reportes, exportables a Excel y PDF: ventas por día, por categoría, por vendedor y por medio de pago; más vendidos; productos sin ventas; stock valorizado; para reponer; y deuda de clientes.

![Reportes](capturas/18-reportes.png)

### Usuarios, auditoría y configuración

![Usuarios](capturas/19-usuarios.png)
![Auditoría](capturas/20-auditoria.png)
![Configuración](capturas/21-configuracion.png)

---

## 3. Permisos

Cada usuario tiene un rol y cada rol, una lista de permisos. El **Administrador** siempre tiene todos. Los demás roles se editan con casillas y se pueden crear nuevos. Los cambios valen desde el siguiente ingreso del usuario.

| Permiso | Vendedor | Depósito |
|---|:---:|:---:|
| Ver productos | ✔ | ✔ |
| Crear y editar productos, costos, categorías y fotos | | ✔ |
| Ver costos y márgenes | | ✔ |
| Aumentar precios en forma masiva | | |
| Importar productos desde Excel | | |
| Ver movimientos de stock | | ✔ |
| Registrar entradas, salidas y recuentos | | ✔ |
| Vender en el mostrador | ✔ | |
| Aplicar descuentos | | |
| Ver historial de ventas | ✔ | |
| Anular ventas | | |
| Abrir, cerrar y mover la caja | ✔ | |
| Cambiar la cotización del dólar y el real | | |
| Crear y editar clientes | ✔ | |
| Cobrar cuentas corrientes | ✔ | |
| Crear y editar proveedores | | ✔ |
| Crear y anular pedidos | | ✔ |
| Recibir mercadería | | ✔ |
| Ver y exportar reportes | | |
| Administrar usuarios y roles | | |
| Cambiar la configuración y hacer copias | | |
| Ver la auditoría | | |

Los permisos se controlan dos veces: la pantalla oculta lo que no corresponde y, además, cada servicio vuelve a verificar antes de actuar. Quien administra usuarios sin ser administrador no puede otorgar permisos que no tiene, y siempre debe quedar un administrador activo.

Así ve el menú un vendedor:

![Menú de vendedor](capturas/23-menu-vendedor.png)

---

## 4. Cómo está organizado el código

```mermaid
flowchart TD
    APP["Tornillo.App<br/>Pantallas, tickets, PDF, etiquetas"] --> DATOS["Tornillo.Datos<br/>Servicios, permisos, transacciones, Excel"]
    APP --> CORE["Tornillo.Core<br/>Entidades, cálculos, contraseñas"]
    DATOS --> CORE
    DATOS --> SQL[("SQL Server")]
```

| Carpeta | Contenido |
|---|---|
| `src/Tornillo.Core` | `Entidades.cs` (modelos), `Permisos.cs` (catálogo y sesión), `Reglas.cs` (cálculos y contraseñas) |
| `src/Tornillo.Datos` | Un servicio por tema: `ProductoServicio`, `VentaServicio`, `CompraServicio`, etc. |
| `src/Tornillo.Datos/Esquema` | Scripts SQL numerados que crean la base |
| `src/Tornillo.App/Comun` | Estilo, tablas, diálogos, acceso e impresión |
| `src/Tornillo.App/Vistas` | Una clase por pantalla del menú |
| `tests/Tornillo.Pruebas` | Pruebas contra un SQL Server real, en bases temporales |
| `tools/Tornillo.Capturas` | Recorre la aplicación, la prueba y genera las capturas de este manual |

Las pantallas están escritas en código, sin el diseñador visual de Visual Studio: se editan en los `.cs` de `Vistas`.

**Para agregar…**

- **un permiso:** una línea en `Permisos.Todos`, y `s.Sesion.Exigir(...)` en el servicio. La casilla aparece sola.
- **una pantalla:** una clase que herede de `Vista` y una línea en `PrincipalForm.Opciones`.
- **un reporte:** una entrada en `ReporteServicio.Disponibles` con su consulta.
- **un cambio en la base:** un script nuevo `004_nombre.sql`. No se modifican los ya publicados: cada uno se aplica una sola vez.

---

## 5. Relaciones de la base de datos

Son 22 tablas, más `VersionEsquema`, que recuerda qué scripts ya se aplicaron. Cómo leer los diagramas: `||--o{` significa «uno a muchos». Por ejemplo, una categoría tiene muchos productos y cada producto pertenece a una categoría.

### Usuarios y permisos

```mermaid
erDiagram
    Rol ||--o{ RolPermiso : otorga
    Rol ||--o{ Usuario : "se asigna a"
    Usuario |o--o{ Auditoria : genera
    Rol { int Id PK
        string Nombre UK
        bit EsAdministrador }
    RolPermiso { int RolId PK,FK
        string Permiso PK }
    Usuario { int Id PK
        string NombreUsuario UK
        string ClaveHash
        int RolId FK
        bit Activo
        int IntentosFallidos
        datetime BloqueadoHasta }
    Auditoria { int Id PK
        int UsuarioId FK
        string Equipo
        string Accion
        string Detalle }
```

### Productos y stock

```mermaid
erDiagram
    Categoria ||--o{ Producto : clasifica
    Proveedor |o--o{ Producto : provee
    Producto ||--o{ ProductoPresentacion : "se vende en"
    Producto ||--o{ ProductoImagen : tiene
    Producto ||--o{ MovimientoStock : registra
    Producto ||--o{ PrecioHistorial : "cambia de precio"
    Producto { int Id PK
        string Codigo UK
        string CodigoBarras UK
        int CategoriaId FK
        int ProveedorId FK
        decimal Costo
        decimal MargenPct
        decimal PrecioVenta "calculado"
        decimal Stock
        decimal StockMinimo
        rowversion Version }
    ProductoPresentacion { int Id PK
        int ProductoId FK
        string Nombre
        decimal Factor "cuanto contiene"
        string CodigoBarras UK
        decimal PrecioVenta "vacio = automatico" }
    ProductoImagen { int Id PK
        int ProductoId FK
        binary Imagen
        binary Miniatura
        bit EsPrincipal }
    MovimientoStock { int Id PK
        int ProductoId FK
        string Tipo
        decimal Cantidad "mas entra, menos sale"
        decimal StockResultante
        int VentaId FK
        int CompraId FK }
```

### Ventas, caja y cuenta corriente

```mermaid
erDiagram
    CajaSesion ||--o{ Venta : "se cobra en"
    CajaSesion ||--o{ CajaMovimiento : contiene
    Cliente |o--o{ Venta : compra
    Venta ||--|{ VentaDetalle : incluye
    Venta ||--o{ VentaPago : "se paga con"
    Producto ||--o{ VentaDetalle : "se vende en"
    ProductoPresentacion |o--o{ VentaDetalle : "como"
    Cliente ||--o{ CuentaCorriente : adeuda
    Venta |o--o{ CuentaCorriente : origina
    Venta |o--o{ CajaMovimiento : origina
    CuentaCorriente |o--o| CajaMovimiento : "se cobra en"
    Venta { int Id PK
        int ClienteId FK
        int UsuarioId FK
        int CajaSesionId FK
        decimal Total
        bit Anulada }
    VentaDetalle { int VentaId FK
        int ProductoId FK
        int PresentacionId FK
        decimal Cantidad
        decimal Factor
        decimal PrecioUnitario
        decimal CostoUnitario }
    CajaSesion { int Id PK
        string Equipo
        decimal MontoInicial
        decimal EfectivoEsperado
        decimal EfectivoContado }
    CuentaCorriente { int ClienteId FK
        decimal Debe
        decimal Haber }
```

### Compras

```mermaid
erDiagram
    Proveedor ||--o{ Compra : recibe
    Compra ||--|{ CompraDetalle : incluye
    Producto ||--o{ CompraDetalle : "se compra en"
    ProductoPresentacion |o--o{ CompraDetalle : "como"
    Compra |o--o{ MovimientoStock : "suma stock"
    Compra |o--o{ CajaMovimiento : "se paga desde"
    Compra { int Id PK
        int ProveedorId FK
        string Estado "Pendiente, Recibida o Anulada"
        string Comprobante
        decimal Total }
    CompraDetalle { int CompraId FK
        int ProductoId FK
        int PresentacionId FK
        decimal Cantidad
        decimal Factor
        decimal CostoUnitario }
```

`Usuario` también se relaciona con ventas, compras, caja, cuenta corriente, stock y precios, para saber quién hizo cada cosa. No se dibuja en todos los diagramas para que se puedan leer. `Configuracion` es una tabla suelta de clave y valor. `Cotizacion` guarda cada cotización cargada (dólar, real, fecha y quién la cargó); la última es la vigente y no se relaciona con las ventas.

### Decisiones importantes

- **El stock siempre se guarda en la unidad básica.** Vender una «Caja x 100» descuenta 100 unidades: `Cantidad × Factor`.
- **El precio es una columna calculada** (`Costo × (1 + Margen / 100)`, redondeado a guaraní entero). No puede quedar desactualizado.
- **El detalle de la venta guarda una copia** del nombre, el precio y el costo de ese momento. Si mañana cambia el producto, la venta vieja no se altera.
- **Nada importante se borra.** Los productos, clientes y usuarios se dan de baja; las ventas se anulan.
- **La propia base impide errores graves:** stock negativo, códigos repetidos, dos fotos principales o dos cajas abiertas en la misma computadora.

---

## 6. Vistas y disparador de SQL Server

| Nombre | Qué devuelve | Dónde se usa |
|---|---|---|
| `vw_Productos` | Productos con el nombre de su categoría y proveedor | Búsquedas y fichas |
| `vw_StockBajo` | Productos en el mínimo o por debajo, con cantidad sugerida para llegar al doble del mínimo | Inicio, pedidos y reporte para reponer |
| `vw_StockValorizado` | Cuánto vale el stock a costo y a precio de venta | Reporte |
| `vw_VentaRenglon` | Cada renglón vendido, sin anuladas y con el descuento ya aplicado | Ganancias, más vendidos y ventas por día o categoría |
| `vw_SaldoCliente` | Cuánto debe cada cliente: suma de Debe menos Haber | Clientes, límite de crédito y reporte de deuda |
| `tr_Producto_HistorialPrecio` | Disparador: anota en `PrecioHistorial` cada cambio de costo o precio | Solapa Historial de precios |

Se pueden consultar desde SQL Server Management Studio, por ejemplo:

```sql
SELECT * FROM dbo.vw_StockBajo ORDER BY Proveedor, Nombre;
```

---

## 7. Qué pasa en cada operación

Cada operación es una **transacción**: se guarda completa o no se guarda nada.

```mermaid
sequenceDiagram
    actor V as Vendedor
    participant P as Pantalla Vender
    participant S as VentaServicio
    participant B as SQL Server
    V->>P: Confirmar venta
    P->>S: Registrar
    S->>S: Verifica permisos y pagos
    S->>B: Empieza la transacción
    S->>B: Comprueba que la caja esté abierta
    S->>B: Lee los precios actuales
    S->>B: Comprueba el límite de crédito, si se fía
    S->>B: Guarda venta, detalle y pagos
    S->>B: Descuenta stock y anota movimientos
    S->>B: Anota en caja o cuenta corriente
    S->>B: Confirma todo
    S-->>P: Número de venta
    P-->>V: Vuelto, ticket y PDF
```

| Operación | Stock | Caja | Cuenta corriente |
|---|---|---|---|
| Venta | Baja | Suma lo cobrado | Suma lo fiado |
| Anulación de venta | Vuelve | Resta de la caja abierta actual | Resta lo fiado |
| Recibir compra | Sube | Resta, solo si se paga desde la caja | — |
| Cobrar a un cliente | — | Suma | Resta |
| Entrada, salida o recuento | Cambia | — | — |

**Dos personas a la vez.** Si dos cajas venden la última unidad al mismo tiempo, solo una lo logra y la otra recibe un aviso. Si dos personas editan el mismo producto, la segunda debe volver a abrirlo. Si un precio cambió mientras se armaba una venta, se avisa antes de cobrar.

---

## 8. Usarlo en varias computadoras

En la computadora que tiene SQL Server:

1. En *SQL Server Configuration Manager*, habilitá el protocolo **TCP/IP** y reiniciá el servicio.
2. Permití el puerto 1433 en el firewall, solo para la red privada.
3. Creá un usuario SQL para el sistema, con permiso `db_owner` únicamente sobre la base `TornilloSystem`, y habilitá el ingreso mixto del servidor.

En las demás, copiá el `.exe`, abrilo y escribí el nombre de la computadora servidora con ese usuario. Las fotos están en la base, así que se ven en todas.

La contraseña SQL se guarda cifrada en cada computadora. Los ajustes locales están en `%LOCALAPPDATA%\Tornillo-System\ajustes.json`; si se borra ese archivo, el programa vuelve a pedir la conexión.

> Este modo está preparado en el diseño y probado con ventas simultáneas sobre un mismo servidor, pero no con varias computadoras físicas. Conviene hacer una prueba antes de usarlo en el local.

---

## 9. Mantenimiento y límites

**Copias de seguridad.** En *Configuración → Hacer copia de seguridad*. El archivo `.bak` queda en la computadora del servidor: copialo también a otro lugar. Se restaura desde SQL Server Management Studio.

**Límites que conviene conocer:**

- Los comprobantes **no son facturas fiscales**: no hay conexión con la DNIT (SIFEN).
- El precio de venta es final. No se discrimina IVA.
- Se cobra en guaraníes. Los dólares y reales son informativos: la caja no lleva billetes de otras monedas, y la cotización no se actualiza sola.
- Un pedido se recibe completo. Si llegó otra cantidad, hay que editarlo antes.
- Una venta se anula entera; no hay devoluciones parciales.
- Los permisos protegen el uso del programa. Quien tenga acceso directo a SQL Server puede ver y cambiar los datos por fuera: cuidá ese usuario.
- SQL Server Express limita el tamaño de cada base. Las fotos se achican para ocupar poco.
