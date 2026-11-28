using System;
using System.Drawing;
using System.Windows.Forms;

namespace PCMonitor
{
    // Janela com as novidades: antes de instalar (Atualizar agora / Agora nao) e depois de atualizar (Entendi).
    public class UpdateDialog : Form
    {
        UpdateDialog(string title, string intro, string[] notes, string version, bool askInstall)
        {
            Text = Lang.T("BMonitor HUD");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = false;
            TopMost = true;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(520, 440);

            HeaderPanel head = new HeaderPanel();
            head.Title = title; head.RightText = "v" + version;
            head.SetBounds(0, 0, 520, 64);
            Controls.Add(head);

            Label li = new Label();
            li.Text = intro;
            li.SetBounds(24, 78, 472, 40);
            Controls.Add(li);

            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            foreach (string n in notes) { if (sb.Length > 0) sb.Append("\r\n\r\n"); sb.Append("•  ").Append(n); }
            if (notes.Length == 0) sb.Append(Lang.T("Melhorias e correções gerais."));
            TextBox tb = new TextBox();
            tb.Multiline = true; tb.ReadOnly = true; tb.ScrollBars = ScrollBars.Vertical; tb.TabStop = false;
            tb.Font = new Font(Lang.T("Segoe UI"), 10);
            tb.Text = sb.ToString();
            tb.SetBounds(24, 122, 472, 240);
            Controls.Add(tb);

            if (askInstall)
            {
                GamerButton yes = new GamerButton(); yes.Primary = true; yes.Text = Lang.T("Atualizar agora"); yes.SetBounds(262, 386, 140, 36);
                yes.Click += delegate { DialogResult = DialogResult.Yes; Close(); };
                GamerButton no = new GamerButton(); no.Text = Lang.T("Agora não"); no.SetBounds(410, 386, 86, 36);
                no.Click += delegate { DialogResult = DialogResult.No; Close(); };
                Controls.Add(yes); Controls.Add(no);
                Label hint = new Label(); hint.Text = Lang.T("O programa fecha e reabre sozinho."); hint.ForeColor = Theme.Dim; hint.SetBounds(24, 396, 230, 20);
                Controls.Add(hint);
                AcceptButton = yes; CancelButton = no;
            }
            else
            {
                GamerButton ok = new GamerButton(); ok.Primary = true; ok.Text = Lang.T("Bora jogar!"); ok.SetBounds(356, 386, 140, 36);
                ok.Click += delegate { Close(); };
                Controls.Add(ok);
                AcceptButton = ok; CancelButton = ok;
            }
            Theme.Apply(this);
            tb.BackColor = Theme.Input; tb.ForeColor = Theme.Text;
        }

        // true = o usuario quer atualizar agora
        public static bool AskUpdate(IWin32Window owner, UpdateInfo info)
        {
            string intro = Lang.T("Você está na versão ") + Updater.VersionText + Lang.T(". A versão ") + info.Version + Lang.T(" traz estas novidades:");
            using (UpdateDialog d = new UpdateDialog(Lang.T("Atualização disponível"), intro, info.Notes ?? new string[0], info.Version.ToString(), true))
                return d.ShowDialog(owner) == DialogResult.Yes;
        }

        // Depois de atualizar: mostra o que mudou (nao bloqueia o programa).
        public static void ShowNews(string[] notes, string version)
        {
            UpdateDialog d = new UpdateDialog(Lang.T("Novidades desta versão"), Lang.T("Obrigado por atualizar. Veja o que mudou:"), notes, version, false);
            d.FormClosed += delegate { d.Dispose(); };
            d.Show();
        }
    }
}
