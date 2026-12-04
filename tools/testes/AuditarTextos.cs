// Abre cada janela do programa fora da tela (sem mostrar), em portugues, ingles e espanhol, e mede cada texto
// contra o tamanho do controle. Lista o que fica cortado. Rodar com tools\testes\AuditarTextos.ps1
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Runtime.Serialization;
using System.Windows.Forms;

namespace PCMonitor
{
    public static class AuditarTextos
    {
        static List<string> saida = new List<string>();
        static string idioma, janela;

        [STAThread]
        public static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            AppSettings.Load();
            if (args.Length > 1 && args[0] == "prints") { Prints(args[1], args.Length > 2 ? args[2] : "pt"); return 0; }
            string[] langs = { "pt", "en", "es" };
            foreach (string l in langs)
            {
                idioma = l; AppSettings.Language = l;
                foreach (Type t in typeof(HudForm).Assembly.GetTypes())
                {
                    if (!typeof(Form).IsAssignableFrom(t) || t.IsAbstract || t == typeof(HudForm) || t.Name == "AlertToast" || t.Name == "GameOsd") continue;
                    Form f = Criar(t);
                    if (f == null) continue;
                    janela = t.Name;
                    try
                    {
                        f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-30000, -30000); f.ShowInTaskbar = false;
                        f.Opacity = 0; f.Show(); Application.DoEvents();
                        Andar(f);
                        // paginas da janela de configuracoes: seleciona cada uma para montar o conteudo
                        foreach (Control c in Todos(f))
                        {
                            ListBox lb = c as ListBox;
                            if (lb == null) continue;
                            for (int i = 0; i < lb.Items.Count; i++) { try { lb.SelectedIndex = i; Application.DoEvents(); } catch { } }
                            Andar(f);
                        }
                    }
                    catch (Exception ex) { saida.Add(idioma + " " + janela + ": falhou ao abrir (" + ex.GetType().Name + ")"); }
                    try { f.Dispose(); } catch { }
                }
            }
            HashSet<string> vistos = new HashSet<string>();
            int n = 0;
            foreach (string s in saida) if (vistos.Add(s)) { Console.WriteLine(s); n++; }
            Console.WriteLine("TOTAL: " + n);
            return 0;
        }

        // salva uma imagem de cada janela pedida (e de cada pagina das Configuracoes) na pasta indicada
        static void Prints(string pasta, string lang)
        {
            AppSettings.Language = lang;
            System.IO.Directory.CreateDirectory(pasta);
            string[] nomes = { "SettingsForm", "FocusForm", "WifiForm", "HealthForm", "MaintForm", "TuneServicesForm", "HogForm", "QuickFixForm", "WeeklyForm", "GainsForm", "ProfilesForm" };
            foreach (string nm in nomes)
            {
                Type t = null; foreach (Type k in typeof(HudForm).Assembly.GetTypes()) if (k.Name == nm) t = k;
                if (t == null) continue;
                Console.WriteLine("janela " + nm + " tipo " + (t == null ? "nulo" : t.FullName)); Form f = Criar(t); if (f == null) { Console.WriteLine("  nao criou"); continue; }
                try
                {
                    f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-30000, -30000); f.ShowInTaskbar = false; f.Show();
                    Esperar(700);
                    NavList nav = null; foreach (Control c in Todos(f)) if (c is NavList) { nav = (NavList)c; break; }
                    int n = nav != null ? nav.Icons.Count : 1;
                    for (int i = 0; i < n; i++)
                    {
                        if (n > 1) { nav.Selected = i; Esperar(700); }
                        using (Bitmap b = new Bitmap(f.Width, f.Height))
                        {
                            f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height));
                            b.Save(System.IO.Path.Combine(pasta, nm + (n > 1 ? "-" + i : "") + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                }
                catch (Exception ex) { Console.WriteLine(nm + ": " + ex.Message); }
                try { f.Dispose(); } catch { }
            }
            foreach (string s in saida) Console.WriteLine(s);
        }

        static void Esperar(int ms)
        {
            DateTime fim = DateTime.Now.AddMilliseconds(ms);
            while (DateTime.Now < fim) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
        }

        static Form Criar(Type t)
        {
            foreach (ConstructorInfo ci in t.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                ParameterInfo[] ps = ci.GetParameters();
                object[] a = new object[ps.Length];
                bool ok = true;
                for (int i = 0; i < ps.Length; i++)
                {
                    Type pt = ps[i].ParameterType;
                    if (pt == typeof(bool)) a[i] = false;
                    else if (pt == typeof(string)) a[i] = "Teste";
                    else if (pt == typeof(Color)) a[i] = Color.Gray;
                    else if (pt == typeof(string[])) a[i] = new string[] { "play", "url", "pasta" };
                    else if (pt.IsClass && pt.Namespace == "PCMonitor" && !typeof(Delegate).IsAssignableFrom(pt) && pt.GetConstructor(Type.EmptyTypes) != null) a[i] = Activator.CreateInstance(pt);
                    else if (pt.IsClass && pt != typeof(string) && !pt.IsArray && !typeof(Delegate).IsAssignableFrom(pt) && pt.Namespace == "PCMonitor")
                        a[i] = Falso(pt, 0);
                    else if (typeof(Delegate).IsAssignableFrom(pt) || pt.IsArray || pt.IsGenericType) a[i] = null;
                    else { ok = false; break; }
                }
                if (!ok) continue;
                try { return (Form)ci.Invoke(a); }
                catch (Exception ex)
                {
                    Exception r = ex.InnerException ?? ex;
                    string st = (r.StackTrace ?? "").Trim(); int q = st.IndexOf('\n'); if (q > 0) st = st.Substring(0, q);
                    saida.Add(idioma + " " + t.Name + ": nao abriu no teste (" + r.GetType().Name + " " + st.Trim() + ")");
                    return null;
                }
            }
            return null;
        }

        // objeto do programa sem rodar o construtor (nao liga sensores), com listas vazias e textos vazios nos campos
        static object Falso(Type t, int nivel)
        {
            object o = FormatterServices.GetUninitializedObject(t);
            for (Type k = t; k != null && k.Namespace == "PCMonitor"; k = k.BaseType)
                foreach (FieldInfo fi in k.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (fi.GetValue(o) != null) continue;
                    Type ft = fi.FieldType;
                    try
                    {
                        if (ft == typeof(string)) fi.SetValue(o, "");
                        else if (ft.IsArray) fi.SetValue(o, Array.CreateInstance(ft.GetElementType(), 0));
                        else if (ft == typeof(object)) fi.SetValue(o, new object());
                        else if (ft.IsGenericType && ft.GetConstructor(Type.EmptyTypes) != null) fi.SetValue(o, Activator.CreateInstance(ft));
                        else if (nivel < 2 && ft.IsClass && ft.Namespace == "PCMonitor" && !typeof(Control).IsAssignableFrom(ft)) fi.SetValue(o, Falso(ft, nivel + 1));
                    }
                    catch { }
                }
            return o;
        }

        static IEnumerable<Control> Todos(Control p)
        {
            foreach (Control c in p.Controls) { yield return c; foreach (Control d in Todos(c)) yield return d; }
        }

        static void Andar(Form f)
        {
            foreach (Control c in Todos(f)) Medir(c);
        }

        static void Medir(Control c)
        {
            string txt = c.Text;
            if (c is ToolItem) { ToolItem ti = (ToolItem)c; Caber(c, ti.Title, Fonts.SansSemi(9.5f), c.Width - 52, 18, false); Caber(c, ti.Caption, Fonts.Sans(8.5f), c.Width - 52, c.Height - 30, true); return; }
            if (string.IsNullOrEmpty(txt) || c.Width <= 0 || c.Height <= 0) return;
            if (c is TextBox || c is ComboBox || c is ListBox || c is ListView || c is NumericUpDown || c is RichTextBox) return;
            if (c is Label)
            {
                Label l = (Label)c; if (l.AutoSize) return;
                Caber(c, txt, c.Font, c.Width - l.Padding.Horizontal, c.Height - l.Padding.Vertical, true);
            }
            else if (c is CheckBox || c is RadioButton) Caber(c, txt, c.Font, c.Width - (c is GamerCheck ? 38 : 20), c.Height, true);
            else if (c is ButtonBase) Caber(c, txt, (c is GamerButton && ((GamerButton)c).Primary) ? Fonts.SansSemi(c.Font.Size) : c.Font, c.Width - 6, c.Height, false);
            else if (c is ThemeCard) return;
        }

        static void Caber(Control c, string txt, Font fn, int w, int h, bool quebra)
        {
            if (string.IsNullOrEmpty(txt) || w <= 4) return;
            TextFormatFlags fl = TextFormatFlags.NoPrefix | (quebra ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine);
            Size s = TextRenderer.MeasureText(txt, fn, new Size(quebra ? w : int.MaxValue, int.MaxValue), fl);
            bool larg = !quebra && s.Width > w + 2;
            bool alt = quebra && s.Height > h + 3;
            if (!larg && !alt) return;
            string nome = string.IsNullOrEmpty(c.Name) ? c.GetType().Name : c.Name;
            string t = txt.Replace("\r", " ").Replace("\n", " "); if (t.Length > 70) t = t.Substring(0, 70) + "...";
            saida.Add(idioma + " " + janela + " | " + nome + " " + c.Width + "x" + c.Height + " precisa " + s.Width + "x" + s.Height + " | " + t);
        }
    }
}
