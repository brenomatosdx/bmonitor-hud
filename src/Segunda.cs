using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace PCMonitor
{
    // O que o PC esta fazendo agora: microfone/camera em uso, tempo sem mexer, programa em foco, programas abertos, janela de horario
    public static class Live
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);

        static DateTime capAt = DateTime.MinValue; static bool mic, cam;
        static DateTime procAt = DateTime.MinValue; static HashSet<string> procs = new HashSet<string>();
        static uint fgPid; static string fgName = ""; static DateTime fgAt = DateTime.MinValue;

        static bool Check(RegistryKey k)
        {
            foreach (string n in k.GetSubKeyNames())
            {
                if (n == "NonPackaged") continue;
                using (RegistryKey s = k.OpenSubKey(n))
                {
                    if (s == null) continue;
                    object a = s.GetValue("LastUsedTimeStart"), b = s.GetValue("LastUsedTimeStop");
                    if (a is long && b is long && (long)a > 0 && (long)b == 0) return true;
                }
            }
            return false;
        }
        // o Windows anota no registro quando um programa abre o microfone ou a camera (parada em 0 = ainda em uso)
        static bool InUse(string cap)
        {
            try
            {
                using (RegistryKey root = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\" + cap))
                {
                    if (root == null) return false;
                    if (Check(root)) return true;
                    using (RegistryKey np = root.OpenSubKey("NonPackaged")) if (np != null && Check(np)) return true;
                }
            }
            catch { }
            return false;
        }
        static void Refresh() { if ((DateTime.Now - capAt).TotalSeconds < 2) return; capAt = DateTime.Now; mic = InUse("microphone"); cam = InUse("webcam"); }
        public static bool Mic() { Refresh(); return mic; }
        public static bool Cam() { Refresh(); return cam; }

        public static double IdleMinutes()
        {
            try { LASTINPUTINFO i = new LASTINPUTINFO(); i.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)); if (!GetLastInputInfo(ref i)) return 0; return unchecked((uint)Environment.TickCount - i.dwTime) / 60000.0; }
            catch { return 0; }
        }

        static string Norm(string n) { n = (n ?? "").Trim().ToLowerInvariant(); if (n.EndsWith(".exe")) n = n.Substring(0, n.Length - 4); return n; }
        public static bool Running(string name)
        {
            name = Norm(name); if (name.Length == 0) return false;
            if ((DateTime.Now - procAt).TotalSeconds >= 3)
            {
                procAt = DateTime.Now; HashSet<string> h = new HashSet<string>();
                try { foreach (Process p in Process.GetProcesses()) { try { h.Add(p.ProcessName.ToLowerInvariant()); } catch { } p.Dispose(); } } catch { }
                procs = h;
            }
            return procs.Contains(name);
        }
        public static string Foreground()
        {
            if ((DateTime.Now - fgAt).TotalMilliseconds < 800) return fgName;
            fgAt = DateTime.Now;
            try
            {
                uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid);
                if (pid != fgPid) { fgPid = pid; try { using (Process p = Process.GetProcessById((int)pid)) fgName = p.ProcessName.ToLowerInvariant(); } catch { fgName = ""; } }
            }
            catch { fgName = ""; }
            return fgName;
        }
        public static bool InForeground(string name) { name = Norm(name); return name.Length > 0 && Foreground() == name; }

        // "22:00-07:00" (vale a virada da meia-noite)
        public static bool InWindow(string spec)
        {
            Match m = Regex.Match(spec ?? "", @"^\s*(\d{1,2}):(\d{2})\s*-\s*(\d{1,2}):(\d{2})\s*$"); if (!m.Success) return false;
            int a = int.Parse(m.Groups[1].Value) * 60 + int.Parse(m.Groups[2].Value), b = int.Parse(m.Groups[3].Value) * 60 + int.Parse(m.Groups[4].Value), n = DateTime.Now.Hour * 60 + DateTime.Now.Minute;
            return a <= b ? (n >= a && n < b) : (n >= a || n < b);
        }

        // silencio de emergencia: saida de som e microfones (liga e desliga)
        public static bool Panic(bool on) { bool a = SysVol.SetMuted(on); bool b = AppAudio.SetMic(on); return a || b; }

        public static string Json() { Refresh(); return mic || cam ? ",\"ia\":\"" + (mic ? "m" : "") + (cam ? "c" : "") + "\"" : ""; }
    }

    // Caixa de avisos: o que scripts, Home Assistant e regras mandaram para o celular
    public static class Inbox
    {
        static readonly List<string[]> list = new List<string[]>();
        public static void Add(string text)
        {
            text = DeckStore.Clean(text, 120); if (text.Length == 0) return;
            lock (list) { list.Insert(0, new string[] { DateTime.Now.ToString("HH:mm"), text }); if (list.Count > 30) list.RemoveAt(30); }
            PhoneServer.PushAlert(text);
        }
        public static void Clear() { lock (list) list.Clear(); }
        public static string Json()
        {
            StringBuilder b = new StringBuilder("[");
            lock (list) for (int i = 0; i < list.Count && i < 15; i++) { if (i > 0) b.Append(','); b.Append("[\"").Append(list[i][0]).Append("\",\"").Append(DeckStore.JsonEsc(list[i][1])).Append("\"]"); }
            return b.Append(']').ToString();
        }
    }

    // Agenda: le um calendario .ics (Google, Outlook, iCloud) e entrega os proximos compromissos
    public static class Agenda
    {
        class Cache { public DateTime At = DateTime.MinValue; public string Json = "[]"; public bool Busy; }
        static readonly Dictionary<string, Cache> cache = new Dictionary<string, Cache>();

        public static string Get(string url)
        {
            url = (url ?? "").Trim(); if (url.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) url = "https://" + url.Substring(9);
            Uri u; if (!Uri.TryCreate(url, UriKind.Absolute, out u) || (u.Scheme != "http" && u.Scheme != "https")) return "[]";
            Cache c; lock (cache) { if (!cache.TryGetValue(url, out c)) { if (cache.Count >= 5) cache.Clear(); c = new Cache(); cache[url] = c; } }
            if (!c.Busy && (DateTime.Now - c.At).TotalMinutes >= 10) { c.Busy = true; Cache cc = c; ThreadPool.QueueUserWorkItem(delegate { try { cc.Json = Fetch(u); } catch (Exception ex) { Log.Write("Agenda: " + ex.Message); } cc.At = DateTime.Now; cc.Busy = false; }); }
            return c.Json;
        }

        static bool Public(string host)
        {
            try
            {
                foreach (IPAddress a in Dns.GetHostAddresses(host))
                {
                    if (IPAddress.IsLoopback(a)) return false;
                    byte[] b = a.GetAddressBytes();
                    if (b.Length == 4 && (b[0] == 10 || b[0] == 127 || b[0] == 0 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254))) return false;
                    if (b.Length == 16 && (a.IsIPv6LinkLocal || a.IsIPv6SiteLocal || (b[0] & 0xFE) == 0xFC)) return false;
                }
                return true;
            }
            catch { return false; }
        }

        static string Fetch(Uri u)
        {
            if (!Public(u.Host)) { Log.Write("Agenda: endereco recusado (rede local)"); return "[]"; }
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(u); r.Timeout = 8000; r.UserAgent = "BMonitorHUD"; r.AllowAutoRedirect = false;
            string txt;
            using (WebResponse w = r.GetResponse()) using (Stream s = w.GetResponseStream())
            {
                byte[] buf = new byte[2 * 1024 * 1024]; int n = 0, k;
                while (n < buf.Length && (k = s.Read(buf, n, buf.Length - n)) > 0) n += k;
                txt = Encoding.UTF8.GetString(buf, 0, n);
            }
            return Parse(txt, DateTime.Now);
        }

        class Ev { public DateTime Start, End; public bool All; public string Title = "", Rule = ""; public HashSet<string> Ex = new HashSet<string>(); }

        static bool Dt(string name, string val, out DateTime d, out bool all)
        {
            all = false; d = DateTime.MinValue; val = val.Trim();
            try
            {
                if (name.IndexOf("VALUE=DATE", StringComparison.OrdinalIgnoreCase) >= 0 && val.Length >= 8) { all = true; d = DateTime.ParseExact(val.Substring(0, 8), "yyyyMMdd", CultureInfo.InvariantCulture); return true; }
                if (val.Length == 8) { all = true; d = DateTime.ParseExact(val, "yyyyMMdd", CultureInfo.InvariantCulture); return true; }
                if (val.Length >= 15)
                {
                    d = DateTime.ParseExact(val.Substring(0, 15), "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture);
                    if (val.EndsWith("Z")) d = DateTime.SpecifyKind(d, DateTimeKind.Utc).ToLocalTime();
                    return true;
                }
            }
            catch { }
            return false;
        }

        public static string Parse(string ics, DateTime now)
        {
            List<string> lines = new List<string>();
            foreach (string raw in ics.Replace("\r\n", "\n").Split('\n')) { if ((raw.StartsWith(" ") || raw.StartsWith("\t")) && lines.Count > 0) lines[lines.Count - 1] += raw.Substring(1); else lines.Add(raw); }
            List<KeyValuePair<DateTime, string[]>> outv = new List<KeyValuePair<DateTime, string[]>>();
            Ev e = null; int count = 0; DateTime from = now.AddHours(-1), to = now.AddDays(30);
            foreach (string l in lines)
            {
                if (l == "BEGIN:VEVENT") { e = new Ev(); if (++count > 500) break; continue; }
                if (l == "END:VEVENT") { if (e != null && e.Title.Length > 0 && e.Start != DateTime.MinValue) Expand(e, from, to, outv); e = null; continue; }
                if (e == null) continue;
                int c = l.IndexOf(':'); if (c <= 0) continue; string key = l.Substring(0, c), val = l.Substring(c + 1), nm = key.Split(';')[0].ToUpperInvariant();
                bool all; DateTime d;
                if (nm == "SUMMARY") e.Title = val.Replace("\\,", ",").Replace("\\;", ";").Replace("\\n", " ").Replace("\\\\", "\\").Trim();
                else if (nm == "DTSTART" && Dt(key, val, out d, out all)) { e.Start = d; e.All = all; }
                else if (nm == "DTEND" && Dt(key, val, out d, out all)) e.End = d;
                else if (nm == "RRULE") e.Rule = val;
                else if (nm == "EXDATE") foreach (string x in val.Split(',')) if (x.Length >= 8) e.Ex.Add(x.Substring(0, 8));
            }
            outv.Sort(delegate(KeyValuePair<DateTime, string[]> a, KeyValuePair<DateTime, string[]> b) { return a.Key.CompareTo(b.Key); });
            StringBuilder sb = new StringBuilder("[");
            for (int i = 0; i < outv.Count && i < 8; i++)
            {
                long ms = (long)(outv[i].Key.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
                if (i > 0) sb.Append(',');
                sb.Append('[').Append(ms).Append(',').Append(outv[i].Value[0]).Append(",\"").Append(DeckStore.JsonEsc(outv[i].Value[1])).Append("\"]");
            }
            return sb.Append(']').ToString();
        }

        static void Expand(Ev e, DateTime from, DateTime to, List<KeyValuePair<DateTime, string[]>> o)
        {
            TimeSpan len = e.End > e.Start ? e.End - e.Start : (e.All ? TimeSpan.FromDays(1) : TimeSpan.FromHours(1));
            if (e.Rule.Length == 0)
            {
                if (e.Start + len >= from && e.Start <= to && !e.Ex.Contains(e.Start.ToString("yyyyMMdd"))) o.Add(new KeyValuePair<DateTime, string[]>(e.Start, new string[] { e.All ? "1" : "0", e.Title }));
                return;
            }
            string freq = "", until = ""; int interval = 1, cnt = 0; HashSet<DayOfWeek> days = new HashSet<DayOfWeek>();
            foreach (string part in e.Rule.Split(';'))
            {
                int q = part.IndexOf('='); if (q < 0) continue; string k = part.Substring(0, q).ToUpperInvariant(), v = part.Substring(q + 1);
                if (k == "FREQ") freq = v.ToUpperInvariant(); else if (k == "INTERVAL") int.TryParse(v, out interval); else if (k == "COUNT") int.TryParse(v, out cnt); else if (k == "UNTIL") until = v;
                else if (k == "BYDAY") foreach (string d in v.Split(',')) { string dd = d.Length > 2 ? d.Substring(d.Length - 2) : d; int ix = Array.IndexOf(new string[] { "SU", "MO", "TU", "WE", "TH", "FR", "SA" }, dd); if (ix >= 0) days.Add((DayOfWeek)ix); }
            }
            if (interval < 1) interval = 1;
            DateTime lim = to; DateTime ud; bool ua;
            if (until.Length >= 8 && Dt("", until, out ud, out ua) && ud < lim) lim = ud.AddDays(1);
            DateTime day = e.Start.Date; int n = 0, guard = 0; TimeSpan tod = e.Start - e.Start.Date;
            while (day <= lim && guard++ < 4000)
            {
                bool hit = false; int dd2 = (int)(day - e.Start.Date).TotalDays;
                if (freq == "DAILY") hit = dd2 % interval == 0;
                else if (freq == "WEEKLY")
                {
                    int wk = (int)Math.Floor((day.AddDays(-(((int)day.DayOfWeek + 6) % 7)) - e.Start.Date.AddDays(-(((int)e.Start.DayOfWeek + 6) % 7))).TotalDays / 7);
                    hit = wk % interval == 0 && (days.Count > 0 ? days.Contains(day.DayOfWeek) : day.DayOfWeek == e.Start.DayOfWeek);
                }
                else if (freq == "MONTHLY") hit = day.Day == e.Start.Day && ((day.Year - e.Start.Year) * 12 + day.Month - e.Start.Month) % interval == 0;
                else if (freq == "YEARLY") hit = day.Month == e.Start.Month && day.Day == e.Start.Day && (day.Year - e.Start.Year) % interval == 0;
                else break;
                if (hit)
                {
                    n++; if (cnt > 0 && n > cnt) break;
                    DateTime st = day + tod;
                    if (st + len >= from && st <= to && !e.Ex.Contains(day.ToString("yyyyMMdd"))) o.Add(new KeyValuePair<DateTime, string[]>(st, new string[] { e.All ? "1" : "0", e.Title }));
                }
                day = day.AddDays(1);
            }
        }
    }

    // Home Assistant: liga, desliga e le o estado de luzes, tomadas, cenas e scripts
    public static class HomeAssist
    {
        static readonly Dictionary<string, string[]> cache = new Dictionary<string, string[]>(); static readonly Dictionary<string, DateTime> cacheAt = new Dictionary<string, DateTime>();
        public static bool Configured() { return Prefs.Get("ha_url", "").Length > 0 && Prefs.Get("ha_token", "").Length > 0; }
        public static bool Conf(string url, string token)
        {
            url = (url ?? "").Trim().TrimEnd('/'); token = (token ?? "").Trim();
            Uri u; if (!Uri.TryCreate(url, UriKind.Absolute, out u) || (u.Scheme != "http" && u.Scheme != "https") || !Regex.IsMatch(token, @"^[A-Za-z0-9._\-]{20,2000}$")) return false;
            Prefs.Set("ha_url", url); Prefs.Set("ha_token", token); lock (cache) { cache.Clear(); cacheAt.Clear(); } return true;
        }
        static bool Ent(string e) { return e != null && Regex.IsMatch(e, @"^[a-z_]+\.[a-z0-9_]+$") && e.Length <= 80; }
        static string Call(string method, string path, string body)
        {
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(Prefs.Get("ha_url", "") + path); r.Method = method; r.Timeout = 5000; r.Headers["Authorization"] = "Bearer " + Prefs.Get("ha_token", ""); r.ContentType = "application/json";
            if (body != null) { byte[] d = Encoding.UTF8.GetBytes(body); r.ContentLength = d.Length; using (Stream s = r.GetRequestStream()) s.Write(d, 0, d.Length); }
            using (WebResponse w = r.GetResponse()) using (StreamReader sr = new StreamReader(w.GetResponseStream(), Encoding.UTF8)) return sr.ReadToEnd();
        }
        // {"s":"on","n":"Luz da sala"} ou {} se nao deu
        public static string State(string entity)
        {
            if (!Configured() || !Ent(entity)) return "{}";
            lock (cache) { DateTime t; string[] c; if (cacheAt.TryGetValue(entity, out t) && (DateTime.Now - t).TotalSeconds < 3 && cache.TryGetValue(entity, out c)) return "{\"s\":\"" + DeckStore.JsonEsc(c[0]) + "\",\"n\":\"" + DeckStore.JsonEsc(c[1]) + "\"}"; }
            try
            {
                string j = Call("GET", "/api/states/" + entity, null);
                Match s = Regex.Match(j, "\"state\"\\s*:\\s*\"([^\"]*)\""), n = Regex.Match(j, "\"friendly_name\"\\s*:\\s*\"([^\"]*)\"");
                string[] v = new string[] { s.Success ? s.Groups[1].Value : "", n.Success ? n.Groups[1].Value : entity };
                lock (cache) { cache[entity] = v; cacheAt[entity] = DateTime.Now; }
                return "{\"s\":\"" + DeckStore.JsonEsc(v[0]) + "\",\"n\":\"" + DeckStore.JsonEsc(v[1]) + "\"}";
            }
            catch (Exception ex) { Log.Write("Home Assistant: " + ex.Message); return "{}"; }
        }
        public static bool Act(string entity, string act)
        {
            if (!Configured() || !Ent(entity)) return false;
            string dom = entity.Substring(0, entity.IndexOf('.')), svc = act == "on" ? "turn_on" : act == "off" ? "turn_off" : "toggle";
            if (dom == "scene" || dom == "script") svc = "turn_on"; else if (dom == "automation" && act != "toggle") { } else dom = "homeassistant";
            try { Call("POST", "/api/services/" + dom + "/" + svc, "{\"entity_id\":\"" + entity + "\"}"); lock (cache) cacheAt.Remove(entity); return true; }
            catch (Exception ex) { Log.Write("Home Assistant: " + ex.Message); return false; }
        }
    }

    // Musica tocando agora: titulo, artista, capa, posicao e controles, lidos da central de midia do Windows por um ajudante em segundo plano
    public static class MediaNow
    {
        static bool wasOn; static int errN; static string lastErr = ""; static System.Diagnostics.Process proc; static string line = "{\"on\":0}"; static DateTime last = DateTime.MinValue; static Timer watch; static readonly object L = new object();
        static string Dir() { string d = Path.Combine(Path.GetTempPath(), "BMonitorHUD"); try { Directory.CreateDirectory(d); } catch { } return d; }
        public static string CoverPath() { return Path.Combine(Dir(), "capa.img"); }
        static string CmdPath() { return Path.Combine(Dir(), "midia.cmd"); }
        const string Script = @"param($cover,$cmd,$ppid)
[Console]::OutputEncoding=[System.Text.Encoding]::UTF8
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null=[Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager,Windows.Media.Control,ContentType=WindowsRuntime]
$null=[Windows.Media.Control.GlobalSystemMediaTransportControlsSessionMediaProperties,Windows.Media.Control,ContentType=WindowsRuntime]
$null=[Windows.Storage.Streams.IRandomAccessStreamWithContentType,Windows.Storage.Streams,ContentType=WindowsRuntime]
$null=[Windows.Storage.Streams.DataReader,Windows.Storage.Streams,ContentType=WindowsRuntime]
$asTask=([System.WindowsRuntimeSystemExtensions].GetMethods()|Where-Object{$_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'})[0]
function Aw($op,$t){$task=$asTask.MakeGenericMethod($t).Invoke($null,@($op));[void]$task.Wait(5000);$task.Result}
$T=[Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager]
$mgr=$null
function Pick(){
 $c=$mgr.GetCurrentSession();$all=@($mgr.GetSessions())
 $cp=$false;if($c){try{$cp=($c.GetPlaybackInfo().PlaybackStatus.ToString() -eq 'Playing')}catch{}}
 if(-not $cp){foreach($x in $all){try{if($x.GetPlaybackInfo().PlaybackStatus.ToString() -eq 'Playing'){return $x}}catch{}}}
 if($c){return $c};if($all.Count -gt 0){return $all[0]};return $null
}
$lastKey='';$cv=0;$has=0
while($true){
 if($ppid -and -not (Get-Process -Id $ppid -ErrorAction SilentlyContinue)){break}
 try{
  if($mgr -eq $null){$mgr=Aw ($T::RequestAsync()) $T;if($mgr -eq $null){throw 'sem acesso ao controle de midia do Windows'}}
  $s=Pick
  if($s -eq $null){[Console]::Out.WriteLine('{""on"":0}')}
  else{
   if(Test-Path $cmd){
    $c=(Get-Content $cmd -Raw).Trim();Remove-Item $cmd -Force -ErrorAction SilentlyContinue
    if($c -eq 'toggle'){[void](Aw ($s.TryTogglePlayPauseAsync()) ([bool]))}
    elseif($c -eq 'next'){[void](Aw ($s.TrySkipNextAsync()) ([bool]))}
    elseif($c -eq 'prev'){[void](Aw ($s.TrySkipPreviousAsync()) ([bool]))}
    elseif($c -like 'seek:*'){$sec=[double]::Parse($c.Substring(5),[Globalization.CultureInfo]::InvariantCulture);[void](Aw ($s.TryChangePlaybackPositionAsync([long]($sec*10000000))) ([bool]))}
   }
   $p=Aw ($s.TryGetMediaPropertiesAsync()) ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionMediaProperties])
   $key=[string]$p.Title+'|'+[string]$p.Artist+'|'+[string]$p.AlbumTitle
   if($key -ne $lastKey){
    $lastKey=$key;$cv++;$has=0
    try{
     $ref=$p.Thumbnail
     if($ref){
      $st=Aw ($ref.OpenReadAsync()) ([Windows.Storage.Streams.IRandomAccessStreamWithContentType])
      $m=[System.IO.WindowsRuntimeStreamExtensions].GetMethod('AsStreamForRead',[Type[]]@([Windows.Storage.Streams.IInputStream]))
      $net=$m.Invoke($null,@($st))
      $fs=[System.IO.File]::Create($cover);$net.CopyTo($fs);$fs.Close();$net.Close();$has=1
     }
    }catch{$has=0}
   }
   $pb=$s.GetPlaybackInfo();$tl=$s.GetTimelineProperties()
   $playing=($pb.PlaybackStatus.ToString() -eq 'Playing')
   $end=($tl.EndTime-$tl.StartTime).TotalSeconds;$pos=$tl.Position.TotalSeconds
   if($playing -and $end -gt 0){$pos+=((Get-Date).ToUniversalTime()-$tl.LastUpdatedTime.UtcDateTime).TotalSeconds}
   if($pos -lt 0){$pos=0};if($end -gt 0 -and $pos -gt $end){$pos=$end}
   $app=[string]$s.SourceAppUserModelId;$app=($app -replace '\.exe$','' -replace '^.*!','')
   $o=@{on=1;t=[string]$p.Title;a=[string]$p.Artist;al=[string]$p.AlbumTitle;app=$app;pl=[int]$playing;pos=[math]::Round($pos,1);dur=[math]::Round($end,1);cv=$cv;hc=$has;sk=[int]$pb.Controls.IsPlaybackPositionEnabled}
   [Console]::Out.WriteLine(($o|ConvertTo-Json -Compress))
  }
 }catch{[Console]::Out.WriteLine('{""on"":0,""e"":'+(ConvertTo-Json ([string]$_.Exception.Message) -Compress)+'}')}
 [Console]::Out.Flush()
 Start-Sleep -Milliseconds 700
}
";
        static void Ensure()
        {
            last = DateTime.Now;
            lock (L)
            {
                if (proc != null && !proc.HasExited) return;
                try
                {
                    string sp = Path.Combine(Dir(), "midia.ps1"); File.WriteAllText(sp, Script, new UTF8Encoding(true));
                    System.Diagnostics.ProcessStartInfo si = new System.Diagnostics.ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + sp + "\" \"" + CoverPath() + "\" \"" + CmdPath() + "\" " + System.Diagnostics.Process.GetCurrentProcess().Id);
                    si.UseShellExecute = false; si.CreateNoWindow = true; si.RedirectStandardOutput = true; si.StandardOutputEncoding = Encoding.UTF8; si.RedirectStandardError = true;
                    proc = System.Diagnostics.Process.Start(si); errN = 0;
                    proc.ErrorDataReceived += delegate(object s, System.Diagnostics.DataReceivedEventArgs e) { if (!string.IsNullOrEmpty(e.Data) && errN++ < 8) Log.Write("Midia: erro do leitor: " + e.Data.Trim()); };   // erros do PowerShell (bloqueio, politica) vao para o log
                    proc.EnableRaisingEvents = true; proc.Exited += delegate(object s2, EventArgs a2) { try { if (s2 == proc) Log.Write("Midia: leitor fechou sozinho (codigo " + ((System.Diagnostics.Process)s2).ExitCode + ")"); } catch { } };   // fechamento por inatividade (Stop) nao registra
                    proc.OutputDataReceived += delegate(object s, System.Diagnostics.DataReceivedEventArgs e)
                    {
                        if (string.IsNullOrEmpty(e.Data) || e.Data[0] != '{') return;
                        bool on = !e.Data.StartsWith("{\"on\":0"); if (on != wasOn) { wasOn = on; Log.Write("Midia: " + (on ? "tocando (" + (e.Data.Contains("\"app\":\"") ? e.Data.Substring(e.Data.IndexOf("\"app\":\"") + 7).Split('"')[0] : "?") + ")" : "nada tocando")); }   // registra quando a leitura liga e desliga
                        int ei = e.Data.IndexOf(",\"e\":"); string er = ei > 0 ? e.Data.Substring(ei + 5).TrimEnd('}') : "";
                        if (er != lastErr) { lastErr = er; if (er.Length > 0) Log.Write("Midia: falha ao ler: " + er); }   // so registra quando a falha muda
                        line = ei > 0 ? "{\"on\":0}" : e.Data;
                    };
                    proc.BeginOutputReadLine(); proc.BeginErrorReadLine();
                    if (watch == null) watch = new Timer(delegate { if ((DateTime.Now - last).TotalSeconds > 90) Stop(); }, null, 30000, 30000);
                }
                catch (Exception ex) { Log.Write("Midia: nao iniciei o leitor: " + ex.Message); }
            }
        }
        public static void Stop() { lock (L) { try { if (proc != null && !proc.HasExited) proc.Kill(); } catch { } proc = null; line = "{\"on\":0}"; } }
        public static string Json() { Ensure(); return line; }
        public static bool Cmd(string c, double sec)
        {
            Ensure();
            if (c == "toggle" || c == "next" || c == "prev") { try { File.WriteAllText(CmdPath(), c); return true; } catch { return false; } }
            if (c == "seek" && sec >= 0 && sec < 86400) { try { File.WriteAllText(CmdPath(), "seek:" + sec.ToString("0.#", CultureInfo.InvariantCulture)); return true; } catch { return false; } }
            return false;
        }
        public static byte[] Cover() { try { using (FileStream f = new FileStream(CoverPath(), FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { if (f.Length > 8 * 1024 * 1024) return null; byte[] b = new byte[f.Length]; int n = 0, k; while (n < b.Length && (k = f.Read(b, n, b.Length - n)) > 0) n += k; return b; } } catch { return null; } }
    }
}
