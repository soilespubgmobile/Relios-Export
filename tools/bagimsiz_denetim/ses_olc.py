"""Bağımsız ses ölçümü (ITU-R BS.1770-4): tümleşik yükseklik (LUFS) ve gerçek tepe (dBTP, 4x üst örnekleme).
Kullanım: ses_olc.py <dosya> — ses, yerel FFmpeg ile 32 bit kayan noktalı PCM'e çözülür, ölçüm burada yapılır."""
import json, subprocess, sys
import numpy as np
from scipy import signal

def coz(yol):
    j = json.loads(subprocess.check_output(["ffprobe", "-v", "error", "-select_streams", "a:0", "-show_entries",
                                            "stream=sample_rate,channels", "-of", "json", yol]))
    s = j["streams"][0]; fs = int(s["sample_rate"]); ch = int(s["channels"])
    ham = subprocess.check_output(["ffmpeg", "-v", "error", "-i", yol, "-map", "0:a:0", "-f", "f32le", "-acodec",
                                   "pcm_f32le", "-"])
    return fs, np.frombuffer(ham, dtype="<f4").reshape(-1, ch).astype(np.float64)

def k_suzgec(fs):
    # BS.1770 K ağırlığı: yüksek raf + RLB yüksek geçiren; katsayılar her örnekleme hızı için analog tasarımdan
    # (çift doğrusal dönüşüm; 48 kHz'te standarttaki katsayıları verir).
    G, Q, fc = 3.999843853973347, 0.7071752369554196, 1681.974450955533
    K = np.tan(np.pi * fc / fs); Vh = 10 ** (G / 20); Vb = Vh ** 0.4996667741545416
    a0 = 1 + K / Q + K * K
    b1 = [(Vh + Vb * K / Q + K * K) / a0, 2 * (K * K - Vh) / a0, (Vh - Vb * K / Q + K * K) / a0]
    a1 = [1, 2 * (K * K - 1) / a0, (1 - K / Q + K * K) / a0]
    Q2, fc2 = 0.5003270373238773, 38.13547087602444
    K = np.tan(np.pi * fc2 / fs)
    a2 = [1, 2 * (K * K - 1) / (1 + K / Q2 + K * K), (1 - K / Q2 + K * K) / (1 + K / Q2 + K * K)]
    b2 = [1, -2, 1]
    return (b1, a1), (b2, a2)

def yukseklik(fs, x):
    (b1, a1), (b2, a2) = k_suzgec(fs)
    y = signal.lfilter(b2, a2, signal.lfilter(b1, a1, x, axis=0), axis=0)
    n = int(round(0.4 * fs)); adim = int(round(0.1 * fs))
    G = np.ones(x.shape[1])  # stereo / mono: kanal ağırlıkları 1 (L, R, C)
    bloklar = []
    for i in range(0, len(y) - n + 1, adim):
        z = np.mean(y[i:i + n] ** 2, axis=0)
        bloklar.append(np.sum(G * z))
    bloklar = np.array(bloklar)
    if not len(bloklar):
        return float("nan")
    L = -0.691 + 10 * np.log10(np.maximum(bloklar, 1e-30))
    m1 = bloklar[L > -70]
    if not len(m1):
        return float("-inf")
    Lg = -0.691 + 10 * np.log10(np.mean(m1)) - 10
    m2 = bloklar[(L > -70) & (L > Lg)]
    return -0.691 + 10 * np.log10(np.mean(m2))

def gercek_tepe(fs, x):
    kat = 4 if fs < 96000 else 2
    y = signal.resample_poly(x, kat, 1, axis=0, window=("kaiser", 12.0))
    return 20 * np.log10(max(np.max(np.abs(y)), 1e-30))

for yol in sys.argv[1:]:
    fs, x = coz(yol)
    print(f"{yukseklik(fs, x):7.2f} LUFS  {gercek_tepe(fs, x):6.2f} dBTP  {20*np.log10(np.max(np.abs(x))+1e-30):6.2f} dBFS örnek  "
          f"{fs} Hz {x.shape[1]} kanal {len(x)/fs:.3f} sn  {yol.rsplit('/',1)[-1]}")
