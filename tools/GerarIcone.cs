using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

// Gera src\app.ico (emblema BMonitor: escudo, mostrador em blocos e B angular) em varios tamanhos.
// Tamanhos pequenos usam uma versao simplificada, para continuar legivel na bandeja (16 px).
// Uso: GerarIcone.exe <saida.ico> [previa.png]
static class GerarIcone
{
    static readonly Color Lime = Color.FromArgb(140, 255, 0), Cyan = Color.FromArgb(0, 230, 255), Orange = Color.FromArgb(255, 170, 0),
        Red = Color.FromArgb(255, 60, 80), Dark = Color.FromArgb(11, 15, 20), Line = Color.FromArgb(42, 58, 78), Ice = Color.FromArgb(232, 244, 255);

    static readonly PointF[] Shield = { new PointF(80, 4), new PointF(142, 30), new PointF(142, 100), new PointF(80, 156), new PointF(18, 100), new PointF(18, 30) };
    static readonly PointF[] ShieldInner = { new PointF(80, 16), new PointF(131, 38), new PointF(131, 96), new PointF(80, 142), new PointF(29, 96), new PointF(29, 38) };

    static GraphicsPath LetterB()
    {
        GraphicsPath p = new GraphicsPath(FillMode.Alternate);
        p.AddPolygon(new PointF[] { new PointF(58, 50), new PointF(91, 50), new PointF(99, 58), new PointF(99, 72), new PointF(93, 80), new PointF(102, 88), new PointF(102, 102), new PointF(94, 110), new PointF(58, 110) });
        p.AddPolygon(new PointF[] { new PointF(70, 60), new PointF(86, 60), new PointF(89, 63), new PointF(89, 69), new PointF(86, 72), new PointF(70, 72) });
        p.AddPolygon(new PointF[] { new PointF(70, 88), new PointF(87, 88), new PointF(91, 92), new PointF(91, 98), new PointF(87, 102), new PointF(70, 102) });
        return p;
    }

    static Bitmap Render(int size)
    {
        int level = size >= 48 ? 3 : (size >= 24 ? 2 : 1);   // 3 = completo, 2 = medio, 1 = simples (bandeja)
        Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            g.ScaleTransform(size / 160f, size / 160f);

            using (Brush b = new SolidBrush(Dark)) g.FillPolygon(b, Shield);
            float sw = level == 3 ? 3.2f : (level == 2 ? 7f : 10f);
            using (Pen p = new Pen(Lime, sw)) { p.Alignment = PenAlignment.Inset; p.LineJoin = LineJoin.Miter; g.DrawPolygon(p, Shield); }
            if (level == 3) using (Pen p = new Pen(Line, 1.5f)) g.DrawPolygon(p, ShieldInner);

            Color[] cols = { Lime, Cyan, Orange, Red };
            if (level == 1)
            {
                // tamanho de bandeja: barra de rotacao (4 blocos) acima de um B grande
                for (int i = 0; i < 4; i++) using (Brush cb = new SolidBrush(cols[i])) g.FillRectangle(cb, 41 + i * 20, 34, 18, 14);
            }
            else
            {
                // mostrador de meia-lua
                float cx = 80, cy = level == 3 ? 84 : 72, r = level == 3 ? 34 : 30, gw = level == 3 ? 7f : 11f;
                RectangleF rc = new RectangleF(cx - r, cy - r, 2 * r, 2 * r);
                for (int i = 0; i < 4; i++)
                {
                    using (Pen p = new Pen(cols[i], gw))
                    {
                        p.StartCap = LineCap.Flat; p.EndCap = LineCap.Flat;
                        if (level == 3) { p.DashStyle = DashStyle.Custom; p.DashPattern = new float[] { 10.4f / gw, 2.95f / gw }; p.DashCap = DashCap.Flat; }
                        g.DrawArc(p, rc, 180 + 45 * i, 45);
                    }
                }
            }

            // B angular
            float bs = level == 3 ? 0.70f : (level == 2 ? 0.70f : 0.92f), by = level == 3 ? 112 : (level == 2 ? 112 : 96);
            using (GraphicsPath bp = LetterB())
            using (Brush bb = new SolidBrush(Ice))
            {
                GraphicsState st = g.Save();
                g.TranslateTransform(80, by); g.ScaleTransform(bs, bs); g.TranslateTransform(-80, -80);
                g.FillPath(bb, bp);
                g.Restore(st);
            }        }
        return bmp;
    }

    static byte[] Png(Bitmap b) { using (MemoryStream ms = new MemoryStream()) { b.Save(ms, ImageFormat.Png); return ms.ToArray(); } }

    static void Main(string[] a)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        List<byte[]> imgs = new List<byte[]>(); List<Bitmap> bmps = new List<Bitmap>();
        foreach (int s in sizes) { Bitmap b = Render(s); bmps.Add(b); imgs.Add(Png(b)); }

        using (FileStream fs = new FileStream(a[0], FileMode.Create))
        using (BinaryWriter w = new BinaryWriter(fs))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
                w.Write(imgs[i].Length); w.Write(offset);
                offset += imgs[i].Length;
            }
            foreach (byte[] d in imgs) w.Write(d);
        }

        if (a.Length > 1)
        {
            // previa: cada tamanho em fundo escuro e claro, ampliado sem suavizar (para ver os pixels reais)
            Bitmap sheet = new Bitmap(980, 360);
            using (Graphics g = Graphics.FromImage(sheet))
            {
                g.Clear(Color.FromArgb(24, 28, 36));
                g.FillRectangle(Brushes.White, 0, 190, 980, 170);
                g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
                int x = 14;
                for (int i = 0; i < sizes.Length - 1; i++)
                {
                    int s = sizes[i], z = s <= 24 ? 6 : (s <= 40 ? 3 : 2);
                    g.DrawImage(bmps[i], x, 20, s * z, s * z);
                    g.DrawImage(bmps[i], x, 200, s * z, s * z);
                    x += s * z + 14;
                }
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            }
            Bitmap big = new Bitmap(280, 280);
            using (Graphics g = Graphics.FromImage(big)) { g.Clear(Color.FromArgb(24, 28, 36)); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(bmps[bmps.Count - 1], 12, 12, 256, 256); }
            sheet.Save(a[1]); big.Save(Path.ChangeExtension(a[1], null) + "_grande.png");
        }
    }
}
