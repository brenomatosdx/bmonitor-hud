using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace PCMonitor
{
    // Movimento das janelas (so em acoes do usuario; o HUD nao anima):
    //  - abrir: a janela surge com fade e sobe 8 px; o conteudo aparece em cascata, de cima para baixo, em faixas;
    //  - trocar de pagina nas Configuracoes ou abrir uma secao: a mesma cascata so no conteudo;
    //  - fechar: fade rapido.
    // Desliga sozinho se o Windows estiver com as animacoes desativadas (acessibilidade).
    public static class Motion
    {
        const int Rise = 8, FadeMs = 170, RiseMs = 220, OutMs = 110;

        public static bool On
        {
            get
            {
                try { return SystemInformation.UIEffectsEnabled && !SystemInformation.TerminalServerSession; } catch { return true; }
            }
        }

        public static float Ease(float t) { if (t <= 0) return 0; if (t >= 1) return 1; float u = 1 - t; return 1 - u * u * u; }

        static readonly HashSet<Form> wired = new HashSet<Form>();

        // chamado por Theme.Apply(form): prepara o fade de abertura e de fechamento
        public static void Wire(Form f)
        {
            if (f == null || f.FormBorderStyle == FormBorderStyle.None || f.Visible || wired.Contains(f)) return;
            wired.Add(f);
            f.Disposed += delegate { wired.Remove(f); };
            if (On && f.Opacity >= 1) f.Opacity = 0;
            f.Shown += delegate { In(f); };
            bool closing = false;
            f.FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (closing || e.Cancel || e.CloseReason != CloseReason.UserClosing || !On || !f.Visible) return;
                e.Cancel = true; closing = true;
                DialogResult dr = f.DialogResult;
                float o0 = (float)f.Opacity; DateTime t0 = DateTime.Now;
                Timer tm = new Timer(); tm.Interval = 15;
                tm.Tick += delegate
                {
                    float t = (float)(DateTime.Now - t0).TotalMilliseconds / OutMs;
                    try { f.Opacity = Math.Max(0, o0 * (1 - Ease(t))); } catch { }
                    if (t < 1) return;
                    tm.Stop(); tm.Dispose();
                    try { if (f.Modal && dr != DialogResult.None) f.DialogResult = dr; else f.Close(); } catch { }
                };
                tm.Start();
            };
        }

        static void In(Form f)
        {
            if (!On) { f.Opacity = 1; return; }
            try { Cascade(f); } catch { }
            int top = f.Top; f.Top = top + Rise;
            DateTime t0 = DateTime.Now;
            Timer tm = new Timer(); tm.Interval = 15;
            tm.Tick += delegate
            {
                double ms = (DateTime.Now - t0).TotalMilliseconds;
                try
                {
                    if (f.IsDisposed) { tm.Stop(); tm.Dispose(); return; }
                    f.Opacity = Ease((float)(ms / FadeMs));
                    f.Top = top + (int)Math.Round(Rise * (1 - Ease((float)(ms / RiseMs))));
                }
                catch { }
                if (ms < Math.Max(FadeMs, RiseMs)) return;
                tm.Stop(); tm.Dispose();
                try { f.Opacity = 1; f.Top = top; } catch { }
            };
            tm.Start();
        }

        // Cascata sobre o conteudo de um controle (janela inteira ou uma pagina)
        public static void Cascade(Control target)
        {
            if (!On || target == null || target.IsDisposed || target.Width < 8 || target.Height < 8) return;
            Control host = target is Form ? target : target.Parent;
            if (host == null) return;
            Rectangle area = target is Form ? ((Form)target).ClientRectangle : target.Bounds;
            foreach (Control c in host.Controls) if (c is CascadeLayer) { ((CascadeLayer)c).Finish(); break; }
            Bitmap snap = Snap(target);
            if (snap == null) return;
            CascadeLayer layer = new CascadeLayer(snap, target.BackColor);
            layer.Bounds = area;
            host.Controls.Add(layer);
            layer.BringToFront();
            layer.Start();
        }

        // imagem do conteudo como esta agora: fundo + cada filho visivel (de tras para frente)
        static Bitmap Snap(Control target)
        {
            Size sz = target is Form ? ((Form)target).ClientSize : target.ClientSize;
            if (sz.Width <= 0 || sz.Height <= 0) return null;
            Bitmap bmp = new Bitmap(sz.Width, sz.Height);
            using (Graphics g = Graphics.FromImage(bmp)) g.Clear(target.BackColor);
            for (int i = target.Controls.Count - 1; i >= 0; i--)
            {
                Control c = target.Controls[i];
                if (!c.Visible || c is CascadeLayer || c.Width <= 0 || c.Height <= 0) continue;
                Rectangle r = c.Bounds;
                if (r.Right <= 0 || r.Bottom <= 0 || r.Left >= sz.Width || r.Top >= sz.Height) continue;
                try
                {
                    if (r.Left >= 0 && r.Top >= 0 && r.Right <= sz.Width && r.Bottom <= sz.Height) c.DrawToBitmap(bmp, r);
                    else
                    {
                        // filho maior que a area visivel (painel rolavel): desenha inteiro e recorta
                        using (Bitmap part = new Bitmap(r.Width, r.Height))
                        {
                            c.DrawToBitmap(part, new Rectangle(0, 0, r.Width, r.Height));
                            using (Graphics g = Graphics.FromImage(bmp)) g.DrawImage(part, r.Left, r.Top);
                        }
                    }
                }
                catch { }
            }
            return bmp;
        }

        // Camada temporaria que pinta a imagem do conteudo em faixas que entram uma apos a outra; some ao terminar
        class CascadeLayer : Control
        {
            const int Band = 36, Dur = 190, MaxDelay = 170, Shift = 6;
            readonly Bitmap snap; readonly Color bg; DateTime t0; Timer tm; bool done;

            public CascadeLayer(Bitmap snap, Color bg)
            {
                this.snap = snap; this.bg = bg;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
                SetStyle(ControlStyles.Selectable, false);
                TabStop = false;
            }

            public void Start()
            {
                t0 = DateTime.Now;
                tm = new Timer(); tm.Interval = 15;
                tm.Tick += delegate { if ((DateTime.Now - t0).TotalMilliseconds > Dur + MaxDelay + 20) Finish(); else Invalidate(); };
                tm.Start();
            }

            public void Finish()
            {
                if (done) return; done = true;
                try { if (tm != null) { tm.Stop(); tm.Dispose(); } } catch { }
                try { if (Parent != null) Parent.Controls.Remove(this); } catch { }
                try { snap.Dispose(); } catch { }
                Dispose();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                if (done) return;
                Graphics g = e.Graphics;
                g.Clear(bg);
                int n = Math.Max(1, (snap.Height + Band - 1) / Band);
                float step = Math.Min(22f, MaxDelay / (float)n);
                double ms = (DateTime.Now - t0).TotalMilliseconds;
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ColorMatrix cm = new ColorMatrix();
                    for (int b = 0; b < n; b++)
                    {
                        float k = Ease((float)((ms - b * step) / Dur));
                        if (k <= 0) continue;
                        int y = b * Band, h = Math.Min(Band, snap.Height - y);
                        Rectangle dst = new Rectangle(0, y + (int)Math.Round(Shift * (1 - k)), snap.Width, h);
                        if (k >= 1) { g.DrawImage(snap, dst, 0, y, snap.Width, h, GraphicsUnit.Pixel); continue; }
                        cm.Matrix33 = k; ia.SetColorMatrix(cm);
                        g.DrawImage(snap, dst, 0, y, snap.Width, h, GraphicsUnit.Pixel, ia);
                    }
                }
            }
        }
    }
}
