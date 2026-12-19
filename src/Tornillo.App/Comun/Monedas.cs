using Tornillo.Core;
using Tornillo.Datos;
using static Tornillo.App.Tema;

namespace Tornillo.App;

/// <summary>Conversor: se escribe en cualquiera de las tres monedas y las otras dos se calculan solas.</summary>
public sealed class ConversorForm : Dialogo
{
    private readonly Servicios _s;
    private readonly Numero _gs, _usd, _brl;
    private readonly Label _detalle;
    private Cotizacion? _c;
    private bool _calculando;

    public bool CambioCotizacion { get; private set; }

    public ConversorForm(Servicios s, decimal guaranies = 0) : base("Conversor de monedas", 220)
    {
        _s = s;
        _gs = Campo("Guaraníes (Gs.)", new Numero());
        _usd = Campo("Dólares (US$)", new Numero(2));
        _brl = Campo("Reales (R$)", new Numero(2));
        foreach (var n in new[] { _gs, _usd, _brl })
        {
            n.Font = Fuente(14, true);
            n.AlEscribir(() => Convertir(n));
        }
        _detalle = Texto("", 9, color: TintaSuave);
        Cuerpo.Controls.Add(_detalle);
        Cuerpo.SetColumnSpan(_detalle, 2);

        var cerrar = Boton("Cerrar", () => DialogResult = DialogResult.OK, Estilo.Primario);
        Botones.Controls.Add(cerrar);
        if (s.Sesion.Tiene(Permisos.CotizacionesEditar))
            Botones.Controls.Add(Boton("Cambiar cotización", () =>
            {
                if (!new CotizacionForm(_s).Mostrar(this)) return;
                CambioCotizacion = true;
                Leer();
            }));
        AcceptButton = CancelButton = cerrar;

        Leer();
        _gs.Value = Math.Min(guaranies, _gs.Maximum);
    }

    private void Leer()
    {
        _c = _s.Cotizaciones.Actual();
        _gs.Enabled = _usd.Enabled = _brl.Enabled = _c is not null;
        _detalle.Text = _c is null ? "Todavía no hay una cotización cargada."
            : $"US$ 1 = {Plata(_c.Dolar)}     R$ 1 = {Plata(_c.Real)}\nCotización del {_c.Fecha:dd/MM/yyyy HH:mm}, cargada por {_c.Usuario}";
        Convertir(_gs);
    }

    private void Convertir(Numero origen)
    {
        if (_calculando || _c is null) return;
        _calculando = true;
        var gs = origen == _usd ? _usd.Escrito * _c.Dolar : origen == _brl ? _brl.Escrito * _c.Real : _gs.Escrito;
        void Poner(Numero n, decimal v) { if (n != origen) n.Value = Math.Min(v, n.Maximum); }
        Poner(_gs, Calculos.Redondear(gs));
        Poner(_usd, _c.ADolares(gs));
        Poner(_brl, _c.AReales(gs));
        _calculando = false;
    }
}

public sealed class CotizacionForm : Dialogo
{
    public CotizacionForm(Servicios s) : base("Cotización", 200)
    {
        var c = s.Cotizaciones.Actual();
        Nota("Cuántos guaraníes vale cada moneda en tu comercio. Se usa para mostrar los precios en dólares y reales; los precios en guaraníes no cambian.");
        var dolar = Campo("Un dólar (US$ 1) en Gs.", new Numero { Value = c?.Dolar ?? 0 });
        var real = Campo("Un real (R$ 1) en Gs.", new Numero { Value = c?.Real ?? 0 });
        if (c is not null) Nota($"Última: {c.Fecha:dd/MM/yyyy HH:mm}, por {c.Usuario}");
        Aceptar("Guardar", () => s.Cotizaciones.Guardar(dolar.Value, real.Value));
    }
}
