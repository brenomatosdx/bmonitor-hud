using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace PCMonitor
{
    // ══════════════════════════════════════════════════════════════════════════
    //  Videos de tutorial: vao embutidos no exe como recurso. No primeiro uso o video e
    //  extraido para a pasta de dados e aberto pelo Explorer: o app roda como administrador
    //  e o player do Windows (app da Store) nao abre arquivos pedidos por processo elevado.
    // ══════════════════════════════════════════════════════════════════════════
    public static class Tutorial
    {
        public const string Pairing = "tutorial-pareamento.mp4";

        public static void Open(Control owner, string name)
        {
            string path = AppData.Combine("tutoriais", name);
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                {
                    if (s == null) throw new FileNotFoundException("recurso ausente: " + name);
                    if (!File.Exists(path) || new FileInfo(path).Length != s.Length)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        string part = path + ".part";
                        using (FileStream f = File.Create(part)) s.CopyTo(f);
                        if (File.Exists(path)) File.Delete(path);
                        File.Move(part, path);
                    }
                }
                // explorer.exe roda sem elevacao e repassa o arquivo ao player padrao
                Process.Start("explorer.exe", "\"" + path + "\"");
            }
            catch (Exception ex)
            {
                Log.Write("Tutorial: " + ex.Message);
                MessageBox.Show(owner, Lang.T("Não foi possível abrir o vídeo. O arquivo está em: ") + path, Lang.T("BMonitor HUD"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }
}
