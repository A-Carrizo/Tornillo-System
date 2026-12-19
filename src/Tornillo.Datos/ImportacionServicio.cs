using System.Data;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Dapper;
using Tornillo.Core;

namespace Tornillo.Datos;

public sealed class FilaImportada
{
    public int Fila { get; init; }
    public string Codigo { get; init; } = "";
    public string Nombre { get; init; } = "";
    public string Resultado { get; set; } = "";
    public bool Valida { get; set; }
    internal Dictionary<string, string> Valores { get; init; } = [];
}

/// <summary>Alta y actualización de productos desde una planilla .xlsx.</summary>
public sealed class ImportacionServicio(Servicios s)
{
    public static readonly string[] Columnas =
        ["Codigo", "Nombre", "Categoria", "Marca", "Proveedor", "Unidad", "Costo", "Margen", "Stock", "StockMinimo", "CodigoBarras", "Ubicacion"];

    public static void GuardarPlantilla(string ruta)
    {
        using var libro = new XLWorkbook();
        var h = libro.AddWorksheet("Productos");
        for (var i = 0; i < Columnas.Length; i++) h.Cell(1, i + 1).Value = Columnas[i];
        object[] ejemplo = ["TOR-001", "Tornillo autoperforante 8 x 1", "Tornillería", "Marca", "Proveedor", "Unidad", 110, 60, 500, 100, "", "A-01"];
        for (var i = 0; i < ejemplo.Length; i++) h.Cell(2, i + 1).Value = XLCellValue.FromObject(ejemplo[i]);
        h.Row(1).Style.Font.Bold = true;
        h.Columns().AdjustToContents();
        libro.SaveAs(ruta);
    }

    /// <summary>Lee y valida sin guardar nada, para mostrar una vista previa.</summary>
    public List<FilaImportada> Analizar(string ruta)
    {
        s.Sesion.Exigir(Permisos.ProductosImportar);
        using var archivo = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var libro = new XLWorkbook(archivo);
        var hoja = libro.Worksheets.First();
        var ultima = hoja.LastRowUsed()?.RowNumber() ?? 0;
        var mapa = new Dictionary<string, int>();
        foreach (var celda in hoja.Row(1).CellsUsed())
            if (Columnas.FirstOrDefault(c => Normalizar(c) == Normalizar(celda.GetString())) is string col) mapa.TryAdd(col, celda.Address.ColumnNumber);
        if (!mapa.ContainsKey("Codigo")) throw new ReglaNegocioException("La primera fila debe tener los títulos de columna, y «Codigo» es obligatoria. Descargá la plantilla para ver el formato.");

        var existentes = s.Db.Leer(cn => cn.Query<string>("SELECT Codigo FROM dbo.Producto")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var filas = new List<FilaImportada>();
        for (var n = 2; n <= ultima; n++)
        {
            var v = new Dictionary<string, string>();
            foreach (var (col, num) in mapa)
            {
                var celda = hoja.Cell(n, num);
                // Un costo se guarda con dos decimales como mucho, para no confundirlo con «1.500» escrito como texto
                var texto = celda.Value.IsNumber ? (col == "Costo" ? Math.Round((decimal)celda.Value.GetNumber(), 2) : (decimal)celda.Value.GetNumber()).ToString("0.######", CultureInfo.InvariantCulture) : celda.GetFormattedString().Trim();
                if (texto != "") v[col] = texto;
            }
            if (v.Count == 0) continue;
            var f = new FilaImportada { Fila = n, Codigo = v.GetValueOrDefault("Codigo", ""), Nombre = v.GetValueOrDefault("Nombre", ""), Valores = v };
            var existe = existentes.Contains(f.Codigo);
            var error =
                f.Codigo == "" ? "Falta el código" :
                f.Codigo.Length > 30 ? "El código supera los 30 caracteres" :
                !vistos.Add(f.Codigo) ? "Código repetido en la planilla" :
                !existe && f.Nombre == "" ? "Falta el nombre" :
                f.Nombre.Length > 150 ? "El nombre supera los 150 caracteres" :
                v.TryGetValue("Unidad", out var u) && Unidad(u) is null ? $"Unidad desconocida: {u}" :
                new[] { "Costo", "Margen", "Stock", "StockMinimo" }.FirstOrDefault(c => v.ContainsKey(c) && (c == "Costo" ? Dinero(v[c]) : Numero(v[c])) is null or < 0) is string mal ? $"{mal} no es un número válido" : null;
            f.Valida = error is null;
            f.Resultado = error ?? (existe ? "Se actualiza (el stock no cambia)" : "Producto nuevo");
            filas.Add(f);
        }
        return filas;
    }

    /// <summary>Guarda las filas válidas. Si una falla, no se guarda ninguna.</summary>
    public (int Nuevos, int Actualizados) Aplicar(IEnumerable<FilaImportada> filas)
    {
        s.Sesion.Exigir(Permisos.ProductosImportar);
        return s.Db.Transaccion((cn, tx) =>
        {
            int nuevos = 0, actualizados = 0;
            int BuscarOCrear(string tabla, string nombre) =>
                cn.ExecuteScalar<int?>($"SELECT Id FROM dbo.{tabla} WHERE Nombre = @nombre", new { nombre }, tx)
                ?? cn.ExecuteScalar<int>($"INSERT dbo.{tabla} (Nombre) OUTPUT inserted.Id VALUES (@nombre)", new { nombre }, tx);

            foreach (var f in filas.Where(f => f.Valida))
            {
                var v = f.Valores;
                var id = cn.ExecuteScalar<int?>("SELECT Id FROM dbo.Producto WHERE Codigo = @Codigo", new { f.Codigo }, tx);
                var p = id is int existente ? ProductoServicio.Cargar(cn, tx, existente) : new Producto { Codigo = f.Codigo };
                if (v.TryGetValue("Nombre", out var nombre)) p.Nombre = nombre;
                if (v.TryGetValue("Categoria", out var cat)) p.CategoriaId = BuscarOCrear("Categoria", cat);
                else if (id is null) p.CategoriaId = BuscarOCrear("Categoria", "Sin categoría");
                if (v.TryGetValue("Proveedor", out var prov)) p.ProveedorId = BuscarOCrear("Proveedor", prov);
                if (v.TryGetValue("Marca", out var marca)) p.Marca = marca;
                if (v.TryGetValue("Unidad", out var uni)) { p.Unidad = Unidad(uni)!; p.AdmiteFraccion = p.Unidad != "Unidad"; }
                if (v.TryGetValue("Costo", out var costo)) p.Costo = Dinero(costo)!.Value;
                if (v.TryGetValue("Margen", out var margen)) p.MargenPct = Numero(margen)!.Value;
                if (v.TryGetValue("StockMinimo", out var min)) p.StockMinimo = Numero(min)!.Value;
                if (v.TryGetValue("CodigoBarras", out var barras)) p.CodigoBarras = barras;
                if (v.TryGetValue("Ubicacion", out var ubi)) p.Ubicacion = ubi;
                if (id is null && v.TryGetValue("Stock", out var stock)) p.Stock = Numero(stock)!.Value;
                try { s.Productos.GuardarEn(cn, tx, p); }
                catch (ReglaNegocioException e) { throw new ReglaNegocioException($"Fila {f.Fila} ({f.Codigo}): {e.Message}\nNo se guardó ningún cambio."); }
                if (id is null) nuevos++; else actualizados++;
            }
            s.Auditar(cn, tx, "Importación de Excel", $"{nuevos} nuevos, {actualizados} actualizados");
            return (nuevos, actualizados);
        });
    }

    internal static string? Unidad(string texto) => Normalizar(texto) switch
    {
        "unidad" or "u" or "un" or "unidades" => "Unidad",
        "metro" or "m" or "mt" or "metros" => "Metro",
        "kilo" or "kg" or "kilos" or "kilogramo" => "Kilo",
        "litro" or "l" or "lt" or "litros" => "Litro",
        "metro2" or "m2" or "metro²" or "m²" => "Metro²",
        _ => null
    };

    /// <summary>Importe en guaraníes: un solo separador seguido de tres cifras es de miles («9.800» son nueve mil ochocientos).</summary>
    public static decimal? Dinero(string texto)
    {
        var t = Limpiar(texto);
        return Numero(Regex.IsMatch(t, @"^-?\d{1,3}[.,]\d{3}$") ? t.Replace(".", "").Replace(",", "") : t);
    }

    private static string Limpiar(string texto) => Regex.Replace(texto, @"Gs\.?|[₲$%\s\u00a0]", "", RegexOptions.IgnoreCase);

    /// <summary>Cantidades y porcentajes. Entiende «1.234,50», «1234.50» y «12,5 %». El último separador es el decimal.</summary>
    public static decimal? Numero(string texto)
    {
        var t = Limpiar(texto);
        if (t.Contains(',')) t = t.LastIndexOf(',') > t.LastIndexOf('.') ? t.Replace(".", "").Replace(',', '.') : t.Replace(",", "");
        else if (t.Count(c => c == '.') > 1) t = t.Replace(".", "");
        return decimal.TryParse(t, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : null;
    }

    private static string Normalizar(string t)
    {
        var sinTildes = t.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark);
        return string.Concat(sinTildes).Replace(" ", "").Replace("_", "");
    }
}

public static class ExportadorExcel
{
    public static void Guardar(DataTable datos, string titulo, string ruta)
    {
        using var libro = new XLWorkbook();
        var h = libro.AddWorksheet(titulo.Length > 31 ? titulo[..31] : titulo);
        h.Cell(1, 1).Value = titulo;
        h.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(14);
        h.Cell(2, 1).Value = $"Generado el {DateTime.Now:dd/MM/yyyy HH:mm}";
        var tabla = h.Cell(4, 1).InsertTable(datos, "Datos", true);
        tabla.Theme = XLTableTheme.TableStyleMedium2;
        for (var i = 0; i < datos.Columns.Count; i++)
        {
            var col = h.Range(5, i + 1, 5 + Math.Max(datos.Rows.Count - 1, 0), i + 1).Style;
            if (datos.Columns[i].DataType == typeof(decimal)) col.NumberFormat.Format = datos.Columns[i].ColumnName.Contains("Gs.") ? "#,##0" : "#,##0.###";
            if (datos.Columns[i].DataType == typeof(DateTime)) col.DateFormat.Format = "dd/mm/yyyy";
        }
        h.Columns().AdjustToContents(4, 200);
        libro.SaveAs(ruta);
    }
}
