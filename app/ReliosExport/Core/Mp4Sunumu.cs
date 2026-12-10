using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace ReliosExport.Core;

// MP4/MOV'da B-kareli izin gösterim süresini film zaman tabanındaki tkhd belirler.
internal static class Mp4Sunumu
{
    private readonly record struct Kutu(string Tip, long Veri, long Son);
    private static IEnumerable<Kutu> Kutular(Stream s, long bas, long son)
    {
        var b = new byte[16];
        while (son - bas >= 8)
        {
            s.Position = bas;
            s.ReadExactly(b, 0, 8);
            long boy = BinaryPrimitives.ReadUInt32BigEndian(b);
            int baslik = 8;
            if (boy == 1)
            {
                if (son - bas < 16) yield break;
                s.ReadExactly(b, 8, 8);
                boy = BinaryPrimitives.ReadInt64BigEndian(b.AsSpan(8));
                baslik = 16;
            }
            else if (boy == 0) boy = son - bas;
            if (boy < baslik || boy > son - bas) yield break;
            yield return new Kutu(Encoding.ASCII.GetString(b, 4, 4), bas + baslik, bas + boy);
            bas += boy;
        }
    }

    private static byte[] Baslik(Stream s, Kutu k, int uzunluk)
    {
        var b = new byte[(int)Math.Min(k.Son - k.Veri, uzunluk)];
        s.Position = k.Veri;
        s.ReadExactly(b);
        return b;
    }

    internal static MediaInfo Oku(string yol, MediaInfo bilgi)
    {
        try
        {
            using var s = File.Open(yol, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var film = Kutular(s, 0, s.Length).FirstOrDefault(k => k.Tip == "moov");
            var kutular = Kutular(s, film.Veri, film.Son);
            var mv = Baslik(s, kutular.FirstOrDefault(k => k.Tip == "mvhd"), 24);
            if (mv.Length < 24 || mv[0] > 1) return bilgi;
            uint olcek = BinaryPrimitives.ReadUInt32BigEndian(mv.AsSpan(mv[0] == 1 ? 20 : 12));
            if (olcek == 0) return bilgi;
            foreach (var iz in kutular.Where(k => k.Tip == "trak"))
            {
                var tk = Baslik(s, Kutular(s, iz.Veri, iz.Son).FirstOrDefault(k => k.Tip == "tkhd"), 36);
                if (tk.Length < 24 || tk[0] > 1 || tk[0] == 1 && tk.Length < 36) continue;
                uint id = BinaryPrimitives.ReadUInt32BigEndian(tk.AsSpan(tk[0] == 1 ? 20 : 12));
                if (id != bilgi.IzKimligi) continue;
                var sure = tk[0] == 1 ? BinaryPrimitives.ReadUInt64BigEndian(tk.AsSpan(28))
                    : BinaryPrimitives.ReadUInt32BigEndian(tk.AsSpan(20));
                if (sure is 0 or ulong.MaxValue || tk[0] == 0 && sure == uint.MaxValue) return bilgi;
                double son = (double)sure / olcek - bilgi.DosyaBaslangici;
                if (son <= bilgi.VideoBaslangici || Math.Abs(son - bilgi.VideoSunumSonu) <= 1.0 / olcek) return bilgi;
                return bilgi with { VideoSunumSonu = son, VideoSuresi = son - bilgi.VideoBaslangici, IzSonuFarkli = true };
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return bilgi;
    }
}
