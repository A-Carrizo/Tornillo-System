# Tornillo-System

Sistema de escritorio para ferreterías: stock con fotos, mostrador, caja, compras y usuarios con permisos.

Hecho en **C# · .NET 10 · Windows Forms · SQL Server**.

![Mostrador de venta](docs/capturas/05-vender.png)

## Qué hace

- **Productos** con fotos, código de barras y stock mínimo; venta por unidad, fraccionada (2,5 m de cable) o por caja.
- **Mostrador** con lector de códigos, pagos combinados, vuelto, ticket de 58 u 80 mm y comprobante PDF.
- **Precios en guaraníes**, con su equivalente en dólares y reales según la cotización que cargue el comercio, y un conversor siempre a mano (F8).
- **Caja** por computadora, con control de diferencias al cierre.
- **Compras** con sugerencia de faltantes y actualización de costos y precios.
- **Clientes** con cuenta corriente y límite de crédito.
- **Roles editables** con 22 permisos, y auditoría.
- **Reportes** a Excel y PDF, importación desde Excel y etiquetas con código de barras.

| Productos | Inicio |
|---|---|
| ![Productos](docs/capturas/09-productos.png) | ![Inicio](docs/capturas/04-inicio.png) |

## Manual

[Manual completo](docs/MANUAL.md): uso de cada pantalla, diagramas de relaciones, vistas SQL y permisos. También en [PDF](docs/Manual.pdf).

## Ejecutarlo

Hace falta Windows, SQL Server (alcanza con Express) y el SDK de .NET 10 o posterior.

```powershell
dotnet run --project src/Tornillo.App
```

La base se crea sola en el primer arranque. Ahí se elige la contraseña del administrador y se pueden cargar datos de ejemplo.

## Generar el .exe

```powershell
./publicar.ps1
```

Deja `dist/Tornillo-System.exe`, un único archivo que no necesita .NET instalado.

## Pruebas

```powershell
dotnet test
```

Corren contra un SQL Server local, en bases temporales que se borran al terminar. Cubren permisos, precios, monedas, stock, ventas simultáneas, caja, cuenta corriente, compras e importación.

## Notas de diseño

- Cada venta, compra o anulación es una sola transacción.
- Los permisos se verifican en los servicios, no solo en la pantalla.
- Contraseñas con PBKDF2-SHA256 y bloqueo tras cinco intentos.
- El precio es una columna calculada y el stock cambia en un único punto del código, siempre con su movimiento.

Los datos que se ven en las capturas son ficticios. Los comprobantes no son facturas fiscales.
