using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ArvoreAVL.Core;

namespace ArvoreAVL.App;

public enum Destaque { Nenhum, Novo, Caminho, Achado, Rotacao, Remocao }

/// <summary>
/// Um quadro da animação: a árvore, os nós destacados e o texto que explica o momento.
/// Seta: o quadro é uma rotação (os nós giram em arco). Cursor: nó onde está o anel da busca.
/// </summary>
public sealed record Quadro(NoFoto<int>? Foto, IReadOnlyDictionary<int, Destaque> Destaques, string Legenda,
                            bool MoverNos = true, Seta? Seta = null, int? Cursor = null, Bola? Bola = null);

/// <summary>
/// Bola do valor que está sendo inserido. No = nó com que está comparando.
/// VaiPara: null = está comparando ao lado do nó; true/false = desceu para o lugar vazio à esquerda/direita dele.
/// </summary>
public sealed record Bola(int Valor, int No, bool? VaiPara, string Texto);

/// <summary>Rotação: qual nó subiu, qual desceu e o sentido (horário = à direita).</summary>
public sealed record Seta(int Subiu, int Desceu, bool Horaria);

/// <summary>
/// Desenha a árvore e anima a passagem de um quadro para o outro.
/// - Nas rotações os nós giram em arco em volta da aresta que está girando, deixando um rastro fino.
/// - Arestas antigas somem e as novas aparecem aos poucos (nada troca de uma vez).
/// - Nó novo sai do pai e cresce; nó removido encolhe e some.
/// - Cores e fatores mudam com transição; nó desbalanceado ganha um anel vermelho.
/// - Na busca, um anel percorre o caminho pelas arestas.
/// Roda do mouse = zoom, arrastar = mover.
/// </summary>
public sealed class VisaoArvore : FrameworkElement
{
    private const double Raio = 20;
    private const double EspacoX = 50;
    private const double EspacoY = 78;
    private const double MargemTopo = 100;

    // ---------- Cores do tema ----------

    private Brush B(string chave) => TryFindResource(chave) as Brush ?? Brushes.Magenta;
    private Color C(string chave) => (B(chave) as SolidColorBrush)?.Color ?? Colors.Magenta;

    private (Color fundo, Color borda, Color texto) Cores(Destaque d)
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
        var texto = d == Destaque.Achado ? C("Arvore.Achado.Texto") : C("Arvore.No.Texto");
        return (C($"Arvore.{nome}.Fundo"), C($"Arvore.{nome}.Borda"), texto);
    }

    // ---------- Estado da animação ----------

    private readonly Queue<Quadro> _fila = new();
    private Quadro _atual = new(null, new Dictionary<int, Destaque>(), "");
    private Quadro _anterior = new(null, new Dictionary<int, Destaque>(), "");
    private Dictionary<int, Point> _de = new();
    private Dictionary<int, Point> _para = new();
    private Dictionary<int, int> _fatoresAntes = new();
    private Point? _centroGiro;          // centro do arco nas rotações
    private int? _noDoRastro;            // nó cujo caminho em arco deixa o rastro

    private bool _rodando;
    private TimeSpan _inicioQuadro;
    private double _t = 1;               // 0..1 do movimento do quadro atual
    private bool _segurando;             // pausa depois do movimento, antes do próximo quadro

    // Câmera
    private double _zoom = 1, _zoomDe = 1, _zoomPara = 1;
    private Vector _pan, _panDe, _panPara;
    private bool _cameraManual;
    private Point? _arrasteInicio;
    private Vector _panNoArraste;

    public double Velocidade { get; set; } = 1;

    // Opções do menu "Animações"
    public bool GiroEmArco { get; set; } = true;
    public bool MostrarRastro { get; set; } = true;
    public bool MostrarAnel { get; set; } = true;
    public bool MostrarFator { get; set; } = true;

    private Point? _bolaDe;              // onde a bola estava no quadro anterior (mundo)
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

    /// <summary>Vai até o quadro animando a partir do que está na tela (setas e histórico).</summary>
    public void IrPara(Quadro quadro)
    {
        Parar();
        _fila.Clear();
        _segurando = false;
        _fila.Enqueue(quadro);
        ProximoQuadro();
        Iniciar();
    }

    /// <summary>Mostra um quadro na hora, sem animar e descartando o que estava na fila.</summary>
    public void MostrarFixo(Quadro quadro)
    {
        Parar();
        _fila.Clear();
        _segurando = false;
        _anterior = quadro;
        _atual = quadro;
        _para = Posicionar(quadro.Foto);
        _de = new Dictionary<int, Point>(_para);
        _fatoresAntes = Fatores(quadro.Foto);
        _centroGiro = null;
        _noDoRastro = null;
        _bolaDe = null;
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
        _anterior = _atual;
        _centroGiro = null;
        Iniciar();
    }

    // ---------- Laço de animação ----------

    private void Iniciar()
    {
        if (_rodando) return;
        _rodando = true;
        _inicioQuadro = TimeSpan.Zero;
        _ultimoTempo = TimeSpan.Zero;
        CompositionTarget.Rendering += AoRenderizar;
    }

    private void Parar()
    {
        _rodando = false;
        CompositionTarget.Rendering -= AoRenderizar;
    }

    private double DuracaoMovimento =>
        (_centroGiro is not null ? 1050 : _atual.Bola is not null ? 760 : _atual.Cursor is not null ? 420 : 650) / Velocidade;
    private double DuracaoPausa =>
        (_atual.Bola is { VaiPara: not null } ? 150 : _atual.Bola is not null ? 420 : _atual.Cursor is not null ? 300 : 520) / Velocidade;

    /// <summary>Congela a animação onde está (o relógio do quadro não anda enquanto pausada).</summary>
    public bool Pausada { get; set; }
    private TimeSpan _ultimoTempo;

    private void AoRenderizar(object? sender, EventArgs e)
    {
        var agora = ((RenderingEventArgs)e).RenderingTime;
        if (_inicioQuadro == TimeSpan.Zero) _inicioQuadro = agora;
        if (Pausada && _ultimoTempo != TimeSpan.Zero) _inicioQuadro += agora - _ultimoTempo;
        _ultimoTempo = agora;
        if (Pausada) return;
        double ms = (agora - _inicioQuadro).TotalMilliseconds;

        // A bola e o anel andam mesmo quando os nós ficam parados.
        double movimento = _atual.MoverNos || _atual.Bola is not null || _atual.Cursor is not null ? DuracaoMovimento : 0;
        _t = movimento <= 0 ? 1 : Math.Min(1, ms / movimento);
        double e2 = Suave(_t);
        _zoom = _zoomDe + (_zoomPara - _zoomDe) * e2;
        _pan = _panDe + (_panPara - _panDe) * e2;

        _segurando = _t >= 1 && ms < movimento + DuracaoPausa;
        if (_t >= 1 && !_segurando)
        {
            if (_fila.Count > 0)
            {
                ProximoQuadro();
                _inicioQuadro = agora;
            }
            else
            {
                _de = new Dictionary<int, Point>(_para);
                _anterior = _atual;
                _fatoresAntes = Fatores(_atual.Foto);
                _centroGiro = null;
                _zoomDe = _zoomPara; _panDe = _panPara;
                Parar();
            }
        }
        InvalidateVisual();
    }

    private void ProximoQuadro()
    {
        var quadro = _fila.Dequeue();
        _anterior = _atual;
        _fatoresAntes = Fatores(_anterior.Foto);
        _de = _para;
        _bolaDe = _anterior.Bola is { } bolaVelha && _de.ContainsKey(bolaVelha.No) ? LugarDaBola(bolaVelha, v => _de[v]) : null;
        _atual = quadro;
        _para = Posicionar(quadro.Foto);
        _t = 0;
        _segurando = false;

        // Rotação indo para frente (seta no quadro novo) ou voltando (seta no quadro anterior):
        // os nós giram em volta do meio da aresta subiu–desceu.
        _centroGiro = null;
        _noDoRastro = null;
        var seta = quadro.Seta ?? _anterior.Seta;
        if (GiroEmArco && seta is not null && _de.ContainsKey(seta.Subiu) && _de.ContainsKey(seta.Desceu)
            && _para.ContainsKey(seta.Subiu) && _para.ContainsKey(seta.Desceu)
            && (_de[seta.Subiu] != _para[seta.Subiu]))
        {
            var m1 = Meio(_de[seta.Subiu], _de[seta.Desceu]);
            var m2 = Meio(_para[seta.Subiu], _para[seta.Desceu]);
            _centroGiro = Meio(m1, m2);
            _noDoRastro = seta.Subiu;
        }

        _zoomDe = _zoom; _panDe = _pan;
        if (!_cameraManual) CalcularEnquadramento();
        else { _zoomPara = _zoom; _panPara = _pan; }
        LegendaMudou?.Invoke(quadro.Legenda);
    }

    // ---------- Curvas de tempo ----------

    private static double Suave(double t) => t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
    private static double Faixa(double a, double b, double t) { double x = Math.Clamp((t - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }
    private static double ComQuique(double t) { const double c1 = 1.5, c3 = c1 + 1; return 1 + c3 * Math.Pow(t - 1, 3) + c1 * Math.Pow(t - 1, 2); }
    private static Point Meio(Point a, Point b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);
    private static Color Misturar(Color a, Color b, double k) => Color.FromArgb(
        (byte)(a.A + (b.A - a.A) * k), (byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k));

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

    private static Dictionary<int, int> Fatores(NoFoto<int>? raiz) => Nos(raiz).ToDictionary(n => n.Valor, n => n.Fator);

    private void CalcularEnquadramento()
    {
        if (_para.Count == 0 || ActualWidth <= 0) { _zoomPara = 1; _panPara = default; return; }
        double minX = _para.Values.Min(p => p.X) - Raio, maxX = _para.Values.Max(p => p.X) + Raio;
        double maxY = _para.Values.Max(p => p.Y) + Raio;
        double zx = (ActualWidth - 140) / (maxX - minX);   // espaço para as setas dos lados
        double zy = (ActualHeight - MargemTopo - 80) / (maxY + Raio);
        _zoomPara = Math.Clamp(Math.Min(zx, zy), 0.25, 1.3);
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

    /// <summary>Posição do nó no instante atual (mundo).</summary>
    private Point Posicao(int v)
    {
        bool tinha = _de.TryGetValue(v, out var a);
        bool tem = _para.TryGetValue(v, out var b);
        double e = Suave(_t);

        if (tinha && tem)
        {
            if (a == b) return a;
            if (_centroGiro is Point c)
            {
                // Gira em arco em volta do centro, no sentido mais curto (é o sentido da rotação).
                var va = a - c; var vb = b - c;
                double ta = Math.Atan2(va.Y, va.X), tb = Math.Atan2(vb.Y, vb.X);
                double dt = tb - ta;
                while (dt > Math.PI) dt -= 2 * Math.PI;
                while (dt < -Math.PI) dt += 2 * Math.PI;
                double ang = ta + dt * e;
                double r = va.Length + (vb.Length - va.Length) * e;
                return new Point(c.X + r * Math.Cos(ang), c.Y + r * Math.Sin(ang));
            }
            // Movimento longo (ex.: sucessor subindo na remoção) vai em curva por cima, sem cruzar a árvore.
            var d = b - a;
            if (d.Length > EspacoX * 1.5)
            {
                var perp = new Vector(-d.Y, d.X);
                perp.Normalize();
                if (perp.Y > 0) perp = -perp;
                var ctrl = a + d / 2 + perp * d.Length * 0.3;
                double u = 1 - e;
                return new Point(u * u * a.X + 2 * u * e * ctrl.X + e * e * b.X, u * u * a.Y + 2 * u * e * ctrl.Y + e * e * b.Y);
            }
            return a + d * e;
        }
        if (tem)
        {
            // Nó novo: se a bola trouxe o valor, sai de onde a bola parou.
            if (_bolaDe is Point daBola) return daBola + (b - daBola) * e;
            // Senão sai de onde o pai estava.
            var pai = PaiDe(_atual.Foto, v);
            var inicio = pai is int p && _de.TryGetValue(p, out var pp) ? pp : b - new Vector(0, EspacoY * 0.4);
            return inicio + (b - inicio) * Suave(Math.Min(1, _t * 1.3));
        }
        // Nó removido: cai para fora da árvore.
        return a + new Vector(Math.Sin(_t * 3) * 4, EspacoY * 1.4 * _t * _t);
    }

    /// <summary>Onde a bola fica (mundo): ao lado do nó comparado, ou no lugar vazio abaixo dele.</summary>
    private static Point LugarDaBola(Bola b, Func<int, Point> pos)
    {
        var p = pos(b.No);
        return b.VaiPara switch
        {
            null => p + new Vector(b.Valor < b.No ? -Raio * 2.4 : Raio * 2.4, 0), // ao lado, já do lado para onde vai
            true => p + new Vector(-EspacoX * 0.6, EspacoY),
            false => p + new Vector(EspacoX * 0.6, EspacoY),
        };
    }

    // ---------- Desenho ----------

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(B("Superficie"), null, new Rect(RenderSize));
        double t = _t;

        var saindo = _de.Keys.Where(v => !_para.ContainsKey(v)).ToList();
        var entrando = _para.Keys.Where(v => !_de.ContainsKey(v)).ToHashSet();

        // Arestas: as que continuam ficam; as antigas somem e as novas aparecem com sobreposição,
        // para nunca ficar nó solto no meio do movimento.
        var antigas = Arestas(_anterior.Foto).ToHashSet();
        var novas = Arestas(_atual.Foto).ToHashSet();
        var corAresta = B("Arvore.Aresta");
        foreach (var a in antigas.Except(novas))
            Linha(dc, a, corAresta, 1 - Faixa(0.25, 0.75, t));
        foreach (var a in novas)
            Linha(dc, a, corAresta, antigas.Contains(a) ? 1 : Faixa(0.2, 0.7, t));

        // Nós removidos: encolhem e somem.
        foreach (var v in saindo)
        {
            double k = Faixa(0.25, 1, t);
            DesenharNo(dc, v, Posicao(v), 1 - k, 1 - 0.25 * k, Cores(Destaque.Remocao), Cores(Destaque.Remocao), 0, null, null);
        }

        // Nós da árvore.
        double kCor = Faixa(0, 0.45, t);
        foreach (var no in Nos(_atual.Foto))
        {
            int v = no.Valor;
            _atual.Destaques.TryGetValue(v, out var dNovo);
            bool novo = entrando.Contains(v);
            var dVelho = novo ? dNovo : (_anterior.Destaques.TryGetValue(v, out var dv) ? dv : Destaque.Nenhum);
            int? fatorVelho = _fatoresAntes.TryGetValue(v, out var fv) ? fv : null;

            bool veioDaBola = novo && _bolaDe is not null;
            double escala = novo && !veioDaBola ? 0.3 + 0.7 * ComQuique(Math.Min(1, t * 1.2)) : 1;
            double opac = novo && !veioDaBola ? Faixa(0, 0.35, t) : 1;
            DesenharNo(dc, v, Posicao(v), opac, escala, Cores(dVelho), Cores(dNovo), kCor, fatorVelho, no.Fator);
        }

        if (MostrarRastro) DesenharRastro(dc);
        DesenharCursor(dc);
        DesenharBola(dc);

        if (_atual.Foto is null)
            Escrever(dc, "Árvore vazia. Digite números no campo de cima e aperte Enter.",
                     new Point(ActualWidth / 2, ActualHeight / 2 - 10), 14, B("Arvore.Fator"), centralizar: true);
    }

    private void Linha(DrawingContext dc, (int pai, int filho) aresta, Brush cor, double opacidade)
    {
        if (opacidade <= 0.01) return;
        var pa = ParaTela(Posicao(aresta.pai));
        var pb = ParaTela(Posicao(aresta.filho));
        var dir = pb - pa;
        double r = Raio * _zoom;
        if (dir.Length <= 2 * r) return;
        dir.Normalize();
        dc.PushOpacity(opacidade);
        dc.DrawLine(new Pen(cor, 1.5), pa + dir * r, pb - dir * r);
        dc.Pop();
    }

    private void DesenharNo(DrawingContext dc, int valor, Point mundo, double opacidade, double escala,
                            (Color fundo, Color borda, Color texto) de, (Color fundo, Color borda, Color texto) para,
                            double k, int? fatorVelho, int? fatorNovo)
    {
        if (opacidade <= 0.01) return;
        var centro = ParaTela(mundo);
        double r = Raio * _zoom * escala;
        var fundo = new SolidColorBrush(Misturar(de.fundo, para.fundo, k));
        var borda = new Pen(new SolidColorBrush(Misturar(de.borda, para.borda, k)), 1.6);
        var texto = new SolidColorBrush(Misturar(de.texto, para.texto, k));

        dc.PushOpacity(opacidade);

        // Anel vermelho em volta de nó desbalanceado (|fator| > 1).
        double ruimAntes = fatorVelho is int fa && Math.Abs(fa) > 1 ? 1 : 0;
        double ruimAgora = fatorNovo is int fn && Math.Abs(fn) > 1 ? 1 : 0;
        double anel = ruimAntes + (ruimAgora - ruimAntes) * k;
        if (MostrarAnel && anel > 0.01)
        {
            dc.PushOpacity(anel * 0.55);
            dc.DrawEllipse(null, new Pen(B("Arvore.FatorRuim"), 2), centro, r + 6 * _zoom, r + 6 * _zoom);
            dc.Pop();
        }

        dc.DrawEllipse(fundo, borda, centro, r, r);
        Escrever(dc, valor.ToString(CultureInfo.InvariantCulture), centro, 13.5 * _zoom * escala, texto, centralizar: true, negrito: true);

        // Fator: troca com um cruzamento suave quando muda.
        var lugar = new Point(centro.X + r * 0.92, centro.Y - r * 1.3);
        if (!MostrarFator) { }
        else if (fatorVelho is int fvel && fatorNovo is int fnov && fvel != fnov)
        {
            dc.PushOpacity(1 - k); EscreverFator(dc, fvel, lugar); dc.Pop();
            dc.PushOpacity(k); EscreverFator(dc, fnov, lugar); dc.Pop();
        }
        else if (fatorNovo is int f) EscreverFator(dc, f, lugar);

        dc.Pop();
    }

    private void EscreverFator(DrawingContext dc, int f, Point lugar)
    {
        string txt = f > 0 ? $"+{f}" : f < 0 ? $"−{-f}" : "0";
        bool ruim = Math.Abs(f) > 1;
        Escrever(dc, txt, lugar, (ruim ? 12.5 : 11) * _zoom, ruim ? B("Arvore.FatorRuim") : B("Arvore.Fator"),
                 centralizar: false, negrito: ruim);
    }

    /// <summary>Rastro fino seguindo o arco do nó que sobe na rotação; aparece e some durante o giro.</summary>
    private void DesenharRastro(DrawingContext dc)
    {
        if (_centroGiro is not Point c || _noDoRastro is not int v || _t >= 1) return;
        if (!_de.TryGetValue(v, out var a) || !_para.ContainsKey(v)) return;

        double brilho = Math.Sin(Math.PI * _t);
        if (brilho < 0.02) return;

        // Pontos do arco percorrido até agora, um pouco por fora do caminho do nó.
        var pontos = new List<Point>();
        double tAtual = _t;
        for (int i = 0; i <= 24; i++)
        {
            _t = tAtual * i / 24.0;
            var p = Posicao(v);
            var fora = p - c;
            if (fora.Length > 0.1) { fora.Normalize(); p += fora * (Raio + 9); }
            pontos.Add(ParaTela(p));
        }
        _t = tAtual;
        if ((pontos[^1] - pontos[0]).Length < 6) return;

        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(pontos[0], false, false);
            g.PolyLineTo(pontos.Skip(1).ToList(), true, true);
        }
        geo.Freeze();

        var cor = B("Arvore.Seta");
        dc.PushOpacity(0.75 * brilho);
        dc.DrawGeometry(null, new Pen(cor, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, geo);

        // Ponta pequena no fim do rastro.
        var dir = pontos[^1] - pontos[^3];
        if (dir.Length > 0.5)
        {
            dir.Normalize();
            var n = new Vector(-dir.Y, dir.X);
            double s = 6;
            var ponta = new StreamGeometry();
            using (var g = ponta.Open())
            {
                g.BeginFigure(pontos[^1] + dir * s, true, true);
                g.LineTo(pontos[^1] - dir * s * 0.5 + n * s * 0.8, false, false);
                g.LineTo(pontos[^1] - dir * s * 0.5 - n * s * 0.8, false, false);
            }
            ponta.Freeze();
            dc.DrawGeometry(cor, null, ponta);
        }
        dc.Pop();
    }

    /// <summary>
    /// Bola da inserção: vai da posição anterior até a nova fazendo uma curvinha para cima,
    /// e mostra a comparação ("25 &lt; 50") quando chega.
    /// </summary>
    private void DesenharBola(DrawingContext dc)
    {
        if (_atual.Bola is not { } bola || !_para.ContainsKey(bola.No)) return;
        var alvo = LugarDaBola(bola, Posicao);
        Point pos;
        if (_bolaDe is Point origem && _anterior.Bola is { } velha && _para.ContainsKey(velha.No))
        {
            // Caminha: sai do lado do nó, segue pela aresta até o próximo e para do lado dele,
            // dando pulinhos pelo caminho.
            var caminho = CaminhoDaBola(origem, _para[velha.No], bola, alvo);
            double total = 0;
            for (int k = 1; k < caminho.Count; k++) total += (caminho[k] - caminho[k - 1]).Length;
            double dist = Suave(_t) * total;
            pos = caminho[^1];
            for (int k = 1; k < caminho.Count; k++)
            {
                double trecho = (caminho[k] - caminho[k - 1]).Length;
                if (dist <= trecho || k == caminho.Count - 1)
                {
                    pos = caminho[k - 1] + (caminho[k] - caminho[k - 1]) * (trecho <= 0 ? 1 : Math.Min(1, dist / trecho));
                    break;
                }
                dist -= trecho;
            }
            int pulos = Math.Max(1, (int)Math.Round(total / 26));
            pos -= new Vector(0, Math.Abs(Math.Sin(Suave(_t) * pulos * Math.PI)) * 5);
        }
        else
        {
            // Primeira comparação: a bola cai de cima até o lado da raiz.
            pos = alvo - new Vector(0, EspacoY * 0.6 * (1 - ComQuique(_t)));
        }
        double opac = _bolaDe is null ? Faixa(0, 0.4, _t) : 1;

        var (fundo, borda, texto) = Cores(Destaque.Novo);
        var centro = ParaTela(pos);
        double r = Raio * _zoom;
        dc.PushOpacity(opac);
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(borda), 1) { DashStyle = DashStyles.Dot }, centro, r + 4 * _zoom, r + 4 * _zoom);
        dc.DrawEllipse(new SolidColorBrush(fundo), new Pen(new SolidColorBrush(borda), 1.8), centro, r, r);
        Escrever(dc, bola.Valor.ToString(CultureInfo.InvariantCulture), centro, 13.5 * _zoom, new SolidColorBrush(texto), centralizar: true, negrito: true);

        if (bola.Texto.Length > 0)
        {
            dc.PushOpacity(Faixa(0.55, 1, _t));
            Escrever(dc, bola.Texto, new Point(centro.X, centro.Y - r - 12 * Math.Max(0.8, _zoom)),
                     12.5 * Math.Max(0.85, _zoom), B("Arvore.Caminho.Borda"), centralizar: true, negrito: true);
            dc.Pop();
        }
        dc.Pop();
    }

    /// <summary>
    /// Pontos por onde a bola passa: do lado do nó anterior, encosta na aresta,
    /// desce por ela e chega ao lado do próximo nó (ou ao lugar vazio).
    /// </summary>
    private List<Point> CaminhoDaBola(Point origem, Point noVelho, Bola bola, Point alvo)
    {
        var pts = new List<Point> { origem };
        var destino = bola.VaiPara is null ? Posicao(bola.No) : alvo;
        var dir = destino - noVelho;
        if (dir.Length < 1) { pts.Add(alvo); return pts; }
        dir.Normalize();
        // um pouco ao lado da aresta, para não passar por cima dos nós
        var lado = new Vector(-dir.Y, dir.X) * (Raio * 0.9);
        if (Vector.Multiply(lado, origem - noVelho) < 0) lado = -lado;
        pts.Add(noVelho + dir * (Raio * 1.4) + lado);
        if (bola.VaiPara is null)
        {
            pts.Add(destino - dir * (Raio * 1.6) + lado);
        }
        pts.Add(alvo);
        return pts;
    }

    /// <summary>Anel da busca: anda do nó anterior até o atual pela aresta.</summary>
    private void DesenharCursor(DrawingContext dc)
    {
        if (_atual.Cursor is not int alvo || !_para.TryGetValue(alvo, out var pAlvo)) return;
        double e = Suave(_t);
        Point pos;
        double escala = 1;
        if (_anterior.Cursor is int origem && _para.TryGetValue(origem, out var pOrigem))
            pos = pOrigem + (pAlvo - pOrigem) * e;
        else
        {
            pos = pAlvo;
            escala = 1.6 - 0.6 * e;   // primeiro anel "fecha" sobre a raiz
        }
        var centro = ParaTela(pos);
        double r = (Raio + 7) * _zoom * escala;
        dc.DrawEllipse(null, new Pen(B("Arvore.Caminho.Borda"), 2.4), centro, r, r);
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

    private static int? PaiDe(NoFoto<int>? raiz, int valor)
    {
        foreach (var (pai, filho) in Arestas(raiz))
            if (filho == valor) return pai;
        return null;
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
