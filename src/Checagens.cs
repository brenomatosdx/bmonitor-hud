using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;

namespace PCMonitor
{
    // Checagens de hardware que costumam roubar FPS sem a pessoa saber
    public class DisplayIssue { public string Device = "", Label = ""; public int Width, Height, CurHz, MaxHz; }

    public static class DisplayCheck
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields;
            public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string dev, int i, ref DISPLAY_DEVICE dd, int flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string dev, ref DEVMODE dm, IntPtr hwnd, int flags, IntPtr param);

        const int ENUM_CURRENT = -1, DM_DISPLAYFREQUENCY = 0x400000, CDS_UPDATEREGISTRY = 1, DISPLAY_ATTACHED = 1, DM_INTERLACED = 2;

        static DEVMODE New() { DEVMODE d = new DEVMODE(); d.dmDeviceName = ""; d.dmFormName = ""; d.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)); return d; }

        // telas ligadas que estao abaixo da maior taxa que aceitam na mesma resolucao
        public static List<DisplayIssue> Find()
        {
            List<DisplayIssue> r = new List<DisplayIssue>();
            try
            {
                int n = 0;
                for (int i = 0; i < 16; i++)
                {
                    DISPLAY_DEVICE dd = new DISPLAY_DEVICE(); dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
                    if (!EnumDisplayDevices(null, i, ref dd, 0)) break;
                    if ((dd.StateFlags & DISPLAY_ATTACHED) == 0) continue;
                    n++;
                    DEVMODE cur = New();
                    if (!EnumDisplaySettings(dd.DeviceName, ENUM_CURRENT, ref cur)) continue;
                    int max = cur.dmDisplayFrequency;
                    for (int m = 0; m < 2000; m++)
                    {
                        DEVMODE d = New();
                        if (!EnumDisplaySettings(dd.DeviceName, m, ref d)) break;
                        if (d.dmPelsWidth == cur.dmPelsWidth && d.dmPelsHeight == cur.dmPelsHeight && d.dmBitsPerPel == cur.dmBitsPerPel
                            && (d.dmDisplayFlags & DM_INTERLACED) == 0 && d.dmDisplayFrequency > max && d.dmDisplayFrequency < 1000) max = d.dmDisplayFrequency;
                    }
                    if (cur.dmDisplayFrequency > 1 && max > cur.dmDisplayFrequency + 1)
                    {
                        DisplayIssue x = new DisplayIssue();
                        x.Device = dd.DeviceName; x.Label = Lang.T("Tela ") + n; x.Width = cur.dmPelsWidth; x.Height = cur.dmPelsHeight; x.CurHz = cur.dmDisplayFrequency; x.MaxHz = max;
                        r.Add(x);
                    }
                }
            }
            catch (Exception ex) { Log.Write("Checagem de tela: " + ex.Message); }
            return r;
        }

        // Muda a tela para a maior taxa; devolve null se deu certo, ou o motivo
        public static string Fix(DisplayIssue x)
        {
            try
            {
                DEVMODE d = New();
                if (!EnumDisplaySettings(x.Device, ENUM_CURRENT, ref d)) return Lang.T("Não foi possível ler a tela.");
                d.dmDisplayFrequency = x.MaxHz; d.dmFields = DM_DISPLAYFREQUENCY;
                int rc = ChangeDisplaySettingsEx(x.Device, ref d, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero);
                if (rc != 0) return Lang.T("O Windows recusou a mudança (código ") + rc + ").";
                Changes.Add(string.Format(Lang.T("{0} passou de {1} Hz para {2} Hz"), x.Label, x.CurHz, x.MaxHz));
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        public static string Describe(DisplayIssue x)
        {
            return string.Format(Lang.T("{0} está em {1} Hz, mas aceita {2} Hz em {3}×{4}. Usar a taxa máxima deixa o jogo mais fluido e reduz o atraso."), x.Label, x.CurHz, x.MaxHz, x.Width, x.Height);
        }
    }

    // Memoria abaixo da velocidade de fabrica (XMP/EXPO desligado na BIOS)
    public static class RamCheck
    {
        public static int Rated = -1, Configured = -1;
        static bool done;

        public static void Read()
        {
            if (done) return; done = true;
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Speed, ConfiguredClockSpeed FROM Win32_PhysicalMemory"))
                    foreach (ManagementObject o in s.Get())
                    {
                        int sp = 0, cf = 0;
                        try { sp = Convert.ToInt32(o["Speed"]); } catch { }
                        try { cf = Convert.ToInt32(o["ConfiguredClockSpeed"]); } catch { }
                        if (sp > 0) Rated = Math.Max(Rated, sp);
                        if (cf > 0) Configured = Configured < 0 ? cf : Math.Min(Configured, cf);
                    }
            }
            catch (Exception ex) { Log.Write("Checagem de memoria: " + ex.Message); }
        }

        public static bool Slow { get { Read(); return Rated > 0 && Configured > 0 && Configured < Rated * 0.92; } }

        public static string Describe()
        {
            Read();
            if (Slow) return string.Format(Lang.T("A memória roda a {0} MT/s, mas aceita {1} MT/s. Ative o perfil XMP (Intel) ou EXPO/DOCP (AMD) na BIOS: costuma dar mais FPS em jogos que pesam na CPU."), Configured, Rated);
            if (Configured > 0) return string.Format(Lang.T("A memória roda a {0} MT/s, a velocidade de fábrica."), Configured);
            return Lang.T("Não foi possível ler a velocidade da memória.");
        }
    }
}
