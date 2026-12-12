using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ReliosExport.Core;

/// <summary>Tanıtıcı kalıtılmaz. Uygulama zorla kapansa bile son tanıtıcıyla motor da kapanır.</summary>
internal static class MotorGrubu
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Sinirlar
    {
        public long IslemSuresi, IsSuresi;
        public uint Bayraklar;
        public nuint EnAz, EnCok;
        public uint IslemSayisi;
        public nuint Islemci;
        public uint Oncelik, Zamanlama;
        public ulong Okuma, Yazma, Diger, Okunan, Yazilan, Aktarilan;
        public nuint IslemBellek, IsBellek, IslemTepe, IsTepe;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeFileHandle CreateJobObjectW(nint guvenlik, nint ad);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(SafeFileHandle isNesnesi, int tur, ref Sinirlar bilgi, int boyut);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle isNesnesi, SafeProcessHandle islem);

    internal static SafeFileHandle? Baslat(Process motor)
    {
        SafeFileHandle? grup = null;
        try
        {
            if (OperatingSystem.IsWindows())
            {
                grup = CreateJobObjectW(0, 0);
                var sinir = new Sinirlar { Bayraklar = 0x2000 }; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
                if (grup.IsInvalid || !SetInformationJobObject(grup, 9, ref sinir, Marshal.SizeOf<Sinirlar>()))
                    throw new IOException("Kodlama işlemi için koruma oluşturulamadı.", new Win32Exception());
            }

            if (!motor.Start()) throw new IOException("Motor başlatılamadı.");
            if (grup != null && !AssignProcessToJobObject(grup, motor.SafeHandle))
            {
                var hata = new Win32Exception();
                if (!motor.HasExited)
                {
                    try { motor.Kill(entireProcessTree: true); }
                    catch (InvalidOperationException) when (motor.HasExited) { }
                    throw new IOException("Motor uygulamaya bağlanamadı.", hata);
                }
            }
            return grup;
        }
        catch
        {
            grup?.Dispose();
            throw;
        }
    }
}
