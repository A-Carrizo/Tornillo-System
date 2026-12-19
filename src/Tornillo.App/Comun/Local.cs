using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Tornillo.Core;

namespace Tornillo.App;

/// <summary>Ajustes propios de esta computadora: a qué servidor conectarse y qué impresora usar.</summary>
public sealed class AjustesLocales
{
    public string Servidor { get; set; } = "localhost";
    public string Base { get; set; } = "TornilloSystem";
    /// <summary>Vacío = usar la cuenta de Windows.</summary>
    public string UsuarioSql { get; set; } = "";
    /// <summary>Cifrada con DPAPI: solo la puede leer este usuario de Windows en esta PC.</summary>
    public string ClaveSqlCifrada { get; set; } = "";
    public string Impresora { get; set; } = "";

    private static string Ruta => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tornillo-System", "ajustes.json");

    public static AjustesLocales? Leer()
    {
        try { return File.Exists(Ruta) ? JsonSerializer.Deserialize<AjustesLocales>(File.ReadAllText(Ruta)) : null; }
        catch (JsonException) { return null; }
    }

    public void Guardar()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Ruta)!);
        File.WriteAllText(Ruta, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    public void PonerClave(string clave) =>
        ClaveSqlCifrada = clave == "" ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(clave), null, DataProtectionScope.CurrentUser));

    public string Cadena()
    {
        var b = new SqlConnectionStringBuilder { DataSource = Servidor, InitialCatalog = Base, TrustServerCertificate = true, ConnectTimeout = 8, ApplicationName = "Tornillo-System" };
        if (UsuarioSql == "") b.IntegratedSecurity = true;
        else
        {
            b.UserID = UsuarioSql;
            try { b.Password = ClaveSqlCifrada == "" ? "" : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(ClaveSqlCifrada), null, DataProtectionScope.CurrentUser)); }
            catch (CryptographicException) { throw new ReglaNegocioException("La contraseña de la base se guardó con otro usuario de Windows. Volvé a ingresarla."); }
        }
        return b.ConnectionString;
    }
}

public static class Imagenes
{
    /// <summary>Achica la foto (máx. 1200 px) y arma la miniatura, ambas en JPEG, para que la base no crezca de más.</summary>
    public static (byte[] Foto, byte[] Miniatura) Preparar(Image original)
    {
        // Las fotos de celular vienen giradas con una marca EXIF
        if (original.PropertyIdList.Contains(0x112))
        {
            var giro = original.GetPropertyItem(0x112)!.Value![0] switch { 3 => RotateFlipType.Rotate180FlipNone, 6 => RotateFlipType.Rotate90FlipNone, 8 => RotateFlipType.Rotate270FlipNone, _ => RotateFlipType.RotateNoneFlipNone };
            original.RotateFlip(giro);
        }
        return (Jpeg(original, 1200), Jpeg(original, 160));
    }

    public static (byte[], byte[]) PrepararArchivo(string ruta)
    {
        try
        {
            using var img = Image.FromStream(new MemoryStream(File.ReadAllBytes(ruta)));
            return Preparar(img);
        }
        catch (Exception e) when (e is ArgumentException or OutOfMemoryException)
        {
            throw new ReglaNegocioException($"«{Path.GetFileName(ruta)}» no es una imagen válida. Usá JPG, PNG, BMP o GIF.");
        }
    }

    private static byte[] Jpeg(Image img, int maximo)
    {
        var f = Math.Min(1f, (float)maximo / Math.Max(img.Width, img.Height));
        using var bmp = new Bitmap(Math.Max(1, (int)(img.Width * f)), Math.Max(1, (int)(img.Height * f)), PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.White);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(img, 0, 0, bmp.Width, bmp.Height);
        }
        using var ms = new MemoryStream();
        using var calidad = new EncoderParameters(1) { Param = { [0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 85L) } };
        bmp.Save(ms, ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid), calidad);
        return ms.ToArray();
    }

    /// <summary>El stream tiene que quedar vivo mientras se use la imagen; por eso se copia a un Bitmap propio.</summary>
    public static Image? Desde(byte[]? datos)
    {
        if (datos is null or { Length: 0 }) return null;
        try { using var ms = new MemoryStream(datos); using var i = Image.FromStream(ms); return new Bitmap(i); }
        catch (ArgumentException) { return null; }
    }

    /// <summary>Ilustración simple para los datos de ejemplo.</summary>
    public static (byte[], byte[]) Ilustrar(string nombre, string categoria)
    {
        using var bmp = new Bitmap(800, 800);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var fondo = categoria switch
            {
                "Tornillería" => Color.FromArgb(226, 232, 240), "Herramientas manuales" => Color.FromArgb(254, 235, 200), "Herramientas eléctricas" => Color.FromArgb(254, 226, 213),
                "Electricidad" => Color.FromArgb(254, 246, 200), "Plomería" => Color.FromArgb(214, 234, 248), "Pinturería" => Color.FromArgb(230, 224, 246), _ => Color.FromArgb(229, 231, 235)
            };
            g.Clear(fondo);
            using var metal = new SolidBrush(Color.FromArgb(100, 112, 130));
            using var oscuro = new SolidBrush(Tema.Acero);
            using var acento = new SolidBrush(Tema.Naranja);
            using var trazo = new Pen(Tema.Acero, 34) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            using var trazoMetal = new Pen(Color.FromArgb(100, 112, 130), 46) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            var n = nombre.ToLowerInvariant();
            void Girado(float grados, Action dibujo) { g.TranslateTransform(400, 400); g.RotateTransform(grados); dibujo(); g.ResetTransform(); }
            if (n.StartsWith("tuerca")) Tema.DibujarLogo(g, new(170, 170, 460, 460), metal.Color);
            else if (n.StartsWith("tornillo") || n.StartsWith("clavo") || n.StartsWith("tarugo"))
                Girado(35, () =>
                {
                    var cuerpo = n.StartsWith("tarugo") ? acento : metal;
                    g.FillRectangle(cuerpo, -32, -190, 64, 400);
                    g.FillPolygon(cuerpo, [new(-32, 208), new(32, 208), new(0, 300)]);
                    g.FillRectangle(oscuro, -95, -240, 190, 60);
                    if (!n.StartsWith("clavo")) for (var y = -150; y < 200; y += 44) g.DrawLine(new Pen(Tema.Acero, 12), -48, y + 18, 48, y - 18);
                });
            else if (n.StartsWith("martillo")) Girado(35, () => { g.FillRectangle(acento, -28, -150, 56, 440); g.FillRectangle(oscuro, -170, -240, 300, 110); g.FillPolygon(oscuro, [new(130, -240), new(230, -190), new(130, -130)]); });
            else if (n.StartsWith("destornillador")) Girado(35, () => { g.FillRectangle(metal, -16, -290, 32, 310); g.FillEllipse(acento, -60, 0, 120, 290); });
            else if (n.StartsWith("pinza")) Girado(0, () => { g.DrawBezier(trazo, -40, -60, -10, 80, -120, 140, -110, 280); g.DrawBezier(trazo, 40, -60, 10, 80, 120, 140, 110, 280); g.FillPolygon(metal, [new(-70, -40), new(-50, -270), new(50, -270), new(70, -40)]); g.FillEllipse(acento, -32, -60, 64, 64); });
            else if (n.StartsWith("llave francesa")) Girado(35, () => { g.FillRectangle(metal, -38, -130, 76, 420); g.FillEllipse(metal, -110, -290, 220, 220); g.FillRectangle(new SolidBrush(fondo), -42, -300, 84, 130); });
            else if (n.StartsWith("taladro")) { g.FillRectangle(acento, 200, 260, 330, 150); g.FillRectangle(oscuro, 250, 400, 110, 230); g.FillRectangle(metal, 530, 290, 70, 90); g.FillRectangle(oscuro, 600, 324, 120, 22); }
            else if (n.StartsWith("amoladora") || n.StartsWith("disco")) { g.FillEllipse(oscuro, 190, 190, 420, 420); g.FillEllipse(metal, 290, 290, 220, 220); g.FillEllipse(new SolidBrush(fondo), 360, 360, 80, 80); if (n.StartsWith("amo")) g.FillRectangle(acento, 440, 360, 300, 90); }
            else if (n.StartsWith("cable") || n.StartsWith("manguera") || n.StartsWith("cinta")) { var c = n.StartsWith("manguera") ? trazoMetal : trazo; for (var r = 130; r <= 270; r += 47) g.DrawEllipse(new Pen(r % 2 == 0 ? Tema.Naranja : c.Color, 32), 400 - r, 400 - r, r * 2, r * 2); }
            else if (n.StartsWith("lámpara")) { g.FillEllipse(new SolidBrush(Color.FromArgb(250, 204, 60)), 230, 140, 340, 340); g.FillRectangle(metal, 320, 460, 160, 130); g.FillRectangle(oscuro, 345, 590, 110, 40); }
            else if (n.StartsWith("llave térmica")) { g.FillRectangle(Brushes.White, 240, 170, 320, 460); g.DrawRectangle(trazo, 240, 170, 320, 460); g.FillRectangle(acento, 340, 320, 120, 150); }
            else if (n.StartsWith("caño")) Girado(35, () => { g.FillRectangle(Brushes.White, -80, -300, 160, 600); g.DrawRectangle(new Pen(Tema.Acero, 16), -80, -300, 160, 600); g.FillRectangle(metal, -100, -300, 200, 90); });
            else if (n.StartsWith("látex") || n.StartsWith("aguarrás")) { g.FillRectangle(Brushes.White, 220, 240, 360, 390); g.DrawRectangle(new Pen(Tema.Acero, 16), 220, 240, 360, 390); g.FillRectangle(acento, 228, 360, 344, 130); g.DrawArc(new Pen(Tema.Acero, 16), 240, 120, 320, 260, 180, 180); }
            else if (n.StartsWith("rodillo")) { g.FillRectangle(Brushes.White, 180, 180, 400, 130); g.DrawRectangle(new Pen(Tema.Acero, 14), 180, 180, 400, 130); g.DrawLines(new Pen(Tema.Acero, 18), [new(580, 245), new(650, 245), new(650, 380), new(400, 380), new(400, 460)]); g.FillRectangle(acento, 365, 450, 70, 210); }
            else if (n.StartsWith("cemento")) { g.FillRectangle(metal, 220, 180, 360, 450); g.FillRectangle(acento, 220, 330, 360, 130); g.FillRectangle(oscuro, 220, 180, 360, 34); }
            else { g.FillPie(new SolidBrush(Color.FromArgb(214, 178, 110)), 140, 260, 520, 560, 180, 180); }
        }
        return Preparar(bmp);
    }
}
