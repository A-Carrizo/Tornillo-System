using System.Drawing.Drawing2D;
using Microsoft.Data.SqlClient;
using Tornillo.Core;

namespace Tornillo.App;

public enum Estilo { Primario, Normal, Peligro }

/// <summary>Colores, medidas y fábricas de controles para que todas las pantallas se vean igual.</summary>
public static class Tema
{
    public static readonly Color Acero = Color.FromArgb(31, 41, 55);
    public static readonly Color AceroClaro = Color.FromArgb(55, 65, 81);
    public static readonly Color Naranja = Color.FromArgb(194, 85, 10);
    public static readonly Color Fondo = Color.FromArgb(243, 244, 246);
    public static readonly Color Superficie = Color.White;
    public static readonly Color Borde = Color.FromArgb(214, 218, 224);
    public static readonly Color Tinta = Color.FromArgb(17, 24, 39);
    public static readonly Color TintaSuave = Color.FromArgb(87, 96, 111);
    public static readonly Color Rojo = Color.FromArgb(185, 28, 28);
    public static readonly Color Verde = Color.FromArgb(21, 115, 71);
    public static readonly Color FondoAlerta = Color.FromArgb(254, 242, 232);

    private static readonly float Escala = ObtenerEscala();
    private static float ObtenerEscala() { using var g = Graphics.FromHwnd(IntPtr.Zero); return g.DpiX / 96f; }

    /// <summary>Convierte píxeles de diseño (96 ppp) a los de la pantalla actual.</summary>
    public static int P(int px) => (int)Math.Round(px * Escala);

    public static Font Fuente(float puntos = 10, bool negrita = false) => new(negrita ? "Segoe UI Semibold" : "Segoe UI", puntos);

    public static string Plata(decimal v) => Guaranies.Texto(v);
    public static string Cant(decimal v, string unidad) => $"{v:#,0.###} {Unidades.Abreviar(unidad)}";

    public static Button Boton(string texto, Action alHacerClic, Estilo estilo = Estilo.Normal)
    {
        var b = new Button
        {
            Text = texto, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new(P(88), P(36)), Padding = new(P(10), P(2), P(10), P(2)),
            Margin = new(0, 0, P(8), P(4)), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Font = Fuente(10, estilo != Estilo.Normal), UseVisualStyleBackColor = false
        };
        (b.BackColor, b.ForeColor) = estilo switch
        {
            Estilo.Primario => (Naranja, Color.White),
            Estilo.Peligro => (Superficie, Rojo),
            _ => (Superficie, Tinta)
        };
        b.FlatAppearance.BorderColor = estilo switch { Estilo.Primario => Naranja, Estilo.Peligro => Rojo, _ => Borde };
        b.Click += (_, _) => Intentar(b, alHacerClic);
        return b;
    }

    public static Label Texto(string texto, float puntos = 10, bool negrita = false, Color? color = null) => new()
    {
        Text = texto, AutoSize = true, Font = Fuente(puntos, negrita), ForeColor = color ?? Tinta, Margin = new(0, P(4), P(8), P(4)), UseMnemonic = false
    };

    /// <summary>Ejecuta una acción y traduce los errores a mensajes entendibles.</summary>
    public static bool Intentar(Control? origen, Action accion)
    {
        var form = origen?.FindForm();
        try
        {
            Cursor.Current = Cursors.WaitCursor;
            accion();
            return true;
        }
        catch (ReglaNegocioException e) { Avisar(form, e.Message, MessageBoxIcon.Warning); }
        catch (SqlException e) { Avisar(form, $"No se pudo completar la operación en la base de datos.\n\nDetalle: {e.Message}", MessageBoxIcon.Error); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Avisar(form, $"No se pudo leer o guardar el archivo. Si está abierto en otro programa, cerralo.\n\nDetalle: {e.Message}", MessageBoxIcon.Error); }
        finally { Cursor.Current = Cursors.Default; }
        return false;
    }

    public static void Avisar(IWin32Window? dueño, string texto, MessageBoxIcon icono = MessageBoxIcon.Information) =>
        MessageBox.Show(dueño, texto, "Tornillo-System", MessageBoxButtons.OK, icono);

    public static bool Confirmar(IWin32Window? dueño, string texto) =>
        MessageBox.Show(dueño, texto, "Tornillo-System", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    /// <summary>Logo: una tuerca hexagonal.</summary>
    public static void DibujarLogo(Graphics g, RectangleF r, Color color)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var (cx, cy, radio) = (r.X + r.Width / 2, r.Y + r.Height / 2, Math.Min(r.Width, r.Height) / 2);
        using var forma = new GraphicsPath(FillMode.Alternate);
        forma.AddPolygon([.. Enumerable.Range(0, 6).Select(i => new PointF(cx + radio * MathF.Cos(MathF.PI / 3 * i), cy + radio * MathF.Sin(MathF.PI / 3 * i)))]);
        forma.AddEllipse(cx - radio * .48f, cy - radio * .48f, radio * .96f, radio * .96f);
        using var b = new SolidBrush(color);
        g.FillPath(b, forma);
    }
}

/// <summary>
/// Campo numérico que selecciona todo al entrar. Con decimales, el punto y la coma son lo mismo;
/// sin decimales (guaraníes) se ignoran, así «10.000» se lee como diez mil.
/// </summary>
public sealed class Numero : NumericUpDown
{
    public Numero(int decimales = 0, decimal maximo = 999_999_999_999m, decimal minimo = 0)
    {
        (DecimalPlaces, Maximum, Minimum) = (decimales, maximo, minimo);
        ThousandsSeparator = true;
        TextAlign = HorizontalAlignment.Right;
        Font = Tema.Fuente();
        Width = Tema.P(150);
        Enter += (_, _) => BeginInvoke(() => Select(0, Text.Length));
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        if (e.KeyChar is '.' or ',' && DecimalPlaces == 0) { e.Handled = true; return; }
        if (e.KeyChar is '.' or ',') e.KeyChar = Application.CurrentCulture.NumberFormat.NumberDecimalSeparator[0];
        base.OnKeyPress(e);
    }

    /// <summary>
    /// Lo que hay escrito, también a medio escribir. Leer Value en ese momento reformatea el texto y mueve el cursor:
    /// al tipear 10000 se perdían cifras.
    /// </summary>
    public decimal Escrito => !UserEdit ? Value : decimal.TryParse(Text, out var v) ? Math.Clamp(Math.Round(v, DecimalPlaces), Minimum, Maximum) : Math.Max(0, Minimum);

    /// <summary>Avisa en cada tecla y en cada cambio. Adentro hay que leer Escrito, no Value.</summary>
    public void AlEscribir(Action accion) { ValueChanged += (_, _) => accion(); KeyUp += (_, _) => accion(); }

    // La rueda del mouse no cambia importes por accidente
    protected override void OnMouseWheel(MouseEventArgs e) { if (e is HandledMouseEventArgs h) h.Handled = true; }
}

/// <summary>Lista desplegable con una opción nula opcional («Todas», «Sin proveedor»...).</summary>
public sealed class Selector<T> : ComboBox where T : class
{
    private sealed record Opcion(T? Valor, string Texto) { public override string ToString() => Texto; }

    public Selector() { DropDownStyle = ComboBoxStyle.DropDownList; Font = Tema.Fuente(); Width = Tema.P(200); FlatStyle = FlatStyle.System; }

    public void Cargar(IEnumerable<T> valores, string? textoNulo = null, Func<T, bool>? elegir = null)
    {
        BeginUpdate();
        Items.Clear();
        if (textoNulo is not null) Items.Add(new Opcion(null, textoNulo));
        foreach (var v in valores)
        {
            Items.Add(new Opcion(v, v.ToString()!));
            if (elegir?.Invoke(v) == true) SelectedIndex = Items.Count - 1;
        }
        if (SelectedIndex < 0 && textoNulo is not null) SelectedIndex = 0;
        EndUpdate();
    }

    public T? Valor => (SelectedItem as Opcion)?.Valor;
}

/// <summary>Grilla tipada: cada columna se define con una función, y se ordena con un clic en el título.</summary>
public sealed class Tabla<T> : DataGridView where T : class
{
    private sealed record Columna(Func<T, object?> Leer, Action<T, string>? Escribir);
    private readonly List<Columna> _columnas = [];
    private List<T> _filas = [];
    private int _orden = -1;
    private bool _descendente;

    /// <summary>Color de texto y de fondo especiales para una fila.</summary>
    public Func<T, (Color Texto, Color Fondo)?>? Resaltar { get; set; }
    public event Action<T>? Elegido;
    public event Action? Cambio;
    public IReadOnlyList<T> Filas => _filas;
    public string TextoVacio { get; set; } = "No hay datos para mostrar";

    public Tabla()
    {
        VirtualMode = true;
        Dock = DockStyle.Fill;
        DoubleBuffered = true;
        AllowUserToAddRows = AllowUserToDeleteRows = AllowUserToResizeRows = RowHeadersVisible = MultiSelect = false;
        SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
        BackgroundColor = Tema.Superficie;
        BorderStyle = BorderStyle.None;
        CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        GridColor = Color.FromArgb(232, 234, 238);
        EnableHeadersVisualStyles = false;
        ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        ColumnHeadersHeight = Tema.P(36);
        ColumnHeadersDefaultCellStyle = new() { BackColor = Tema.Fondo, ForeColor = Tema.TintaSuave, SelectionBackColor = Tema.Fondo, SelectionForeColor = Tema.TintaSuave, Font = Tema.Fuente(9, true), Alignment = DataGridViewContentAlignment.MiddleLeft, WrapMode = DataGridViewTriState.False };
        DefaultCellStyle = new() { Font = Tema.Fuente(), ForeColor = Tema.Tinta, SelectionBackColor = Color.FromArgb(253, 230, 212), SelectionForeColor = Tema.Tinta, Padding = new(Tema.P(4), 0, Tema.P(4), 0) };
        RowTemplate.Height = Tema.P(34);
        StandardTab = true;

        CellValueNeeded += (_, e) => { if (e.RowIndex < _filas.Count) e.Value = _columnas[e.ColumnIndex].Leer(_filas[e.RowIndex]); };
        CellValuePushed += (_, e) =>
        {
            if (e.RowIndex >= _filas.Count) return;
            Tema.Intentar(this, () => _columnas[e.ColumnIndex].Escribir!(_filas[e.RowIndex], e.Value?.ToString() ?? ""));
            BeginInvoke(() => Cambio?.Invoke());
        };
        CellDoubleClick += (_, e) => { if (e.RowIndex >= 0 && _columnas[e.ColumnIndex].Escribir is null) Elegir(); };
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.Handled = true; Elegir(); } };
        ColumnHeaderMouseClick += (_, e) =>
        {
            if (Columns[e.ColumnIndex] is DataGridViewImageColumn) return;
            _descendente = _orden == e.ColumnIndex && !_descendente;
            _orden = e.ColumnIndex;
            Cargar(_filas);
        };
        CellFormatting += (_, e) =>
        {
            if (Resaltar is null || e.RowIndex >= _filas.Count || Resaltar(_filas[e.RowIndex]) is not var (texto, fondo)) return;
            e.CellStyle!.ForeColor = e.CellStyle.SelectionForeColor = texto;
            e.CellStyle.BackColor = fondo;
        };
        DataError += (_, e) => e.ThrowException = false;
    }

    private void Elegir() { if (Actual is T t) Tema.Intentar(this, () => Elegido?.Invoke(t)); }

    /// <param name="ancho">Ancho en píxeles; negativo = proporción del espacio libre.</param>
    public Tabla<T> Col(string titulo, Func<T, object?> leer, int ancho = -100, string? formato = null, bool derecha = false, Action<T, string>? escribir = null)
    {
        var c = new DataGridViewTextBoxColumn { HeaderText = titulo, ReadOnly = escribir is null, SortMode = DataGridViewColumnSortMode.Programmatic };
        if (ancho < 0) { c.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; c.FillWeight = -ancho; c.MinimumWidth = Tema.P(90); }
        else c.Width = Tema.P(ancho);
        if (formato is not null) c.DefaultCellStyle.Format = formato;
        if (derecha) c.DefaultCellStyle.Alignment = c.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
        if (escribir is not null) c.DefaultCellStyle.BackColor = Color.FromArgb(255, 251, 235);
        Columns.Add(c);
        _columnas.Add(new(leer, escribir));
        return this;
    }

    public Tabla<T> ColPlata(string titulo, Func<T, object?> leer, int ancho = 120, Action<T, string>? escribir = null) => Col(titulo, leer, ancho, "N0", true, escribir);
    /// <summary>Costos por unidad: muestra decimales solo si los hay (una caja dividida por su contenido).</summary>
    public Tabla<T> ColCosto(string titulo, Func<T, object?> leer, int ancho = 120, Action<T, string>? escribir = null) => Col(titulo, leer, ancho, "#,0.##", true, escribir);
    public Tabla<T> ColExtranjera(string titulo, Func<T, object?> leer, int ancho = 90) => Col(titulo, leer, ancho, "N2", true);
    public Tabla<T> ColFecha(string titulo, Func<T, object?> leer, int ancho = 135) => Col(titulo, leer, ancho, "dd/MM/yyyy HH:mm");

    public Tabla<T> ColImagen(Func<T, Image?> leer, int lado = 48)
    {
        Columns.Add(new DataGridViewImageColumn { HeaderText = "", Width = Tema.P(lado + 12), ImageLayout = DataGridViewImageCellLayout.Zoom, DefaultCellStyle = { NullValue = null, Padding = new(Tema.P(3)) } });
        _columnas.Add(new(leer, null));
        RowTemplate.Height = Tema.P(lado);
        return this;
    }

    public void Cargar(IEnumerable<T> filas)
    {
        var anterior = Actual;
        var pos = CurrentCell?.RowIndex ?? 0;
        _filas = [.. filas];
        if (_orden >= 0)
        {
            var leer = _columnas[_orden].Leer;
            var cmp = Comparer<object?>.Create((a, b) => a is null ? (b is null ? 0 : -1) : b is null ? 1 : a is string x ? string.Compare(x, b.ToString(), true) : System.Collections.Comparer.Default.Compare(a, b));
            _filas = _descendente ? [.. _filas.OrderByDescending(leer, cmp)] : [.. _filas.OrderBy(leer, cmp)];
        }
        foreach (DataGridViewColumn c in Columns) c.HeaderCell.SortGlyphDirection = c.Index != _orden ? System.Windows.Forms.SortOrder.None : _descendente ? System.Windows.Forms.SortOrder.Descending : System.Windows.Forms.SortOrder.Ascending;
        RowCount = 0;
        RowCount = _filas.Count;
        if (_filas.Count > 0)
        {
            var i = anterior is null ? 0 : _filas.IndexOf(anterior);
            CurrentCell = this[0, i >= 0 ? i : Math.Min(Math.Max(pos, 0), _filas.Count - 1)];
        }
        Invalidate();
    }

    public T? Actual => CurrentCell is { RowIndex: >= 0 } c && c.RowIndex < _filas.Count ? _filas[c.RowIndex] : null;

    public T Exigir(string que) => Actual ?? throw new ReglaNegocioException($"Elegí {que} de la lista.");

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_filas.Count == 0)
            TextRenderer.DrawText(e.Graphics, TextoVacio, Tema.Fuente(), new Rectangle(0, ColumnHeadersHeight, Width, Tema.P(80)), Tema.TintaSuave, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
    }
}
