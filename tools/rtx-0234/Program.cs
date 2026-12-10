using System.Text.Json;
using ReliosExport.Core;

using var kayitlar = JsonDocument.Parse(File.ReadAllText(args.Single()));
var liste = kayitlar.RootElement;
if (liste.GetArrayLength() != 8) return 1;
foreach (var kayit in liste.EnumerateArray())
{
    var sonuc = HataAciklamasi.Bul(kayit.GetProperty("driver").GetString()!);
    if (sonuc != kayit.GetProperty("message").GetString()) return 1;
    Console.WriteLine($"{kayit.GetProperty("id").GetString()} · {sonuc}");
}
return 0;
