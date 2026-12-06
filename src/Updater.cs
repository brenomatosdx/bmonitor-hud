using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace PCMonitor
{
    public class UpdateInfo
    {
        public Version Version;
        public string File;     // nome do arquivo no release: o instalador (.exe) ou, nas versoes antigas, um .zip
        public bool IsSetup { get { return File != null && File.EndsWith(".exe", StringComparison.OrdinalIgnoreCase); } }
        public string Sha256;   // hex minusculo, 64 caracteres
        public string ZipUrl;
        public string[] Notes = new string[0];   // novidades para o usuario final (texto simples)
    }

    // Atualizacao automatica via GitHub Releases.
    //   Cada release publica 2 arquivos: version.json e o .zip (gerados por tools\Empacotar.ps1).
    //   version.json: { "version": "2.6.0", "file": "BMonitorHUD-2.6.0.zip", "sha256": "<64 hex>" }
    // O .zip so e instalado se o SHA-256 calculado for igual ao do version.json.
    public static class Updater
    {
        // "dono/repositorio" no GitHub. Enquanto estiver como OWNER/REPO a atualizacao fica desativada.
        public static readonly string Repo = "brenomatosdx/bmonitor-hud";

        const long MaxManifestBytes = 16 * 1024;
        const long MaxZipBytes = 200L * 1024 * 1024;

        public static bool Configured
        {
            get { return Regex.IsMatch(Repo, @"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$") && !Repo.StartsWith("OWNER/", StringComparison.Ordinal); }
        }

        public static Version Current { get { return Assembly.GetExecutingAssembly().GetName().Version; } }

        // "2.5.1" (sem o quarto numero, que e sempre 0)
        public static string VersionText { get { Version v = Current; return v.Major + "." + v.Minor + "." + Math.Max(0, v.Build); } }

        static string AppDir { get { return AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'); } }

        static HttpWebRequest NewRequest(string url)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2 (nao existe no enum do .NET 4.0)
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = "BMonitorHUD-Updater";
            r.Timeout = 20000;
            r.ReadWriteTimeout = 30000;
            r.AllowAutoRedirect = true;
            return r;
        }

        // Os redirecionamentos do GitHub vao para github.com ou *.githubusercontent.com, sempre em HTTPS.
        static void CheckResponseHost(HttpWebResponse resp)
        {
            Uri u = resp.ResponseUri;
            bool ok = u.Scheme == Uri.UriSchemeHttps &&
                      (u.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
                       u.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase));
            if (!ok) throw new InvalidOperationException("Redirecionamento inesperado: " + u.Host);
        }

        static string ReleaseUrl(string path) { return "https://github.com/" + Repo + "/releases/" + path; }

        // Retorna null se ja esta na versao mais recente. Lanca excecao em caso de erro.
        public static UpdateInfo Check()
        {
            if (!Configured) throw new InvalidOperationException("Repositorio de atualizacao nao configurado.");
            string json;
            HttpWebRequest req = NewRequest(ReleaseUrl("latest/download/version.json"));
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            {
                CheckResponseHost(resp);
                if (resp.ContentLength > MaxManifestBytes) throw new InvalidDataException("version.json grande demais.");
                using (Stream s = resp.GetResponseStream())
                {
                    byte[] buf = new byte[MaxManifestBytes + 1];
                    int n = 0, r;
                    while (n < buf.Length && (r = s.Read(buf, n, buf.Length - n)) > 0) n += r;
                    if (n > MaxManifestBytes) throw new InvalidDataException("version.json grande demais.");
                    json = Encoding.UTF8.GetString(buf, 0, n);
                }
            }
            UpdateInfo info = ParseManifest(json);
            Log.Write("Atualizacao: versao atual " + Current + ", mais recente " + info.Version);
            return info.Version > Current ? info : null;
        }

        static string Field(string json, string name)
        {
            Match m = Regex.Match(json, "\"" + name + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value.Trim() : "";
        }

        // "notes": ["linha 1", "linha 2"]  ->  so texto, limitado em quantidade e tamanho (nunca e executado)
        static string[] ParseNotes(string json)
        {
            System.Collections.Generic.List<string> l = new System.Collections.Generic.List<string>();
            try
            {
                Match arr = Regex.Match(json, "\"notes\"\\s*:\\s*\\[((?:[^\\]\"]|\"(?:[^\"\\\\]|\\\\.)*\")*)\\]", RegexOptions.Singleline);
                if (!arr.Success) return l.ToArray();
                foreach (Match s in Regex.Matches(arr.Groups[1].Value, "\"((?:[^\"\\\\]|\\\\.)*)\""))
                {
                    string t = Regex.Unescape(s.Groups[1].Value).Trim();
                    if (t.Length == 0) continue;
                    if (t.Length > 300) t = t.Substring(0, 300) + "...";
                    l.Add(t);
                    if (l.Count >= 30) break;
                }
            }
            catch { }
            return l.ToArray();
        }

        // Valida tudo o que vem da rede antes de usar (versao, nome de arquivo, hash).
        public static UpdateInfo ParseManifest(string json)
        {
            string ver = Field(json, "version"), file = Field(json, "file"), sha = Field(json, "sha256");
            string setup = Field(json, "setup"), setupSha = Field(json, "setupSha256");
            if (setup.Length > 0 && setupSha.Length > 0) { file = setup; sha = setupSha; }   // o instalador tem prioridade; o .zip do release e so para versoes antigas
            if (!Regex.IsMatch(ver, @"^\d+(\.\d+){1,3}$")) throw new InvalidDataException("version.json: versao invalida.");
            if (!Regex.IsMatch(file, @"^[A-Za-z0-9._-]+\.(zip|exe)$") || file.Contains("..")) throw new InvalidDataException("version.json: nome de arquivo invalido.");
            if (!Regex.IsMatch(sha, @"^[0-9A-Fa-f]{64}$")) throw new InvalidDataException("version.json: SHA-256 invalido.");
            UpdateInfo i = new UpdateInfo();
            i.Version = new Version(ver);
            i.File = file;
            i.Sha256 = sha.ToLowerInvariant();
            i.ZipUrl = ReleaseUrl("download/v" + ver + "/" + file);
            i.Notes = ParseNotes(json);
            return i;
        }

        public static string ComputeSha256(string path)
        {
            using (FileStream fs = File.OpenRead(path))
            using (SHA256 h = SHA256.Create())
            {
                byte[] d = h.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(64);
                foreach (byte b in d) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        // Baixa o arquivo, confere o SHA-256 e prepara a instalacao. Para .zip extrai numa pasta temporaria e retorna a pasta;
        // para o instalador (.exe) retorna o caminho do proprio .exe baixado.
        public static string DownloadAndVerify(UpdateInfo info, Action<int> progress)
        {
            string work = Path.Combine(Path.GetTempPath(), "BMonitorHUD-update-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            string zip = Path.Combine(work, info.File);
            try
            {
                HttpWebRequest req = NewRequest(info.ZipUrl);
                req.Timeout = 60000;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    CheckResponseHost(resp);
                    long total = resp.ContentLength;
                    if (total > MaxZipBytes) throw new InvalidDataException("Arquivo de atualizacao grande demais.");
                    using (Stream s = resp.GetResponseStream())
                    using (FileStream fs = new FileStream(zip, FileMode.Create, FileAccess.Write))
                    {
                        byte[] buf = new byte[81920];
                        long done = 0; int n, last = -1;
                        while ((n = s.Read(buf, 0, buf.Length)) > 0)
                        {
                            done += n;
                            if (done > MaxZipBytes) throw new InvalidDataException("Arquivo de atualizacao grande demais.");
                            fs.Write(buf, 0, n);
                            if (progress != null && total > 0)
                            {
                                int pct = (int)(done * 100 / total);
                                if (pct != last) { last = pct; progress(pct); }
                            }
                        }
                    }
                }

                string actual = ComputeSha256(zip);
                if (!actual.Equals(info.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    Log.Write("SHA-256 NAO CONFERE. Esperado " + info.Sha256 + ", obtido " + actual);
                    throw new InvalidDataException("O SHA-256 do arquivo baixado nao confere com o esperado. A atualizacao foi descartada.");
                }
                Log.Write("SHA-256 conferido: " + actual);

                if (info.IsSetup) return zip;
                string stage = Path.Combine(work, "novo");
                Extract(zip, stage);
                if (!File.Exists(Path.Combine(stage, "BMonitorHUD.exe")))
                    throw new InvalidDataException("O pacote nao contem BMonitorHUD.exe.");
                File.Delete(zip);
                return stage;
            }
            catch
            {
                try { Directory.Delete(work, true); } catch { }
                throw;
            }
        }

        // Extrai protegendo contra "zip slip" (entradas com ..\ ou caminho absoluto). Se todo o conteudo
        // estiver dentro de uma unica pasta raiz, ela e removida do caminho.
        static void Extract(string zipPath, string dest)
        {
            string destFull = Path.GetFullPath(dest).TrimEnd('\\') + "\\";
            Directory.CreateDirectory(dest);
            using (ZipArchive z = ZipFile.OpenRead(zipPath))
            {
                string root = null; bool single = true;
                foreach (ZipArchiveEntry e in z.Entries)
                {
                    if (e.FullName.EndsWith("/")) continue;
                    int slash = e.FullName.IndexOf('/');
                    string top = slash < 0 ? "" : e.FullName.Substring(0, slash);
                    if (top.Length == 0) { single = false; break; }
                    if (root == null) root = top; else if (root != top) { single = false; break; }
                }
                foreach (ZipArchiveEntry e in z.Entries)
                {
                    if (e.FullName.EndsWith("/")) continue;
                    string rel = e.FullName.Replace('/', '\\');
                    if (single && root != null) rel = rel.Substring(root.Length + 1);
                    string ext = Path.GetExtension(rel).ToLowerInvariant();
                    if (ext == ".ini" || ext == ".log") continue;   // nunca sobrescreve configuracoes do usuario
                    string target = Path.GetFullPath(Path.Combine(dest, rel));
                    if (!target.StartsWith(destFull, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Caminho suspeito no pacote: " + e.FullName);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    e.ExtractToFile(target, true);
                }
            }
        }

        // Gera um .cmd temporario que espera este processo fechar, copia os arquivos novos por cima da
        // instalacao e reabre o programa. O chamador deve fechar o aplicativo logo em seguida.
        public static void StartInstaller(string stageDir)
        {
            if (stageDir.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(stageDir))
            {
                // atualizacao pelo instalador: ele fecha o programa, troca os arquivos desta pasta (sem tocar nas configuracoes) e abre de novo
                ProcessStartInfo sp = new ProcessStartInfo(stageDir, "/UPDATE /D=\"" + AppDir + "\"");
                sp.UseShellExecute = true;
                sp.WorkingDirectory = Path.GetTempPath();
                Process.Start(sp);
                Log.Write("Instalador da atualizacao iniciado (setup).");
                return;
            }
            string work = Directory.GetParent(stageDir).FullName;
            string cmd = Path.Combine(work, "atualizar.cmd");
            string app = AppDir;
            int pid = Process.GetCurrentProcess().Id;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("set TRIES=0");
            sb.AppendLine(":wait");
            sb.AppendLine("tasklist /FI \"PID eq " + pid + "\" 2>nul | find \"" + pid + "\" >nul");
            sb.AppendLine("if not errorlevel 1 (ping -n 2 127.0.0.1 >nul & goto wait)");
            sb.AppendLine(":copy");
            sb.AppendLine("xcopy \"" + stageDir + "\\*\" \"" + app + "\\\" /e /y /q /i >nul");
            sb.AppendLine("if errorlevel 1 (set /a TRIES+=1 & if %TRIES% lss 10 (ping -n 3 127.0.0.1 >nul & goto copy) else echo %date% %time% falha ao copiar a atualizacao >> \"" + Path.Combine(app, "BMonitorHUD.log") + "\")");
            sb.AppendLine("start \"\" \"" + Path.Combine(app, "BMonitorHUD.exe") + "\"");
            sb.AppendLine("rmdir /s /q \"" + work + "\" 2>nul");
            File.WriteAllText(cmd, sb.ToString(), Encoding.Default);

            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c \"\"" + cmd + "\"\"");
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            psi.WorkingDirectory = Path.GetTempPath();
            Process.Start(psi);
            Log.Write("Instalador da atualizacao iniciado.");
        }
    }
}
