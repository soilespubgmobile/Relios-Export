using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport.Arayuz;

/// <summary>Bir ayarın iki ayar arasındaki farkı (ör. şu anki ayar ile varsayılan): adı ve iki değer, arayüzdeki adlarıyla.</summary>
/// <param name="Yol">Ayarın yolu (ayar dosyasındaki adlarla), ör. "Video.X264.Crf".</param>
/// <param name="Ad">Arayüzdeki adı, ör. "x264 · CRF".</param>
/// <param name="Simdi">Şu anki değeri, ör. "22".</param>
/// <param name="Diger">Karşılaştırılan (varsayılan) değeri, ör. "24".</param>
public sealed record AyarFarki(string Yol, string Ad, string Simdi, string Diger)
{
    /// <summary>Varsayılandan şu ana: "x264 · CRF: 24 → 22".</summary>
    public string Metin => $"{Ad}: {Diger} → {Simdi}";

    /// <summary>Şu andan varsayılana (dönülünce ne olacağı): "x264 · CRF: 22 → 24".</summary>
    public string DonusMetni => $"{Ad}: {Simdi} → {Diger}";
}

/// <summary>
/// İki ayarın farkları: ayar dosyasındaki hâlleri (bütün video, ses ve anahtar kare ayarları) karşılaştırılır; her farklı
/// değer arayüzdeki adıyla ve seçenek adıyla yazılır (listedeki değerler listedeki adıyla, açık / kapalı, sayılar
/// kutulardaki gibi).
/// </summary>
public static class AyarFarklari
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly object O = OnAyarDegeri.Ornek;

    private sealed record Tanim(string Ad, Secenek[]? Liste = null, string? Bos = null);

    private static Secenek[] L(params (object? Deger, string Ad)[] x) => x.Select(i => new Secenek(i.Deger, i.Ad)).ToArray();

    private static readonly Dictionary<string, Tanim> Tanimlar = Olustur();

    private static Dictionary<string, Tanim> Olustur()
    {
        var t = new Dictionary<string, Tanim>(StringComparer.Ordinal)
        {
            // Video
            ["Video.Cozunurluk"] = new("Boyut", L((CozunurlukModu.Kaynak, "Kaynakla aynı"), (CozunurlukModu.Hedef, "Hedef boyut"))),
            ["Video.Genislik"] = new("Genişlik"),
            ["Video.Yukseklik"] = new("Yükseklik"),
            ["Video.Oran"] = new("Oran farklıysa", Secenekler.OranUyumlari),
            ["Video.Olcekleme"] = new("Ölçekleme", Secenekler.Olceklemeler),
            ["Video.HassasYuvarlama"] = new("Hassas yuvarlama"),
            ["Video.KareHiziModu"] = new("Kare hızı", L((KareHiziModu.Kaynak, "Kaynakla aynı"), (KareHiziModu.Sabit, "Sabit"))),
            ["Video.KareHizi"] = new("Kare hızı (fps)", Secenekler.KareHizlari),
            ["Video.Kodlayici"] = new("Kodlayıcı", Secenekler.VideoKodlayicilar),
            ["Video.EkKodlayici"] = new("Video işlemi", Secenekler.VideoKodlayicilar),
            ["Video.Hevc10Bit"] = new("HEVC · 10 bit"),
            ["Video.HevcKalite"] = new("HEVC · kalite"),
            ["Video.HedefMb"] = new("Hedef boyut (MB)"),
            ["Video.Kap"] = new("Dosya biçimi", Secenekler.Kaplar),

            ["Video.X265.Mod"] = new("x265 · Kodlama modu"),
            ["Video.X265.OnAyar"] = new("x265 · Hız ayarı (preset)"),
            ["Video.X265.Ayar"] = new("x265 · İçerik ayarı (tune)"),
            ["Video.X265.OnBit"] = new("x265 · 10 bit (Main 10)"),
            ["Video.X265.Kalite"] = new("x265 · Kalite (CRF / CQ)"),
            ["Video.X265.Qp"] = new("x265 · Sabit QP"),
            ["Video.X265.BitHizi"] = new("x265 · Hedef bit hızı (kb/s)"),
            ["Video.X265.MaksBitHizi"] = new("x265 · En yüksek bit hızı (kb/s)"),
            ["Video.X265.Tampon"] = new("x265 · VBV tamponu (kbit)"),
            ["Video.X265.BKare"] = new("x265 · Ardışık B-kare"),
            ["Video.X265.IleriBakis"] = new("x265 · İleri bakış (kare)"),
            ["Video.X265.Referans"] = new("x265 · Referans kare"),
            ["Video.X265.Hareket"] = new("x265 · Hareket arama yöntemi"),
            ["Video.X265.AltPiksel"] = new("x265 · Alt piksel inceltme (subme)"),
            ["Video.X265.AramaAraligi"] = new("x265 · Hareket aralığı (merange)"),
            ["Video.X265.Rd"] = new("x265 · Hareket ve kalite analizi (RD)"),
            ["Video.X265.AqModu"] = new("x265 · Uyarlamalı niceleme (AQ modu)"),
            ["Video.X265.AqGucu"] = new("x265 · AQ gücü"),
            ["Video.X265.PsyRd"] = new("x265 · Psy-RD"),
            ["Video.X265.PsyRdoq"] = new("x265 · Psy-RDOQ"),
            ["Video.X265.Rdoq"] = new("x265 · RDOQ seviyesi"),
            ["Video.X265.Sao"] = new("x265 · Örnek uyarlamalı ofset (SAO)"),
            ["Video.X265.LimitSao"] = new("x265 · SAO'yu sınırla (limit-sao)"),
            ["Video.X265.CuTree"] = new("x265 · CU-tree"),
            ["Video.X265.Wpp"] = new("x265 · Wavefront paralelleştirme"),
            ["Video.X265.IsParcacigi"] = new("x265 · Kare iş parçacığı"),
            ["Video.X265.Ctu"] = new("x265 · Kodlama ağacı birimi (CTU)"),
            ["Video.HevcNvenc.Mod"] = new("HEVC NVENC · Kodlama modu"),
            ["Video.HevcNvenc.OnAyar"] = new("HEVC NVENC · Hız ayarı (preset)"),
            ["Video.HevcNvenc.Ayar"] = new("HEVC NVENC · İçerik ayarı (tune)"),
            ["Video.HevcNvenc.OnBit"] = new("HEVC NVENC · 10 bit (Main 10)"),
            ["Video.HevcNvenc.Kalite"] = new("HEVC NVENC · Kalite (CRF / CQ)"),
            ["Video.HevcNvenc.Qp"] = new("HEVC NVENC · Sabit QP"),
            ["Video.HevcNvenc.BitHizi"] = new("HEVC NVENC · Hedef bit hızı (kb/s)"),
            ["Video.HevcNvenc.MaksBitHizi"] = new("HEVC NVENC · En yüksek bit hızı (kb/s)"),
            ["Video.HevcNvenc.Tampon"] = new("HEVC NVENC · VBV tamponu (kbit)"),
            ["Video.HevcNvenc.BKare"] = new("HEVC NVENC · Ardışık B-kare"),
            ["Video.HevcNvenc.IleriBakis"] = new("HEVC NVENC · İleri bakış (kare)"),
            ["Video.HevcNvenc.CokGecis"] = new("HEVC NVENC · Çok geçişli analiz"),
            ["Video.HevcNvenc.UzamsalAq"] = new("HEVC NVENC · Uzamsal AQ"),
            ["Video.HevcNvenc.ZamansalAq"] = new("HEVC NVENC · Zamansal AQ"),
            ["Video.HevcNvenc.AqGucu"] = new("HEVC NVENC · Uzamsal AQ gücü"),
            ["Video.HevcNvenc.BRef"] = new("HEVC NVENC · B-kare referans modu"),
            ["Video.HevcNvenc.UyarlamaliB"] = new("HEVC NVENC · Uyarlamalı B-kare"),
            ["Video.HevcNvenc.Duzey"] = new("HEVC NVENC · HEVC seviyesi"),
            ["Video.HevcNvenc.Katman"] = new("HEVC NVENC · HEVC katmanı (tier)"),
            ["Video.HevcNvenc.SikiGop"] = new("HEVC NVENC · GOP bit hızını dengele"),

            ["Video.X264.DilimBayt"] = new("x264 · En büyük dilim (bayt)"),
            ["Video.Nvenc.SikiGop"] = new("NVENC · GOP bit hızını dengele"),

            ["Video.HevcNvenc.IleriBakisSeviyesi"] = new("HEVC NVENC · İleri bakış seviyesi"),
            ["Video.Nvenc.IleriBakisSeviyesi"] = new("NVENC · İleri bakış seviyesi"),

            ["Video.X264.CrfTavani"] = new("x264 · CRF üst sınırı (VBV)"),
            ["Video.Nvenc.QpMin"] = new("NVENC · En küçük QP"),
            ["Video.Nvenc.QpMax"] = new("NVENC · En büyük QP"),
            ["Video.Nvenc.CbQpOfseti"] = new("NVENC · Mavi renk farkı QP ofseti (Cb)"),
            ["Video.Nvenc.CrQpOfseti"] = new("NVENC · Kırmızı renk farkı QP ofseti (Cr)"),
            ["Video.X265.QpMin"] = new("x265 · En küçük QP"),
            ["Video.X265.QpMax"] = new("x265 · En büyük QP"),
            ["Video.X265.CbQpOfseti"] = new("x265 · Mavi renk farkı QP ofseti (Cb)"),
            ["Video.X265.CrQpOfseti"] = new("x265 · Kırmızı renk farkı QP ofseti (Cr)"),
            ["Video.X265.UyarlamaliB"] = new("x265 · Uyarlamalı B-kare seçimi"),
            ["Video.X265.BPiramit"] = new("x265 · B-karelerini referans olarak kullan"),
            ["Video.X265.AgirlikliP"] = new("x265 · P-karelerinde ağırlıklı tahmin"),
            ["Video.X265.AgirlikliB"] = new("x265 · B-karelerinde ağırlıklı tahmin"),
            ["Video.HevcNvenc.QpMin"] = new("HEVC NVENC · En küçük QP"),
            ["Video.HevcNvenc.QpMax"] = new("HEVC NVENC · En büyük QP"),
            ["Video.HevcNvenc.CbQpOfseti"] = new("HEVC NVENC · Mavi renk farkı QP ofseti (Cb)"),
            ["Video.HevcNvenc.CrQpOfseti"] = new("HEVC NVENC · Kırmızı renk farkı QP ofseti (Cr)"),
            ["Video.X265.Deblock"] = new("x265 · Blok kenarı filtresi"),
            ["Video.X265.DeblockTc"] = new("x265 · Filtre gücü ofseti (tC)"),
            ["Video.X265.DeblockBeta"] = new("x265 · Filtre eşiği ofseti (beta)"),
            ["Video.HevcNvenc.Referans"] = new("HEVC NVENC · Referans kare sayısı"),
            // Ses
            ["Ses.Kaynak"] = new("Ses · Kaynak", Secenekler.SesKaynaklari),
            ["Ses.Gecikme"] = new("Ses · Gecikme (ms)"),
            ["Ses.Seviye"] = new("Ses · Değişim (dB)"),
            ["Ses.OrnekHizi"] = new("Ses · Örnekleme hızı", Secenekler.OrnekHizlari),
            ["Ses.Kalite"] = new("Ses · Dönüşüm kalitesi", Secenekler.Kaliteler),
            ["Ses.Titresim"] = new("Ses · Titreşim", Secenekler.Titresimler),
            ["Ses.Kanal"] = new("Ses · Kanal", Secenekler.Kanallar),
            ["Ses.Kodlayici"] = new("Ses · Kodlayıcı", Secenekler.SesKodlayicilar),
            ["Ses.WavBit"] = new("Ses · WAV bit derinliği", Secenekler.WavBitleri),
            ["Ses.Sinirlayici"] = new("Ses · Tepe sınırlayıcı"),
            ["Ses.SinirlayiciTavan"] = new("Ses · Tavan (dB)"),
            ["Ses.Esitleme"] = new("Ses · LUFS eşitleme"),
            ["Ses.EsitlemeHedef"] = new("Ses · Hedef (LUFS)"),
            ["Ses.EsitlemeYonu"] = new("Ses · Eşitleme yönü", Secenekler.EsitlemeYonleri),

            // FDK AAC
            ["Ses.Fdk.Profil"] = new("FDK AAC · Profil", Secenekler.FdkProfiller),
            ["Ses.Fdk.Mod"] = new("FDK AAC · Kodlama modu", Secenekler.FdkModlari),
            ["Ses.Fdk.BitHizi"] = new("FDK AAC · Bit hızı (kb/s)"),
            ["Ses.Fdk.Kesim"] = new("FDK AAC · Kesim frekansı (Hz)"),
            ["Ses.Fdk.Afterburner"] = new("FDK AAC · Afterburner"),
            ["Ses.Fdk.Sinyal"] = new("FDK AAC · Sinyal", Secenekler.FdkSinyaller),
            ["Ses.Fdk.DrcProfili"] = new("FDK AAC · DRC profili", Secenekler.DrcProfilleri),
            ["Ses.Fdk.SikistirmaProfili"] = new("FDK AAC · Sıkıştırma profili", Secenekler.DrcProfilleri),
            ["Ses.Fdk.DrcHedef"] = new("FDK AAC · DRC hedef seviyesi (dB)", Bos: "yok"),
            ["Ses.Fdk.SikistirmaHedef"] = new("FDK AAC · Sıkıştırma hedef seviyesi (dB)", Bos: "yok"),
            ["Ses.Fdk.ProgramSeviyesi"] = new("FDK AAC · Program referans seviyesi (dB)", Bos: "yok"),

            // Anahtar kare
            ["AnahtarKare.Birim"] = new("Anahtar kare · Birim", Secenekler.AralikBirimleri),
            ["AnahtarKare.EnBuyuk"] = new("Anahtar kare · En fazla", Bos: "kodlayıcının"),
            ["AnahtarKare.EnKucuk"] = new("Anahtar kare · En az", Bos: "kodlayıcının"),
            ["AnahtarKare.SahneDegisimi"] = new("Anahtar kare · Sahne eşiği", Bos: "kodlayıcının"),
            ["AnahtarKare.AcikGop"] = new("Anahtar kare · Açık GOP"),
            ["AnahtarKare.IntraYenileme"] = new("Anahtar kare · İntra yenileme"),
        };

        // x264 (boş kutu: hız ayarının değeri)
        foreach (var (ad, tanim) in new (string, Tanim)[]
                 {
                     ("OnAyar", new("Hız ayarı (preset)", Secenekler.X264OnAyarlar)),
                     ("Ayar", new("Ayar (tune)", Secenekler.X264Ayarlar)),
                     ("Profil", new("Profil", Secenekler.X264Profiller)),
                     ("Seviye", new("Seviye", Secenekler.Seviyeler)),
                     ("Mod", new("Kodlama modu", Secenekler.X264Modlari)),
                     ("Crf", new("CRF")),
                     ("Qp", new("QP")),
                     ("BitHizi", new("Bit hızı (kb/s)")),
                     ("HizliIlkGecis", new("Hızlı ilk geçiş")),
                     ("IsParcacigi", new("İş parçacığı")),
                     ("IleriBakisIsParcacigi", new("İleri bakış iş parçacığı")),
                     ("Me", new("Hareket arama (me)", Secenekler.HareketArama)),
                     ("MeAraligi", new("Arama aralığı (merange)")),
                     ("AltPiksel", new("Alt piksel inceltme (subme)", Secenekler.AltPikseller)),
                     ("DogrudanMv", new("Doğrudan MV tahmini (direct)", Secenekler.DogrudanMvler)),
                     ("AgirlikliP", new("Ağırlıklı P tahmini (weightp)", Secenekler.AgirlikliPler)),
                     ("AgirlikliB", new("Ağırlıklı B tahmini (weightb)")),
                     ("KarisikRef", new("Karışık referans (mixed-refs)")),
                     ("KromaMe", new("Kroma hareket tahmini (chroma-me)")),
                     ("Ref", new("Referans kare (ref)")),
                     ("BKare", new("B-kare (bframes)")),
                     ("BSapma", new("B-kare sapması (b-bias)")),
                     ("BUyarlamali", new("Uyarlamalı B-kare (b-adapt)", Secenekler.BUyarlamalilar)),
                     ("BPiramit", new("B-piramit (b-pyramid)", Secenekler.BPiramitler)),
                     ("IleriBakis", new("Önden bakış (rc-lookahead)")),
                     ("Dilim", new("Dilim sayısı (slices)")),
                     ("Deblock", new("Bloklaşma giderici (deblock)")),
                     ("DeblockAlfa", new("Bloklaşma giderici gücü (alfa)")),
                     ("DeblockBeta", new("Bloklaşma giderici eşiği (beta)")),
                     ("Cabac", new("CABAC")),
                     ("Gecmeli", new("Geçmeli kodlama (interlaced)")),
                     ("Bolumler", new("Bölümler (partitions)", Secenekler.Bolumler)),
                     ("Dct8x8", new("8x8 DCT")),
                     ("Trellis", new("Trellis niceleme", Secenekler.Trellisler)),
                     ("PsyRd", new("Psy-RD")),
                     ("PsyTrellis", new("Psy-Trellis")),
                     ("Psy", new("Psikogörsel iyileştirme (psy)")),
                     ("OluBolgeInter", new("Ölü bölge (inter)")),
                     ("OluBolgeIntra", new("Ölü bölge (intra)")),
                     ("GurultuAzaltma", new("Gürültü azaltma (nr)")),
                     ("MbAgaci", new("Makro blok ağacı (mbtree)")),
                     ("HizliPAtlama", new("Hızlı P atlama (fast-pskip)")),
                     ("DctSeyreltme", new("DCT seyreltme (dct-decimate)")),
                     ("QpMin", new("En küçük QP (qpmin)")),
                     ("QpMax", new("En büyük QP (qpmax)")),
                     ("QpAdim", new("En büyük QP adımı (qpstep)")),
                     ("IpOrani", new("I/P oranı (ipratio)")),
                     ("PbOrani", new("P/B oranı (pbratio)")),
                     ("KromaQpOfseti", new("Kroma QP ofseti")),
                     ("Qcomp", new("QP sıkıştırma (qcomp)")),
                     ("CplxBlur", new("Karmaşıklık bulanıklığı (cplxblur)")),
                     ("QBlur", new("QP bulanıklığı (qblur)")),
                     ("Cqm", new("Niceleme matrisi (cqm)", Secenekler.Cqmler)),
                     ("AqModu", new("Uyarlamalı niceleme (aq-mode)", Secenekler.AqModlari)),
                     ("AqGucu", new("AQ gücü")),
                     ("VbvMaks", new("En yüksek bit hızı (kb/s)", Bos: "yok")),
                     ("VbvTampon", new("Tampon boyutu (kb)", Bos: "yok")),
                     ("VbvBaslangic", new("Tampon başlangıç doluluğu (vbv-init)")),
                     ("NalHrd", new("NAL HRD", Secenekler.NalHrdler)),
                     ("Dolgu", new("Dolgu (filler)")),
                     ("Aud", new("Erişim birimi ayracı (aud)")),
                     ("PicStruct", new("Resim yapısı bilgisi (pic-struct)")),
                     ("BlurayUyumlu", new("Blu-ray uyumlu")),
                     ("KisitliIntra", new("Kısıtlı intra tahmini")),
                     ("EkParametreler", new("Ek parametreler", Bos: "yok")),
                 })
        {
            t["Video.X264." + ad] = tanim with { Ad = "x264 · " + tanim.Ad, Bos = tanim.Bos ?? "hız ayarının" };
        }

        // NVENC (boş kutu: ön ayarın / kartın değeri)
        foreach (var (ad, tanim) in new (string, Tanim)[]
                 {
                     ("OnAyar", new("Hız ayarı (preset)", Secenekler.NvencOnAyarlar)),
                     ("Ayar", new("Ayar (tune)", Secenekler.NvencAyarlar)),
                     ("Profil", new("Profil", Secenekler.NvencProfiller)),
                     ("Seviye", new("Seviye", Secenekler.Seviyeler)),
                     ("Mod", new("Kodlama modu", Secenekler.NvencModlari)),
                     ("Cq", new("CQ")),
                     ("Qp", new("QP")),
                     ("BitHizi", new("Bit hızı (kb/s)")),
                     ("MaksBitHizi", new("En yüksek bit hızı (kb/s)", Bos: "yok")),
                     ("Tampon", new("Tampon boyutu (kb)", Bos: "bit hızı kadar")),
                     ("CokGecis", new("Çok geçiş (multipass)", Secenekler.CokGecisler)),
                     ("IleriBakis", new("Önden bakış (rc-lookahead)")),
                     ("UzamsalAq", new("Uzamsal AQ")),
                     ("AqGucu", new("AQ gücü")),
                     ("ZamansalAq", new("Zamansal AQ")),
                     ("BKare", new("Ardışık B-kare (bf)")),
                     ("BRefModu", new("B-kare referans modu", Secenekler.BRefModlari)),
                     ("UyarlamaliB", new("Uyarlamalı B-kare")),
                     ("Ref", new("Referans kare (refs)")),
                     ("AgirlikliTahmin", new("Ağırlıklı tahmin")),
                     ("Kodlama", new("Entropi kodlama", Secenekler.Kodlamalar)),
                     ("GpuCozme", new("Ekran kartıyla çözme (NVDEC)")),
                     ("EkParametreler", new("Ek parametreler", Bos: "yok")),
                 })
        {
            t["Video.Nvenc." + ad] = tanim with { Ad = "NVENC · " + tanim.Ad, Bos = tanim.Bos ?? "ön ayarın" };
        }

        return t;
    }

    /// <summary>
    /// <paramref name="simdi"/> ile <paramref name="diger"/>'in farkları, ayar dosyasındaki sırayla (video, ses, anahtar
    /// kare). Aynıysa boş.
    /// </summary>
    public static List<AyarFarki> Bul(ProfilAyarlari simdi, ProfilAyarlari diger) =>
        BulMetinden(AyarDosyasi.Yaz(simdi), AyarDosyasi.Yaz(diger));

    /// <summary>İki ayarın farkları, ayar dosyasındaki metinlerinden (denemelerde: türlere çevrilemeyen değerler için de).</summary>
    public static List<AyarFarki> BulMetinden(string simdi, string diger)
    {
        var liste = new List<AyarFarki>();
        Karsilastir(JsonNode.Parse(simdi), JsonNode.Parse(diger), string.Empty, liste);
        return liste;
    }

    /// <summary>Ayarın arayüzdeki adı tanımlı mı (denemelerde: her ayarın fark listesinde bir adı olmalı).</summary>
    public static bool AdiVar(string yol) => Tanimlar.ContainsKey(yol);

    private static void Karsilastir(JsonNode? a, JsonNode? b, string yol, List<AyarFarki> liste)
    {
        if (a is JsonObject oa && b is JsonObject ob)
        {
            var adlar = oa.Select(p => p.Key).Concat(ob.Select(p => p.Key)).Distinct(StringComparer.Ordinal);
            foreach (var ad in adlar)
            {
                // Ayar dosyasının biçim sürümü ayar değildir.
                if ((yol.Length == 0 && ad == nameof(ProfilAyarlari.Surum)) ||
                    (yol == "Video" && ad is ("Hevc10Bit" or "HevcKalite") && oa.ContainsKey("X265") && ob.ContainsKey("X265")))
                {
                    continue;
                }

                Karsilastir(oa[ad], ob[ad], yol.Length == 0 ? ad : yol + "." + ad, liste);
            }

            return;
        }

        if ((a?.ToJsonString() ?? "null") == (b?.ToJsonString() ?? "null"))
        {
            return;
        }

        Tanimlar.TryGetValue(yol, out var t);
        liste.Add(new AyarFarki(yol, t?.Ad ?? yol, Deger(a, t), Deger(b, t)));
    }

    /// <summary>Değerin arayüzdeki yazılışı.</summary>
    private static string Deger(JsonNode? d, Tanim? t)
    {
        if (d is null || d.GetValueKind() == JsonValueKind.Null)
        {
            return t?.Liste?.FirstOrDefault(s => s.Deger is null || ReferenceEquals(s.Deger, O))?.Ad ?? t?.Bos ?? "boş";
        }

        switch (d.GetValueKind())
        {
            case JsonValueKind.True:
                return "açık";
            case JsonValueKind.False:
                return "kapalı";
            case JsonValueKind.Number:
                var sayi = d.GetValue<double>();
                if (t?.Liste?.FirstOrDefault(s => s.Deger is IConvertible c and not string && !ReferenceEquals(s.Deger, O)
                        && Convert.ToDouble(c, CultureInfo.InvariantCulture) == sayi) is { } ns)
                {
                    return ns.Ad;
                }

                // Kutulardaki gibi (binlik ayırıcısız, Türkçe ondalık): 8000, -2,5.
                return sayi.ToString("0.###", Tr);
            case JsonValueKind.String:
                var metin = d.GetValue<string>();
                if (t?.Liste?.FirstOrDefault(s => s.Deger is not null && !ReferenceEquals(s.Deger, O)
                        && string.Equals(Convert.ToString(s.Deger, CultureInfo.InvariantCulture), metin, StringComparison.Ordinal)) is { } ss)
                {
                    return ss.Ad;
                }

                return metin.Length == 0 ? t?.Bos ?? "boş" : metin;
            default:
                return d.ToJsonString();
        }
    }
}
