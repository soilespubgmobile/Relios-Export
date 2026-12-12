using System.IO;

namespace ReliosExport.Core;

/// <summary>Girdi değiştiğinde tamamlanan çıktıyı koru, denetimin sonucundan bağımsız olarak uyar.</summary>
internal sealed class KaynakIzleyici(string yol, Action<string> bildir) : IDisposable
{
    private readonly (long Boyut, DateTime Zaman)? _ilk = Oku(yol);

    private static (long, DateTime)? Oku(string yol)
    {
        try
        {
            var dosya = new FileInfo(yol);
            return (dosya.Length, dosya.LastWriteTimeUtc);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    public void Dispose()
    {
        if (_ilk is not { } ilk) return;
        var son = Oku(yol);
        if (son == ilk) return;
        var ayrinti = son is { } s ? $"{s.Item1} bayt, {s.Item2:O}" : "okunamıyor";
        bildir($"Kaynak işlem sırasında değişti veya erişilemez oldu. Çıktıyı denetleyin. " +
               $"Başlangıç {ilk.Boyut} bayt, {ilk.Zaman:O} · Bitiş {ayrinti}");
    }
}
