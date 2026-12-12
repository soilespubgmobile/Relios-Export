using System.Globalization;
using System.Text.Json;
using ReliosExport.Core;
using ReliosExport.Core.Ayarlar;

/// <summary>
/// 0.24.0: TikTok fabrika ayarı x265 (slow, CRF 24, en yüksek 6000 kb/s, tampon 12000 kb, ileri bakış 60, limit-sao) + FDK AAC 128 kb/s
/// 48 kHz, LUFS iki yön; 0.23.9'un TikTok ayarı dondurulmuş (<see cref="Varsayilanlar.TikTok0230"/>); ayar sürümü 15 geçişi;
/// limit-sao alanı; x265'te boyut tahmini ("tahmini"); 0.23.9'un fabrika ayarlarıyla bayt karşılaştırması (Referans0239/:
/// 0.23.9'un kendi AyarDosyasi.Yaz çıktısı, gömülü kaynak).
/// </summary>
internal static partial class BirimKontrol
{
    /// <summary>Referans0239/&lt;ad&gt;.json (gömülü kaynak; satır sonları \n).</summary>
    private static string Referans0239(string ad)
    {
        using var akis = typeof(BirimKontrol).Assembly.GetManifestResourceStream("Referans0239." + ad + ".json")
            ?? throw new InvalidOperationException("Referans0239/" + ad + ".json Smoke'a gömülü değil.");
        using var okuyucu = new StreamReader(akis);
        return okuyucu.ReadToEnd().Replace("\r\n", "\n").TrimEnd('\n');
    }

    private static void TikTok0240()
    {
        Console.WriteLine();
        Console.WriteLine("--- 0.24.0: TikTok fabrika ayarı (x265, AAC 48 kHz, iki yön), 0.23.9'un ayarları, ayar sürümü 15, limit-sao");
        static string Json<T>(T x) => JsonSerializer.Serialize(x, AyarDosyasi.Secenekler);
        static string Bos(object? x) => x?.ToString() ?? "boş";
        static string Yaz(ProfilAyarlari a) => AyarDosyasi.Yaz(a).Replace("\r\n", "\n");
        static ProfilAyarlari RefOku(string ad) => AyarDosyasi.Oku(Referans0239(ad))
            ?? throw new InvalidOperationException("Referans0239/" + ad + ".json okunamadı.");
        var inv = CultureInfo.InvariantCulture;

        // 1) Fabrika ayarının değerleri.
        var tt = Varsayilanlar.TikTok();
        var eski = Varsayilanlar.TikTok0230();
        Kontrol("TikTok: kodlayıcı x265 (HEVC)", "X265 True", $"{tt.Video.Kodlayici} {tt.Video.Hevc}");
        var beklenenX265 = new X265Ayarlari
        {
            Mod = HevcModu.Kalite, OnAyar = "slow", Kalite = 24, MaksBitHizi = 6000, Tampon = 12000, IleriBakis = 60, LimitSao = true,
        };
        Kontrol("TikTok: x265 slow, CRF 24, en yüksek 6000 kb/s, tampon 12000 kb, ileri bakış 60, limit-sao; gerisi x265'in (SAO açık, 8 bit Main, B-kare, kare iş parçacığı işlemciye göre)",
            Json(beklenenX265), Json(tt.Video.X265));
        Kontrol("TikTok: SAO boş (x265'in: açık), limit-sao açık, kare iş parçacığı boş, 8 bit, ince ayar yok", "boş True boş False ",
            $"{Bos(tt.Video.X265.Sao)} {Bos(tt.Video.X265.LimitSao)} {Bos(tt.Video.X265.IsParcacigi)} {tt.Video.X265.OnBit} {tt.Video.X265.Ayar}");
        var yalnizFark = AyarDosyasi.Kopyala(tt);
        yalnizFark.Video.Kodlayici = eski.Video.Kodlayici;
        yalnizFark.Video.X265 = AyarDosyasi.Kopyala(eski.Video.X265);
        yalnizFark.Ses = AyarDosyasi.Kopyala(eski.Ses);
        Kontrol("TikTok: 0.23.9'dan farkı yalnızca kodlayıcı, x265 bölümü ve ses (x264, NVENC, HEVC NVENC, boyut, anahtar kare aynı)",
            Yaz(eski), Yaz(yalnizFark));
        Kontrol("TikTok: boyut ve kare hızı kaynakla aynı, MOV", "Kaynak Kaynak Mov .mov",
            $"{tt.Video.Cozunurluk} {tt.Video.KareHiziModu} {tt.Video.Kap} {tt.Uzanti}");
        Kontrol("TikTok anahtar kare aralığında hedef 10 sn, en az ve sahne eşiği x265'in, kapalı GOP", "Saniye 10 boş boş False",
            $"{tt.AnahtarKare.Birim} {tt.AnahtarKare.EnBuyuk} {Bos(tt.AnahtarKare.EnKucuk)} {Bos(tt.AnahtarKare.SahneDegisimi)} {tt.AnahtarKare.AcikGop}");

        // 2) Ses: FDK AAC-LC 128 kb/s 48 kHz, eşitleme -14 iki yön, tepe -1.
        var s = tt.Ses;
        Kontrol("TikTok sesi: FDK AAC, 16 bit, 48 kHz, en yüksek dönüşüm, üçgen titreşim", "FdkAac Bit16 48000 EnYuksek Ucgen",
            $"{s.Kodlayici} {s.WavBit} {s.OrnekHizi} {s.Kalite} {s.Titresim}");
        Kontrol("TikTok sesi: AAC-LC CBR 128 kb/s, afterburner açık", "aac_low Cbr 128 True",
            $"{s.Fdk.Profil} {s.Fdk.Mod} {s.Fdk.BitHizi} {s.Fdk.Afterburner}");
        Kontrol("TikTok sesi: LUFS eşitleme açık, -14, iki yön; sınırlayıcı açık, -1 dB", "True -14 IkiYon True -1",
            string.Create(inv, $"{s.Esitleme} {s.EsitlemeHedef} {s.EsitlemeYonu} {s.Sinirlayici} {s.SinirlayiciTavan}"));
        var sesFark = AyarDosyasi.Kopyala(s);
        sesFark.OrnekHizi = eski.Ses.OrnekHizi;
        sesFark.EsitlemeYonu = eski.Ses.EsitlemeYonu;
        Kontrol("TikTok sesi: 0.23.9'dan farkı yalnızca örnekleme hızı (44,1 → 48 kHz) ve eşitleme yönü", Json(eski.Ses), Json(sesFark));

        // 3) x265 komutu (HevcSecenekleri: hevc.exe'ye giden ayarlar).
        static string Hevc(ProfilAyarlari a, double fps) => " " + string.Join(' ', HevcSecenekleri.Olustur(a, fps, null)) + " ";
        var h60 = Hevc(tt, 60);
        Iceriyor("TikTok x265 komutu (60 fps)", h60,
            " -c:v libx265 -preset slow -profile:v main -pix_fmt yuv420p -crf 24 -maxrate 6000k -bufsize 12000k -g 600 ");
        Iceriyor("TikTok x265 parametreleri: yalnızca ileri bakış 60, limit-sao ve kapalı GOP", h60, " -x265-params rc-lookahead=60:limit-sao=1:open-gop=0 ");
        Iceriyor("TikTok x265: renk etiketleri BT.709 sınırlı aralık", h60, " -colorspace bt709 -color_range tv -color_primaries bt709 -color_trc bt709 ");
        Icermiyor("TikTok x265: SAO x265'in (sao= yazılmaz)", h60, "params sao=");
        Icermiyor("TikTok x265: SAO x265'in (:sao= yazılmaz)", h60, ":sao=");
        foreach (var yok in new[] { "frame-threads", "bframes", "-keyint_min", "-tune", "scenecut", "pools", "main10" })
        {
            Icermiyor("TikTok x265: yazılmaz: " + yok, h60, yok);
        }

        Iceriyor("TikTok x265 (29,97 fps): anahtar kare en çok 300", Hevc(tt, 30000.0 / 1001), " -g 300 ");
        var saoKapali = Varsayilanlar.TikTok();
        saoKapali.Video.X265.Sao = false;
        var hk = Hevc(saoKapali, 60);
        Iceriyor("SAO kapalı + limit-sao seçili: yalnızca sao=0", hk, " -x265-params rc-lookahead=60:sao=0:open-gop=0 ");
        Icermiyor("SAO kapalı: limit-sao komuta yazılmaz", hk, "limit-sao");
        Kontrol("SAO kapalı: limit-sao seçimi ayarda kalır (SAO açılınca geri gelir)", "True", Bos(saoKapali.Video.X265.LimitSao));
        var saoAcik = Varsayilanlar.TikTok();
        saoAcik.Video.X265.Sao = true;
        Iceriyor("SAO açık + limit-sao", Hevc(saoAcik, 60), " -x265-params rc-lookahead=60:sao=1:limit-sao=1:open-gop=0 ");
        var limitYok = Varsayilanlar.TikTok();
        limitYok.Video.X265.LimitSao = null;
        Icermiyor("limit-sao boş: yazılmaz (x265'in: kapalı)", Hevc(limitYok, 60), "limit-sao");
        var limitKapali = Varsayilanlar.TikTok();
        limitKapali.Video.X265.LimitSao = false;
        Iceriyor("limit-sao kapalı: limit-sao=0", Hevc(limitKapali, 60), " -x265-params rc-lookahead=60:limit-sao=0:open-gop=0 ");
        var nvencHevc = Varsayilanlar.TikTok();
        nvencHevc.Video.Kodlayici = VideoKodlayici.HevcNvenc;
        Icermiyor("HEVC NVENC: limit-sao yok (x265'in ayarı)", Hevc(nvencHevc, 60), "limit-sao");

        // HEVC motoruna giden görüntünün süzgeçleri x264'ünkiyle aynı (renk, HDR → SDR, boyut aynı zincir).
        var sdr = new MediaInfo(1920, 1080, 1, 1, 0, 10, true, 60, "bt709", "bt709", "tv") { VideoCodec = "h264", VideoProfil = "High", VideoSeviye = 42 };
        Kontrol("TikTok (x265): görüntünün süzgeçleri 0.23.9'unkiyle (x264) aynı", string.Join(',', ArgsBuilder.VideoFiltreleri(eski, sdr)),
            string.Join(',', ArgsBuilder.VideoFiltreleri(tt, sdr)));

        // 4) Ayar dosyası: limit-sao boşken yazılmaz (0.23.9'un yazdığı biçim değişmez); gidiş-dönüş aynı.
        Icermiyor("Ayar dosyası: limit-sao boşken yazılmaz", Yaz(limitYok), "LimitSao");
        Iceriyor("Ayar dosyası: limit-sao açıkken yazılır", Yaz(tt), "\"LimitSao\": true");
        Kontrol("Ayar dosyası: TikTok gidiş-dönüş aynı", Yaz(tt), Yaz(AyarDosyasi.Oku(AyarDosyasi.Yaz(tt))!));
        Kontrol("Ayar dosyası: limit-sao kapalı gidiş-dönüş", "False", Bos(AyarDosyasi.Oku(AyarDosyasi.Yaz(limitKapali))!.Video.X265.LimitSao));

        // 5) 0.23.9'un fabrika ayarları (kendi çıktısı) ile bayt karşılaştırması: yalnızca sürüm 14 → 15.
        foreach (var (ad, a) in new[] { ("TikTok", Varsayilanlar.TikTok0230()), ("Instagram", Varsayilanlar.Instagram()), ("YouTube", Varsayilanlar.YouTube()) })
        {
            var beklenen = Referans0239(ad).Replace("\"Surum\": 14,", "\"Surum\": " + ProfilAyarlari.GuncelSurum.ToString(inv) + ",");
            Kontrol($"0.23.9'un {ad} fabrika ayarı ile bayt bayt aynı (yalnızca sürüm)", beklenen, Yaz(a));
        }

        // 6) Ayar sürümü 15 geçişi (kayıtlı profil; görüntü ve ses ayrı ayrı).
        static ProfilAyarlari Gec(ProfilAyarlari p, ExportProfileId id = ExportProfileId.TikTok)
        {
            var ayar = new AppSettings();
            ayar.Profiller[id] = p;
            return ayar.ProfilAyari(id);
        }

        var g = Gec(RefOku("TikTok"));
        Kontrol("Sürüm 14 → 15: 0.23.9'un değiştirilmemiş TikTok ayarı 0.24.0'ın fabrika ayarı olur (bayt bayt)", Yaz(tt), Yaz(g));
        Kontrol("Sürüm 14 → 15: sürüm", ProfilAyarlari.GuncelSurum.ToString(inv), g.Surum.ToString(inv));
        var kCrf = RefOku("TikTok");
        kCrf.Video.X264.Crf = 22;
        var gCrf = Gec(kCrf);
        Kontrol("Sürüm 14 → 15: kendi CRF'si (22) varsa görüntü olduğu gibi kalır", "X264 22", $"{gCrf.Video.Kodlayici} {gCrf.Video.X264.Crf}");
        Kontrol("Sürüm 14 → 15: kendi CRF'si varsa da değiştirilmemiş ses yeni olur", Json(tt.Ses), Json(gCrf.Ses));
        var kHedef = RefOku("TikTok");
        kHedef.Ses.EsitlemeHedef = -16;
        var gHedef = Gec(kHedef);
        Kontrol("Sürüm 14 → 15: kendi LUFS hedefi (-16) varsa ses olduğu gibi kalır", "44100 -16 YalnizcaYukselt",
            string.Create(inv, $"{gHedef.Ses.OrnekHizi} {gHedef.Ses.EsitlemeHedef} {gHedef.Ses.EsitlemeYonu}"));
        Kontrol("Sürüm 14 → 15: kendi sesi varsa da değiştirilmemiş görüntü yeni olur", Json(tt.Video), Json(gHedef.Video));
        var kBit = RefOku("TikTok");
        kBit.Ses.Fdk.BitHizi = 192;
        var gBit = Gec(kBit);
        Kontrol("Sürüm 14 → 15: kendi ses bit hızı (192 kb/s) varsa ses olduğu gibi kalır", "192 44100", $"{gBit.Ses.Fdk.BitHizi} {gBit.Ses.OrnekHizi}");
        var kNv = RefOku("TikTok");
        kNv.Video.Kodlayici = VideoKodlayici.Nvenc;
        var gNv = Gec(kNv);
        Kontrol("Sürüm 14 → 15: NVENC seçiliyse görüntü olduğu gibi kalır", "Nvenc", gNv.Video.Kodlayici.ToString());
        Kontrol("Sürüm 14 → 15: NVENC seçiliyse de değiştirilmemiş ses yeni olur", Json(tt.Ses), Json(gNv.Ses));
        var kAk = RefOku("TikTok");
        kAk.AnahtarKare.EnBuyuk = 5;
        var gAk = Gec(kAk);
        Kontrol("Sürüm 14 → 15: kendi anahtar karesi (5 sn) kalır; görüntü ve ses yeni olur", "5 True True",
            $"{gAk.AnahtarKare.EnBuyuk} {Json(gAk.Video) == Json(tt.Video)} {Json(gAk.Ses) == Json(tt.Ses)}");

        var onAyar = new AppSettings().OnAyariYukle(ExportProfileId.TikTok, RefOku("TikTok"));
        Kontrol("Sürüm 14 ön ayar (\"TikTok x264 (önceki)\"): olduğu gibi yüklenir (x264, 44,1 kHz, yalnızca yükselt)",
            "X264 44100 YalnizcaYukselt", $"{onAyar.Video.Kodlayici} {onAyar.Ses.OrnekHizi} {onAyar.Ses.EsitlemeYonu}");
        Kontrol("Sürüm 14 ön ayar: 0.23.9'un TikTok fabrika ayarıyla bayt bayt aynı (yalnızca sürüm)", Yaz(eski), Yaz(onAyar));
        var kv = new AppSettings();
        kv.KendiVarsayilaniKaydet(ExportProfileId.TikTok, RefOku("TikTok"), DateTimeOffset.UnixEpoch);
        var kvA = kv.Varsayilan(ExportProfileId.TikTok);
        Kontrol("Sürüm 14 kendi varsayılan: olduğu gibi (x264, 44,1 kHz)", "X264 44100", $"{kvA.Video.Kodlayici} {kvA.Ses.OrnekHizi}");
        var fb = new AppSettings();
        fb.FabrikaAyarlari[ExportProfileId.TikTok] = new KendiVarsayilan { Zaman = DateTimeOffset.UnixEpoch, Ayarlar = RefOku("TikTok") };
        var fbA = fb.Fabrika(ExportProfileId.TikTok);
        Kontrol("Sürüm 14 kayıtlı fabrika ayarı: olduğu gibi (x264, 44,1 kHz)", "X264 44100", $"{fbA.Video.Kodlayici} {fbA.Ses.OrnekHizi}");
        Kontrol("Kayıt yoksa TikTok fabrika ayarı (0.24.0)", Yaz(tt), Yaz(new AppSettings().ProfilAyari(ExportProfileId.TikTok)));
        foreach (var (ad, id) in new[] { ("Instagram", ExportProfileId.Instagram), ("YouTube", ExportProfileId.YouTube) })
        {
            var bek = RefOku(ad);
            bek.Surum = ProfilAyarlari.GuncelSurum;
            Kontrol($"Sürüm 14 → 15: {ad} değişmez (yalnızca sürüm)", Yaz(bek), Yaz(Gec(RefOku(ad), id)));
        }

        var gelecek = RefOku("TikTok");
        gelecek.Surum = ProfilAyarlari.GuncelSurum + 1;
        Kontrol("Bilinmeyen gelecek sürüm: TikTok fabrika ayarı", Yaz(tt), Yaz(Gec(gelecek)));

        // 7) Boyut tahmini: x265 CRF + en yüksek bit hızında "tahmini" (en yüksek bit hızı × süre; "en çok" değil: x265'in
        // VBV'si kesin sınır değil, Codex 11 Aralık). En yüksek QP x265'inkinden (51) düşükse tahmin yok.
        var m = new MediaInfo(1080, 1920, 1, 1, 0, 60, true, 60, "bt709", "bt709", "tv")
        {
            SesAkislari = [new SesAkisi(1, "aac", 44100, 2, null, 128)],
        };
        static string Tahmin(ProfilAyarlari a, MediaInfo mi) => BoyutTahmini.Hesapla(a, mi, ArgsBuilder.SesSec(a.Ses, mi, "YOK.mp4"))?.Metin ?? "yok";
        // (6000 + 128) × 60 = 367 680 kbit = 45 960 000 bayt = 46,0 MB (0.24.0'ın ilk hâli tamponla "en çok 47,3 MB")
        Kontrol("TikTok (x265) 60 sn 1080×1920 60 fps: tahmini (en yüksek bit hızı × süre)", "tahmini 46,0 MB", Tahmin(tt, m));
        // 5 sn: (6000 + 128) × 5 = 30 640 kbit = 3 830 000 bayt = 3,8 MB (tampon sayılmaz)
        Kontrol("TikTok (x265) 5 sn: tampon sayılmaz", "tahmini 3,8 MB", Tahmin(tt, m with { DurationSeconds = 5 }));
        var tamponsuz = Varsayilanlar.TikTok();
        tamponsuz.Video.X265.Tampon = null;
        Kontrol("TikTok (x265), tampon boş: aynı tahmin", "tahmini 46,0 MB", Tahmin(tamponsuz, m));
        var qp19 = Varsayilanlar.TikTok();
        qp19.Video.X265.QpMax = 19;
        Kontrol("TikTok (x265), en yüksek QP 19: tahmin yok", "yok", Tahmin(qp19, m));
        var qp30 = Varsayilanlar.TikTok();
        qp30.Video.X265.QpMax = 30;
        Kontrol("TikTok (x265), en yüksek QP 30: tahmin yok (x265 bit hızını indiremeyebilir)", "yok", Tahmin(qp30, m));
        var qp51 = Varsayilanlar.TikTok();
        qp51.Video.X265.QpMax = 51;
        Kontrol("TikTok (x265), en yüksek QP 51 (x265'in sınırı): tahmin", "tahmini 46,0 MB", Tahmin(qp51, m));
        Kontrol("TikTok (x265): tahmin türü Yaklasik", "Yaklasik",
            BoyutTahmini.Hesapla(tt, m, ArgsBuilder.SesSec(tt.Ses, m, "YOK.mp4"))?.Tur.ToString() ?? "yok");
        Kontrol("TikTok (x265), 3840×2160 60 fps: en yüksek bit hızı en yüksek QP'nin harcadığından az, tahmin yok", "yok",
            Tahmin(tt, m with { Width = 3840, Height = 2160 }));
        var sinirsiz = Varsayilanlar.TikTok();
        sinirsiz.Video.X265.MaksBitHizi = null;
        sinirsiz.Video.X265.Tampon = null;
        Kontrol("x265 CRF, üst sınır yok: tahmin yok", "yok", Tahmin(sinirsiz, m));
        Kontrol("HEVC NVENC: tahmin yok (kartın tamponu bilinmiyor)", "yok", Tahmin(nvencHevc, m));
        Kontrol("0.23.9 TikTok varsayılanı (x264) 60 sn: değişmedi", "en çok 62,3 MB", Tahmin(eski, m));
    }
}
