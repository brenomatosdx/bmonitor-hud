using System;
using System.Collections.Generic;
using System.Globalization;

namespace PCMonitor
{
    // Idiomas: o texto do programa e escrito em portugues e passa por Lang.T("texto"); para ingles/espanhol procura a traducao
    // na tabela (LangData.cs, gerada por tools\GerarIdiomas.ps1 a partir de src\lang\*.txt). Sem traducao, mostra o portugues.
    public static class Lang
    {
        static Dictionary<string, string> en, es;
        static readonly object lk = new object();

        // idioma em uso: o escolhido nas Configuracoes, ou o do Windows (portugues, espanhol; qualquer outro vira ingles)
        public static string Code
        {
            get
            {
                string l = AppSettings.Language;
                if (string.IsNullOrEmpty(l))
                {
                    try { l = CultureInfo.InstalledUICulture.TwoLetterISOLanguageName.ToLowerInvariant(); } catch { l = "pt"; }
                }
                return (l == "pt" || l == "es") ? l : "en";
            }
        }

        static void Load()
        {
            lock (lk)
            {
                if (en != null) return;
                Dictionary<string, string> e = new Dictionary<string, string>(), s = new Dictionary<string, string>();
                string[] pt = LangData.Pt;
                for (int i = 0; i < pt.Length; i++)
                {
                    if (i < LangData.En.Length && LangData.En[i].Length > 0) e[pt[i]] = LangData.En[i];
                    if (i < LangData.Es.Length && LangData.Es[i].Length > 0) s[pt[i]] = LangData.Es[i];
                }
                es = s; en = e;
            }
        }

        public static string T(string pt)
        {
            if (string.IsNullOrEmpty(pt)) return pt;
            string c = Code;
            if (c == "pt") return pt;
            Load();
            string r;
            return (c == "es" ? es : en).TryGetValue(pt, out r) ? r : pt;
        }
    }
}
