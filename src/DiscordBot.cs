using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;

namespace PCMonitor
{
    // Robo que cadastra sozinho no Discord os atalhos de mutar (F13) e ensurdecer (F14) que os botoes do programa mandam.
    //
    // Como funciona:
    // 1. O Discord (Chromium) so monta a arvore de acessibilidade quando um leitor de tela pede. O robo faz o mesmo pedido
    //    (IAccessible2 por QueryService) e espera os botoes aparecerem. Nenhuma configuracao do Windows e alterada.
    // 2. Abre Configuracoes de usuario > Sistema > Atalhos do teclado personalizados e le as linhas que ja existem.
    // 3. Para cada acao que falta: Adicionar atalho, escolhe a acao na lista (foco + seta para baixo, e aperta a opcao
    //    pelo nome) e grava a tecla (Gravar atalho + a tecla). Depois fecha as configuracoes (com elas abertas o Discord
    //    desliga todos os atalhos) e devolve a janela que estava na frente.
    //
    // Por que F13/F14: nao existem no teclado (nao colidem com jogo nem com digitacao) e o Discord grava tecla sozinha sem
    // erro. Ctrl+Alt+... falha no teclado ABNT2: a tela de gravacao do Discord confunde Ctrl+Alt com AltGr e grava so parte.
    // Teste real: com outra janela na frente, F14 ensurdece e desensurdece sem trazer o Discord para a frente.
    //
    // Seguranca: cada passo acha o elemento pelo nome e para se nao achar; teclas so sao mandadas com o Discord na frente e o
    // foco no campo certo (nunca digita num chat). O X das configuracoes e escolhido pelo lugar (fora da barra de titulo),
    // porque o X da janela tem o mesmo nome "Fechar".
    //
    // Se o Discord mudar os nomes ou o caminho, atualize as listas abaixo. So os nomes em portugues foram conferidos (Discord
    // de 12/2026); os em ingles e espanhol sao palpites e, se nao baterem, o robo para e mostra o caminho para fazer a mao.
    public static class DiscordBot
    {
        public const string MuteKey = "f13", DeafKey = "f14";
        const byte VkMute = 0x7C, VkDeaf = 0x7D;   // F13, F14

        static readonly string[] NSettings = { "Configurações de usuário", "User Settings", "Ajustes de usuario", "Configuración de usuario" };
        static readonly string[] NSystem = { "Sistema", "System" };
        static readonly string[] NKeybinds = { "Atalhos do teclado personalizados", "Custom Keybinds", "Keybinds", "Atajos de teclado personalizados" };
        static readonly string[] NAdd = { "Adicionar atalho", "Add a Keybind", "Add Keybind", "Añadir un atajo", "Agregar atajo" };
        static readonly string[] NUnassigned = { "Sem atribuição", "Unassigned", "Sin asignar" };
        static readonly string[] NMute = { "Ativar/desativar microfone", "Toggle Mute", "Activar/desactivar silencio" };
        static readonly string[] NDeaf = { "Ativar/desativar áudio", "Toggle Deafen", "Activar/desactivar ensordecimiento" };
        static readonly string[] NRecord = { "Gravar atalho", "Record Keybind", "Grabar atajo" };
        static readonly string[] NEdit = { "Editar atalho", "Edit Keybind", "Editar atajo" };
        static readonly string[] NStop = { "Parar gravação", "Stop Recording", "Detener grabación" };
        static readonly string[] NRemove = { "Remover atalho", "Remove Keybind", "Eliminar atajo" };
        static readonly string[] NClose = { "Fechar", "Close", "Cerrar" };

        // o robo ja cadastrou F13/F14 nesta sessao (a tela de botoes aberta usa isso para atualizar a copia dela)
        public static bool Done;

        // ---------- janela de espera (chamada pela tela de editar botao) ----------

        // roda o robo com uma janelinha de "aguarde"; true se cadastrou (e ja trocou as teclas dos botoes de Discord)
        public static bool RunWithDialog(IWin32Window owner)
        {
            if (MessageBox.Show(owner, Lang.T("O programa vai abrir o Discord e cadastrar sozinho os atalhos de mutar (F13) e ensurdecer (F14).\n\nNão use o teclado e o mouse até terminar (cerca de 20 segundos).\n\nContinuar?"), Lang.T("Configurar no Discord"), MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return false;
            string err = null; bool ok = false;
            using (Form f = new Form())
            {
                f.Text = Lang.T("Configurar no Discord"); f.FormBorderStyle = FormBorderStyle.FixedDialog; f.ControlBox = false; f.ShowInTaskbar = false;
                f.StartPosition = FormStartPosition.CenterParent; f.TopMost = true; f.Font = new Font(Lang.T("Segoe UI"), 9); f.ClientSize = new Size(420, 90);
                Label l = new Label(); l.SetBounds(20, 18, 380, 54); l.Text = Lang.T("Abrindo o Discord..."); f.Controls.Add(l);
                Action<string> step = delegate (string s) { try { f.BeginInvoke(new MethodInvoker(delegate { l.Text = s + "\n" + Lang.T("Não use o teclado e o mouse até terminar."); })); } catch { } };
                f.Shown += delegate
                {
                    Thread t = new Thread(delegate ()
                    {
                        try { err = Configure(step); ok = err == null; }
                        catch (Exception ex) { err = Lang.T("O robô parou por um erro:") + " " + ex.Message; Log.Write("DiscordBot: erro " + ex); }
                        try { f.BeginInvoke(new MethodInvoker(delegate { f.Close(); })); } catch { }
                    });
                    t.IsBackground = true; t.Start();
                };
                f.ShowDialog(owner);
            }
            if (ok)
            {
                Done = true; Desk.UseDiscordBotKeys();
                MessageBox.Show(owner, Lang.T("Pronto! O Discord agora muta com F13 e ensurdece com F14, e os botões Mutar mic e Ensurdecer do programa já usam essas teclas. Funciona com o jogo na frente."), Lang.T("Configurar no Discord"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
                MessageBox.Show(owner, err + "\n\n" + Lang.T("Para fazer à mão: no Discord, Configurações de usuário > Sistema > Atalhos do teclado personalizados > Adicionar atalho, e escolha \"Ativar/desativar microfone\" ou \"Ativar/desativar áudio\" com a mesma tecla do botão."), Lang.T("Configurar no Discord"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return ok;
        }

        // pedido pelo painel do celular (Mesa > editar Mutar mic/Ensurdecer > Configurar no Discord); null = deu certo
        static int busy;
        public static string RunFromPhone()
        {
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return Lang.T("O robô já está configurando o Discord. Espere terminar.");
            try
            {
                Log.Write("DiscordBot: pedido pelo celular");
                string err = Configure(delegate (string s) { });
                if (err != null) return err + "\n\n" + Lang.T("Para fazer à mão: no Discord, Configurações de usuário > Sistema > Atalhos do teclado personalizados > Adicionar atalho, e escolha \"Ativar/desativar microfone\" ou \"Ativar/desativar áudio\" com a mesma tecla do botão.");
                Done = true; Desk.UseDiscordBotKeys();
                return null;
            }
            catch (Exception ex) { Log.Write("DiscordBot: erro " + ex); return Lang.T("O robô parou por um erro:") + " " + ex.Message; }
            finally { busy = 0; }
        }

        // ---------- o robo ----------

        // null = deu certo; senao, a mensagem para o usuario
        public static string Configure(Action<string> step)
        {
            IntPtr h = FindDiscord();
            if (h == IntPtr.Zero) return Lang.T("O Discord não está aberto. Abra o Discord, entre na sua conta e tente de novo.");
            IntPtr prev = GetForegroundWindow();
            bool wasVisible = IsWindowVisible(h), wasIconic = IsIconic(h);
            Log.Write("DiscordBot: comecando (visivel=" + wasVisible + ", minimizado=" + wasIconic + ")");
            try
            {
                step(Lang.T("Abrindo o Discord..."));
                ShowWindow(h, 9); SetForegroundWindow(h);
                AutomationElement root = Wake(h);
                if (root == null) return Lang.T("Não consegui ler a tela do Discord. Deixe o Discord aberto (sem estar carregando) e tente de novo.");

                step(Lang.T("Abrindo as configurações do Discord..."));
                string e = OpenKeybinds(root);
                if (e != null) return e;

                step(Lang.T("Cadastrando o atalho de mutar (F13)..."));
                e = Ensure(h, root, NMute, VkMute, "F13");
                if (e != null) return e;
                step(Lang.T("Cadastrando o atalho de ensurdecer (F14)..."));
                e = Ensure(h, root, NDeaf, VkDeaf, "F14");
                if (e != null) return e;
                Log.Write("DiscordBot: atalhos F13 (mutar) e F14 (ensurdecer) conferidos");
                return null;
            }
            finally
            {
                // fecha as configuracoes (com elas abertas os atalhos ficam desligados) e devolve tudo como estava
                try { AutomationElement r = AutomationElement.FromHandle(h); if (r != null) CloseSettings(r); } catch { }
                if (!wasVisible) ShowWindow(h, 0); else if (wasIconic) ShowWindow(h, 6);
                if (prev != IntPtr.Zero && prev != h) SetForegroundWindow(prev);
            }
        }

        // Configuracoes > Sistema > Atalhos do teclado personalizados (pula o que ja estiver aberto)
        static string OpenKeybinds(AutomationElement root)
        {
            if (Wait(root, ControlType.Button, NAdd, 300) != null) return null;
            if (Wait(root, ControlType.Hyperlink, NSystem, 300) == null)
            {
                AutomationElement s = Wait(root, ControlType.Button, NSettings, 3000);
                if (s == null) return Missing(NSettings[0]);
                if (!Press(s)) return Missing(NSettings[0]);
            }
            AutomationElement sys = Wait(root, ControlType.Hyperlink, NSystem, 5000);
            if (sys == null || !Press(sys)) return Missing(NSystem[0]);
            AutomationElement kb = Wait(root, ControlType.Hyperlink, NKeybinds, 4000);
            if (kb == null || !Press(kb)) return Missing(NKeybinds[0]);
            if (Wait(root, ControlType.Button, NAdd, 4000) == null) return Missing(NAdd[0]);
            return null;
        }

        // garante uma linha "acao = tecla" ligada; cadastra se faltar
        static string Ensure(IntPtr h, AutomationElement root, string[] action, byte vk, string keyName)
        {
            List<Row> rows = Rows(root);
            foreach (Row r in rows)
                if (In(r.Action, action) && string.Equals(r.Keys.Trim(), keyName, StringComparison.OrdinalIgnoreCase))
                {
                    if (r.Toggle != null && StateOf(r.Toggle) == ToggleState.Off) Flip(r.Toggle);
                    Log.Write("DiscordBot: " + action[0] + " = " + keyName + " ja existia");
                    return null;
                }

            // nova linha
            HashSet<string> old = new HashSet<string>(); foreach (Row r in rows) old.Add(Id(r.Combo));
            AutomationElement add = Wait(root, ControlType.Button, NAdd, 2000);
            if (add == null || !Press(add)) return Missing(NAdd[0]);
            Row row = null;
            for (int i = 0; i < 20 && row == null; i++)
            {
                Thread.Sleep(200);
                foreach (Row r in Rows(root)) if (!old.Contains(Id(r.Combo)) && In(r.Action, NUnassigned)) { row = r; break; }
            }
            if (row == null) return Lang.T("O Discord não criou a linha nova do atalho.");

            // escolhe a acao: foco na lista, seta para baixo abre as opcoes, aperta a opcao pelo nome
            string e = PickAction(h, root, row, action);
            if (e != null) { Discard(root, row); return e; }

            // grava a tecla
            row = Same(root, row);
            AutomationElement rec = row == null ? null : row.Record;
            if (rec == null || !Press(rec)) { Discard(root, row); return Missing(NRecord[0]); }
            bool recording = false;
            for (int i = 0; i < 15 && !recording; i++) { Thread.Sleep(200); recording = Wait(root, ControlType.Button, NStop, 0) != null; }
            AutomationElement fe = Focused();
            if (!recording || fe == null || fe.Current.ControlType != ControlType.Edit || !Front(h))
            {
                Discard(root, row);
                return Lang.T("O Discord não entrou no modo de gravar a tecla. Nenhuma tecla foi enviada.");
            }
            Thread.Sleep(300);
            Key(vk);
            for (int i = 0; i < 20; i++)
            {
                Thread.Sleep(200);
                Row now = Same(root, row);
                if (now != null && string.Equals(now.Keys.Trim(), keyName, StringComparison.OrdinalIgnoreCase))
                {
                    // se a gravacao continuar ligada, aperta "Parar gravacao" para o Discord salvar a tecla
                    Thread.Sleep(500); now = Same(root, row) ?? now;
                    if (now.Record != null && In(SafeName(now.Record), NStop)) { Press(now.Record); now = Same(root, row) ?? now; }
                    if (now.Toggle != null && StateOf(now.Toggle) == ToggleState.Off) Flip(now.Toggle);
                    Log.Write("DiscordBot: cadastrado " + action[0] + " = " + keyName);
                    return null;
                }
            }
            Discard(root, Same(root, row));
            return Lang.T("O Discord não gravou a tecla. Tente de novo.");
        }

        static string PickAction(IntPtr h, AutomationElement root, Row row, string[] action)
        {
            if (!Front(h)) return Lang.T("Não consegui trazer o Discord para a frente. Nenhuma tecla foi enviada.");
            try { row.Combo.SetFocus(); } catch { }
            Thread.Sleep(300);
            AutomationElement fe = Focused();
            if (fe == null || !Automation.Compare(fe, row.Combo) || !Front(h)) return Lang.T("Não consegui pôr o foco na lista de ações do Discord. Nenhuma tecla foi enviada.");
            Key(0x28);   // seta para baixo abre a lista
            AutomationElement opt = Wait(root, ControlType.ListItem, action, 3000);
            if (opt == null) { Key(0x1B); return Missing(action[0]); }
            object p;
            if (opt.TryGetCurrentPattern(InvokePattern.Pattern, out p)) ((InvokePattern)p).Invoke();
            else if (opt.TryGetCurrentPattern(SelectionItemPattern.Pattern, out p)) ((SelectionItemPattern)p).Select();
            else { Key(0x1B); return Missing(action[0]); }
            for (int i = 0; i < 15; i++) { Thread.Sleep(200); if (In(Val(row.Combo), action)) return null; }
            return Lang.T("O Discord não aceitou a ação escolhida.");
        }

        // apaga a linha que o robo criou e nao terminou (nao deixa lixo no Discord)
        static void Discard(AutomationElement root, Row row)
        {
            try { if (row != null && row.Remove != null) { Press(row.Remove); Thread.Sleep(600); } } catch { }
        }

        static void CloseSettings(AutomationElement root)
        {
            if (Wait(root, ControlType.Button, NAdd, 0) == null && Wait(root, ControlType.Hyperlink, NSystem, 0) == null) return;   // configuracoes ja fechadas
            System.Windows.Rect wr = root.Current.BoundingRectangle;
            foreach (AutomationElement b in root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)))
            {
                try
                {
                    if (!In(b.Current.Name, NClose)) continue;
                    System.Windows.Rect r = b.Current.BoundingRectangle;
                    if (r.IsEmpty || r.Top - wr.Top <= 20) continue;   // o X da barra de titulo fecharia o Discord
                    Press(b); Thread.Sleep(800); return;
                }
                catch { }
            }
        }

        // ---------- linhas da pagina de atalhos ----------

        class Row { public AutomationElement Combo, Field, Record, Remove, Toggle; public string Action = "", Keys = ""; }

        static readonly Condition RowParts = new OrCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ComboBox),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));

        // tudo que vem depois de "Adicionar atalho": cada lista de acao abre uma linha (acao, tecla, gravar/editar, remover, liga/desliga)
        static List<Row> Rows(AutomationElement root)
        {
            List<Row> rows = new List<Row>(); bool after = false; Row cur = null;
            foreach (AutomationElement e in root.FindAll(TreeScope.Descendants, RowParts))
            {
                string n; ControlType ct;
                try { n = e.Current.Name ?? ""; ct = e.Current.ControlType; } catch { continue; }
                if (!after) { if (ct == ControlType.Button && In(n, NAdd)) after = true; continue; }
                if (ct == ControlType.ComboBox) { cur = new Row(); cur.Combo = e; cur.Action = Val(e); rows.Add(cur); continue; }
                if (cur == null) continue;
                if (ct == ControlType.Edit) { if (cur.Field == null) { cur.Field = e; cur.Keys = Val(e); } }
                else if (In(n, NRecord) || In(n, NEdit) || In(n, NStop)) cur.Record = e;
                else if (In(n, NRemove)) cur.Remove = e;
                else if (cur.Toggle == null && HasToggle(e)) cur.Toggle = e;
            }
            return rows;
        }

        // a mesma linha lida de novo (os botoes dela mudam de nome ao gravar)
        static Row Same(AutomationElement root, Row row)
        {
            if (row == null) return null;
            string id = Id(row.Combo);
            foreach (Row r in Rows(root)) if (Id(r.Combo) == id) return r;
            return null;
        }

        // ---------- automacao ----------

        static IntPtr FindDiscord()
        {
            List<int> pids = new List<int>();
            foreach (string n in new string[] { "Discord", "DiscordPTB", "DiscordCanary" })
                foreach (Process p in Process.GetProcessesByName(n)) { pids.Add(p.Id); p.Dispose(); }
            if (pids.Count == 0) return IntPtr.Zero;
            IntPtr best = IntPtr.Zero;
            EnumWindows(delegate (IntPtr w, IntPtr l)
            {
                uint pid; GetWindowThreadProcessId(w, out pid);
                if (!pids.Contains((int)pid) || GetWindowTextLength(w) == 0) return true;
                StringBuilder c = new StringBuilder(64); GetClassName(w, c, 64);
                if (c.ToString() != "Chrome_WidgetWin_1") return true;
                StringBuilder t = new StringBuilder(256); GetWindowText(w, t, 256);
                if (best == IntPtr.Zero || t.ToString().EndsWith("Discord")) best = w;
                return !t.ToString().EndsWith("Discord");
            }, IntPtr.Zero);
            return best;
        }

        // pede a arvore de acessibilidade (como um leitor de tela) e espera a pagina do Discord aparecer nela
        static AutomationElement Wake(IntPtr h)
        {
            try
            {
                Guid ia = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71"), ia2 = new Guid("E89F726E-C4F4-4c19-BB19-B647D7FA8478");
                object acc;
                if (AccessibleObjectFromWindow(h, 0xFFFFFFFC, ref ia, out acc) == 0 && acc != null)
                {
                    IServiceProvider2 sp = acc as IServiceProvider2;
                    IntPtr x; if (sp != null) { sp.QueryService(ref ia, ref ia2, out x); if (x != IntPtr.Zero) Marshal.Release(x); }
                }
            }
            catch (Exception ex) { Log.Write("DiscordBot: pedido de acessibilidade falhou: " + ex.Message); }
            AutomationElement root = null;
            Condition doc = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document);
            for (int i = 0; i < 60; i++)   // ate ~15 s (na primeira vez o Discord demora alguns segundos para montar)
            {
                try { root = AutomationElement.FromHandle(h); if (root != null && root.FindFirst(TreeScope.Descendants, doc) != null) return root; } catch { }
                Thread.Sleep(250);
            }
            return null;
        }

        // espera um elemento com um desses nomes (ms = 0: olha uma vez so)
        static AutomationElement Wait(AutomationElement root, ControlType type, string[] names, int ms)
        {
            Condition[] byName = new Condition[names.Length];
            for (int i = 0; i < names.Length; i++) byName[i] = new PropertyCondition(AutomationElement.NameProperty, names[i]);
            Condition c = new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, type), names.Length == 1 ? byName[0] : new OrCondition(byName));
            DateTime end = DateTime.UtcNow.AddMilliseconds(ms);
            while (true)
            {
                try { AutomationElement e = root.FindFirst(TreeScope.Descendants, c); if (e != null) return e; } catch { }
                if (DateTime.UtcNow >= end) return null;
                Thread.Sleep(200);
            }
        }

        static bool Press(AutomationElement e)
        {
            try
            {
                object p;
                if (e.TryGetCurrentPattern(InvokePattern.Pattern, out p)) { ((InvokePattern)p).Invoke(); Thread.Sleep(500); return true; }
                if (e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out p)) { ((SelectionItemPattern)p).Select(); Thread.Sleep(500); return true; }
            }
            catch (Exception ex) { Log.Write("DiscordBot: nao apertei '" + SafeName(e) + "': " + ex.Message); }
            return false;
        }

        static bool HasToggle(AutomationElement e) { object p; try { return e.TryGetCurrentPattern(TogglePattern.Pattern, out p); } catch { return false; } }
        static ToggleState StateOf(AutomationElement e) { try { return ((TogglePattern)e.GetCurrentPattern(TogglePattern.Pattern)).Current.ToggleState; } catch { return ToggleState.Indeterminate; } }
        static void Flip(AutomationElement e) { try { ((TogglePattern)e.GetCurrentPattern(TogglePattern.Pattern)).Toggle(); Thread.Sleep(400); } catch { } }
        static string Val(AutomationElement e) { object p; try { if (e != null && e.TryGetCurrentPattern(ValuePattern.Pattern, out p)) return ((ValuePattern)p).Current.Value ?? ""; } catch { } return ""; }
        static string Id(AutomationElement e) { try { return string.Join(".", Array.ConvertAll(e.GetRuntimeId(), delegate (int v) { return v.ToString(); })); } catch { return ""; } }
        static string SafeName(AutomationElement e) { try { return e.Current.Name; } catch { return "?"; } }
        static AutomationElement Focused() { try { return AutomationElement.FocusedElement; } catch { return null; } }
        static bool In(string s, string[] names) { foreach (string n in names) if (s == n) return true; return false; }
        static string Missing(string what) { Log.Write("DiscordBot: nao achei '" + what + "'"); return string.Format(Lang.T("Não achei \"{0}\" no Discord. O Discord pode ter mudado as telas."), what); }

        // o Discord precisa estar na frente para receber a tecla; tenta trazer uma vez
        static bool Front(IntPtr h)
        {
            if (GetForegroundWindow() == h) return true;
            SetForegroundWindow(h); Thread.Sleep(300);
            return GetForegroundWindow() == h;
        }

        // aperta e solta uma tecla com o codigo fisico, como os botoes da Mesa mandam
        static void Key(byte vk)
        {
            byte sc = (byte)MapVirtualKey(vk, 0);
            uint ext = (vk >= 0x21 && vk <= 0x28) ? 1u : 0u;
            keybd_event(vk, sc, ext, UIntPtr.Zero); Thread.Sleep(60);
            keybd_event(vk, sc, ext | 2u, UIntPtr.Zero); Thread.Sleep(100);
        }

        [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IServiceProvider2 { [PreserveSig] int QueryService(ref Guid service, ref Guid riid, out IntPtr obj); }

        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr h, uint id, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    }
}
