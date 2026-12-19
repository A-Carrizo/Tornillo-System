namespace Tornillo.Core;

/// <summary>El sistema trabaja en guaraníes, que no tienen centavos.</summary>
public static class Guaranies
{
    public const string Simbolo = "Gs.";
    public static string Texto(decimal v) => v < 0 ? $"-{Simbolo} {-v:N0}" : $"{Simbolo} {v:N0}";
}

/// <summary>Cuántos guaraníes vale un dólar y un real. Solo sirve para mostrar equivalencias: todo se guarda en guaraníes.</summary>
public sealed class Cotizacion
{
    public int Id { get; set; }
    public DateTime Fecha { get; set; }
    public decimal Dolar { get; set; }
    public decimal Real { get; set; }
    public string? Usuario { get; set; }

    public decimal ADolares(decimal guaranies) => Math.Round(guaranies / Dolar, 2, MidpointRounding.AwayFromZero);
    public decimal AReales(decimal guaranies) => Math.Round(guaranies / Real, 2, MidpointRounding.AwayFromZero);

    public string Equivalencia(decimal guaranies) => $"US$ {ADolares(guaranies):N2}   ·   R$ {AReales(guaranies):N2}";
}
