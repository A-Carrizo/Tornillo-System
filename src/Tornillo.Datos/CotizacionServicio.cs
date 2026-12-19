using Dapper;
using Tornillo.Core;

namespace Tornillo.Datos;

public sealed class CotizacionServicio(Servicios s)
{
    private const string Seleccion = "SELECT TOP {0} c.Id, c.Fecha, c.Dolar, c.Real, u.NombreCompleto AS Usuario FROM dbo.Cotizacion c JOIN dbo.Usuario u ON u.Id = c.UsuarioId ORDER BY c.Id DESC";

    /// <summary>La última cargada, o null si todavía no hay ninguna. La puede ver cualquier usuario.</summary>
    public Cotizacion? Actual() => s.Db.Leer(cn => cn.QueryFirstOrDefault<Cotizacion>(string.Format(Seleccion, 1)));

    public List<Cotizacion> Historial() => s.Db.Leer(cn => cn.Query<Cotizacion>(string.Format(Seleccion, 100)).AsList());

    /// <summary>Agrega una cotización nueva; las anteriores quedan como historial.</summary>
    public void Guardar(decimal dolar, decimal real)
    {
        s.Sesion.Exigir(Permisos.CotizacionesEditar);
        if (dolar <= 0 || real <= 0) throw new ReglaNegocioException("Ingresá cuántos guaraníes vale cada moneda.");
        s.Db.Transaccion((cn, tx) =>
        {
            cn.Execute("INSERT dbo.Cotizacion (Dolar, Real, UsuarioId) VALUES (@dolar, @real, @UsuarioId)", new { dolar, real, s.Sesion.UsuarioId }, tx);
            s.Auditar(cn, tx, "Cotización cargada", $"Dólar {Guaranies.Texto(dolar)}, real {Guaranies.Texto(real)}");
        });
    }
}
