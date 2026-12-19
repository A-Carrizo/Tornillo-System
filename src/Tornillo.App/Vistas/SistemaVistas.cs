using System.Data;
using System.Drawing.Printing;
using Tornillo.Core;
using Tornillo.Datos;
using static Tornillo.App.Tema;

namespace Tornillo.App;

public sealed class ReportesVista : Vista
{
    private readonly ComboBox _reporte;
    private readonly DateTimePicker _desde, _hasta;
    private readonly Panel _marco = new() { Dock = DockStyle.Fill };
    private DataTable _datos = new();

    public ReportesVista(Servicios s) : base(s)
    {
        _reporte = Filtro(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, 260);
        _reporte.Items.AddRange([.. ReporteServicio.Disponibles.Select(r => r.Nombre)]);
        _reporte.SelectedIndex = 0;
        (_desde, _hasta) = Fechas(Actualizar);
        _reporte.SelectedIndexChanged += (_, _) => Intentar(this, Actualizar);
        Accion("Exportar Excel", () =>
        {
            if (ElegirDestino($"{_datos.TableName}.xlsx", "Excel|*.xlsx") is not string ruta) return;
            ExportadorExcel.Guardar(_datos, _datos.TableName, ruta);
            AbrirArchivo(ruta);
        });
        Accion("Exportar PDF", () =>
        {
            if (ElegirDestino($"{_datos.TableName}.pdf", "PDF|*.pdf") is not string ruta) return;
            Pdf.Reporte(_datos, S.Configuracion.Leer(), Periodo, ruta);
            AbrirArchivo(ruta);
        });
        Contenido.Controls.Add(_marco);
    }

    private bool UsaFechas => ReporteServicio.Disponibles[_reporte.SelectedIndex].UsaFechas;
    private string Periodo => UsaFechas ? $"Del {_desde.Value:dd/MM/yyyy} al {_hasta.Value:dd/MM/yyyy}" : $"Al {DateTime.Now:dd/MM/yyyy HH:mm}";

    public override void Actualizar()
    {
        _desde.Enabled = _hasta.Enabled = UsaFechas;
        _datos = S.Reportes.Generar((string)_reporte.SelectedItem!, _desde.Value, _hasta.Value);
        while (_marco.Controls.Count > 0) _marco.Controls[0].Dispose();
        var t = new Tabla<DataRow> { TextoVacio = "Sin datos para ese período" };
        foreach (DataColumn c in _datos.Columns)
        {
            object? Leer(DataRow r) => r[c] is DBNull ? null : r[c];
            if (c.DataType == typeof(decimal)) t.Col(c.ColumnName, Leer, 140, c.ColumnName.Contains('$') ? "N2" : "#,0.###", true);
            else if (c.DataType == typeof(int)) t.Col(c.ColumnName, Leer, 90, derecha: true);
            else if (c.DataType == typeof(DateTime)) t.Col(c.ColumnName, Leer, 110, "dd/MM/yyyy");
            else t.Col(c.ColumnName, Leer, c.ColumnName is "Código" or "Unidad" ? 90 : -100);
        }
        _marco.Controls.Add(Tarjeta(t, $"{_datos.TableName} · {Periodo}"));
        t.Cargar(_datos.Rows.Cast<DataRow>());
    }
}

public sealed class UsuariosVista : Vista
{
    private readonly Tabla<Usuario> _usuarios = new();
    private readonly ListBox _roles = new() { Font = Fuente(11), BorderStyle = BorderStyle.None, IntegralHeight = false };
    private readonly CheckedListBox _permisos = new() { Font = Fuente(), BorderStyle = BorderStyle.None, CheckOnClick = true, HorizontalScrollbar = true, IntegralHeight = false };

    public UsuariosVista(Servicios s) : base(s)
    {
        Accion("Nuevo usuario", () => Editar(new Usuario()), Estilo.Primario);
        Accion("Editar usuario", () => Editar(_usuarios.Exigir("un usuario")));
        Accion("Nuevo rol", NuevoRol);
        Accion("Guardar permisos", GuardarPermisos);
        Accion("Eliminar rol", EliminarRol, Estilo.Peligro);
        _usuarios.Col("Nombre", u => u.NombreCompleto).Col("Usuario", u => u.NombreUsuario, 90).Col("Rol", u => u.Rol, 105).Col("Estado", u => u.Activo ? "Activo" : "De baja", 65).ColFecha("Último ingreso", u => u.UltimoAcceso);
        _usuarios.Resaltar = u => u.Activo ? null : (TintaSuave, Fondo);
        _usuarios.Elegido += Editar;
        foreach (var p in Permisos.Todos) _permisos.Items.Add($"{p.Grupo}: {p.Descripcion}");
        _roles.SelectedIndexChanged += (_, _) => VerPermisos();
        Contenido.Controls.Add(Columnas((Tarjeta(_usuarios, "Usuarios"), 49), (Tarjeta(_roles, "Roles"), 13), (Tarjeta(_permisos, "Qué puede hacer el rol elegido"), 38)));
    }

    private Rol RolActual => _roles.SelectedItem as Rol ?? throw new ReglaNegocioException("Elegí un rol.");

    public override void Actualizar()
    {
        _usuarios.Cargar(S.Usuarios.Listar());
        var id = (_roles.SelectedItem as Rol)?.Id;
        _roles.Items.Clear();
        foreach (var r in S.Usuarios.Roles()) { _roles.Items.Add(r); if (r.Id == id) _roles.SelectedItem = r; }
        if (_roles.SelectedIndex < 0) _roles.SelectedIndex = 0;
    }

    private void VerPermisos()
    {
        if (_roles.SelectedItem is not Rol r) return;
        _permisos.Enabled = !r.EsAdministrador;
        for (var i = 0; i < Permisos.Todos.Count; i++) _permisos.SetItemChecked(i, r.EsAdministrador || r.Permisos.Contains(Permisos.Todos[i].Clave));
    }

    private void GuardarPermisos()
    {
        var r = RolActual;
        S.Usuarios.GuardarRol(new Rol { Id = r.Id, Nombre = r.Nombre, Permisos = [.. _permisos.CheckedIndices.Cast<int>().Select(i => Permisos.Todos[i].Clave)] });
        Avisar(FindForm(), $"Permisos de «{r.Nombre}» guardados. Se aplican la próxima vez que cada usuario ingrese.");
        Actualizar();
    }

    private void NuevoRol()
    {
        var d = new Dialogo("Nuevo rol");
        var nombre = d.Entrada("Nombre", "", 50);
        d.Nota("Se crea sin permisos. Después marcá las casillas y guardá.");
        var id = 0;
        d.Aceptar("Crear", () => id = S.Usuarios.GuardarRol(new Rol { Nombre = nombre.Text }));
        if (!d.Mostrar(this)) return;
        Actualizar();
        _roles.SelectedItem = _roles.Items.Cast<Rol>().First(r => r.Id == id);
    }

    private void EliminarRol()
    {
        var r = RolActual;
        if (Confirmar(FindForm(), $"¿Eliminar el rol «{r.Nombre}»?")) { S.Usuarios.EliminarRol(r.Id); Actualizar(); }
    }

    private void Editar(Usuario u)
    {
        var d = new Dialogo(u.Id == 0 ? "Nuevo usuario" : "Usuario");
        var nombre = d.Entrada("Nombre completo", u.NombreCompleto);
        var usuario = d.Entrada("Usuario", u.NombreUsuario, 50);
        var clave = d.Entrada(u.Id == 0 ? "Contraseña" : "Contraseña nueva", clave: true);
        if (u.Id != 0) d.Nota("Dejala vacía para no cambiarla. Una contraseña nueva también desbloquea al usuario.");
        var rol = d.Campo("Rol", new Selector<Rol>());
        rol.Cargar(S.Usuarios.Roles(), u.Id == 0 ? "Elegir..." : null, r => r.Id == u.RolId);
        var activo = d.Casilla("Activo", u.Activo);
        d.Aceptar("Guardar", () =>
        {
            if (rol.Valor is null) throw new ReglaNegocioException("Elegí un rol.");
            S.Usuarios.Guardar(new Usuario { Id = u.Id, NombreCompleto = nombre.Text, NombreUsuario = usuario.Text, RolId = rol.Valor.Id, Activo = activo.Checked }, clave.Text);
        });
        if (d.Mostrar(this)) Actualizar();
    }
}

public sealed class AuditoriaVista : Vista
{
    private readonly DateTimePicker _desde, _hasta;
    private readonly TextBox _buscar;
    private readonly Tabla<RegistroAuditoria> _tabla = new() { TextoVacio = "No hay registros en esas fechas" };

    public AuditoriaVista(Servicios s) : base(s)
    {
        (_desde, _hasta) = Fechas(Actualizar, 7);
        _buscar = Buscador("Usuario, acción o detalle", Actualizar, 240);
        _tabla.ColFecha("Fecha", a => a.Fecha).Col("Usuario", a => a.Usuario, 170).Col("Equipo", a => a.Equipo, 140).Col("Acción", a => a.Accion, 190).Col("Detalle", a => a.Detalle);
        Contenido.Controls.Add(Tarjeta(_tabla));
    }

    public override void Actualizar() => _tabla.Cargar(S.Configuracion.Auditoria(_desde.Value, _hasta.Value, _buscar.Text));
}

public sealed class ConfiguracionVista : Vista
{
    private readonly TextBox _nombre, _direccion, _telefono, _cuit, _pie;
    private readonly ComboBox _ancho, _impresora;
    private readonly TableLayoutPanel _g = new() { ColumnCount = 2, AutoSize = true, Padding = new(P(16)) };

    public ConfiguracionVista(Servicios s) : base(s)
    {
        Accion("Guardar", Guardar, Estilo.Primario);
        Accion("Hacer copia de seguridad", () => Avisar(FindForm(), $"Copia guardada en la computadora del servidor:\n\n{S.Configuracion.Respaldar()}\n\nCopiala también a un pendrive o a la nube."));
        _nombre = Poner("Nombre del comercio", new TextBox { MaxLength = 100 });
        _direccion = Poner("Dirección", new TextBox { MaxLength = 200 });
        _telefono = Poner("Teléfono", new TextBox { MaxLength = 40 });
        _cuit = Poner("CUIT", new TextBox { MaxLength = 20 });
        _pie = Poner("Mensaje al pie del ticket", new TextBox { MaxLength = 200 });
        _ancho = Poner("Ancho del ticket", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
        _ancho.Items.AddRange(["80 mm", "58 mm"]);
        _impresora = Poner("Impresora de esta PC", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
        _impresora.Items.Add("Predeterminada de Windows");
        foreach (string i in PrinterSettings.InstalledPrinters) _impresora.Items.Add(i);
        _g.Controls.Add(new Label { Height = 0 }); // absorbe el alto sobrante
        Contenido.Controls.Add(Tarjeta(_g, "Datos del comercio e impresión"));
    }

    private C Poner<C>(string etiqueta, C c) where C : Control
    {
        c.Width = P(380);
        c.Font = Fuente();
        c.Margin = new(0, P(6), 0, P(6));
        var l = Texto(etiqueta);
        l.Anchor = AnchorStyles.Left;
        l.Margin = new(0, 0, P(16), 0);
        _g.Controls.Add(l);
        _g.Controls.Add(c);
        return c;
    }

    public override void Actualizar()
    {
        var d = S.Configuracion.Leer();
        (_nombre.Text, _direccion.Text, _telefono.Text, _cuit.Text, _pie.Text) = (d.Nombre, d.Direccion, d.Telefono, d.Cuit, d.PieTicket);
        _ancho.SelectedIndex = d.AnchoTicketMm == 58 ? 1 : 0;
        var i = _impresora.Items.IndexOf(AjustesLocales.Leer()?.Impresora ?? "");
        _impresora.SelectedIndex = Math.Max(i, 0);
    }

    private void Guardar()
    {
        S.Configuracion.Guardar(new DatosComercio { Nombre = _nombre.Text, Direccion = _direccion.Text, Telefono = _telefono.Text, Cuit = _cuit.Text, PieTicket = _pie.Text, AnchoTicketMm = _ancho.SelectedIndex == 1 ? 58 : 80 });
        var a = AjustesLocales.Leer() ?? new AjustesLocales();
        a.Impresora = _impresora.SelectedIndex <= 0 ? "" : (string)_impresora.SelectedItem!;
        a.Guardar();
        Avisar(FindForm(), "Configuración guardada.");
    }
}
