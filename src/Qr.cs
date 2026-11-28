using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace PCMonitor
{
    // Gerador de QR Code (modo bytes, correcao de erros M, versoes 1 a 10) sem bibliotecas externas.
    public class QrCode
    {
        public readonly int Size, Version; public int Mask;
        readonly bool[,] mod, fn;   // [y, x]
        static readonly int[] EccM = { 0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26 };
        static readonly int[] BlocksM = { 0, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5 };

        public bool Get(int x, int y) { return x >= 0 && y >= 0 && x < Size && y < Size && mod[y, x]; }
        public bool IsFunction(int x, int y) { return fn[y, x]; }
        public static int EccLen(int ver) { return EccM[ver]; }
        public static int NumBlocks(int ver) { return BlocksM[ver]; }
        public static int RawModules(int ver)
        {
            int r = (16 * ver + 128) * ver + 64;
            if (ver >= 2) { int n = ver / 7 + 2; r -= (25 * n - 10) * n - 55; if (ver >= 7) r -= 36; }
            return r;
        }
        static int DataCodewords(int ver) { return RawModules(ver) / 8 - EccM[ver] * BlocksM[ver]; }
        static bool Bit(int v, int i) { return ((v >> i) & 1) != 0; }
        static void Append(List<bool> l, int val, int len) { for (int i = len - 1; i >= 0; i--) l.Add(Bit(val, i)); }

        public static QrCode Encode(string text) { return new QrCode(Encoding.UTF8.GetBytes(text)); }

        QrCode(byte[] data)
        {
            int ver = 1;
            for (; ; ver++)
            {
                if (ver > 10) throw new ArgumentException("texto longo demais para o QR");
                if (4 + (ver < 10 ? 8 : 16) + data.Length * 8 <= DataCodewords(ver) * 8) break;
            }
            Version = ver; Size = ver * 4 + 17; mod = new bool[Size, Size]; fn = new bool[Size, Size];
            int cap = DataCodewords(ver) * 8;
            List<bool> bb = new List<bool>();
            Append(bb, 4, 4); Append(bb, data.Length, ver < 10 ? 8 : 16); foreach (byte b in data) Append(bb, b, 8);
            Append(bb, 0, Math.Min(4, cap - bb.Count)); Append(bb, 0, (8 - bb.Count % 8) % 8);
            for (int pad = 0xEC; bb.Count < cap; pad ^= 0xEC ^ 0x11) Append(bb, pad, 8);
            byte[] cw = new byte[bb.Count / 8];
            for (int i = 0; i < bb.Count; i++) if (bb[i]) cw[i >> 3] |= (byte)(1 << (7 - (i & 7)));
            byte[] all = Interleave(cw, ver);
            DrawFunction(ver); DrawCodewords(all);
            int best = 0; long bestPen = long.MaxValue;
            for (int m = 0; m < 8; m++)
            {
                ApplyMask(m); DrawFormat(m);
                long p = Penalty(); if (p < bestPen) { bestPen = p; best = m; }
                ApplyMask(m);
            }
            Mask = best; ApplyMask(best); DrawFormat(best);
        }

        // ── Reed-Solomon ──
        static int Mul(int x, int y) { int z = 0; for (int i = 7; i >= 0; i--) { z = (z << 1) ^ ((z >> 7) * 0x11D); z ^= ((y >> i) & 1) * x; } return z; }
        static byte[] Divisor(int degree)
        {
            byte[] r = new byte[degree]; r[degree - 1] = 1; int root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < degree; j++) { r[j] = (byte)Mul(r[j], root); if (j + 1 < degree) r[j] ^= r[j + 1]; }
                root = Mul(root, 2);
            }
            return r;
        }
        public static byte[] RsRemainder(byte[] data, int eccLen)
        {
            byte[] div = Divisor(eccLen), r = new byte[eccLen];
            foreach (byte b in data)
            {
                int f = b ^ r[0]; Array.Copy(r, 1, r, 0, eccLen - 1); r[eccLen - 1] = 0;
                for (int i = 0; i < eccLen; i++) r[i] ^= (byte)Mul(div[i], f);
            }
            return r;
        }
        static byte[] Interleave(byte[] data, int ver)
        {
            int blocks = BlocksM[ver], eccLen = EccM[ver], raw = RawModules(ver) / 8, numShort = blocks - raw % blocks, shortLen = raw / blocks;
            List<byte[]> bl = new List<byte[]>(); int k = 0;
            for (int i = 0; i < blocks; i++)
            {
                int dl = shortLen - eccLen + (i < numShort ? 0 : 1); byte[] dat = new byte[dl]; Array.Copy(data, k, dat, 0, dl); k += dl;
                byte[] full = new byte[shortLen + 1]; Array.Copy(dat, 0, full, 0, dl); Array.Copy(RsRemainder(dat, eccLen), 0, full, shortLen + 1 - eccLen, eccLen); bl.Add(full);
            }
            List<byte> res = new List<byte>();
            for (int i = 0; i <= shortLen; i++) for (int j = 0; j < blocks; j++) if (i != shortLen - eccLen || j >= numShort) res.Add(bl[j][i]);
            return res.ToArray();
        }

        // ── desenho ──
        void SetFn(int x, int y, bool dark) { mod[y, x] = dark; fn[y, x] = true; }
        static int[] AlignPos(int ver)
        {
            if (ver == 1) return new int[0];
            int n = ver / 7 + 2, step = (ver * 8 + n * 3 + 5) / (n * 4 - 4) * 2, size = ver * 4 + 17; int[] r = new int[n]; r[0] = 6;
            for (int i = n - 1, pos = size - 7; i >= 1; i--, pos -= step) r[i] = pos;
            return r;
        }
        void DrawFunction(int ver)
        {
            for (int i = 0; i < Size; i++) { SetFn(6, i, i % 2 == 0); SetFn(i, 6, i % 2 == 0); }
            Finder(3, 3); Finder(Size - 4, 3); Finder(3, Size - 4);
            int[] al = AlignPos(ver); int n = al.Length;
            for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) if (!((i == 0 && j == 0) || (i == 0 && j == n - 1) || (i == n - 1 && j == 0))) Align(al[i], al[j]);
            DrawFormat(0);
            if (ver >= 7)
            {
                int rem = ver; for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
                int bits = (ver << 12) | rem;
                for (int i = 0; i < 18; i++) { bool c = Bit(bits, i); int a = Size - 11 + i % 3, b = i / 3; SetFn(a, b, c); SetFn(b, a, c); }
            }
        }
        void Finder(int cx, int cy)
        {
            for (int dy = -4; dy <= 4; dy++) for (int dx = -4; dx <= 4; dx++)
            {
                int d = Math.Max(Math.Abs(dx), Math.Abs(dy)), x = cx + dx, y = cy + dy;
                if (x >= 0 && x < Size && y >= 0 && y < Size) SetFn(x, y, d != 2 && d != 4);
            }
        }
        void Align(int cx, int cy) { for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) SetFn(cx + dx, cy + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1); }
        public static int FormatBits(int mask)   // correcao M = 00
        {
            int rem = mask; for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            return ((mask << 10) | rem) ^ 0x5412;
        }
        void DrawFormat(int mask)
        {
            int bits = FormatBits(mask);
            for (int i = 0; i <= 5; i++) SetFn(8, i, Bit(bits, i));
            SetFn(8, 7, Bit(bits, 6)); SetFn(8, 8, Bit(bits, 7)); SetFn(7, 8, Bit(bits, 8));
            for (int i = 9; i < 15; i++) SetFn(14 - i, 8, Bit(bits, i));
            for (int i = 0; i < 8; i++) SetFn(Size - 1 - i, 8, Bit(bits, i));
            for (int i = 8; i < 15; i++) SetFn(8, Size - 15 + i, Bit(bits, i));
            SetFn(8, Size - 8, true);
        }
        void DrawCodewords(byte[] data)
        {
            int i = 0;
            for (int right = Size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < Size; vert++)
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j, y = ((right + 1) & 2) == 0 ? Size - 1 - vert : vert;
                        if (!fn[y, x] && i < data.Length * 8) { mod[y, x] = Bit(data[i >> 3], 7 - (i & 7)); i++; }
                    }
            }
        }
        public static bool MaskInverts(int m, int x, int y)
        {
            switch (m)
            {
                case 0: return (x + y) % 2 == 0; case 1: return y % 2 == 0; case 2: return x % 3 == 0; case 3: return (x + y) % 3 == 0;
                case 4: return (x / 3 + y / 2) % 2 == 0; case 5: return x * y % 2 + x * y % 3 == 0;
                case 6: return (x * y % 2 + x * y % 3) % 2 == 0; default: return ((x + y) % 2 + x * y % 3) % 2 == 0;
            }
        }
        void ApplyMask(int m) { for (int y = 0; y < Size; y++) for (int x = 0; x < Size; x++) if (!fn[y, x] && MaskInverts(m, x, y)) mod[y, x] = !mod[y, x]; }

        long Penalty()
        {
            long r = 0; int dark = 0;
            for (int pass = 0; pass < 2; pass++)
                for (int a = 0; a < Size; a++)
                {
                    int run = 1; int hist = 0;
                    for (int b = 0; b < Size; b++)
                    {
                        bool cur = pass == 0 ? mod[a, b] : mod[b, a];
                        if (pass == 0 && cur) dark++;
                        if (b > 0)
                        {
                            bool prev = pass == 0 ? mod[a, b - 1] : mod[b - 1, a];
                            if (cur == prev) { run++; if (run == 5) r += 3; else if (run > 5) r++; } else run = 1;
                        }
                        hist = ((hist << 1) | (cur ? 1 : 0)) & 0x7FF;
                        if (b >= 10 && (hist == 0x5D0 || hist == 0x05D)) r += 40;   // 10111010000 / 00001011101
                    }
                }
            for (int y = 0; y < Size - 1; y++) for (int x = 0; x < Size - 1; x++) { bool c = mod[y, x]; if (c == mod[y, x + 1] && c == mod[y + 1, x] && c == mod[y + 1, x + 1]) r += 3; }
            int total = Size * Size, k = (Math.Abs(dark * 20 - total * 10) + total - 1) / total - 1; r += Math.Max(0, k) * 10;
            return r;
        }

        // Imagem preta sobre branco com a zona de silencio de 4 modulos (exigida pelos leitores)
        public Bitmap ToBitmap(int scale)
        {
            int n = (Size + 8) * scale; Bitmap bmp = new Bitmap(n, n);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                using (SolidBrush b = new SolidBrush(Color.Black))
                    for (int y = 0; y < Size; y++) for (int x = 0; x < Size; x++) if (mod[y, x]) g.FillRectangle(b, (x + 4) * scale, (y + 4) * scale, scale, scale);
            }
            return bmp;
        }
    }

    // Caixa que desenha o QR Code de um endereco (ou um texto quando nao ha endereco)
    public class QrBox : Control
    {
        string url = ""; Bitmap img; string placeholder = "QR";
        public QrBox() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        public string Placeholder { get { return placeholder; } set { placeholder = value; Invalidate(); } }
        public string Url
        {
            get { return url; }
            set
            {
                url = value ?? ""; if (img != null) { img.Dispose(); img = null; }
                if (url.Length > 0) { try { int s = Math.Max(2, Math.Min(Width, Height) / (QrCode.Encode(url).Size + 8)); img = QrCode.Encode(url).ToBitmap(s); } catch { img = null; } }
                Invalidate();
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Theme.Input);
            using (Pen p = new Pen(Theme.Line2)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            if (img != null)
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                g.DrawImage(img, (Width - img.Width) / 2, (Height - img.Height) / 2, img.Width, img.Height);
            }
            else using (Font f = new Font("Segoe UI", 9)) TextRenderer.DrawText(g, placeholder, f, new Rectangle(0, 0, Width, Height), Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        }
        protected override void Dispose(bool d) { if (d && img != null) img.Dispose(); base.Dispose(d); }
    }
}
