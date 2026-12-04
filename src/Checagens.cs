using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Windows.Forms;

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

        // Muda a taxa de atualizacao de uma tela; devolve null se deu certo, ou o motivo
        public static string SetHz(string device, int hz)
        {
            try
            {
                DEVMODE d = New();
                if (!EnumDisplaySettings(device, ENUM_CURRENT, ref d)) return Lang.T("Não foi possível ler a tela.");
                d.dmDisplayFrequency = hz; d.dmFields = DM_DISPLAYFREQUENCY;
                int rc = ChangeDisplaySettingsEx(device, ref d, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero);
                if (rc != 0) return Lang.T("O Windows recusou a mudança (código ") + rc + ").";
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        // Muda a tela para a maior taxa; devolve null se deu certo, ou o motivo
        public static string Fix(DisplayIssue x)
        {
            string e = SetHz(x.Device, x.MaxHz);
            if (e == null) Changes.Add(string.Format(Lang.T("{0} passou de {1} Hz para {2} Hz"), x.Label, x.CurHz, x.MaxHz), "hz:" + x.Device + ":" + x.CurHz);
            return e;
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

    // Precisao do ponteiro do Windows ("aceleracao do mouse"): atrapalha a mira em jogos
    public static class MouseCheck
    {
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(int action, int p1, int[] p2, int flags);
        const int SPI_GETMOUSE = 0x0003, SPI_SETMOUSE = 0x0004, SPIF_UPDATE = 0x01 | 0x02;

        public static bool Read(out int t1, out int t2, out int accel)
        {
            t1 = t2 = accel = 0; int[] m = new int[3];
            try { if (!SystemParametersInfo(SPI_GETMOUSE, 0, m, 0)) return false; t1 = m[0]; t2 = m[1]; accel = m[2]; return true; } catch { return false; }
        }
        public static bool On { get { int a, b, c; return Read(out a, out b, out c) && c != 0; } }

        static string Apply(int t1, int t2, int accel)
        {
            try { return SystemParametersInfo(SPI_SETMOUSE, 0, new int[] { t1, t2, accel }, SPIF_UPDATE) ? null : Lang.T("O Windows recusou a mudança."); }
            catch (Exception ex) { return ex.Message; }
        }

        // desliga a precisao do ponteiro; devolve null se deu certo
        public static string Disable()
        {
            int a, b, c; if (!Read(out a, out b, out c)) return Lang.T("Não foi possível ler o mouse.");
            string e = Apply(0, 0, 0);
            if (e == null) Changes.Add(Lang.T("Precisão do ponteiro do mouse desligada"), "mouse:" + a + ":" + b + ":" + c);
            return e;
        }
        public static string Restore(string key)
        {
            string[] f = key.Split(':'); int a, b, c;
            if (f.Length < 4 || !int.TryParse(f[1], out a) || !int.TryParse(f[2], out b) || !int.TryParse(f[3], out c)) return Lang.T("Sem dados para desfazer.");
            return Apply(a, b, c);
        }

        public static HRow Row()
        {
            int a, b, c; if (!Read(out a, out b, out c)) return null;
            HRow r = new HRow(); bool on = c != 0;
            r.Title = on ? Lang.T("Precisão do ponteiro do mouse: ligada") : Lang.T("Precisão do ponteiro do mouse: desligada");
            r.Status = on ? 1 : 0;
            r.Detail = on ? Lang.T("Esse recurso do Windows muda a distância que o cursor anda conforme a velocidade da mão, e atrapalha a mira em jogos. Desligar deixa o movimento 1 para 1.") : Lang.T("O movimento do mouse é 1 para 1, o ideal para jogos.");
            if (on) { r.Button = Lang.T("Desligar"); r.Fix = delegate { string e = Disable(); MessageBox.Show(e ?? Lang.T("Pronto. A precisão do ponteiro foi desligada."), Lang.T("Mouse"), MessageBoxButtons.OK, e == null ? MessageBoxIcon.Information : MessageBoxIcon.Warning); }; }
            return r;
        }
    }

    // Largura do encaixe PCIe da placa de video (x16 esperado numa placa grande)
    public static class PcieCheck
    {
        public static HRow Row()
        {
            try
            {
                System.Diagnostics.ProcessStartInfo si = new System.Diagnostics.ProcessStartInfo("nvidia-smi", "--query-gpu=name,pcie.link.width.current,pcie.link.width.max,pcie.link.gen.max --format=csv,noheader,nounits");
                si.CreateNoWindow = true; si.UseShellExecute = false; si.RedirectStandardOutput = true;
                string o; using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(si)) { o = p.StandardOutput.ReadToEnd(); if (!p.WaitForExit(6000)) { try { p.Kill(); } catch { } return null; } }
                string[] f = o.Trim().Split('\n')[0].Split(','); if (f.Length < 4) return null;
                int cur, max; if (!int.TryParse(f[1].Trim(), out cur) || !int.TryParse(f[2].Trim(), out max) || cur <= 0 || max <= 0) return null;
                HRow r = new HRow(); r.Title = string.Format(Lang.T("Encaixe PCIe da placa de vídeo: x{0}"), cur);
                bool low = cur < max;
                r.Status = low ? 1 : 0;
                r.Detail = low ? string.Format(Lang.T("A placa aceita x{0}, mas está em x{1}. Isso costuma ser a placa mal encaixada, no slot errado da placa-mãe ou dividindo linhas com um SSD. Desligue o PC, reencaixe a placa e confira o manual da placa-mãe."), max, cur)
                               : string.Format(Lang.T("A placa roda na largura máxima (x{0})."), cur);
                return r;
            }
            catch { return null; }
        }
    }

    // Limite de FPS sugerido para o monitor
    public static class FpsCap
    {
        public static HRow Row()
        {
            int cur, max, w, h; if (!DisplayInfo.Read(out cur, out max, out w, out h) || cur < 30) return null;
            HRow r = new HRow(); r.Status = 2;
            r.Title = string.Format(Lang.T("Limite de FPS sugerido: {0}"), cur - 3);
            r.Detail = string.Format(Lang.T("Com G-Sync ou FreeSync, limitar o jogo a {0} FPS (3 abaixo dos {1} Hz do monitor) evita o travamento do V-Sync e reduz o atraso. Sem eles, use {1} FPS."), cur - 3, cur);
            return r;
        }
    }

    // Conselho de upgrade: o que mais limitou as partidas gravadas
    public static class UpgradeAdvisor
    {
        public static string Advise(List<SessionInfo> all, out int games)
        {
            games = 0; int n = 0; double[] pct = new double[7]; HashSet<string> names = new HashSet<string>();
            foreach (SessionInfo s in all)
            {
                if (s.Seconds < 180) continue;
                n++; for (int i = 0; i < 7; i++) pct[i] += s.Pct[i] * s.Seconds / 60.0;
                if (!string.IsNullOrEmpty(s.Name)) names.Add(s.Name.ToLowerInvariant());
            }
            games = names.Count;
            if (n < 3) return null;
            double tot = 0; for (int i = 1; i < 7; i++) tot += pct[i];
            int best = 0; double bv = 0; for (int i = 1; i < 7; i++) if (pct[i] > bv) { bv = pct[i]; best = i; }
            double all0 = 0; for (int i = 0; i < 7; i++) all0 += pct[i];
            if (all0 <= 0 || best == 0 || bv * 100 / all0 < 25) return Lang.T("As partidas gravadas ficaram equilibradas: nenhuma peça limitou o desempenho por muito tempo. Um upgrade agora daria pouco ganho.");
            string who = LimitText.Long((Limit)best); int share = (int)Math.Round(bv * 100 / all0);
            string tip;
            switch ((Limit)best)
            {
                case Limit.Gpu: tip = Lang.T("Trocar a placa de vídeo rende mais que trocar o processador."); break;
                case Limit.Cpu: tip = Lang.T("Um processador melhor rende mais que uma placa nova."); break;
                case Limit.Ram: tip = Lang.T("Mais memória RAM (ou ativar o XMP/EXPO) é o upgrade mais barato."); break;
                case Limit.Vram: tip = Lang.T("Uma placa com mais memória de vídeo resolve; antes disso, baixe a qualidade das texturas."); break;
                case Limit.Temp: tip = Lang.T("Antes de trocar peças, melhore a refrigeração e a limpeza do PC."); break;
                default: tip = Lang.T("Antes de comprar peças, aumente ou tire o limite de FPS."); break;
            }
            return string.Format(Lang.T("Em {0} partidas, {1} limitou o desempenho em {2}% do tempo. {3}"), n, who, share, tip);
        }
    }
}
