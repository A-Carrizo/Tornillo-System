using System.Text.RegularExpressions;
using Dapper;
using Microsoft.Data.SqlClient;
using Tornillo.Core;

namespace Tornillo.Datos;

/// <summary>Abre conexiones y ejecuta operaciones todo-o-nada.</summary>
public sealed class BaseDatos(string cadenaConexion)
{
    public string Cadena { get; } = cadenaConexion;
    public string Nombre => new SqlConnectionStringBuilder(Cadena).InitialCatalog;

    public SqlConnection Abrir()
    {
        var cn = new SqlConnection(Cadena);
        try { cn.Open(); return cn; }
        catch { cn.Dispose(); throw; }
    }

    public T Leer<T>(Func<SqlConnection, T> consulta)
    {
        using var cn = Abrir();
        return consulta(cn);
    }

    public T Transaccion<T>(Func<SqlConnection, SqlTransaction, T> trabajo)
    {
        using var cn = Abrir();
        using var tx = cn.BeginTransaction();
        try
        {
            var r = trabajo(cn, tx);
            tx.Commit();
            return r;
        }
        catch (SqlException e) when (e.Number is 2601 or 2627)
        {
            throw new ReglaNegocioException("Ya existe otro registro con ese nombre o código.");
        }
        catch (SqlException e) when (e.Number == 1205)
        {
            throw new ReglaNegocioException("Otra computadora estaba usando los mismos datos. Volvé a intentarlo.");
        }
    }

    public void Transaccion(Action<SqlConnection, SqlTransaction> trabajo) =>
        Transaccion((cn, tx) => { trabajo(cn, tx); return 0; });

    /// <summary>Crea la base si falta y aplica los scripts pendientes, en orden y una sola vez cada uno.</summary>
    public void Preparar()
    {
        var b = new SqlConnectionStringBuilder(Cadena);
        var nombre = b.InitialCatalog;
        b.InitialCatalog = "master";
        using (var maestro = new SqlConnection(b.ConnectionString))
        {
            maestro.Open();
            if (maestro.ExecuteScalar<int?>("SELECT DB_ID(@nombre)", new { nombre }) is null)
            {
                maestro.Execute($"CREATE DATABASE [{nombre.Replace("]", "]]")}] COLLATE Modern_Spanish_CI_AI");
                SqlConnection.ClearAllPools();
            }
        }

        var asm = typeof(BaseDatos).Assembly;
        var scripts = asm.GetManifestResourceNames().Where(n => n.EndsWith(".sql")).Order(StringComparer.Ordinal).ToList();
        Transaccion((cn, tx) =>
        {
            // Evita que dos computadoras actualicen la estructura a la vez
            cn.Execute("EXEC sp_getapplock 'TornilloEsquema', 'Exclusive', 'Transaction', 30000", transaction: tx);
            cn.Execute("""
                IF OBJECT_ID('dbo.VersionEsquema') IS NULL
                    CREATE TABLE dbo.VersionEsquema (
                        Script VARCHAR(100) CONSTRAINT PK_VersionEsquema PRIMARY KEY,
                        Aplicado DATETIME2(0) NOT NULL CONSTRAINT DF_Version_Aplicado DEFAULT SYSDATETIME());
                """, transaction: tx);
            var aplicados = cn.Query<string>("SELECT Script FROM dbo.VersionEsquema", transaction: tx).ToHashSet();
            foreach (var recurso in scripts)
            {
                var script = Regex.Match(recurso, @"\d{3}_\w+\.sql$").Value;
                if (aplicados.Contains(script)) continue;
                using var lector = new StreamReader(asm.GetManifestResourceStream(recurso)!);
                foreach (var lote in Regex.Split(lector.ReadToEnd(), @"^\s*GO\s*$", RegexOptions.Multiline))
                    if (!string.IsNullOrWhiteSpace(lote)) cn.Execute(lote, transaction: tx);
                cn.Execute("INSERT dbo.VersionEsquema (Script) VALUES (@script)", new { script }, tx);
            }
        });
    }
}

/// <summary>Reúne todos los servicios para el usuario conectado.</summary>
public sealed class Servicios(BaseDatos db, Sesion sesion, string? equipo = null)
{
    public BaseDatos Db { get; } = db;
    public Sesion Sesion { get; } = sesion;
    public string Equipo { get; } = equipo ?? Environment.MachineName;

    public ProductoServicio Productos => new(this);
    public StockServicio Stock => new(this);
    public VentaServicio Ventas => new(this);
    public CompraServicio Compras => new(this);
    public CajaServicio Caja => new(this);
    public ClienteServicio Clientes => new(this);
    public ProveedorServicio Proveedores => new(this);
    public UsuarioServicio Usuarios => new(this);
    public ConfiguracionServicio Configuracion => new(this);
    public ReporteServicio Reportes => new(this);
    public CotizacionServicio Cotizaciones => new(this);
    public ImportacionServicio Importacion => new(this);

    internal void Auditar(SqlConnection cn, SqlTransaction? tx, string accion, string? detalle) =>
        cn.Execute("INSERT dbo.Auditoria (UsuarioId, Equipo, Accion, Detalle) VALUES (@u, @Equipo, @accion, LEFT(@detalle, 500))",
            new { u = Sesion.UsuarioId, Equipo, accion, detalle }, tx);
}

internal static class Texto
{
    public static string? Limpio(this string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public static string Requerido(this string? s, string campo) =>
        s.Limpio() ?? throw new ReglaNegocioException($"Completá el campo «{campo}».");

    /// <summary>Escapa los comodines para usar el texto del usuario dentro de un LIKE.</summary>
    public static string Like(this string s) =>
        "%" + s.Trim().Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]") + "%";
}
