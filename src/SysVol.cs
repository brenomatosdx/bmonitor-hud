using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace PCMonitor
{
    // Volume, mudo e nivel de som do dispositivo de audio padrao do Windows (Core Audio), para os widgets animados do celular
    public static class SysVol
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCom { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
            [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
            [PreserveSig] int GetChannelCount(out uint count);
            [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid ctx);
            [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
            [PreserveSig] int GetMasterVolumeLevel(out float db);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
            [PreserveSig] int SetChannelVolumeLevel(uint ch, float db, ref Guid ctx);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint ch, float level, ref Guid ctx);
            [PreserveSig] int GetChannelVolumeLevel(uint ch, out float db);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint ch, out float level);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }

        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioMeterInformation
        {
            [PreserveSig] int GetPeakValue(out float peak);
        }

        static readonly Guid IidVol = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        static readonly Guid IidMeter = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");

        // 0..100 a partir do valor escalar do Windows (0.0 a 1.0)
        public static int ToPercent(float scalar)
        {
            int p = (int)Math.Round(scalar * 100.0);
            return p < 0 ? 0 : p > 100 ? 100 : p;
        }

        static IMMDevice DefaultDevice()
        {
            IMMDeviceEnumerator en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            try { IMMDevice d; return en.GetDefaultAudioEndpoint(0, 1, out d) == 0 ? d : null; }   // 0 = saida (alto-falantes), 1 = multimidia
            finally { Marshal.ReleaseComObject(en); }
        }

        static object Activate(IMMDevice d, Guid iid)
        {
            object o; return d.Activate(ref iid, 23, IntPtr.Zero, out o) == 0 ? o : null;   // 23 = qualquer contexto
        }

        static void Free(object o) { if (o != null) { try { Marshal.ReleaseComObject(o); } catch { } } }

        // volume (0 a 100), mudo e nivel de som saindo agora (0 a 100); false se o Windows nao tem dispositivo de audio
        public static bool Read(out int percent, out bool mute, out int level)
        {
            percent = 0; mute = false; level = 0;
            IMMDevice d = null; object ov = null, om = null;
            try
            {
                d = DefaultDevice(); if (d == null) return false;
                ov = Activate(d, IidVol); IAudioEndpointVolume v = ov as IAudioEndpointVolume; if (v == null) return false;
                float f; if (v.GetMasterVolumeLevelScalar(out f) != 0) return false;
                percent = ToPercent(f);
                bool m; if (v.GetMute(out m) == 0) mute = m;
                om = Activate(d, IidMeter); IAudioMeterInformation mi = om as IAudioMeterInformation;
                if (mi != null)
                {
                    float mx = 0;
                    for (int i = 0; i < 3; i++) { float p; if (mi.GetPeakValue(out p) == 0 && p > mx) mx = p; if (i < 2) Thread.Sleep(10); }
                    level = ToPercent(mx);
                }
                return true;
            }
            catch { return false; }
            finally { Free(om); Free(ov); Free(d); }
        }

        // ajusta o volume (0 a 100); se o som estava mudo e o volume sobe, tira do mudo
        public static bool SetPercent(int percent)
        {
            if (percent < 0) percent = 0; if (percent > 100) percent = 100;
            IMMDevice d = null; object ov = null;
            try
            {
                d = DefaultDevice(); if (d == null) return false;
                ov = Activate(d, IidVol); IAudioEndpointVolume v = ov as IAudioEndpointVolume; if (v == null) return false;
                Guid ctx = Guid.Empty;
                if (v.SetMasterVolumeLevelScalar(percent / 100f, ref ctx) != 0) return false;
                if (percent > 0) v.SetMute(false, ref ctx);
                return true;
            }
            catch { return false; }
            finally { Free(ov); Free(d); }
        }

        // muda so o mudo da saida padrao (silencio de emergencia)
        public static bool SetMuted(bool on)
        {
            IMMDevice d = null; object ov = null;
            try
            {
                d = DefaultDevice(); if (d == null) return false;
                ov = Activate(d, IidVol); IAudioEndpointVolume v = ov as IAudioEndpointVolume; if (v == null) return false;
                Guid ctx = Guid.Empty; return v.SetMute(on, ref ctx) == 0;
            }
            catch { return false; }
            finally { Free(ov); Free(d); }
        }

        public static string JsonOf(int percent, bool mute, int level)
        {
            return "{\"v\":" + percent + ",\"m\":" + (mute ? 1 : 0) + ",\"p\":" + level + "}";
        }

        // estado do audio para o status do celular; null se nao ha dispositivo de audio
        public static string Json()
        {
            int p, l; bool m;
            return Read(out p, out m, out l) ? JsonOf(p, m, l) : null;
        }
    }

    // Audio do Discord (volume e mudo so do Discord no mixer do Windows) e mudo do microfone padrao, para os botoes do Discord da Mesa
    public static class AppAudio
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCom { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int Item(uint i, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        }

        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionManager2
        {
            [PreserveSig] int GetAudioSessionControl(IntPtr guid, int flags, out IntPtr ctl);
            [PreserveSig] int GetSimpleAudioVolume(IntPtr guid, int flags, out IntPtr vol);
            [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator e);
        }

        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionEnumerator
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int GetSession(int i, out IAudioSessionControl2 s);
        }

        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionControl2
        {
            [PreserveSig] int GetState(out int state);
            [PreserveSig] int GetDisplayName(out IntPtr name);
            [PreserveSig] int SetDisplayName(IntPtr name, IntPtr ctx);
            [PreserveSig] int GetIconPath(out IntPtr path);
            [PreserveSig] int SetIconPath(IntPtr path, IntPtr ctx);
            [PreserveSig] int GetGroupingParam(out Guid g);
            [PreserveSig] int SetGroupingParam(IntPtr g, IntPtr ctx);
            [PreserveSig] int RegisterAudioSessionNotification(IntPtr n);
            [PreserveSig] int UnregisterAudioSessionNotification(IntPtr n);
            [PreserveSig] int GetSessionIdentifier(out IntPtr id);
            [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr id);
            [PreserveSig] int GetProcessId(out uint pid);
        }

        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISimpleAudioVolume
        {
            [PreserveSig] int SetMasterVolume(float level, ref Guid ctx);
            [PreserveSig] int GetMasterVolume(out float level);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
            [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
            [PreserveSig] int GetChannelCount(out uint count);
            [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid ctx);
            [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
            [PreserveSig] int GetMasterVolumeLevel(out float db);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
            [PreserveSig] int SetChannelVolumeLevel(uint ch, float db, ref Guid ctx);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint ch, float level, ref Guid ctx);
            [PreserveSig] int GetChannelVolumeLevel(uint ch, out float db);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint ch, out float level);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }

        static readonly Guid IidMgr = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
        static readonly Guid IidVol = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        static readonly object gate = new object();

        static void Free(object o) { if (o != null) { try { Marshal.ReleaseComObject(o); } catch { } } }

        // nomes do Discord (normal, PTB e Canary); o nome de cada processo fica guardado para nao consultar o Windows a cada leitura
        public static bool IsDiscordName(string n)
        {
            if (n == null) return false; n = n.ToLowerInvariant();
            return n == "discord" || n == "discordptb" || n == "discordcanary" || n == "discorddevelopment";
        }
        static readonly Dictionary<uint, bool> pidCache = new Dictionary<uint, bool>();
        static bool IsDiscordPid(uint pid)
        {
            if (pid == 0) return false;
            bool r; if (pidCache.TryGetValue(pid, out r)) return r;
            try { using (Process p = Process.GetProcessById((int)pid)) r = IsDiscordName(p.ProcessName); } catch { r = false; }
            if (pidCache.Count > 200) pidCache.Clear();
            pidCache[pid] = r; return r;
        }

        // percorre as sessoes de audio do Discord em todas as saidas ativas; fn recebe o volume de cada uma (chamar dentro do lock)
        static int ForDiscord(Action<ISimpleAudioVolume> fn)
        {
            int n = 0; IMMDeviceEnumerator en = null; IMMDeviceCollection col = null;
            try
            {
                en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                if (en.EnumAudioEndpoints(0, 1, out col) != 0 || col == null) return 0;   // 0 = saida, 1 = so dispositivos ativos
                uint cnt; if (col.GetCount(out cnt) != 0) return 0;
                for (uint i = 0; i < cnt; i++)
                {
                    IMMDevice d = null; object om = null; IAudioSessionEnumerator se = null;
                    try
                    {
                        if (col.Item(i, out d) != 0 || d == null) continue;
                        Guid iid = IidMgr; if (d.Activate(ref iid, 23, IntPtr.Zero, out om) != 0) continue;
                        IAudioSessionManager2 m = om as IAudioSessionManager2; if (m == null || m.GetSessionEnumerator(out se) != 0 || se == null) continue;
                        int sc; if (se.GetCount(out sc) != 0) continue;
                        for (int k = 0; k < sc; k++)
                        {
                            IAudioSessionControl2 s = null;
                            try
                            {
                                if (se.GetSession(k, out s) != 0 || s == null) continue;
                                uint pid; if (s.GetProcessId(out pid) != 0 || !IsDiscordPid(pid)) continue;
                                ISimpleAudioVolume v = s as ISimpleAudioVolume; if (v == null) continue;
                                fn(v); n++;
                            }
                            catch { }
                            finally { Free(s); }
                        }
                    }
                    catch { }
                    finally { Free(se); Free(om); Free(d); }
                }
            }
            catch { }
            finally { Free(col); Free(en); }
            return n;
        }

        static int ForAll(Action<uint, ISimpleAudioVolume> fn)
        {
            int n = 0; IMMDeviceEnumerator en = null; IMMDeviceCollection col = null;
            try
            {
                en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                if (en.EnumAudioEndpoints(0, 1, out col) != 0 || col == null) return 0;   // 0 = saida, 1 = so dispositivos ativos
                uint cnt; if (col.GetCount(out cnt) != 0) return 0;
                for (uint i = 0; i < cnt; i++)
                {
                    IMMDevice d = null; object om = null; IAudioSessionEnumerator se = null;
                    try
                    {
                        if (col.Item(i, out d) != 0 || d == null) continue;
                        Guid iid = IidMgr; if (d.Activate(ref iid, 23, IntPtr.Zero, out om) != 0) continue;
                        IAudioSessionManager2 m = om as IAudioSessionManager2; if (m == null || m.GetSessionEnumerator(out se) != 0 || se == null) continue;
                        int sc; if (se.GetCount(out sc) != 0) continue;
                        for (int k = 0; k < sc; k++)
                        {
                            IAudioSessionControl2 s = null;
                            try
                            {
                                if (se.GetSession(k, out s) != 0 || s == null) continue;
                                uint pid; if (s.GetProcessId(out pid) != 0) continue;
                                ISimpleAudioVolume v = s as ISimpleAudioVolume; if (v == null) continue;
                                fn(pid, v); n++;
                            }
                            catch { }
                            finally { Free(s); }
                        }
                    }
                    catch { }
                    finally { Free(se); Free(om); Free(d); }
                }
            }
            catch { }
            finally { Free(col); Free(en); }
            return n;
        }

        // ---- mixer: volume e mudo de cada programa que esta tocando som (agrupado pelo nome do processo) ----
        public class MixApp { public string Name; public int Vol; public bool Mute; }
        static string ProcName(uint pid)
        {
            if (pid == 0) return null;
            try { using (Process p = Process.GetProcessById((int)pid)) return p.ProcessName; } catch { return null; }
        }
        public static List<MixApp> MixList()
        {
            List<MixApp> l = new List<MixApp>(); Dictionary<string, MixApp> map = new Dictionary<string, MixApp>();
            lock (gate) ForAll(delegate(uint pid, ISimpleAudioVolume v)
            {
                string n = ProcName(pid); if (n == null) return;
                float f; bool m; if (v.GetMasterVolume(out f) != 0) return; if (v.GetMute(out m) != 0) m = false;
                MixApp a; int pc = SysVol.ToPercent(f);
                if (!map.TryGetValue(n, out a)) { a = new MixApp(); a.Name = n; a.Vol = pc; a.Mute = m; map[n] = a; l.Add(a); }
                else { a.Vol = Math.Max(a.Vol, pc); a.Mute = a.Mute && m; }
            });
            return l;
        }
        public static bool MixSet(string name, int pct)
        {
            if (string.IsNullOrEmpty(name)) return false; if (pct < 0) pct = 0; if (pct > 100) pct = 100; int hit = 0;
            lock (gate) ForAll(delegate(uint pid, ISimpleAudioVolume v)
            {
                string n = ProcName(pid); if (n == null || !n.Equals(name, StringComparison.OrdinalIgnoreCase)) return;
                Guid g = Guid.Empty; v.SetMasterVolume(pct / 100f, ref g); if (pct > 0) v.SetMute(false, ref g); hit++;
            });
            return hit > 0;
        }
        public static bool MixMute(string name)
        {
            if (string.IsNullOrEmpty(name)) return false; int hit = 0; bool cur = false, first = true;
            lock (gate)
            {
                ForAll(delegate(uint pid, ISimpleAudioVolume v) { string n = ProcName(pid); bool m; if (n != null && n.Equals(name, StringComparison.OrdinalIgnoreCase) && v.GetMute(out m) == 0) { if (first) { cur = m; first = false; } } });
                if (first) return false;
                ForAll(delegate(uint pid, ISimpleAudioVolume v) { string n = ProcName(pid); if (n == null || !n.Equals(name, StringComparison.OrdinalIgnoreCase)) return; Guid g = Guid.Empty; v.SetMute(!cur, ref g); hit++; });
            }
            return hit > 0;
        }

        // volume (0 a 100) e mudo do Discord no mixer do Windows; false se o Discord nao tem audio aberto
        public static bool ReadDiscord(out int percent, out bool mute)
        {
            int p = 0; bool m = false, any = false; int n;
            lock (gate) n = ForDiscord(delegate(ISimpleAudioVolume v)
            {
                float f; bool mm;
                if (v.GetMasterVolume(out f) == 0) p = Math.Max(p, SysVol.ToPercent(f));
                if (v.GetMute(out mm) == 0) { if (!any) m = mm; else m = m && mm; any = true; }
            });
            percent = p; mute = m; return n > 0;
        }

        public static bool SetDiscordPercent(int percent)
        {
            if (percent < 0) percent = 0; if (percent > 100) percent = 100;
            lock (gate) return ForDiscord(delegate(ISimpleAudioVolume v) { Guid g = Guid.Empty; v.SetMasterVolume(percent / 100f, ref g); if (percent > 0) v.SetMute(false, ref g); }) > 0;
        }

        public static bool StepDiscord(int delta)
        {
            int p; bool m; if (!ReadDiscord(out p, out m)) return false;
            return SetDiscordPercent(p + delta);
        }

        public static bool ToggleDiscordMute()
        {
            int p; bool m; if (!ReadDiscord(out p, out m)) return false;
            lock (gate) return ForDiscord(delegate(ISimpleAudioVolume v) { Guid g = Guid.Empty; v.SetMute(!m, ref g); }) > 0;
        }

        // mudo do microfone padrao do Windows (e do de comunicacao, se for outro); vale para todos os programas
        static int ForMic(Action<IAudioEndpointVolume> fn)
        {
            int n = 0; IMMDeviceEnumerator en = null;
            try
            {
                en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                foreach (int role in new int[] { 0, 2 })   // 0 = console, 2 = comunicacao
                {
                    IMMDevice d = null; object ov = null;
                    try
                    {
                        if (en.GetDefaultAudioEndpoint(1, role, out d) != 0 || d == null) continue;   // 1 = captura
                        Guid iid = IidVol; if (d.Activate(ref iid, 23, IntPtr.Zero, out ov) != 0) continue;
                        IAudioEndpointVolume v = ov as IAudioEndpointVolume; if (v == null) continue;
                        fn(v); n++;
                    }
                    catch { }
                    finally { Free(ov); Free(d); }
                }
            }
            catch { }
            finally { Free(en); }
            return n;
        }

        public static bool ReadMic(out bool mute)
        {
            bool m = false; int n;
            lock (gate) n = ForMic(delegate(IAudioEndpointVolume v) { bool mm; if (v.GetMute(out mm) == 0 && mm) m = true; });
            mute = m; return n > 0;
        }

        public static bool SetMic(bool mute)
        {
            lock (gate) return ForMic(delegate(IAudioEndpointVolume v) { Guid g = Guid.Empty; v.SetMute(mute, ref g); }) > 0;
        }

        public static bool ToggleMic()
        {
            bool m; if (!ReadMic(out m)) return false;
            lock (gate) return ForMic(delegate(IAudioEndpointVolume v) { Guid g = Guid.Empty; v.SetMute(!m, ref g); }) > 0;
        }

        // pedaco do status do celular: "dc" (volume e mudo do Discord) e "mi" (mic mudo); vazio se nao ha nada a mostrar
        public static string Json(bool discord, bool mic)
        {
            StringBuilder b = new StringBuilder();
            int p; bool m;
            if (discord && ReadDiscord(out p, out m)) b.Append(",\"dc\":{\"v\":").Append(p).Append(",\"m\":").Append(m ? 1 : 0).Append("}");
            if (mic && ReadMic(out m)) b.Append(",\"mi\":").Append(m ? 1 : 0);
            return b.ToString();
        }
    }

    // Saidas de audio do Windows: lista e troca da padrao (interface IPolicyConfig, sem documentacao oficial mas estavel desde o Windows 7)
    public static class OutDev
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class EnumCom { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnum { [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IColl c); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDev d); }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IColl { [PreserveSig] int GetCount(out uint n); [PreserveSig] int Item(uint i, out IDev d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDev
        {
            [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
            [PreserveSig] int OpenPropertyStore(int access, out IProp s);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out int st);
        }
        [StructLayout(LayoutKind.Sequential)] struct PKey { public Guid Fmt; public uint Pid; }
        [StructLayout(LayoutKind.Sequential)] struct PVar { public ushort Vt, R1, R2, R3; public IntPtr P, Q; }
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IProp
        {
            [PreserveSig] int GetCount(out uint c); [PreserveSig] int GetAt(uint i, out PKey k);
            [PreserveSig] int GetValue(ref PKey k, out PVar v); [PreserveSig] int SetValue(ref PKey k, ref PVar v); [PreserveSig] int Commit();
        }
        [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class PolicyCom { }
        [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicy
        {
            [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string id, out IntPtr f);
            [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, int def, out IntPtr f);
            [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id);
            [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr ep, IntPtr mix);
            [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, int def, out long d, out long m);
            [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, ref long p);
            [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr m);
            [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr m);
            [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, ref PKey k, out PVar v);
            [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, ref PKey k, ref PVar v);
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
            [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string id, int vis);
        }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PVar v);

        public class Dev { public string Id, Name; public bool Def; }

        static string FriendlyName(IDev d)
        {
            IProp ps = null;
            try
            {
                if (d.OpenPropertyStore(0, out ps) != 0 || ps == null) return "";
                PKey k = new PKey(); k.Fmt = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"); k.Pid = 14;
                PVar v; if (ps.GetValue(ref k, out v) != 0) return "";
                string r = v.Vt == 31 && v.P != IntPtr.Zero ? Marshal.PtrToStringUni(v.P) : ""; PropVariantClear(ref v); return r ?? "";
            }
            catch { return ""; }
            finally { if (ps != null) { try { Marshal.ReleaseComObject(ps); } catch { } } }
        }

        public static List<Dev> List()
        {
            List<Dev> l = new List<Dev>(); IEnum en = null; IColl col = null; IDev def = null; string defId = "";
            try
            {
                en = (IEnum)new EnumCom();
                if (en.GetDefaultAudioEndpoint(0, 1, out def) == 0 && def != null) def.GetId(out defId);
                if (en.EnumAudioEndpoints(0, 1, out col) != 0 || col == null) return l;
                uint n; if (col.GetCount(out n) != 0) return l;
                for (uint i = 0; i < n; i++)
                {
                    IDev d = null;
                    try
                    {
                        if (col.Item(i, out d) != 0 || d == null) continue;
                        Dev x = new Dev(); d.GetId(out x.Id); x.Name = FriendlyName(d); x.Def = x.Id == defId; if (x.Name.Length == 0) x.Name = "?"; l.Add(x);
                    }
                    catch { }
                    finally { if (d != null) { try { Marshal.ReleaseComObject(d); } catch { } } }
                }
            }
            catch { }
            finally { if (col != null) { try { Marshal.ReleaseComObject(col); } catch { } } if (def != null) { try { Marshal.ReleaseComObject(def); } catch { } } if (en != null) { try { Marshal.ReleaseComObject(en); } catch { } } }
            return l;
        }

        // so troca para um dispositivo que a propria lista do Windows acabou de mostrar
        public static bool SetDefaultByName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            foreach (Dev d in List())
                if (d.Name == name)
                {
                    if (d.Def) return true;
                    try { IPolicy p = (IPolicy)new PolicyCom(); int a = p.SetDefaultEndpoint(d.Id, 0), b = p.SetDefaultEndpoint(d.Id, 1), c = p.SetDefaultEndpoint(d.Id, 2); Marshal.ReleaseComObject(p); return a == 0 || b == 0; }
                    catch (Exception ex) { Log.Write("Saida de audio: " + ex.Message); return false; }
                }
            return false;
        }
    }
}
