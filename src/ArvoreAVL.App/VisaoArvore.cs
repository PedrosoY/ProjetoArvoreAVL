using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ArvoreAVL.Core;

namespace ArvoreAVL.App;

public enum Destaque { Nenhum, Novo, Caminho, Achado, Rotacao, Remocao }

/// <summary>Um quadro da animação: a árvore, os nós destacados e o texto que explica o momento.</summary>
public sealed record Quadro(NoFoto<int>? Foto, IReadOnlyDictionary<int, Destaque> Destaques, string Legenda, bool MoverNos = true, Seta? Seta = null);

/// <summary>Seta curva desenhada durante uma rotação: gira em volta da aresta entre o nó que sobe e o que desce.</summary>
public sealed record Seta(int Subiu, int Desceu, bool Horaria);

/// <summary>
/// Desenha a árvore e anima a passagem de um quadro para o outro:
/// os nós deslizam da posição antiga para a nova, os que chegam aparecem e os que saem somem.
/// Roda do mouse = zoom, arrastar = mover.
/// </summary>
public sealed class VisaoArvore : FrameworkElement
{
    private const double Raio = 19;
    private const double EspacoX = 48;
    private const double EspacoY = 74;
    private const double MargemTopo = 100;

    // Cores: lidas do tema atual (Temas/Escuro.xaml ou Temas/Claro.xaml) a cada desenho.
    private Brush B(string chave) => TryFindResource(chave) as Brush ?? Brushes.Magenta;
    private Brush Fundo => B("Superficie");
    private Pen Aresta => new(B("Arvore.Aresta"), 1.4);
    private Brush TextoFator => B("Arvore.Fator");
    private Brush FatorRuim => B("Arvore.FatorRuim");

    private (Brush fundo, Pen borda, Brush texto) EstiloDe(Destaque d)
    {
        string nome = d switch
        {
            Destaque.Novo => "Novo",
            Destaque.Caminho => "Caminho",
            Destaque.Achado => "Achado",
            Destaque.Rotacao => "Rotacao",
            Destaque.Remocao => "Remocao",
            _ => "No",
        };
        var texto = d == Destaque.Achado ? B("Arvore.Achado.Texto") : B("Arvore.No.Texto");
        return (B($"Arvore.{nome}.Fundo"), new Pen(B($"Arvore.{nome}.Borda"), 1.6), texto);
    }

    private readonly Queue<Quadro> _fila = new();
    private Quadro _atual = new(null, new Dictionary<int, Destaque>(), "");
    private NoFoto<int>? _fotoAnterior;
    private Dictionary<int, Point> _de = new();
    private Dictionary<int, Point> _para = new();

    private bool _rodando;
    private TimeSpan _inicioQuadro;
    private double _t = 1;              // 0..1 do movimento do quadro atual
    private bool _segurando;            // pausa depois do movimento, antes do próximo quadro

    // Câmera
    private double _zoom = 1, _zoomDe = 1, _zoomPara = 1;
    private Vector _pan, _panDe, _panPara;
    private bool _cameraManual;
    private Point? _arrasteInicio;
    private Vector _panNoArraste;

    public double Velocidade { get; set; } = 1;
    public bool Ocupada => _fila.Count > 0 || _t < 1 || _segurando;

    public event Action<string>? LegendaMudou;

    public VisaoArvore()
    {
        ClipToBounds = true;
        Focusable = true;
        SizeChanged += (_, _) => { if (!_cameraManual) { EnquadrarDireto(); InvalidateVisual(); } };
    }

    // ---------- API usada pela janela ----------

    public void Enfileirar(Quadro quadro)
    {
        _fila.Enqueue(quadro);
        if (_rodando) return;
        ProximoQuadro();
        Iniciar();
    }

    /// <summary>Mostra um quadro na hora, sem animar e descartando o que estava na fila.</summary>
    /// <summary>Vai até o quadro animando a partir do que está na tela (usado pelas setas e pelo histórico).</summary>
    public void IrPara(Quadro quadro)
    {
        Parar();
        _fila.Clear();
        _segurando = false;
        _fila.Enqueue(quadro);
        ProximoQuadro();
        Iniciar();
    }

    public void MostrarFixo(Quadro quadro)
    {
        Parar();
        _fila.Clear();
        _segurando = false;
        _atual = quadro;
        _fotoAnterior = quadro.Foto;
        _para = Posicionar(quadro.Foto);
        _de = new Dictionary<int, Point>(_para);
        _t = 1;
        if (!_cameraManual) EnquadrarDireto();
        LegendaMudou?.Invoke(quadro.Legenda);
        InvalidateVisual();
    }

    /// <summary>Pula direto para o último quadro da fila.</summary>
    public void Pular()
    {
        var ultimo = _atual;
        while (_fila.Count > 0) ultimo = _fila.Dequeue();
        MostrarFixo(ultimo);
    }

    public void Centralizar()
    {
        _cameraManual = false;
        if (_rodando) return; // o próximo quadro já enquadra
        CalcularEnquadramento();
        _zoomDe = _zoom; _panDe = _pan;
        _de = new Dictionary<int, Point>(_para);
        Iniciar();
    }

    // ---------- Laço de animação ----------

    private void Iniciar()
    {
        if (_rodando) return;
        _rodando = true;
        _inicioQuadro = TimeSpan.Zero;
        CompositionTarget.Rendering += AoRenderizar;
    }

    private void Parar()
    {
        _rodando = false;
        CompositionTarget.Rendering -= AoRenderizar;
    }

    private double DuracaoMovimento => (_atual.Seta is null ? 600 : 1100) / Velocidade; // rotação anda mais devagar
    private double DuracaoPausa => 450 / Velocidade;

    private void AoRenderizar(object? sender, EventArgs e)
    {
        var agora = ((RenderingEventArgs)e).RenderingTime;
        if (_inicioQuadro == TimeSpan.Zero) _inicioQuadro = agora;
        double ms = (agora - _inicioQuadro).TotalMilliseconds;

        double movimento = _atual.MoverNos ? DuracaoMovimento : 0;
        _t = movimento <= 0 ? 1 : Math.Min(1, ms / movimento);
        double e2 = Suavizar(_t);
        _zoom = _zoomDe + (_zoomPara - _zoomDe) * e2;
        _pan = _panDe + (_panPara - _panDe) * e2;

        _segurando = _t >= 1 && ms < movimento + DuracaoPausa;
        bool acabouQuadro = _t >= 1 && !_segurando;

        if (acabouQuadro)
        {
            if (_fila.Count > 0)
            {
                ProximoQuadro();
                _inicioQuadro = agora;
            }
            else
            {
                _de = new Dictionary<int, Point>(_para);
                _zoomDe = _zoomPara; _panDe = _panPara;
                Parar();
            }
        }
        InvalidateVisual();
    }

    private void ProximoQuadro()
    {
        var quadro = _fila.Dequeue();
        _fotoAnterior = _atual.Foto;
        _de = _para;
        _atual = quadro;
        _para = Posicionar(quadro.Foto);
        _t = 0;
        _segurando = false;
        _zoomDe = _zoom; _panDe = _pan;
        if (!_cameraManual) CalcularEnquadramento();
        else { _zoomPara = _zoom; _panPara = _pan; }
        LegendaMudou?.Invoke(quadro.Legenda);
    }

    private static double Suavizar(double t) => t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;

    // ---------- Posições (x pela ordem em-ordem, y pela profundidade) ----------

    private static Dictionary<int, Point> Posicionar(NoFoto<int>? raiz)
    {
        var lista = new List<(int valor, int prof)>();
        void Em(NoFoto<int>? n, int p)
        {
            if (n is null) return;
            Em(n.Esquerda, p + 1);
            lista.Add((n.Valor, p));
            Em(n.Direita, p + 1);
        }
        Em(raiz, 0);

        var pos = new Dictionary<int, Point>();
        double meio = (lista.Count - 1) / 2.0;
        for (int i = 0; i < lista.Count; i++)
            pos[lista[i].valor] = new Point((i - meio) * EspacoX, lista[i].prof * EspacoY);
        return pos;
    }

    private void CalcularEnquadramento()
    {
        if (_para.Count == 0 || ActualWidth <= 0) { _zoomPara = 1; _panPara = default; return; }
        double minX = _para.Values.Min(p => p.X) - Raio, maxX = _para.Values.Max(p => p.X) + Raio;
        double maxY = _para.Values.Max(p => p.Y) + Raio;
        double zx = (ActualWidth - 60) / (maxX - minX);
        double zy = (ActualHeight - MargemTopo - 70) / (maxY + Raio);
        _zoomPara = Math.Clamp(Math.Min(zx, zy), 0.25, 1.6);
        _panPara = default;
    }

    private void EnquadrarDireto()
    {
        CalcularEnquadramento();
        _zoom = _zoomDe = _zoomPara;
        _pan = _panDe = _panPara;
    }

    private Point ParaTela(Point mundo) =>
        new(ActualWidth / 2 + _pan.X + mundo.X * _zoom, MargemTopo + _pan.Y + mundo.Y * _zoom);

    // ---------- Desenho ----------

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Fundo, null, new Rect(RenderSize));
        double e = Suavizar(_t);

        Point PosAtual(int v) =>
            _de.TryGetValue(v, out var a) && _para.TryGetValue(v, out var b)
                ? new Point(a.X + (b.X - a.X) * e, a.Y + (b.Y - a.Y) * e)
                : _para.TryGetValue(v, out var c) ? c : _de[v];

        var saindo = _de.Keys.Where(v => !_para.ContainsKey(v)).ToHashSet();
        var entrando = _para.Keys.Where(v => !_de.ContainsKey(v)).ToHashSet();

        // Arestas que somem (de nós que saíram)
        if (e < 1 && saindo.Count > 0)
        {
            dc.PushOpacity(1 - e);
            foreach (var (pai, filho) in Arestas(_fotoAnterior))
                if (saindo.Contains(pai) || saindo.Contains(filho))
                    Linha(dc, PosAtual(pai), PosAtual(filho));
            dc.Pop();
        }

        // Arestas da árvore nova
        foreach (var (pai, filho) in Arestas(_atual.Foto))
        {
            bool nova = entrando.Contains(filho);
            if (nova) dc.PushOpacity(e);
            Linha(dc, PosAtual(pai), PosAtual(filho));
            if (nova) dc.Pop();
        }

        // Nós que saíram
        foreach (var v in saindo)
            DesenharNo(dc, v, null, _de[v], 1 - e, Destaque.Remocao);

        // Nós da árvore nova
        foreach (var no in Nos(_atual.Foto))
        {
            double opacidade = entrando.Contains(no.Valor) ? e : 1;
            _atual.Destaques.TryGetValue(no.Valor, out var d);
            DesenharNo(dc, no.Valor, no.Fator, PosAtual(no.Valor), opacidade, d);
        }

        if (_atual.Seta is { } seta && _para.ContainsKey(seta.Subiu) && _para.ContainsKey(seta.Desceu))
            DesenharSeta(dc, seta, PosAtual(seta.Subiu), PosAtual(seta.Desceu), e);

        if (_atual.Foto is null)
            Escrever(dc, "Árvore vazia. Digite números no campo de cima e aperte Enter.", new Point(ActualWidth / 2, ActualHeight / 2 - 10), 14, TextoFator, centralizar: true);
    }

    private Brush PontaSeta => B("Arvore.Seta");
    private Pen PenSeta => new(PontaSeta, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

    /// <summary>
    /// Arco com ponta de seta em volta do meio da aresta "subiu–desceu", crescendo junto com a animação.
    /// Horária = rotação à direita, anti-horária = rotação à esquerda. Fica por cima da árvore.
    /// </summary>
    private void DesenharSeta(DrawingContext dc, Seta seta, Point subiu, Point desceu, double progresso)
    {
        var a = ParaTela(subiu);
        var b = ParaTela(desceu);
        var centro = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
        double raio = (a - b).Length / 2 + Raio * _zoom * 0.7;
        if (raio < 4) return;

        // Ângulos em graus na tela (y para baixo): 270° é "em cima".
        // Direita: passa por cima da esquerda para a direita (horário). Esquerda: o contrário.
        const double inicio = 205, fim = 335;
        double de = seta.Horaria ? inicio : fim;
        double ate = de + (seta.Horaria ? 1 : -1) * (fim - inicio) * Math.Max(0.02, Math.Pow(progresso, 0.6));

        Point NoArco(double graus) => new(centro.X + raio * Math.Cos(graus * Math.PI / 180), centro.Y + raio * Math.Sin(graus * Math.PI / 180));
        var p0 = NoArco(de);
        var p1 = NoArco(ate);

        var arco = new StreamGeometry();
        using (var g = arco.Open())
        {
            g.BeginFigure(p0, false, false);
            g.ArcTo(p1, new Size(raio, raio), 0, Math.Abs(ate - de) > 180, seta.Horaria ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, true);
        }
        arco.Freeze();

        // Ponta: tangente ao arco no ponto final.
        double rad = ate * Math.PI / 180;
        var tangente = seta.Horaria ? new Vector(-Math.Sin(rad), Math.Cos(rad)) : new Vector(Math.Sin(rad), -Math.Cos(rad));
        var normal = new Vector(-tangente.Y, tangente.X);
        double t = 9 * Math.Max(0.6, _zoom);
        var ponta = new StreamGeometry();
        using (var g = ponta.Open())
        {
            g.BeginFigure(p1 + tangente * t, true, true);
            g.LineTo(p1 - tangente * t * 0.4 + normal * t * 0.75, false, false);
            g.LineTo(p1 - tangente * t * 0.4 - normal * t * 0.75, false, false);
        }
        ponta.Freeze();

        dc.PushOpacity(0.9);
        dc.DrawGeometry(null, PenSeta, arco);
        dc.DrawGeometry(PontaSeta, null, ponta);
        dc.Pop();

        // Rótulo do sentido, acima do arco.
        Escrever(dc, seta.Horaria ? "gira à direita" : "gira à esquerda", new Point(centro.X, centro.Y - raio - 13 * Math.Max(0.8, _zoom)),
                 11.5 * Math.Max(0.8, _zoom), PontaSeta, centralizar: true, negrito: true);
    }

    private void Linha(DrawingContext dc, Point a, Point b)
    {
        var pa = ParaTela(a);
        var pb = ParaTela(b);
        var dir = pb - pa;
        if (dir.Length < 1) return;
        dir.Normalize();
        double r = Raio * _zoom;
        dc.DrawLine(Aresta, pa + dir * r, pb - dir * r);
    }

    private void DesenharNo(DrawingContext dc, int valor, int? fator, Point mundo, double opacidade, Destaque destaque)
    {
        if (opacidade <= 0.01) return;
        var (fundo, borda, texto) = EstiloDe(destaque);
        var centro = ParaTela(mundo);
        double r = Raio * _zoom;

        dc.PushOpacity(opacidade);
        dc.DrawEllipse(fundo, borda, centro, r, r);
        Escrever(dc, valor.ToString(CultureInfo.InvariantCulture), centro, 13 * _zoom, texto, centralizar: true, negrito: true);

        if (fator is int f)
        {
            string txt = f > 0 ? $"+{f}" : f < 0 ? $"−{-f}" : "0";
            bool ruim = Math.Abs(f) > 1;
            Escrever(dc, txt, new Point(centro.X + r * 0.95, centro.Y - r * 1.25), (ruim ? 12 : 10.5) * _zoom,
                     ruim ? FatorRuim : TextoFator, centralizar: false, negrito: ruim);
        }
        dc.Pop();
    }

    private void Escrever(DrawingContext dc, string s, Point p, double tamanho, Brush cor, bool centralizar, bool negrito = false)
    {
        if (tamanho < 4) return;
        var ft = new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, negrito ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
            tamanho, cor, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var origem = centralizar ? new Point(p.X - ft.Width / 2, p.Y - ft.Height / 2) : p;
        dc.DrawText(ft, origem);
    }

    private static IEnumerable<NoFoto<int>> Nos(NoFoto<int>? n)
    {
        if (n is null) yield break;
        yield return n;
        foreach (var x in Nos(n.Esquerda)) yield return x;
        foreach (var x in Nos(n.Direita)) yield return x;
    }

    private static IEnumerable<(int pai, int filho)> Arestas(NoFoto<int>? raiz)
    {
        foreach (var n in Nos(raiz))
        {
            if (n.Esquerda is not null) yield return (n.Valor, n.Esquerda.Valor);
            if (n.Direita is not null) yield return (n.Valor, n.Direita.Valor);
        }
    }

    // ---------- Zoom e arraste ----------

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        var m = e.GetPosition(this);
        var origem = new Point(ActualWidth / 2, MargemTopo);
        var mundo = (m - origem - _pan) / _zoom;
        double novo = Math.Clamp(_zoom * (e.Delta > 0 ? 1.12 : 1 / 1.12), 0.15, 4);
        _pan = (m - origem) - mundo * novo;
        _zoom = novo;
        FixarCamera();
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        _arrasteInicio = e.GetPosition(this);
        _panNoArraste = _pan;
        CaptureMouse();
        Cursor = Cursors.SizeAll;
        Focus();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_arrasteInicio is not Point inicio) return;
        _pan = _panNoArraste + (e.GetPosition(this) - inicio);
        FixarCamera();
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        _arrasteInicio = null;
        ReleaseMouseCapture();
        Cursor = null;
    }

    private void FixarCamera()
    {
        _cameraManual = true;
        _zoomDe = _zoomPara = _zoom;
        _panDe = _panPara = _pan;
    }

    // ---------- Utilitários ----------

}
