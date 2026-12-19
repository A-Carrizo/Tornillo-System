using Dapper;
using Microsoft.Data.SqlClient;
using Tornillo.Core;

namespace Tornillo.Datos;

/// <summary>Ingreso al sistema. Es lo único que funciona sin sesión.</summary>
public sealed class AccesoServicio(BaseDatos db)
{
    public const int MaximoIntentos = 5;
    public const int MinutosBloqueo = 10;
    private static readonly Lazy<string> HashFicticio = new(() => Claves.Hashear("usuario-inexistente"));

    public bool HayUsuarios() => db.Leer(cn => cn.ExecuteScalar<int>("SELECT COUNT(*) FROM dbo.Usuario") > 0);

    /// <summary>Primer arranque: crea los roles base y el administrador.</summary>
    public void CrearPrimerAdministrador(string usuario, string nombre, string clave)
    {
        Claves.Validar(clave);
        var hash = Claves.Hashear(clave);
        db.Transaccion((cn, tx) =>
        {
            if (cn.ExecuteScalar<int>("SELECT COUNT(*) FROM dbo.Usuario WITH (TABLOCKX, HOLDLOCK)", transaction: tx) > 0)
                throw new ReglaNegocioException("El sistema ya tiene un administrador.");
            var admin = CrearRol(cn, tx, "Administrador", true, []);
            CrearRol(cn, tx, "Vendedor", false, Permisos.Vendedor);
            CrearRol(cn, tx, "Depósito", false, Permisos.Deposito);
            cn.Execute("INSERT dbo.Usuario (NombreUsuario, NombreCompleto, ClaveHash, RolId) VALUES (@u, @n, @hash, @admin)",
                new { u = usuario.Requerido("Usuario"), n = nombre.Requerido("Nombre"), hash, admin }, tx);
        });
    }

    private static int CrearRol(SqlConnection cn, SqlTransaction tx, string nombre, bool admin, IEnumerable<string> permisos)
    {
        var id = cn.ExecuteScalar<int>("INSERT dbo.Rol (Nombre, EsAdministrador) OUTPUT inserted.Id VALUES (@nombre, @admin)", new { nombre, admin }, tx);
        cn.Execute("INSERT dbo.RolPermiso (RolId, Permiso) VALUES (@id, @p)", permisos.Select(p => new { id, p }), tx);
        return id;
    }

    private sealed record Fila(int Id, string NombreUsuario, string NombreCompleto, string ClaveHash, bool Activo,
        bool Bloqueado, int RolId, string Rol, bool EsAdministrador);

    public Sesion Ingresar(string usuario, string clave)
    {
        using var cn = db.Abrir();
        var f = cn.QuerySingleOrDefault<Fila>("""
            SELECT u.Id, u.NombreUsuario, u.NombreCompleto, u.ClaveHash, u.Activo,
                   CAST(CASE WHEN u.BloqueadoHasta > SYSDATETIME() THEN 1 ELSE 0 END AS BIT) AS Bloqueado,
                   u.RolId, r.Nombre AS Rol, r.EsAdministrador
            FROM dbo.Usuario u JOIN dbo.Rol r ON r.Id = u.RolId WHERE u.NombreUsuario = @usuario
            """, new { usuario = usuario.Trim() });

        if (f is { Bloqueado: true })
            throw new ReglaNegocioException($"Usuario bloqueado por varios intentos fallidos. Esperá {MinutosBloqueo} minutos.");

        // Se calcula siempre, para que no se note por el tiempo si el usuario existe
        var claveOk = Claves.Verificar(clave, f?.ClaveHash ?? HashFicticio.Value);
        if (f is null || !claveOk || !f.Activo)
        {
            if (f is not null && !claveOk)
            {
                cn.Execute("""
                    UPDATE dbo.Usuario SET
                        BloqueadoHasta = CASE WHEN IntentosFallidos + 1 >= @MaximoIntentos THEN DATEADD(MINUTE, @MinutosBloqueo, SYSDATETIME()) END,
                        IntentosFallidos = CASE WHEN IntentosFallidos + 1 >= @MaximoIntentos THEN 0 ELSE IntentosFallidos + 1 END
                    WHERE Id = @Id
                    """, new { f.Id, MaximoIntentos, MinutosBloqueo });
                cn.Execute("INSERT dbo.Auditoria (UsuarioId, Equipo, Accion) VALUES (@Id, @e, N'Ingreso fallido')", new { f.Id, e = Environment.MachineName });
            }
            throw new ReglaNegocioException("Usuario o contraseña incorrectos.");
        }

        cn.Execute("UPDATE dbo.Usuario SET IntentosFallidos = 0, BloqueadoHasta = NULL, UltimoAcceso = SYSDATETIME() WHERE Id = @Id", new { f.Id });
        cn.Execute("INSERT dbo.Auditoria (UsuarioId, Equipo, Accion) VALUES (@Id, @e, N'Ingreso')", new { f.Id, e = Environment.MachineName });
        var permisos = cn.Query<string>("SELECT Permiso FROM dbo.RolPermiso WHERE RolId = @RolId", new { f.RolId });
        return new Sesion(f.Id, f.NombreUsuario, f.NombreCompleto, f.Rol, f.EsAdministrador, permisos);
    }
}

public sealed class UsuarioServicio(Servicios s)
{
    public List<Usuario> Listar()
    {
        s.Sesion.Exigir(Permisos.UsuariosGestionar);
        return s.Db.Leer(cn => cn.Query<Usuario>("""
            SELECT u.Id, u.NombreUsuario, u.NombreCompleto, u.RolId, r.Nombre AS Rol, u.Activo, u.UltimoAcceso
            FROM dbo.Usuario u JOIN dbo.Rol r ON r.Id = u.RolId ORDER BY u.NombreCompleto
            """).AsList());
    }

    public List<Rol> Roles()
    {
        s.Sesion.Exigir(Permisos.UsuariosGestionar);
        return s.Db.Leer(cn =>
        {
            var roles = cn.Query<Rol>("SELECT Id, Nombre, EsAdministrador FROM dbo.Rol ORDER BY EsAdministrador DESC, Nombre").AsList();
            var permisos = cn.Query<(int RolId, string Permiso)>("SELECT RolId, Permiso FROM dbo.RolPermiso").ToLookup(x => x.RolId, x => x.Permiso);
            foreach (var r in roles) r.Permisos = [.. permisos[r.Id]];
            return roles;
        });
    }

    /// <param name="clave">Obligatoria al crear; al editar, null la deja como está.</param>
    public int Guardar(Usuario u, string? clave)
    {
        s.Sesion.Exigir(Permisos.UsuariosGestionar);
        clave = string.IsNullOrEmpty(clave) ? null : clave;
        if (u.Id == 0 && clave is null) throw new ReglaNegocioException("Ingresá una contraseña para el usuario nuevo.");
        if (clave is not null) Claves.Validar(clave);
        if (u.Id == s.Sesion.UsuarioId && !u.Activo) throw new ReglaNegocioException("No podés desactivar tu propio usuario.");
        var hash = clave is null ? null : Claves.Hashear(clave);
        var datos = new { u.Id, Usr = u.NombreUsuario.Requerido("Usuario"), Nom = u.NombreCompleto.Requerido("Nombre completo"), hash, u.RolId, u.Activo };

        return s.Db.Transaccion((cn, tx) =>
        {
            ExigirSinEscalar(cn, tx, u.RolId);
            if (u.Id != 0)
                ExigirSinEscalar(cn, tx, cn.ExecuteScalar<int>("SELECT RolId FROM dbo.Usuario WHERE Id = @Id", new { u.Id }, tx));

            var id = u.Id;
            if (id == 0)
                id = cn.ExecuteScalar<int>("INSERT dbo.Usuario (NombreUsuario, NombreCompleto, ClaveHash, RolId, Activo) OUTPUT inserted.Id VALUES (@Usr, @Nom, @hash, @RolId, @Activo)", datos, tx);
            else
                cn.Execute("""
                    UPDATE dbo.Usuario SET NombreUsuario = @Usr, NombreCompleto = @Nom, RolId = @RolId, Activo = @Activo,
                        ClaveHash = ISNULL(@hash, ClaveHash),
                        BloqueadoHasta = CASE WHEN @hash IS NULL THEN BloqueadoHasta END,
                        IntentosFallidos = CASE WHEN @hash IS NULL THEN IntentosFallidos ELSE 0 END
                    WHERE Id = @Id
                    """, datos, tx);

            if (cn.ExecuteScalar<int>("SELECT COUNT(*) FROM dbo.Usuario u WITH (UPDLOCK, HOLDLOCK) JOIN dbo.Rol r ON r.Id = u.RolId WHERE u.Activo = 1 AND r.EsAdministrador = 1", transaction: tx) == 0)
                throw new ReglaNegocioException("Tiene que quedar al menos un administrador activo.");
            s.Auditar(cn, tx, u.Id == 0 ? "Usuario creado" : "Usuario modificado", $"{datos.Usr}{(clave is not null && u.Id != 0 ? " (contraseña nueva)" : "")}");
            return id;
        });
    }

    public int GuardarRol(Rol r)
    {
        s.Sesion.Exigir(Permisos.UsuariosGestionar);
        var nombre = r.Nombre.Requerido("Nombre del rol");
        var validos = r.Permisos.Where(p => Permisos.Todos.Any(t => t.Clave == p)).Distinct().ToList();
        if (!s.Sesion.EsAdministrador && validos.Any(p => !s.Sesion.Tiene(p)))
            throw new ReglaNegocioException("No podés otorgar permisos que vos no tenés.");
        return s.Db.Transaccion((cn, tx) =>
        {
            var id = r.Id;
            if (id == 0)
                id = cn.ExecuteScalar<int>("INSERT dbo.Rol (Nombre) OUTPUT inserted.Id VALUES (@nombre)", new { nombre }, tx);
            else
            {
                if (cn.ExecuteScalar<bool>("SELECT EsAdministrador FROM dbo.Rol WHERE Id = @id", new { id }, tx))
                    throw new ReglaNegocioException("El rol Administrador siempre tiene todos los permisos y no se modifica.");
                ExigirSinEscalar(cn, tx, id);
                cn.Execute("UPDATE dbo.Rol SET Nombre = @nombre WHERE Id = @id; DELETE dbo.RolPermiso WHERE RolId = @id", new { id, nombre }, tx);
            }
            cn.Execute("INSERT dbo.RolPermiso (RolId, Permiso) VALUES (@id, @p)", validos.Select(p => new { id, p }), tx);
            s.Auditar(cn, tx, "Rol guardado", $"{nombre}: {string.Join(", ", validos)}");
            return id;
        });
    }

    public void EliminarRol(int id)
    {
        s.Sesion.Exigir(Permisos.UsuariosGestionar);
        s.Db.Transaccion((cn, tx) =>
        {
            ExigirSinEscalar(cn, tx, id);
            if (cn.ExecuteScalar<bool>("SELECT EsAdministrador FROM dbo.Rol WHERE Id = @id", new { id }, tx))
                throw new ReglaNegocioException("El rol Administrador no se puede eliminar.");
            if (cn.ExecuteScalar<int>("SELECT COUNT(*) FROM dbo.Usuario WHERE RolId = @id", new { id }, tx) > 0)
                throw new ReglaNegocioException("Hay usuarios con este rol. Asignales otro antes de eliminarlo.");
            cn.Execute("DELETE dbo.Rol WHERE Id = @id", new { id }, tx);
            s.Auditar(cn, tx, "Rol eliminado", $"#{id}");
        });
    }

    public void CambiarMiClave(string actual, string nueva)
    {
        Claves.Validar(nueva);
        var hash = Claves.Hashear(nueva);
        s.Db.Transaccion((cn, tx) =>
        {
            var guardada = cn.ExecuteScalar<string>("SELECT ClaveHash FROM dbo.Usuario WHERE Id = @UsuarioId", new { s.Sesion.UsuarioId }, tx)!;
            if (!Claves.Verificar(actual, guardada)) throw new ReglaNegocioException("La contraseña actual no es correcta.");
            cn.Execute("UPDATE dbo.Usuario SET ClaveHash = @hash WHERE Id = @UsuarioId", new { hash, s.Sesion.UsuarioId }, tx);
            s.Auditar(cn, tx, "Contraseña cambiada", null);
        });
    }

    /// <summary>Quien administra usuarios sin ser administrador no puede tocar roles más poderosos que el suyo.</summary>
    private void ExigirSinEscalar(SqlConnection cn, SqlTransaction tx, int rolId)
    {
        if (s.Sesion.EsAdministrador) return;
        var esAdmin = cn.ExecuteScalar<bool?>("SELECT EsAdministrador FROM dbo.Rol WHERE Id = @rolId", new { rolId }, tx)
            ?? throw new ReglaNegocioException("Elegí un rol.");
        if (esAdmin || cn.Query<string>("SELECT Permiso FROM dbo.RolPermiso WHERE RolId = @rolId", new { rolId }, tx).Any(p => !s.Sesion.Tiene(p)))
            throw new ReglaNegocioException("Ese rol tiene permisos que vos no tenés. Pedíselo a un administrador.");
    }
}
