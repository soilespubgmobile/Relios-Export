using System.Globalization;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport.Core;

internal static class HevcSecenekleri
{
    /// <summary>
    /// x265'e verilecek kare hızı (0.24.0; "fps" parametresi): kaynak kare hızında kaynağın zamanları korunuyorsa
    /// (passthrough; <see cref="MediaInfo.KaynakZamaniKorunur"/>) karelerin çoğunun kare hızı
    /// (<see cref="KaynakZamani.TipikKareHizi"/>). x265'in hız denetimi değişken kare hızını bilmez; FFmpeg'in verdiği hız bir
    /// tahmindir (av_guess_frame_rate) ve kaynağın gerçek hızından çok uzak olabilir (ekran kaydı: kodek 30, kareler 60 fps).
    /// Izgarada, sabit kare hızı seçiliyken, başka kodlayıcıda ya da hesaplanamadıysa null (FFmpeg'in hızı: kareler zaten
    /// o hızın ızgarasında). Zamanlar ve anahtar kare aralığı değişmez (aralık <see cref="ArgsBuilder.CiktiKareHizi"/>'ndan).
    /// </summary>
    internal static string? KaynakKareHizi(ProfilAyarlari a, MediaInfo m) =>
        a.Video.Kodlayici == VideoKodlayici.X265 && a.Video.KareHiziModu == KareHiziModu.Kaynak && m.KaynakZamaniKorunur
            ? m.KaynakZamani?.TipikKareHizi
            : null;

    internal static List<string> Olustur(ProfilAyarlari a, double fps, int? hedefKbps, string? kaynakKareHizi = null)
    {
        var v = a.Video;
        bool gpu = v.Kodlayici == VideoKodlayici.HevcNvenc;
        var h = v.EtkinHevc;
        if (hedefKbps.HasValue && h.Mod == HevcModu.Kayipsiz)
            throw new InvalidOperationException("Kayıpsız HEVC için hedef boyutu 0 yap veya başka bir kodlama modu seç.");
        var mod = hedefKbps.HasValue ? HevcModu.BitHizi : h.Mod;
        int bitHizi = hedefKbps ?? h.BitHizi;
        var (gop, enAz) = AnahtarKareHesabi.Aralik(a.AnahtarKare, fps);
        List<string> args = ["-c:v", gpu ? "hevc_nvenc" : "libx265", "-preset", h.OnAyar,
            "-profile:v", h.OnBit ? "main10" : "main", "-pix_fmt", h.OnBit ? (gpu ? "p010le" : "yuv420p10le") : "yuv420p"];
        var tune = gpu && mod == HevcModu.Kayipsiz ? "lossless" : h.Ayar;
        if (!string.IsNullOrEmpty(tune)) args.AddRange(["-tune", tune]);
        void Ekle(string ad, int? sayi)
        {
            if (sayi.HasValue) args.AddRange([ad, sayi.Value.ToString(CultureInfo.InvariantCulture)]);
        }
        switch (mod)
        {
            case HevcModu.Kalite when !gpu:
                Ekle("-crf", h.Kalite);
                break;
            case HevcModu.Kayipsiz:
                if (gpu) args.AddRange(["-rc", "constqp", "-qp", "0"]);
                break;
            case HevcModu.SabitQp:
            case HevcModu.Kalite when gpu && h.Kalite == 0:
                if (gpu) args.AddRange(["-rc", "constqp"]);
                Ekle("-qp", mod == HevcModu.Kalite ? 0 : h.Qp);
                break;
            case HevcModu.Kalite:
                args.AddRange(["-rc", "vbr", "-b:v", "0"]);
                Ekle("-cq", h.Kalite);
                break;
            case HevcModu.BitHizi:
            case HevcModu.IkiGecis when !gpu:
            case HevcModu.Cbr:
                if (gpu) args.AddRange(["-rc", mod == HevcModu.Cbr ? "cbr" : "vbr"]);
                args.AddRange(["-b:v", $"{bitHizi}k"]);
                break;
            default:
                throw new InvalidOperationException("Bu kodlama modu seçili HEVC kodlayıcısıyla kullanılamıyor.");
        }

        bool sabitQp = mod is HevcModu.SabitQp or HevcModu.Kayipsiz || (gpu && mod == HevcModu.Kalite && h.Kalite == 0);
        if (!sabitQp)
        {
            int? maks = hedefKbps ?? (mod == HevcModu.Cbr ? bitHizi : h.MaksBitHizi);
            int? tampon = hedefKbps ?? h.Tampon;
            if (mod == HevcModu.Cbr) tampon ??= bitHizi * 2;
            if (!gpu && maks.HasValue) tampon ??= maks.Value * 2;
            if (tampon.HasValue && !maks.HasValue && !gpu)
            {
                if (mod == HevcModu.Kalite) throw new InvalidOperationException("x265 CRF tamponu için en yüksek bit hızını da gir.");
                maks = bitHizi;
            }
            if (maks < bitHizi && mod != HevcModu.Kalite)
                throw new InvalidOperationException("En yüksek bit hızı, hedef bit hızından küçük olamaz.");
            if (maks.HasValue) args.AddRange(["-maxrate", $"{maks}k"]);
            if (tampon.HasValue && !(gpu && mod == HevcModu.Kalite)) args.AddRange(["-bufsize", $"{tampon}k"]);
        }
        Ekle("-g", gpu ? AnahtarKareHesabi.NvidiaAraligi(a.AnahtarKare, fps, h.BKare) : gop);
        if (gpu)
        {
            var n = v.HevcNvenc;
            if (tune == "uhq" && n.BKare.HasValue && n.BKare != 4)
                throw new InvalidOperationException("NVIDIA UHQ için B-kare sayısını 4 yap veya hız ayarına bırak.");
            if (mod == HevcModu.BitHizi) ArgsBuilder.NvencQpSinirlari(args, n.QpMin, n.QpMax);
            if (mod != HevcModu.Kayipsiz)
            {
                Ekle("-qp_cb_offset", n.CbQpOfseti);
                Ekle("-qp_cr_offset", n.CrQpOfseti);
            }
            Ekle("-refs", n.Referans);
            Ekle("-bf", n.BKare);
            Ekle("-rc-lookahead", n.IleriBakis);
            if (n.IleriBakis > 0) Ekle("-lookahead_level", n.IleriBakisSeviyesi);
            if (!sabitQp)
            {
                args.AddRange(["-multipass", n.CokGecis]);
                if (n.UzamsalAq) { args.AddRange(["-spatial-aq", "1"]); Ekle("-aq-strength", n.AqGucu); }
                if (n.ZamansalAq) args.AddRange(["-temporal-aq", "1"]);
            }
            if (n.BKare != 0 && n.BRef.Length > 0) args.AddRange(["-b_ref_mode", n.BRef]);
            if (!n.UyarlamaliB && n.IleriBakis > 0) args.AddRange(["-b_adapt", "0"]);
            if (n.SikiGop && !sabitQp) args.AddRange(["-strict_gop", "1"]);
            if (n.IleriBakis > 0 && a.AnahtarKare.SahneDegisimi == 0) args.AddRange(["-no-scenecut", "1"]);
            args.AddRange(["-level", n.Duzey, "-tier", n.Katman]);
        }
        else
        {
            var x = v.X265;
            var param = new List<string>();
            void Param(string ad, object? deger)
            {
                if (deger == null || deger is "") return;
                string metin = deger is bool b ? (b ? "1" : "0") : Convert.ToString(deger, CultureInfo.InvariantCulture)!;
                param.Add($"{ad}={metin}");
            }
            Ekle("-keyint_min", enAz);
            if (x.BKare > 0 && x.IleriBakis <= x.BKare)
                throw new InvalidOperationException("x265 ileri bakış değeri B-kare sayısından büyük olmalı.");
            // Yalnızca biri değiştirilirse öteki, x265 4.3 preset ve tune değerinden gerektiği kadar ayrılır.
            int bakis = x.OnAyar switch { "ultrafast" => 5, "superfast" => 10, "veryfast" or "faster" or "fast" => 15,
                "slow" => 25, "slower" or "veryslow" => 40, "placebo" => 60, _ => 20 };
            int bVarsayilan = x.OnAyar switch { "ultrafast" or "superfast" => 3, "slower" or "veryslow" or "placebo" => 8, _ => 4 };
            if (x.Ayar == "zerolatency") { bakis = 0; bVarsayilan = 0; }
            if (x.Ayar == "animation" && bVarsayilan + 2 < bakis) bVarsayilan += 2;
            Param("bframes", x.BKare ?? (x.IleriBakis <= bVarsayilan ? Math.Max(0, x.IleriBakis!.Value - 1) : null));
            Param("rc-lookahead", x.IleriBakis ?? (x.BKare > 0 && x.BKare >= bakis ? x.BKare.Value + 1 : null));
            int bKare = x.BKare ?? Math.Min(bVarsayilan, Math.Max(0, (x.IleriBakis ?? bakis) - 1));
            if (bKare > 0)
            {
                Param("b-adapt", x.UyarlamaliB);
                Param("weightb", x.AgirlikliB);
                if (bKare > 1) Param("b-pyramid", x.BPiramit);
            }
            Param("weightp", x.AgirlikliP);
            if (!sabitQp)
            {
                if (x.QpMin > x.QpMax) throw new InvalidOperationException("En küçük QP, en büyük QP'den büyük olamaz.");
                Param("qpmin", x.QpMin);
                Param("qpmax", x.QpMax);
            }
            if (mod != HevcModu.Kayipsiz)
            {
                Param("cbqpoffs", x.CbQpOfseti);
                Param("crqpoffs", x.CrQpOfseti);
            }
            Param("ref", x.Referans);
            Param("me", x.Hareket);
            Param("subme", x.AltPiksel);
            Param("merange", x.AramaAraligi);
            Param("rd", x.Rd);
            Param("aq-mode", x.AqModu);
            Param("aq-strength", x.AqGucu);
            Param("psy-rd", x.PsyRd);
            Param("psy-rdoq", x.PsyRdoq);
            Param("rdoq-level", x.Rdoq);
            if (mod != HevcModu.Kayipsiz)
            {
                // x265 sayısal 0 değerini açık filtre ve sıfır ofset olarak okur.
                if (x.Deblock == false) Param("deblock", "false");
                else if (x.DeblockTc.HasValue || x.DeblockBeta.HasValue)
                {
                    int varsayilan = x.Ayar == "animation" ? 1 : 0;
                    Param("deblock", $"{x.DeblockTc ?? varsayilan},{x.DeblockBeta ?? varsayilan}");
                }
                else if (x.Deblock == true) Param("deblock", "true");
            }
            Param("sao", x.Sao);
            // limit-sao yalnızca SAO kapalı değilken anlamlı: kapalıyken yazılmaz (seçim ayarda saklanır).
            if (x.Sao != false) Param("limit-sao", x.LimitSao);
            Param("cutree", x.CuTree);
            Param("wpp", x.Wpp);
            Param("frame-threads", x.IsParcacigi);
            Param("ctu", x.Ctu);
            // CTU 16 ve en küçük TU 4 için her iki dönüşüm ağacı da en fazla üç düzeylidir.
            if (x.OnAyar == "placebo" && x.Ctu == 16)
            {
                Param("tu-inter-depth", 3);
                Param("tu-intra-depth", 3);
            }
            Param("scenecut", a.AnahtarKare.SahneDegisimi);
            Param("open-gop", a.AnahtarKare.AcikGop);
            if (mod == HevcModu.Kayipsiz) Param("lossless", true);
            if (mod == HevcModu.Cbr) Param("strict-cbr", true);
            // Kaynağın zamanları korunuyorsa x265'in kare hızı karelerin çoğununki (KaynakKareHizi); yoksa FFmpeg'inki.
            Param("fps", kaynakKareHizi);
            args.AddRange(["-x265-params", string.Join(':', param)]);
        }
        args.AddRange(["-colorspace", "bt709", "-color_range", "tv", "-color_primaries", "bt709", "-color_trc", "bt709"]);
        return args;
    }
}
