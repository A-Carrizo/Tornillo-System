using System.Security.Cryptography;

namespace Tornillo.Core;

/// <summary>Contraseñas: PBKDF2-SHA256 con sal aleatoria. Nunca se guarda la contraseña en texto.</summary>
public static class Claves
{
    public const int LargoMinimo = 8;
    public const int Iteraciones = 600_000;

    public static string Hashear(string clave)
    {
        var sal = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(clave, sal, Iteraciones, HashAlgorithmName.SHA256, 32);
        return $"pbkdf2-sha256${Iteraciones}${Convert.ToBase64String(sal)}${Convert.ToBase64String(hash)}";
    }

    public static bool Verificar(string clave, string guardado)
    {
        var p = guardado.Split('$');
        if (p.Length != 4 || p[0] != "pbkdf2-sha256" || !int.TryParse(p[1], out var iteraciones)) return false;
        var esperado = Convert.FromBase64String(p[3]);
        var calculado = Rfc2898DeriveBytes.Pbkdf2(clave, Convert.FromBase64String(p[2]), iteraciones, HashAlgorithmName.SHA256, esperado.Length);
        return CryptographicOperations.FixedTimeEquals(calculado, esperado);
    }

    public static void Validar(string clave)
    {
        if (clave.Length < LargoMinimo)
            throw new ReglaNegocioException($"La contraseña debe tener al menos {LargoMinimo} caracteres.");
    }
}

/// <summary>Cuentas de dinero y cantidades, en un solo lugar para que pantalla y base den lo mismo.</summary>
public static class Calculos
{
    /// <summary>A guaraní entero.</summary>
    public static decimal Redondear(decimal importe) => Math.Round(importe, 0, MidpointRounding.AwayFromZero);

    /// <summary>Igual que la columna calculada Producto.PrecioVenta.</summary>
    public static decimal PrecioVenta(decimal costo, decimal margenPct) => Redondear(costo * (1 + margenPct / 100m));

    /// <summary>Precio de una presentación: el propio si lo tiene; si no, precio unitario por contenido.</summary>
    public static decimal PrecioPresentacion(decimal precioUnidad, decimal factor, decimal? precioPropio) =>
        precioPropio ?? Redondear(precioUnidad * factor);

    public static decimal Importe(decimal cantidad, decimal precio) => Redondear(cantidad * precio);

    public static decimal Total(decimal subtotal, decimal descuentoPct) =>
        subtotal - Redondear(subtotal * descuentoPct / 100m);

    public static void ValidarCantidad(decimal cantidad, bool admiteFraccion, string producto)
    {
        if (cantidad <= 0) throw new ReglaNegocioException($"La cantidad de «{producto}» debe ser mayor que cero.");
        if (!admiteFraccion && cantidad != decimal.Truncate(cantidad))
            throw new ReglaNegocioException($"«{producto}» se vende por unidad entera.");
        if (decimal.Round(cantidad, 3) != cantidad)
            throw new ReglaNegocioException($"La cantidad de «{producto}» admite hasta 3 decimales.");
    }
}
