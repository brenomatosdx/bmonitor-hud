using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace PCMonitor
{
    // ══════════════════════════════════════════════════════════════════════════
    //  Limpeza de disco: so arquivos que o Windows e os jogos recriam sozinhos.
    //  Nada de registro, documentos ou configuracoes.
    // ══════════════════════════════════════════════════════════════════════════
    public class CleanCat
    {
        public string Name, Desc, Pattern = "*";
        public string[] Dirs = new string[0], Files = new string[0];
        public bool Recycle, Default = true;
        public long Size;
    }

    public static class DiskCleaner
    {
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string root, ref SHQUERYRBINFO info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);

        static string Local { get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }
        static string Prog { get { return Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData); } }
        static string Win { get { return Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows"; } }

        public static List<CleanCat> Categories()
        {
            List<CleanCat> l = new List<CleanCat>();
            CleanCat c;

            c = new CleanCat(); c.Name = Lang.T("Arquivos temporários"); c.Desc = Lang.T("Sobras de instalações e programas (só os com mais de 1 dia)");
            c.Dirs = new string[] { Path.GetTempPath(), Path.Combine(Win, "Temp") }; l.Add(c);

            c = new CleanCat(); c.Name = Lang.T("Lixeira"); c.Desc = Lang.T("Tudo o que está na lixeira de todos os discos"); c.Recycle = true; l.Add(c);

            c = new CleanCat(); c.Name = Lang.T("Cache do Windows Update"); c.Desc = Lang.T("Atualizações já instaladas que ficaram no disco");
            c.Dirs = new string[] { Path.Combine(Win, @"SoftwareDistribution\Download"), Path.Combine(Win, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache") }; l.Add(c);

            c = new CleanCat(); c.Name = Lang.T("Relatórios de erro e despejos de memória"); c.Desc = Lang.T("Arquivos de falhas antigas, úteis só para suporte técnico");
            c.Dirs = new string[] { Path.Combine(Prog, @"Microsoft\Windows\WER\ReportArchive"), Path.Combine(Prog, @"Microsoft\Windows\WER\ReportQueue"), Path.Combine(Local, "CrashDumps"), Path.Combine(Win, "Minidump") };
            c.Files = new string[] { Path.Combine(Win, "MEMORY.DMP") }; l.Add(c);

            c = new CleanCat(); c.Name = Lang.T("Miniaturas do Explorer"); c.Desc = Lang.T("As imagens de prévia são refeitas quando você abre a pasta");
            c.Dirs = new string[] { Path.Combine(Local, @"Microsoft\Windows\Explorer") }; c.Pattern = "thumbcache_*.db"; l.Add(c);

            c = new CleanCat(); c.Name = Lang.T("Cache de shaders (NVIDIA, AMD, DirectX)"); c.Desc = Lang.T("Os jogos refazem na próxima abertura, que pode engasgar uma vez. Só limpe se tiver problema de imagem");
            c.Default = false;
            c.Dirs = new string[] { Path.Combine(Local, @"NVIDIA\DXCache"), Path.Combine(Local, @"NVIDIA\GLCache"), Path.Combine(Prog, @"NVIDIA Corporation\NV_Cache"),
                Path.Combine(Local, @"AMD\DxCache"), Path.Combine(Local, @"AMD\DxcCache"), Path.Combine(Local, @"AMD\GLCache"), Path.Combine(Local, "D3DSCache") };
            l.Add(c);
            return l;
        }

        public static long Scan(CleanCat c) { return Run(c, false); }
        public static long Clean(CleanCat c) { return Run(c, true); }

        static long Run(CleanCat c, bool delete)
        {
            if (c.Recycle)
            {
                try
                {
                    SHQUERYRBINFO i = new SHQUERYRBINFO(); i.cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO));
                    long before = SHQueryRecycleBin(null, ref i) == 0 ? i.i64Size : 0;
                    if (delete && before > 0) SHEmptyRecycleBin(IntPtr.Zero, null, 7);   // sem confirmacao, sem janela, sem som
                    return before;
                }
                catch { return 0; }
            }
            long sum = 0;
            // so o Temp respeita o limite de 1 dia; as demais categorias sao cache puro
            DateTime limit = c.Name == Lang.T("Arquivos temporários") ? DateTime.Now.AddDays(-1) : DateTime.MaxValue;
            foreach (string d in c.Dirs) sum += Walk(d, c.Pattern, limit, delete);
            foreach (string f in c.Files) sum += One(f, DateTime.MaxValue, delete);
            return sum;
        }

        static long One(string f, DateTime limit, bool delete)
        {
            try
            {
                FileInfo fi = new FileInfo(f);
                if (!fi.Exists || fi.LastWriteTime > limit) return 0;
                long len = fi.Length;
                if (delete) { fi.Attributes = FileAttributes.Normal; fi.Delete(); }
                return len;
            }
            catch { return 0; }   // arquivo em uso ou sem permissao: ignora
        }

        static long Walk(string dir, string pattern, DateTime limit, bool delete)
        {
            long sum = 0;
            try
            {
                if (!Directory.Exists(dir)) return 0;
                foreach (string f in Directory.GetFiles(dir, pattern)) sum += One(f, limit, delete);
                foreach (string s in Directory.GetDirectories(dir))
                {
                    sum += Walk(s, pattern, limit, delete);
                    if (delete) { try { if (Directory.GetFileSystemEntries(s).Length == 0) Directory.Delete(s); } catch { } }
                }
            }
            catch { }
            return sum;
        }

        public static string Fmt(long b)
        {
            if (b >= 1073741824L) return (b / 1073741824.0).ToString("0.0") + " GB";
            if (b >= 1048576L) return (b / 1048576L) + " MB";
            if (b > 0) return Math.Max(1, b / 1024L) + " KB";
            return "0";
        }
    }

    public class CleanupForm : Form
    {
        ListView lv; Button scan, go; Label status;
        List<CleanCat> cats = new List<CleanCat>();
        volatile bool busy;

        public CleanupForm()
        {
            Text = Lang.T("Limpeza de disco");
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true; ShowInTaskbar = false;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(760, 440);
            MinimizeBox = false; MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;

            Label top = new Label();
            top.Text = Lang.T("Apaga só arquivos que o Windows e os jogos recriam sozinhos: nada de documentos, programas ou configurações. Marque o que quer limpar. Arquivos em uso são ignorados.");
            top.SetBounds(10, 8, 740, 40); Controls.Add(top);

            lv = new ListView();
            lv.View = View.Details; lv.CheckBoxes = true; lv.FullRowSelect = true;
            lv.Columns.Add(Lang.T("O que limpar"), 250); lv.Columns.Add(Lang.T("Tamanho"), 90); lv.Columns.Add(Lang.T("Detalhes"), 380);
            lv.SetBounds(10, 52, 740, 300); Controls.Add(lv);

            status = new Label(); status.SetBounds(10, 360, 740, 22); Controls.Add(status);

            scan = new GamerButton(); scan.Text = Lang.T("Verificar de novo"); scan.SetBounds(10, 394, 150, 32);
            scan.Click += delegate { Rescan(); };
            go = new GamerButton(); go.Text = Lang.T("Limpar selecionados"); go.SetBounds(440, 394, 200, 32);
            go.Click += delegate { Clean(); };
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(650, 394, 100, 32);
            close.Click += delegate { Close(); };
            Controls.Add(scan); Controls.Add(go); Controls.Add(close);
            lv.ItemChecked += delegate { UpdateTotal(); };
            Theme.Apply(this);
            Rescan();
        }

        void SetBusy(bool b, string msg) { busy = b; scan.Enabled = !b; go.Enabled = !b; lv.Enabled = !b; status.Text = msg; }

        void Rescan()
        {
            if (busy) return;
            SetBusy(true, Lang.T("Verificando o que pode ser limpo..."));
            cats = DiskCleaner.Categories();
            Thread t = new Thread(delegate()
            {
                foreach (CleanCat c in cats) { try { c.Size = DiskCleaner.Scan(c); } catch { } }
                try { BeginInvoke(new MethodInvoker(Fill)); } catch { }
            });
            t.IsBackground = true; t.Start();
        }

        void Fill()
        {
            lv.Items.Clear();
            foreach (CleanCat c in cats)
            {
                ListViewItem li = new ListViewItem(c.Name);
                li.SubItems.Add(DiskCleaner.Fmt(c.Size)); li.SubItems.Add(c.Desc);
                li.Tag = c; li.Checked = c.Default && c.Size > 0;
                lv.Items.Add(li);
            }
            SetBusy(false, "");
            UpdateTotal();
        }

        void UpdateTotal()
        {
            if (busy) return;
            long sum = 0;
            foreach (ListViewItem li in lv.Items) { CleanCat c = li.Tag as CleanCat; if (c != null && li.Checked) sum += c.Size; }
            status.Text = Lang.T("Dá para liberar cerca de ") + DiskCleaner.Fmt(sum) + ".";
        }

        void Clean()
        {
            if (busy) return;
            List<CleanCat> pick = new List<CleanCat>();
            foreach (ListViewItem li in lv.Items) { CleanCat c = li.Tag as CleanCat; if (c != null && li.Checked) pick.Add(c); }
            if (pick.Count == 0) { status.Text = Lang.T("Marque pelo menos um item."); return; }
            SetBusy(true, Lang.T("Limpando..."));
            Thread t = new Thread(delegate()
            {
                long freed = 0;
                foreach (CleanCat c in pick) { try { freed += DiskCleaner.Clean(c); } catch { } }
                Log.Write("Limpeza de disco: " + DiskCleaner.Fmt(freed) + " liberados");
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        SetBusy(false, "");
                        MessageBox.Show(this, Lang.T("Liberados cerca de ") + DiskCleaner.Fmt(freed) + ".", Lang.T("Limpeza de disco"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                        Rescan();
                    }));
                }
                catch { }
            });
            t.IsBackground = true; t.Start();
        }
    }
}
