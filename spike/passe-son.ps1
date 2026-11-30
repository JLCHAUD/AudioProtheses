<#
  PROTOTYPE JETABLE (spike 2) — AudioProtheses
  Capte ce qui sort des haut-parleurs du PC (sortie par défaut de Windows), renforce les graves,
  et l'envoie vers une autre sortie (les prothèses Bluetooth). Ni micro, ni droits administrateur.

  Lancement dans PowerShell, depuis le dossier du fichier :
      Unblock-File .\passe-son.ps1      (une seule fois, après copie depuis un mail / OneDrive)
      .\passe-son.ps1                   (liste les sorties puis demande laquelle utiliser)
      .\passe-son.ps1 -Liste            (liste seulement)

  Touches pendant le fonctionnement : flèches haut/bas = graves, + / - = volume, B = brut/traité, Q = quitter.
#>
param(
  [int]$Sortie = -1,        # numéro de la sortie prothèses (sinon demandé)
  [double]$Graves = 8,      # renfort des graves au départ, en dB
  [double]$Volume = 0,      # volume de sortie au départ, en dB
  [int]$Duree = 0,          # arrêt automatique après N secondes (0 = jamais) — pour les essais
  [switch]$Liste
)
$ErrorActionPreference = 'Stop'

$code = @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace AudioProtheses
{
    [StructLayout(LayoutKind.Sequential)]
    public struct PropertyKey { public Guid fmtid; public int pid; public PropertyKey(Guid g, int p) { fmtid = g; pid = p; } }

    [StructLayout(LayoutKind.Sequential)]
    public struct PropVariant { public ushort vt; public ushort r1; public ushort r2; public ushort r3; public IntPtr p; public IntPtr p2; }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMDeviceEnumerator {
        void EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        void GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        void RegisterEndpointNotificationCallback(IntPtr client);
        void UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMDeviceCollection {
        void GetCount(out uint count);
        void Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMDevice {
        void Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        void OpenPropertyStore(int access, out IPropertyStore store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetState(out int state);
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPropertyStore {
        void GetCount(out int count);
        void GetAt(int index, out PropertyKey key);
        void GetValue(ref PropertyKey key, out PropVariant value);
        void SetValue(ref PropertyKey key, ref PropVariant value);
        void Commit();
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioClient {
        void Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);
        void GetBufferSize(out uint frames);
        void GetStreamLatency(out long latency);
        void GetCurrentPadding(out uint padding);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        void GetMixFormat(out IntPtr format);
        void GetDevicePeriod(out long defaultPeriod, out long minPeriod);
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle(IntPtr handle);
        void GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioCaptureClient {
        void GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devicePosition, out ulong qpcPosition);
        void ReleaseBuffer(uint frames);
        void GetNextPacketSize(out uint frames);
    }

    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioRenderClient {
        void GetBuffer(uint frames, out IntPtr data);
        void ReleaseBuffer(uint frames, uint flags);
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    public class MMDeviceEnumeratorCom { }

    public class DeviceInfo { public string Id; public string Name; public bool IsDefault; }

    public static class Devices
    {
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant pv);

        public static IMMDeviceEnumerator Enumerator() { return (IMMDeviceEnumerator)new MMDeviceEnumeratorCom(); }

        public static string NameOf(IMMDevice d)
        {
            IPropertyStore ps; d.OpenPropertyStore(0, out ps);
            PropertyKey k = new PropertyKey(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14); // PKEY_Device_FriendlyName
            PropVariant v; ps.GetValue(ref k, out v);
            string s = v.vt == 31 ? Marshal.PtrToStringUni(v.p) : "(sans nom)";
            PropVariantClear(ref v);
            return s;
        }

        // Sorties actives (eRender = 0, DEVICE_STATE_ACTIVE = 1)
        public static List<DeviceInfo> Outputs()
        {
            IMMDeviceEnumerator e = Enumerator();
            string defId = null;
            try { IMMDevice def; e.GetDefaultAudioEndpoint(0, 0, out def); def.GetId(out defId); } catch { }
            IMMDeviceCollection col; e.EnumAudioEndpoints(0, 1, out col);
            uint n; col.GetCount(out n);
            List<DeviceInfo> list = new List<DeviceInfo>();
            for (uint i = 0; i < n; i++)
            {
                IMMDevice d; col.Item(i, out d);
                string id; d.GetId(out id);
                list.Add(new DeviceInfo { Id = id, Name = NameOf(d), IsDefault = id == defId });
            }
            return list;
        }
    }

    public class Engine
    {
        // Réglages, modifiables pendant le fonctionnement
        public volatile float BassDb = 8f;
        public volatile float VolumeDb = 0f;
        public volatile bool Bypass = false;
        public double ShelfHz = 200.0;

        // Mesures
        public volatile float InPeakDb = -120f, OutPeakDb = -120f, LimiterDb = 0f;
        public volatile string Error = null;
        public volatile bool Running = false;
        public long CapturedFrames = 0, SilenceFills = 0, Drops = 0;
        public int SampleRate, Channels;
        public string Format = "";

        Thread thread; volatile bool stop; string renderId;

        [DllImport("winmm.dll")] static extern int timeBeginPeriod(int ms);
        [DllImport("winmm.dll")] static extern int timeEndPeriod(int ms);

        const int CLSCTX_ALL = 23;
        const int LOOPBACK = 0x00020000;
        const int AUTOCONVERTPCM = unchecked((int)0x80000000);
        const int SRC_DEFAULT_QUALITY = 0x08000000;
        const uint BUFFER_SILENT = 2;

        public void Start(string renderDeviceId)
        {
            renderId = renderDeviceId; stop = false;
            thread = new Thread(Run); thread.IsBackground = true; thread.Priority = ThreadPriority.Highest;
            thread.Start();
        }

        public void Stop() { stop = true; if (thread != null) thread.Join(2000); }

        static float ToDb(double v) { return v > 1e-6 ? (float)(20 * Math.Log10(v)) : -120f; }

        void Run()
        {
            timeBeginPeriod(1);
            IntPtr fmt = IntPtr.Zero;
            IAudioClient cap = null, ren = null;
            try
            {
                IMMDeviceEnumerator en = Devices.Enumerator();
                IMMDevice capDev; en.GetDefaultAudioEndpoint(0, 0, out capDev);
                IMMDevice renDev; en.GetDevice(renderId, out renDev);

                Guid iidClient = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
                object o;
                capDev.Activate(ref iidClient, CLSCTX_ALL, IntPtr.Zero, out o); cap = (IAudioClient)o;
                renDev.Activate(ref iidClient, CLSCTX_ALL, IntPtr.Zero, out o); ren = (IAudioClient)o;

                cap.GetMixFormat(out fmt);
                int tag = (ushort)Marshal.ReadInt16(fmt, 0);
                Channels = Marshal.ReadInt16(fmt, 2);
                SampleRate = Marshal.ReadInt32(fmt, 4);
                int bits = Marshal.ReadInt16(fmt, 14);
                bool isFloat = tag == 3;
                if (tag == 0xFFFE)
                {
                    byte[] g = new byte[16]; Marshal.Copy(IntPtr.Add(fmt, 24), g, 0, 16);
                    isFloat = new Guid(g) == new Guid("00000003-0000-0010-8000-00aa00389b71");
                }
                Format = SampleRate + " Hz, " + Channels + " canaux, " + bits + " bits " + (isFloat ? "float" : "entier");
                if (!isFloat || bits != 32) throw new Exception("Format de capture non géré : " + Format);

                // Capture en boucle de la sortie par défaut ; la sortie prothèses convertit elle-même (fréquence, canaux)
                cap.Initialize(0, LOOPBACK, 500000, 0, fmt, IntPtr.Zero);                                   // 50 ms
                ren.Initialize(0, AUTOCONVERTPCM | SRC_DEFAULT_QUALITY, 1000000, 0, fmt, IntPtr.Zero);       // 100 ms

                Guid iidCap = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
                Guid iidRen = new Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2");
                cap.GetService(ref iidCap, out o); IAudioCaptureClient cc = (IAudioCaptureClient)o;
                ren.GetService(ref iidRen, out o); IAudioRenderClient rc = (IAudioRenderClient)o;
                uint renBuf; ren.GetBufferSize(out renBuf);

                int ch = Channels;
                int target = SampleRate * 25 / 1000;          // réserve visée dans la sortie : 25 ms
                int maxRing = SampleRate * 50 / 1000;         // au-delà de 50 ms d'attente : on rattrape
                float[] ring = new float[SampleRate * ch];    // 1 s
                int rHead = 0, rCount = 0;                    // en échantillons
                float[] tmp = new float[SampleRate * ch];
                SetupDsp(ch);

                IntPtr p;
                rc.GetBuffer((uint)target, out p); rc.ReleaseBuffer((uint)target, BUFFER_SILENT);
                cap.Start(); ren.Start(); Running = true;

                float inPk = 0, outPk = 0; int loops = 0;
                while (!stop)
                {
                    uint packet; cc.GetNextPacketSize(out packet);
                    while (packet > 0)
                    {
                        IntPtr data; uint frames, flags; ulong dp, qp;
                        cc.GetBuffer(out data, out frames, out flags, out dp, out qp);
                        int n = Math.Min((int)frames * ch, tmp.Length);
                        if ((flags & BUFFER_SILENT) != 0) Array.Clear(tmp, 0, n); else Marshal.Copy(data, tmp, 0, n);
                        cc.ReleaseBuffer(frames);
                        CapturedFrames += frames;

                        for (int i = 0; i < n; i++) { float a = Math.Abs(tmp[i]); if (a > inPk) inPk = a; }
                        Process(tmp, n, ch);
                        for (int i = 0; i < n; i++) { float a = Math.Abs(tmp[i]); if (a > outPk) outPk = a; }

                        for (int i = 0; i < n; i++)
                        {
                            if (rCount == ring.Length) { rHead = (rHead + 1) % ring.Length; rCount--; }
                            ring[(rHead + rCount) % ring.Length] = tmp[i]; rCount++;
                        }
                        cc.GetNextPacketSize(out packet);
                    }

                    // Les deux horloges (PC et Bluetooth) dérivent : si l'attente grossit trop, on saute un bout
                    if (rCount / ch > maxRing)
                    {
                        int drop = (rCount / ch - target / 2) * ch;
                        rHead = (rHead + drop) % ring.Length; rCount -= drop; Drops++;
                    }

                    uint pad; ren.GetCurrentPadding(out pad);
                    int room = Math.Min((int)renBuf - (int)pad, target * 2 - (int)pad);
                    int w = Math.Min(room, rCount / ch);
                    if (w > 0)
                    {
                        rc.GetBuffer((uint)w, out p);
                        int ns = w * ch;
                        int first = Math.Min(ns, ring.Length - rHead);
                        Marshal.Copy(ring, rHead, p, first);
                        if (ns > first) Marshal.Copy(ring, 0, IntPtr.Add(p, first * 4), ns - first);
                        rHead = (rHead + ns) % ring.Length; rCount -= ns;
                        rc.ReleaseBuffer((uint)w, 0);
                    }
                    else if (pad < target / 4 && room > 0)
                    {
                        // Rien à jouer (Windows n'envoie rien quand tout est silencieux) : on comble par du silence
                        int s = Math.Min(room, target - (int)pad);
                        if (s > 0) { rc.GetBuffer((uint)s, out p); rc.ReleaseBuffer((uint)s, BUFFER_SILENT); SilenceFills++; }
                    }

                    if (++loops >= 50)
                    {
                        InPeakDb = ToDb(inPk); OutPeakDb = ToDb(outPk); LimiterDb = ToDb(minLim);
                        inPk = 0; outPk = 0; minLim = 1.0; loops = 0;
                    }
                    Thread.Sleep(2);
                }
            }
            catch (Exception ex) { Error = ex.GetType().Name + " : " + ex.Message; }
            finally
            {
                Running = false;
                try { if (cap != null) cap.Stop(); } catch { }
                try { if (ren != null) ren.Stop(); } catch { }
                if (fmt != IntPtr.Zero) Marshal.FreeCoTaskMem(fmt);
                timeEndPeriod(1);
            }
        }

        // ---- Traitement : plateau grave (RBJ), volume, limiteur -1 dBFS ----
        double b0, b1, b2, a1, a2;
        double[] x1, x2, y1, y2;
        float curBass = float.NaN;
        double limEnv = 0, limRel, minLim = 1.0;

        void SetupDsp(int ch)
        {
            x1 = new double[ch]; x2 = new double[ch]; y1 = new double[ch]; y2 = new double[ch];
            limRel = Math.Exp(-1.0 / (0.15 * SampleRate));
        }

        void UpdateShelf(float db)
        {
            double A = Math.Pow(10, db / 40.0), w0 = 2 * Math.PI * ShelfHz / SampleRate;
            double cs = Math.Cos(w0), sn = Math.Sin(w0);
            double alpha = sn / 2 * Math.Sqrt(2.0);   // pente S = 1
            double sq = 2 * Math.Sqrt(A) * alpha;
            double a0 = (A + 1) + (A - 1) * cs + sq;
            b0 = A * ((A + 1) - (A - 1) * cs + sq) / a0;
            b1 = 2 * A * ((A - 1) - (A + 1) * cs) / a0;
            b2 = A * ((A + 1) - (A - 1) * cs - sq) / a0;
            a1 = -2 * ((A - 1) + (A + 1) * cs) / a0;
            a2 = ((A + 1) + (A - 1) * cs - sq) / a0;
            curBass = db;
        }

        void Process(float[] buf, int n, int ch)
        {
            if (Bypass) return;
            float bass = BassDb; if (bass != curBass) UpdateShelf(bass);
            double g = Math.Pow(10, VolumeDb / 20.0);
            const double thr = 0.891; // -1 dBFS
            for (int i = 0; i + ch <= n; i += ch)
            {
                double peak = 0;
                for (int c = 0; c < ch; c++)
                {
                    double x = buf[i + c];
                    double y = b0 * x + b1 * x1[c] + b2 * x2[c] - a1 * y1[c] - a2 * y2[c];
                    if (Math.Abs(y) < 1e-25) y = 0;
                    x2[c] = x1[c]; x1[c] = x; y2[c] = y1[c]; y1[c] = y;
                    y *= g; buf[i + c] = (float)y;
                    double a = Math.Abs(y); if (a > peak) peak = a;
                }
                limEnv = peak > limEnv ? peak : limEnv * limRel + peak * (1 - limRel);
                double lg = limEnv > thr ? thr / limEnv : 1.0;
                if (lg < minLim) minLim = lg;
                for (int c = 0; c < ch; c++)
                {
                    double v = buf[i + c] * lg;
                    if (v > 1) v = 1; else if (v < -1) v = -1;
                    buf[i + c] = (float)v;
                }
            }
        }
    }
}
'@

if (-not ('AudioProtheses.Engine' -as [type])) { Add-Type -TypeDefinition $code -Language CSharp }

$outs = [AudioProtheses.Devices]::Outputs()
Write-Host ''
Write-Host 'Sorties audio actives :'
for ($i = 0; $i -lt $outs.Count; $i++) {
  $d = $outs[$i]
  $mark = if ($d.IsDefault) { '   <- sortie par défaut (c''est elle qui est captée)' } else { '' }
  Write-Host ("  [{0}] {1}{2}" -f $i, $d.Name, $mark)
}
if ($Liste) { return }

if ($Sortie -lt 0) { $Sortie = [int](Read-Host "`nNuméro de la sortie prothèses") }
if ($Sortie -lt 0 -or $Sortie -ge $outs.Count) { Write-Host 'Numéro inconnu.' -ForegroundColor Red; exit 1 }
$dev = $outs[$Sortie]
if ($dev.IsDefault -and $Volume -gt -60) {
  Write-Host 'Cette sortie est la sortie par défaut : celle qu''on capte. Ça ferait un larsen.' -ForegroundColor Red
  Write-Host 'Mets d''abord les haut-parleurs du PC en sortie par défaut dans Windows, puis choisis les prothèses ici.'
  exit 1
}

$e = New-Object AudioProtheses.Engine
$e.BassDb = [float]$Graves
$e.VolumeDb = [float]$Volume
$e.Start($dev.Id)
Write-Host ''
Write-Host ("Envoi vers : {0}" -f $dev.Name) -ForegroundColor Green
Write-Host 'Touches : flèches haut/bas = graves · + / - = volume · B = brut/traité · Q = quitter'
Write-Host ''

$t0 = Get-Date
$quit = $false
try {
  while (-not $quit) {
    if ($e.Error) { Write-Host ''; Write-Host ("ERREUR : {0}" -f $e.Error) -ForegroundColor Red; break }
    $ka = $false
    try { $ka = [Console]::KeyAvailable } catch { $ka = $false }
    if ($ka) {
      $k = [Console]::ReadKey($true)
      if ($k.Key -eq 'UpArrow')   { $e.BassDb = [float][Math]::Min(18, $e.BassDb + 1) }
      elseif ($k.Key -eq 'DownArrow') { $e.BassDb = [float][Math]::Max(0, $e.BassDb - 1) }
      elseif ($k.KeyChar -eq '+') { $e.VolumeDb = [float][Math]::Min(12, $e.VolumeDb + 1) }
      elseif ($k.KeyChar -eq '-') { $e.VolumeDb = [float][Math]::Max(-30, $e.VolumeDb - 1) }
      elseif ($k.Key -eq 'B')     { $e.Bypass = -not $e.Bypass }
      elseif ($k.Key -eq 'Q' -or $k.Key -eq 'Escape') { $quit = $true }
    }
    $mode = if ($e.Bypass) { 'BRUT   ' } else { 'TRAITÉ ' }
    $line = "`r{0}| Graves +{1,2:0} dB | Volume {2,3:+0;-0;0} dB | Entrée {3,4:0} dB | Sortie {4,4:0} dB | Limiteur {5,3:0} dB   " -f `
      $mode, $e.BassDb, $e.VolumeDb, $e.InPeakDb, $e.OutPeakDb, $e.LimiterDb
    [Console]::Write($line)
    if ($Duree -gt 0 -and ((Get-Date) - $t0).TotalSeconds -ge $Duree) { $quit = $true }
    Start-Sleep -Milliseconds 100
  }
}
finally {
  $e.Stop()
  Write-Host ''
  Write-Host ("Format : {0} · trames captées : {1} · silences comblés : {2} · rattrapages : {3}" -f `
    $e.Format, $e.CapturedFrames, $e.SilenceFills, $e.Drops)
}
