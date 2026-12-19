using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace WeekMineInstaller;

static class Program
{
    [STAThread]
    static void Main()
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(true);
        Application.Run(new Janela());
    }
}

static class Recursos
{
    static readonly PrivateFontCollection Fontes = new();
    static Recursos()
    {
        foreach (var nome in new[] { "BebasNeue-Regular.ttf", "Outfit-Regular.ttf", "Outfit-SemiBold.ttf" })
        {
            var d = Bytes(nome);
            var p = Marshal.AllocCoTaskMem(d.Length);
            Marshal.Copy(d, 0, p, d.Length);
            Fontes.AddMemoryFont(p, d.Length);
        }
    }
    public static byte[] Bytes(string nome)
    {
        using var s = typeof(Recursos).Assembly.GetManifestResourceStream(nome)!;
        using var m = new MemoryStream(); s.CopyTo(m); return m.ToArray();
    }
    public static Font Fonte(string f, float pt, FontStyle e = FontStyle.Regular)
    {
        var fam = Fontes.Families.FirstOrDefault(x => x.Name == f);
        return fam != null ? new Font(fam, pt, e, GraphicsUnit.Pixel) : new Font("Segoe UI", pt, e, GraphicsUnit.Pixel);
    }
    public static Image Imagem(string n) => Image.FromStream(new MemoryStream(Bytes(n)));
    public static Icon Icone(string n) => new(new MemoryStream(Bytes(n)));
}

public class Janela : Form
{
    // paleta
    static readonly Color Fundo = C("#07060a"), Painel = C("#110d17"), PainelSel = C("#1c1228"),
        Borda = C("#2a2236"), BordaHover = C("#5b3f8a"), Roxo = C("#8A2BE2"), RoxoClaro = C("#a855f7"),
        Lavanda = C("#c084fc"), Texto = C("#ece9f5"), Cinza = C("#8f8c9c"), Brasa = C("#ff9a3c");
    static Color C(string h) => ColorTranslator.FromHtml(h);

    record Perfil(string Id, string Nome, string Desc, int Fps, int Visual, string[] Destaques);
    static readonly Perfil[] Perfis =
    [
        new("leve", "LEVE", "Para PCs simples", 5, 2, ["Sodium + Lithium", "Luz dinâmica", "Voice chat"]),
        new("medio", "MÉDIO", "O equilíbrio", 3, 4, ["Fresh Animations", "Distant Horizons", "Texturas conectadas"]),
        new("ultra", "ULTRA", "Tudo no máximo", 2, 5, ["Tudo do Médio", "Shader realista", "Iris"]),
    ];

    enum Tela { Escolha, Instalando, Pronto, Erro }
    Tela tela = Tela.Escolha;
    string edicao = "java", perfil = "medio", status = "Carregando a lista de mods...", erro = "";
    string? hover;
    bool online;
    float pct, pctAlvo, t;
    List<Item>? catalogo;

    readonly Font fLogo, fH1, fH2, fCard, fBtn, fTxt, fTxtB, fMini;
    readonly System.Windows.Forms.Timer relogio = new() { Interval = 16 };
    readonly Random rnd = new(7);
    readonly List<(float x, float y, float vy, float s, float fase, bool brasa)> parts = [];
    float k = 1;
    const int W = 760, H = 560;

    public Janela()
    {
        Text = "WeekMine — Instalador";
        Icon = Recursos.Icone("weekmine.ico");
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Fundo;
        AutoScaleMode = AutoScaleMode.None;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        fLogo = Recursos.Fonte("Bebas Neue", 22); fH1 = Recursos.Fonte("Bebas Neue", 46); fH2 = Recursos.Fonte("Bebas Neue", 17);
        fCard = Recursos.Fonte("Bebas Neue", 34); fBtn = Recursos.Fonte("Bebas Neue", 26);
        fTxt = Recursos.Fonte("Outfit", 13); fTxtB = Recursos.Fonte("Outfit SemiBold", 13); fMini = Recursos.Fonte("Outfit", 11);
        Escala(); DpiChanged += (_, _) => Escala();
        for (int i = 0; i < 70; i++) parts.Add(Nova(true));
        relogio.Tick += (_, _) => { Passo(); Invalidate(); };
        relogio.Start();
        Load += async (_, _) => await Carregar();
    }

    void Escala() { k = DeviceDpi / 96f; ClientSize = new Size((int)(W * k), (int)(H * k)); Region = null; }
    RectangleF R(float x, float y, float w, float h) => new(x * k, y * k, w * k, h * k);
    PointF P(float x, float y) => new(x * k, y * k);

    (float, float, float, float, float, bool) Nova(bool qualquer) =>
        ((float)rnd.NextDouble() * W, qualquer ? (float)rnd.NextDouble() * H : H + 5,
         0.2f + (float)rnd.NextDouble() * 0.6f, rnd.Next(2, 5), (float)rnd.NextDouble() * 6.28f, rnd.NextDouble() < 0.15);

    void Passo()
    {
        t += 0.016f;
        for (int i = 0; i < parts.Count; i++)
        {
            var p = parts[i]; p.y -= p.vy;
            parts[i] = p.y < -6 ? Nova(false) : p;
        }
        pct += (pctAlvo - pct) * 0.12f;
    }

    // ---------- layout ----------
    RectangleF BtFechar => R(W - 46, 0, 46, 36);
    RectangleF BtMin => R(W - 92, 0, 46, 36);
    RectangleF Edicao(int i) => R(300 + i * 112, 74, 104, 34);
    RectangleF Card(int i) => R(300 + i * 150, 150, 138, 250);
    RectangleF Botao => R(300, 470, 438, 58);

    // ---------- desenho ----------
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;

        PainelEsquerdo(g);
        Particulas(g);
        BarraTitulo(g);

        switch (tela)
        {
            case Tela.Escolha: Escolha(g); break;
            case Tela.Instalando: Progresso(g); break;
            case Tela.Pronto: Final(g, true); break;
            case Tela.Erro: Final(g, false); break;
        }
        using var bp = new Pen(Borda, k); g.DrawRectangle(bp, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }

    void PainelEsquerdo(Graphics g)
    {
        var area = R(0, 0, 270, H);
        using (var b = new LinearGradientBrush(area, C("#120a1d"), C("#07060a"), LinearGradientMode.Vertical)) g.FillRectangle(b, area);
        var cx = 135f; var cy = 230f;
        // portal: anéis girando
        var st = g.Save();
        g.TranslateTransform(cx * k, cy * k);
        for (int i = 0; i < 6; i++)
        {
            var r = (60 + i * 26) * k;
            g.RotateTransform((i % 2 == 0 ? 1 : -1) * (t * (14 - i * 1.6f)) % 360);
            using var pen = new Pen(Color.FromArgb(Math.Max(18, 120 - i * 18), i % 2 == 0 ? Roxo : C("#b0306a")), (3 - i * 0.3f) * k)
            { DashPattern = [3f + i, 2f + i * 0.5f] };
            g.DrawEllipse(pen, -r, -r, r * 2, r * 2);
        }
        g.Restore(st);
        using (var path = new GraphicsPath())
        {
            var halo = R(cx - 120, cy - 120, 240, 240); path.AddEllipse(halo);
            using var pgb = new PathGradientBrush(path) { CenterColor = Color.FromArgb(110 + (int)(30 * MathF.Sin(t * 2)), Roxo), SurroundColors = [Color.FromArgb(0, Roxo)] };
            g.FillEllipse(pgb, halo);
        }
        var flut = MathF.Sin(t * 1.6f) * 4;
        PortalPixel(g, cx, cy + flut);
        Centro(g, "WEEKMINE", fH1, R(0, 340, 270, 56), Lavanda, brilho: true);
        Centro(g, "SMP DARK FANTASY", fH2, R(0, 392, 270, 22), Cinza, espaco: 4);
        Centro(g, "JAVA  ·  BEDROCK", fH2, R(0, 414, 270, 22), Color.FromArgb(150, RoxoClaro), espaco: 4);
        using var lp = new Pen(Borda, k); g.DrawLine(lp, 270 * k, 36 * k, 270 * k, H * k);
        using var fp = new SolidBrush(Color.FromArgb(150, Cinza));
        g.DrawString((online ? "● online" : "○ offline") + "   v" + (typeof(Janela).Assembly.GetName().Version?.ToString(3) ?? ""), fMini, fp, 22 * k, (H - 30) * k);
    }

    // portal em losango feito de blocos, inspirado no estilo pixel da arte
    void PortalPixel(Graphics g, float cx, float cy)
    {
        var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.None;
        var s = 6f;
        for (int y = -9; y <= 9; y++)
            for (int x = -9; x <= 9; x++)
            {
                var d = Math.Abs(x) + Math.Abs(y);
                Color? c = d == 9 ? Lavanda : d == 8 ? C("#2a1440") : d == 7 ? C("#6d28d9") : d < 7 ? null : (Color?)null;
                if (d < 7)
                {
                    var onda = MathF.Sin(t * 3 - d * 0.9f) * 0.5f + 0.5f;
                    c = d <= 1 ? C("#f3e8ff") : Mix(C("#1a0b2e"), Roxo, onda * (1 - d / 7f));
                }
                if (c is { } cor) using (var b = new SolidBrush(cor)) g.FillRectangle(b, (cx + x * s - s / 2) * k, (cy + y * s - s / 2) * k, s * k, s * k);
            }
        g.SmoothingMode = sm;
    }
    static Color Mix(Color a, Color b, float f) => Color.FromArgb((int)(a.R + (b.R - a.R) * f), (int)(a.G + (b.G - a.G) * f), (int)(a.B + (b.B - a.B) * f));

    void Particulas(Graphics g)
    {
        foreach (var p in parts)
        {
            var a = (int)(90 + 80 * MathF.Sin(t * 2 + p.fase));
            using var b = new SolidBrush(Color.FromArgb(Math.Clamp(a, 0, 255), p.brasa ? Brasa : Lavanda));
            var s = MathF.Round(p.s * k);
            g.FillRectangle(b, MathF.Round(p.x * k), MathF.Round(p.y * k), s, s);
        }
    }

    void BarraTitulo(Graphics g)
    {
        using (var b = new SolidBrush(Color.FromArgb(160, Fundo))) g.FillRectangle(b, R(270, 0, W - 270, 36));
        using var tb = new SolidBrush(Cinza);
        g.DrawString("INSTALADOR DO CLIENTE", fH2, tb, 300 * k, 10 * k);
        foreach (var (r, id, x) in new[] { (BtMin, "min", "—"), (BtFechar, "fechar", "✕") })
        {
            if (hover == id) using (var hb = new SolidBrush(id == "fechar" ? C("#c42b4b") : C("#241c30"))) g.FillRectangle(hb, r);
            Centro(g, x, fTxt, r, Texto);
        }
    }

    void Escolha(Graphics g)
    {
        Secao(g, "Onde você joga", 52);
        string[] ed = ["JAVA", "BEDROCK"];
        for (int i = 0; i < 2; i++)
        {
            var id = i == 0 ? "java" : "bedrock"; var sel = edicao == id; var r = Edicao(i);
            Pixel(g, r, sel ? PainelSel : Painel, sel ? RoxoClaro : hover == id ? BordaHover : Borda, sel);
            Centro(g, ed[i], fH2, r, sel ? Texto : Cinza, espaco: 2);
        }

        if (edicao == "java")
        {
            Secao(g, "Escolha seu perfil", 128);
            for (int i = 0; i < 3; i++) CardPerfil(g, i);
        }
        else
        {
            var r = R(300, 150, 438, 250);
            Pixel(g, r, Painel, Borda, false);
            Centro(g, "NADA PARA INSTALAR", fCard, R(300, 200, 438, 40), RoxoClaro);
            Centro(g, "No Bedrock, é só entrar no servidor WeekMine.\nOs pacotes de recursos chegam sozinhos,\nno celular, no console ou no Windows.", fTxt, R(320, 250, 398, 90), Texto);
        }

        var pode = edicao == "java" && catalogo != null;
        BotaoPrincipal(g, pode ? "INSTALAR " + Perfis.First(p => p.Id == perfil).Nome : edicao == "bedrock" ? "TUDO PRONTO" : "CARREGANDO...", pode);
        Centro(g, status, fMini, R(300, 430, 438, 30), Cinza);
    }

    void CardPerfil(Graphics g, int i)
    {
        var p = Perfis[i]; var r = Card(i); var sel = perfil == p.Id; var hv = hover == p.Id;
        var sobe = (sel ? 6 : hv ? 3 : 0) * k;
        r.Offset(0, -sobe);
        Pixel(g, r, sel ? PainelSel : Painel, sel ? RoxoClaro : hv ? BordaHover : Borda, sel);
        Icone(g, i, r.X + r.Width / 2, r.Y + 42 * k, sel);
        Centro(g, p.Nome, fCard, new RectangleF(r.X, r.Y + 62 * k, r.Width, 46 * k), sel ? Texto : C("#c7c3d6"));
        Centro(g, p.Desc, fMini, new RectangleF(r.X, r.Y + 104 * k, r.Width, 18 * k), sel ? Lavanda : Cinza);
        Barra(g, "FPS", p.Fps, r.X + 14 * k, r.Y + 134 * k, r.Width - 28 * k, sel);
        Barra(g, "VISUAL", p.Visual, r.X + 14 * k, r.Y + 160 * k, r.Width - 28 * k, sel);
        using var tb = new SolidBrush(sel ? Texto : Cinza);
        for (int j = 0; j < p.Destaques.Length; j++)
            g.DrawString("› " + p.Destaques[j], fMini, tb, r.X + 12 * k, r.Y + (188 + j * 17) * k);
    }

    void Barra(Graphics g, string rot, int n, float x, float y, float w, bool sel)
    {
        using var tb = new SolidBrush(Cinza); g.DrawString(rot, fMini, tb, x, y - 2 * k);
        var bx = x + 48 * k; var bw = (w - 48 * k - 4 * 3 * k) / 5;
        for (int i = 0; i < 5; i++)
        {
            using var b = new SolidBrush(i < n ? (sel ? RoxoClaro : C("#5b3f8a")) : C("#221b2c"));
            g.FillRectangle(b, bx + i * (bw + 3 * k), y + 2 * k, bw, 8 * k);
        }
    }

    // ícones em pixel art (8x8): pena, espada, coroa
    static readonly string[][] Icones =
    [
        ["......XX", ".....XXX", "....XXX.", "...XXX..", "..XXX...", ".XXX....", ".XX.....", "X......."],
        ["......XX", ".....XXX", "....XXX.", "X..XXX..", ".XXXX...", "..XX....", ".X.XX...", "X...X..."],
        ["X..XX..X", "X..XX..X", "XXXXXXXX", "XXXXXXXX", "XX.XX.XX", "XXXXXXXX", "XXXXXXXX", "........"],
    ];
    void Icone(Graphics g, int i, float cx, float cy, bool sel)
    {
        var s = 4 * k; var x0 = cx - 4 * s; var y0 = cy - 4 * s;
        using var b = new SolidBrush(sel ? Lavanda : C("#6d5a8c"));
        using var sh = new SolidBrush(Color.FromArgb(sel ? 90 : 0, Roxo));
        var ic = Icones[i];
        for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++)
            if (ic[y][x] == 'X')
            {
                g.FillRectangle(sh, x0 + x * s - s * 0.6f, y0 + y * s - s * 0.6f, s * 2.2f, s * 2.2f);
            }
        for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++)
            if (ic[y][x] == 'X') g.FillRectangle(b, x0 + x * s, y0 + y * s, s, s);
    }

    void Progresso(Graphics g)
    {
        Centro(g, "INSTALANDO", fH1, R(270, 120, W - 270, 60), Texto, brilho: true);
        Centro(g, "Perfil " + Perfis.First(p => p.Id == perfil).Nome, fH2, R(270, 178, W - 270, 24), Lavanda, espaco: 3);
        // barra em blocos
        var x = 320f; var w = 398f; var n = 24; var bw = (w - (n - 1) * 3) / n;
        for (int i = 0; i < n; i++)
        {
            var cheio = i < pct / 100f * n;
            var brilho = cheio && Math.Abs(i - (t * 10 % (n + 6)) + 3) < 2;
            using var b = new SolidBrush(cheio ? (brilho ? Lavanda : Roxo) : C("#1d1726"));
            g.FillRectangle(b, R(x + i * (bw + 3), 250, bw, 22));
        }
        Centro(g, $"{(int)Math.Round(pct)}%", fCard, R(270, 290, W - 270, 40), Texto);
        Centro(g, status, fTxt, R(300, 340, 438, 40), Cinza);
    }

    void Final(Graphics g, bool ok)
    {
        var cor = ok ? RoxoClaro : C("#ff5c7a");
        var cx = 270 + (W - 270) / 2f; var cy = 175f;
        using (var pen = new Pen(Color.FromArgb(120, cor), 3 * k)) g.DrawEllipse(pen, R(cx - 44, cy - 44, 88, 88));
        using (var pen = new Pen(cor, 6 * k) { StartCap = LineCap.Square, EndCap = LineCap.Square })
            if (ok) g.DrawLines(pen, [P(cx - 18, cy), P(cx - 5, cy + 14), P(cx + 20, cy - 14)]);
            else { g.DrawLine(pen, P(cx - 14, cy - 14), P(cx + 14, cy + 14)); g.DrawLine(pen, P(cx + 14, cy - 14), P(cx - 14, cy + 14)); }
        Centro(g, ok ? "TUDO PRONTO!" : "ALGO DEU ERRADO", fH1, R(270, 240, W - 270, 60), Texto, brilho: ok);
        Centro(g, ok ? "Abra o Minecraft Launcher, escolha o perfil\n\"WeekMine\" e clique em Jogar." : erro,
            fTxt, R(300, 300, 438, 70), ok ? C("#cfcbe0") : Cinza);
        BotaoPrincipal(g, ok ? "FECHAR" : "TENTAR DE NOVO", true);
    }

    void BotaoPrincipal(Graphics g, string texto, bool ativo)
    {
        var r = Botao;
        if (ativo)
        {
            var pulso = (int)(60 + 40 * MathF.Sin(t * 3));
            using (var glow = new SolidBrush(Color.FromArgb(hover == "botao" ? 110 : pulso, Roxo))) g.FillRectangle(glow, RectangleF.Inflate(r, 4 * k, 4 * k));
            using var lg = new LinearGradientBrush(r, hover == "botao" ? C("#b26bff") : C("#9a46f5"), C("#6a1fbf"), LinearGradientMode.Vertical);
            Pixel(g, r, Color.Empty, Lavanda, false, lg);
        }
        else Pixel(g, r, C("#1d1726"), Borda, false);
        Centro(g, texto, fBtn, r, ativo ? Color.White : Cinza, espaco: 2);
    }

    // caixa com cantos "em degrau", estilo pixel
    void Pixel(Graphics g, RectangleF r, Color fundo, Color borda, bool brilho, Brush? pincel = null)
    {
        var d = 4 * k;
        using var path = new GraphicsPath();
        path.AddPolygon(new[] {
            new PointF(r.X + d, r.Y), new PointF(r.Right - d, r.Y), new PointF(r.Right - d, r.Y + d), new PointF(r.Right, r.Y + d),
            new PointF(r.Right, r.Bottom - d), new PointF(r.Right - d, r.Bottom - d), new PointF(r.Right - d, r.Bottom),
            new PointF(r.X + d, r.Bottom), new PointF(r.X + d, r.Bottom - d), new PointF(r.X, r.Bottom - d),
            new PointF(r.X, r.Y + d), new PointF(r.X + d, r.Y + d) });
        var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.None;
        if (brilho) using (var hp = new Pen(Color.FromArgb(70, RoxoClaro), 6 * k)) g.DrawPath(hp, path);
        if (pincel != null) g.FillPath(pincel, path);
        else using (var b = new SolidBrush(fundo)) g.FillPath(b, path);
        using (var p = new Pen(borda, (brilho ? 2 : 1) * k)) g.DrawPath(p, path);
        g.SmoothingMode = sm;
    }

    void Secao(Graphics g, string s, float y)
    {
        using var b = new SolidBrush(RoxoClaro);
        g.DrawString(s.ToUpperInvariant(), fH2, b, 300 * k, y * k);
    }

    void Centro(Graphics g, string s, Font f, RectangleF r, Color cor, bool brilho = false, int espaco = 0)
    {
        if (espaco > 0) s = string.Join(new string(' ', 1), s.ToCharArray()).Replace("   ", "  ");
        using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        if (brilho)
            for (int i = 3; i >= 1; i--)
            {
                using var bb = new SolidBrush(Color.FromArgb(26, Roxo)); var d = i * 2 * k;
                foreach (var (dx, dy) in new[] { (-d, 0f), (d, 0f), (0f, -d), (0f, d) })
                    g.DrawString(s, f, bb, new RectangleF(r.X + dx, r.Y + dy, r.Width, r.Height), fmt);
            }
        using var b = new SolidBrush(cor);
        g.DrawString(s, f, b, r, fmt);
    }

    // ---------- mouse ----------
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, int w, int l);

    string? Alvo(Point p)
    {
        if (BtFechar.Contains(p)) return "fechar";
        if (BtMin.Contains(p)) return "min";
        if (tela == Tela.Instalando) return null;
        if (tela == Tela.Escolha)
        {
            for (int i = 0; i < 2; i++) if (Edicao(i).Contains(p)) return i == 0 ? "java" : "bedrock";
            if (edicao == "java") for (int i = 0; i < 3; i++) if (Card(i).Contains(p)) return Perfis[i].Id;
            if (Botao.Contains(p) && edicao == "java" && catalogo != null) return "botao";
        }
        else if (Botao.Contains(p)) return "botao";
        return null;
    }

    protected override void OnMouseMove(MouseEventArgs e) { hover = Alvo(e.Location); Cursor = hover != null ? Cursors.Hand : Cursors.Default; }
    protected override void OnMouseLeave(EventArgs e) { hover = null; }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && e.Y < 36 * k && Alvo(e.Location) == null)
        { ReleaseCapture(); SendMessage(Handle, 0xA1, 0x2, 0); } // arrasta a janela
    }

    protected override async void OnMouseClick(MouseEventArgs e)
    {
        var a = Alvo(e.Location);
        switch (a)
        {
            case null: return;
            case "fechar": Close(); return;
            case "min": WindowState = FormWindowState.Minimized; return;
            case "java" or "bedrock": edicao = a; return;
            case "botao":
                if (tela == Tela.Pronto) { Close(); return; }
                if (tela == Tela.Erro) { tela = Tela.Escolha; return; }
                await Instalar(); return;
            default: perfil = a; return;
        }
    }

    // ---------- instalação ----------
    async Task Carregar()
    {
        var (itens, on) = await Instalador.CarregarCatalogo();
        catalogo = itens; online = on;
        status = on ? "Lista de mods atualizada." : "Usando a lista de mods do instalador.";
    }

    async Task Instalar()
    {
        if (catalogo == null) return;
        var problema = Instalador.Problema();
        if (problema != null) { erro = problema; tela = Tela.Erro; return; }
        tela = Tela.Instalando; pct = pctAlvo = 0; hover = null;
        var prog = new Progress<(int Pct, string Msg)>(p => { pctAlvo = p.Pct; status = p.Msg; });
        try
        {
            await Instalador.Instalar(catalogo, perfil, prog);
            await Task.Delay(400);
            tela = Tela.Pronto;
        }
        catch (Exception ex) { erro = ex.Message; tela = Tela.Erro; }
    }
}
