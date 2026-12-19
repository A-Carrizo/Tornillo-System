using System.Data;
using System.Drawing.Printing;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using Tornillo.Core;
using Tornillo.Datos;
using ZXing;
using ZXing.Common;
using Color = System.Drawing.Color;
using Font = System.Drawing.Font;

namespace Tornillo.App;

/// <summary>Ticket para impresora térmica de 58 u 80 mm (o cualquier impresora de Windows).</summary>
public static class Ticket
{
    public static PrintDocument Crear(Venta v, DatosComercio c, string impresora)
    {
        var doc = new PrintDocument { DocumentName = $"Venta {v.Id}", PrintController = new StandardPrintController() };
        if (impresora != "") doc.PrinterSettings.PrinterName = impresora;
        var ancho = (int)(c.AnchoTicketMm / 25.4 * 100);
        using var bmp = new Bitmap(1, 1);
        bmp.SetResolution(100, 100); // 1 píxel = 1 centésima de pulgada, la unidad de la impresora
        using (var g = Graphics.FromImage(bmp))
        {
            doc.DefaultPageSettings.PaperSize = new PaperSize("Ticket", ancho, (int)Dibujar(g, v, c, ancho, false) + 40);
        }
        doc.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);
        doc.PrintPage += (_, e) => Dibujar(e.Graphics!, v, c, ancho, true);
        return doc;
    }

    /// <summary>Dibuja (o solo mide) el ticket. Unidades: centésimas de pulgada al imprimir.</summary>
    public static float Dibujar(Graphics g, Venta v, DatosComercio c, float ancho, bool pintar)
    {
        using var normal = new Font("Segoe UI", 8);
        using var negrita = new Font("Segoe UI", 8, FontStyle.Bold);
        using var grande = new Font("Segoe UI", 11, FontStyle.Bold);
        using var centro = new StringFormat { Alignment = StringAlignment.Center };
        using var derecha = new StringFormat { Alignment = StringAlignment.Far };
        float m = 10, util = ancho - 2 * m, y = 8;

        void Linea(string t, Font f, StringFormat? formato = null)
        {
            if (string.IsNullOrWhiteSpace(t)) return;
            var alto = g.MeasureString(t, f, (int)util, formato).Height;
            if (pintar) g.DrawString(t, f, Brushes.Black, new RectangleF(m, y, util, alto + 2), formato);
            y += alto;
        }
        void Par(string izq, string der, Font f)
        {
            var anchoDer = g.MeasureString(der, f).Width + 2;
            var alto = g.MeasureString(izq, f, (int)(util - anchoDer)).Height;
            if (pintar)
            {
                g.DrawString(izq, f, Brushes.Black, new RectangleF(m, y, util - anchoDer, alto + 2));
                g.DrawString(der, f, Brushes.Black, new RectangleF(m, y, util, alto + 2), derecha);
            }
            y += alto;
        }
        void Raya() { y += 4; if (pintar) g.DrawLine(Pens.Black, m, y, ancho - m, y); y += 4; }

        Linea(c.Nombre, grande, centro);
        Linea(c.Direccion, normal, centro);
        Linea(string.Join(" · ", new[] { c.Telefono == "" ? "" : "Tel. " + c.Telefono, c.Cuit == "" ? "" : "CUIT " + c.Cuit }.Where(x => x != "")), normal, centro);
        Raya();
        Par($"Venta N.º {v.Id}", v.Fecha.ToString("dd/MM/yyyy HH:mm"), normal);
        Linea($"Atendió: {v.Usuario}", normal);
        if (v.Cliente is not null) Linea($"Cliente: {v.Cliente}", normal);
        if (v.Anulada) Linea("*** VENTA ANULADA ***", grande, centro);
        Raya();
        foreach (var l in v.Lineas)
        {
            Linea(l.Descripcion, negrita);
            Par($"{Tema.Cant(l.Cantidad, l.Unidad)} x {l.PrecioUnitario:N2}", l.Importe.ToString("N2"), normal);
        }
        Raya();
        if (v.DescuentoPct > 0)
        {
            Par("Subtotal", v.Subtotal.ToString("N2"), normal);
            Par($"Descuento {v.DescuentoPct:0.##} %", (v.Total - v.Subtotal).ToString("N2"), normal);
        }
        Par("TOTAL", Tema.Plata(v.Total), grande);
        foreach (var p in v.Pagos) Par(p.Medio, p.Importe.ToString("N2"), normal);
        Raya();
        Linea(c.PieTicket, normal, centro);
        Linea("Documento no válido como factura", normal, centro);
        return y + 10;
    }
}

/// <summary>Comprobantes, pedidos y reportes en PDF A4.</summary>
public static class Pdf
{
    private static (Document, Section) Nuevo(DatosComercio c, string titulo, string subtitulo, bool apaisado = false)
    {
        var d = new Document { Info = { Title = titulo, Author = c.Nombre } };
        var normal = d.Styles["Normal"]!;
        normal.Font.Name = "Segoe UI";
        normal.Font.Size = 9.5;
        var s = d.AddSection();
        s.PageSetup = d.DefaultPageSetup.Clone();
        s.PageSetup.PageFormat = PageFormat.A4;
        s.PageSetup.Orientation = apaisado ? MigraDoc.DocumentObjectModel.Orientation.Landscape : MigraDoc.DocumentObjectModel.Orientation.Portrait;
        s.PageSetup.LeftMargin = s.PageSetup.RightMargin = s.PageSetup.TopMargin = s.PageSetup.BottomMargin = Unit.FromCentimeter(1.8);

        var p = s.AddParagraph(c.Nombre);
        p.Format.Font.Size = 18;
        p.Format.Font.Bold = true;
        p.Format.Font.Color = Col(Tema.Naranja);
        var datos = string.Join("  ·  ", new[] { c.Direccion, c.Telefono, c.Cuit == "" ? "" : "CUIT " + c.Cuit }.Where(x => x != ""));
        if (datos != "") s.AddParagraph(datos).Format.Font.Color = Col(Tema.TintaSuave);
        p = s.AddParagraph(titulo);
        p.Format.SpaceBefore = 14;
        p.Format.Font.Size = 13;
        p.Format.Font.Bold = true;
        p = s.AddParagraph(subtitulo);
        p.Format.SpaceAfter = 10;

        var pie = s.Footers.Primary.AddParagraph("Documento no válido como factura  ·  Página ");
        pie.AddPageField();
        pie.Format.Font.Size = 8;
        pie.Format.Font.Color = Col(Tema.TintaSuave);
        return (d, s);
    }

    private static MigraDoc.DocumentObjectModel.Color Col(Color c) => new(c.R, c.G, c.B);

    private static Table AgregarTabla(Section s, (string Titulo, double Cm, bool Derecha)[] columnas)
    {
        var t = s.AddTable();
        t.Borders.Bottom.Width = 0.4;
        t.Borders.Bottom.Color = Col(Tema.Borde);
        t.TopPadding = t.BottomPadding = 3;
        foreach (var c in columnas) t.AddColumn(Unit.FromCentimeter(c.Cm)).Format.Alignment = c.Derecha ? ParagraphAlignment.Right : ParagraphAlignment.Left;
        var h = t.AddRow();
        h.HeadingFormat = true;
        h.Format.Font.Bold = true;
        h.Shading.Color = Col(Tema.Fondo);
        for (var i = 0; i < columnas.Length; i++) h.Cells[i].AddParagraph(columnas[i].Titulo);
        return t;
    }

    private static void Fila(Table t, params string[] celdas)
    {
        var f = t.AddRow();
        for (var i = 0; i < celdas.Length; i++) f.Cells[i].AddParagraph(celdas[i]);
    }

    private static void Guardar(Document d, string ruta)
    {
        var r = new PdfDocumentRenderer { Document = d };
        r.RenderDocument();
        r.PdfDocument.Save(ruta);
    }

    private static void Total(Section s, string texto, bool grande = false)
    {
        var p = s.AddParagraph(texto);
        p.Format.Alignment = ParagraphAlignment.Right;
        p.Format.SpaceBefore = 4;
        if (grande) { p.Format.Font.Size = 14; p.Format.Font.Bold = true; }
    }

    public static void Comprobante(Venta v, DatosComercio c, string ruta)
    {
        var (d, s) = Nuevo(c, $"Comprobante de venta N.º {v.Id}{(v.Anulada ? " — ANULADA" : "")}",
            $"Fecha: {v.Fecha:dd/MM/yyyy HH:mm}    Cliente: {v.Cliente ?? "Consumidor final"}    Atendió: {v.Usuario}");
        var t = AgregarTabla(s, [("Producto", 8.4, false), ("Cantidad", 2.8, true), ("Precio", 3, true), ("Importe", 3.2, true)]);
        foreach (var l in v.Lineas) Fila(t, l.Descripcion, Tema.Cant(l.Cantidad, l.Unidad), l.PrecioUnitario.ToString("N2"), l.Importe.ToString("N2"));
        if (v.DescuentoPct > 0) Total(s, $"Subtotal {Tema.Plata(v.Subtotal)}    Descuento {v.DescuentoPct:0.##} %  {Tema.Plata(v.Total - v.Subtotal)}");
        Total(s, "Total " + Tema.Plata(v.Total), true);
        Total(s, string.Join("    ", v.Pagos.Select(p => $"{p.Medio}: {Tema.Plata(p.Importe)}")));
        Guardar(d, ruta);
    }

    public static void Pedido(Compra p, DatosComercio c, string ruta)
    {
        var (d, s) = Nuevo(c, $"Pedido de compra N.º {p.Id}", $"Proveedor: {p.Proveedor}    Fecha: {p.Fecha:dd/MM/yyyy}    Estado: {p.Estado}");
        var t = AgregarTabla(s, [("Producto", 8.4, false), ("Cantidad", 2.8, true), ("Costo", 3, true), ("Importe", 3.2, true)]);
        foreach (var l in p.Lineas) Fila(t, l.Descripcion, l.Cantidad.ToString("#,0.###"), l.CostoUnitario.ToString("N2"), l.Importe.ToString("N2"));
        Total(s, "Total " + Tema.Plata(p.Total), true);
        Guardar(d, ruta);
    }

    public static void Reporte(DataTable datos, DatosComercio c, string subtitulo, string ruta)
    {
        var apaisado = datos.Columns.Count > 5;
        var (d, s) = Nuevo(c, datos.TableName, subtitulo, apaisado);
        var cols = datos.Columns.Cast<DataColumn>().ToList();
        // El texto largo se lleva el doble de ancho que los números
        double Peso(DataColumn x) => x.DataType == typeof(string) && x.ColumnName is not ("Código" or "Unidad") ? 2 : 1;
        var unidad = (apaisado ? 26.1 : 17.4) / cols.Sum(Peso);
        bool EsNumero(DataColumn x) => x.DataType == typeof(decimal) || x.DataType == typeof(int);
        var t = AgregarTabla(s, [.. cols.Select(x => (x.ColumnName, Peso(x) * unidad, EsNumero(x)))]);
        foreach (DataRow r in datos.Rows)
            Fila(t, [.. cols.Select(x => r[x] switch { decimal n => n.ToString(x.ColumnName.Contains('$') ? "N2" : "#,0.###"), DateTime f => f.ToString("dd/MM/yyyy"), DBNull => "", var o => o.ToString()! })]);
        Guardar(d, ruta);
    }
}

/// <summary>Etiquetas de góndola con código de barras, en hoja A4 de 3 x 8.</summary>
public static class Etiquetas
{
    public sealed record Dato(string Nombre, string Detalle, string Codigo, decimal Precio);

    /// <summary>Barras del código (EAN-13 si es válido; si no, Code 128).</summary>
    public static bool[] Barras(string codigo)
    {
        var ean = codigo.Length == 13 && codigo.All(char.IsAsciiDigit) && DatosEjemplo.Ean13(long.Parse(codigo[..12])) == codigo;
        if (codigo.Any(c => c > 126)) throw new ReglaNegocioException($"El código «{codigo}» tiene letras que no se pueden poner en un código de barras.");
        var m = new MultiFormatWriter().encode(codigo, ean ? BarcodeFormat.EAN_13 : BarcodeFormat.CODE_128, 0, 1, new Dictionary<EncodeHintType, object> { [EncodeHintType.MARGIN] = 0 });
        return [.. Enumerable.Range(0, m.Width).Select(x => m[x, 0])];
    }

    public static void Generar(IReadOnlyList<Dato> etiquetas, string ruta)
    {
        const int columnas = 3, filas = 8;
        const double margen = 14; // las impresoras no llegan al borde de la hoja
        using var doc = new PdfDocument();
        doc.Info.Title = "Etiquetas";
        var nombre = new XFont("Segoe UI", 9, XFontStyleEx.Bold);
        var chico = new XFont("Segoe UI", 7);
        var precio = new XFont("Segoe UI", 17, XFontStyleEx.Bold);
        for (var i = 0; i < etiquetas.Count; i += columnas * filas)
        {
            var pag = doc.AddPage();
            pag.Size = PdfSharp.PageSize.A4;
            using var g = XGraphics.FromPdfPage(pag);
            double w = (pag.Width.Point - 2 * margen) / columnas, h = (pag.Height.Point - 2 * margen) / filas;
            for (var j = 0; j < columnas * filas && i + j < etiquetas.Count; j++)
            {
                var e = etiquetas[i + j];
                double x = margen + j % columnas * w + 12, y = margen + j / columnas * h + 10, an = w - 24;
                g.DrawRectangle(new XPen(XColors.LightGray, 0.5), x - 8, y - 6, w - 8, h - 8);
                var n = e.Nombre;
                while (g.MeasureString(n, nombre).Width > an && n.Length > 4) n = n[..^2].TrimEnd('…') + "…";
                g.DrawString(n, nombre, XBrushes.Black, new XRect(x, y, an, 12), XStringFormats.TopLeft);
                g.DrawString(e.Detalle, chico, XBrushes.DimGray, new XRect(x, y + 13, an, 10), XStringFormats.TopLeft);
                g.DrawString(Tema.Plata(e.Precio), precio, XBrushes.Black, new XRect(x, y + 21, an, 24), XStringFormats.TopLeft);
                var barras = Barras(e.Codigo);
                var modulo = Math.Min(an / barras.Length, 1.2);
                for (var b = 0; b < barras.Length; b++) if (barras[b]) g.DrawRectangle(XBrushes.Black, x + b * modulo, y + 49, modulo, 26);
                g.DrawString(e.Codigo, chico, XBrushes.Black, new XRect(x, y + 76, barras.Length * modulo, 9), XStringFormats.TopCenter);
            }
        }
        doc.Save(ruta);
    }
}
