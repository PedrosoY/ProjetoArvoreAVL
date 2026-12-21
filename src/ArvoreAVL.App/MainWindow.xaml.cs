using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ArvoreAVL.Core;
using Microsoft.Win32;

namespace ArvoreAVL.App;

/// <summary>Uma linha do registro. Guarda o quadro para mostrar a árvore daquele momento.</summary>
public sealed class EntradaRegistro
{
    public int Numero { get; init; }
    public string Rotulo { get; init; } = "";
    public string Texto { get; init; } = "";
    public Brush Cor { get; init; } = Brushes.Gray;
    public Quadro? Quadro { get; init; }
}

public partial class MainWindow : Window
{
    private static readonly Brush CorInsercao = Pincel("#2F7D46");
    private static readonly Brush CorRemocao = Pincel("#C0392B");
    private static readonly Brush CorRotacao = Pincel("#2E5BDA");
    private static readonly Brush CorBusca = Pincel("#B7791F");
    private static readonly Brush CorInfo = Pincel("#6B6B66");

    private readonly ArvoreAvl<int> _arvore = new();
    private readonly ObservableCollection<EntradaRegistro> _registro = new();
    private readonly Random _sorteio = new();
    private bool _ignorarSelecao;

    public MainWindow()
    {
        InitializeComponent();
        ListaRegistro.ItemsSource = _registro;
        Visao.LegendaMudou += texto => TextoPasso.Text = texto;
        Loaded += (_, _) => { Visao.MostrarFixo(QuadroAtual("")); CampoValor.Focus(); };
    }

    // ---------- Operações ----------

    private void Inserir(int valor)
    {
        var r = _arvore.Inserir(valor);
        if (!r.Sucesso) { Avisar(r.Mensagem); Registrar("Aviso", r.Mensagem, CorInfo, QuadroAtual(r.Mensagem)); return; }
        Reproduzir(r);
    }

    private void Remover(int valor)
    {
        var r = _arvore.Remover(valor);
        if (!r.Sucesso) { Avisar(r.Mensagem); Registrar("Aviso", r.Mensagem, CorInfo, QuadroAtual(r.Mensagem)); return; }
        Reproduzir(r);
    }

    private void Buscar(int valor)
    {
        var busca = _arvore.Buscar(valor);
        var foto = _arvore.Foto();

        if (foto is null) { Avisar("A árvore está vazia."); return; }

        // Um quadro por nó visitado, acendendo o caminho aos poucos.
        for (int i = 0; i < busca.Caminho.Count; i++)
        {
            var destaques = busca.Caminho.Take(i + 1).ToDictionary(v => v, _ => Destaque.Caminho);
            int atual = busca.Caminho[i];
            string comparacao = valor == atual ? $"{valor} = {atual}"
                              : valor < atual ? $"{valor} < {atual}, vai para a esquerda"
                              : $"{valor} > {atual}, vai para a direita";
            Visao.Enfileirar(new Quadro(foto, destaques, $"Buscando {valor}: {comparacao}", MoverNos: false));
        }

        var final = busca.Caminho.ToDictionary(v => v, _ => Destaque.Caminho);
        if (busca.Encontrado) final[valor] = Destaque.Achado;
        string texto = busca.Encontrado
            ? $"{valor} encontrado em {busca.Caminho.Count} comparaç{(busca.Caminho.Count == 1 ? "ão" : "ões")}"
            : $"{valor} não está na árvore (caminho: {string.Join(" → ", busca.Caminho)})";
        var quadroFinal = new Quadro(foto, final, texto, MoverNos: false);
        Visao.Enfileirar(quadroFinal);
        Registrar("Busca", texto, CorBusca, quadroFinal);
    }

    /// <summary>Manda os passos da operação para a animação e para o registro.</summary>
    private void Reproduzir(ResultadoOperacao<int> resultado)
    {
        foreach (var passo in resultado.Passos)
        {
            var tipo = passo.Tipo switch
            {
                TipoPasso.Insercao => Destaque.Novo,
                TipoPasso.Remocao => Destaque.Remocao,
                TipoPasso.Rotacao => Destaque.Rotacao,
                _ => Destaque.Nenhum,
            };
            var destaques = passo.Destaques.Distinct().ToDictionary(v => v, _ => tipo);

            // Mostra quem ficou desbalanceado antes da rotação.
            string legenda = passo.Descricao;
            if (passo.Tipo != TipoPasso.Rotacao && NoDesbalanceadoMaisFundo(passo.Arvore) is { } d)
                legenda += $"  ·  {d.Valor} ficou com fator {FormatarFator(d.Fator)}";

            var seta = passo.Sentido is { } sentido && passo.Destaques.Count >= 2
                ? new Seta(passo.Destaques[0], passo.Destaques[1], Horaria: sentido == Sentido.Direita)
                : null;
            var quadro = new Quadro(passo.Arvore, destaques, legenda, Seta: seta);
            Visao.Enfileirar(quadro);

            var (rotulo, cor) = passo.Tipo switch
            {
                TipoPasso.Insercao => ("Inserção", CorInsercao),
                TipoPasso.Remocao => ("Remoção", CorRemocao),
                TipoPasso.Rotacao => ("Rotação", CorRotacao),
                _ => ("Info", CorInfo),
            };
            Registrar(rotulo, legenda, cor, quadro);
        }

        var fim = QuadroAtual(resultado.Rotacoes.Count == 0 ? $"{resultado.Mensagem}. Árvore continua balanceada." : $"{resultado.Mensagem}. Árvore balanceada de novo.");
        Visao.Enfileirar(fim with { MoverNos = false });
        AtualizarResumo();
    }

    private Quadro QuadroAtual(string legenda) => new(_arvore.Foto(), new Dictionary<int, Destaque>(), legenda);

    /// <summary>O nó desbalanceado mais baixo: é nele que a próxima rotação acontece.</summary>
    private static NoFoto<int>? NoDesbalanceadoMaisFundo(NoFoto<int>? raiz)
    {
        NoFoto<int>? achado = null;
        int maisFundo = -1;
        void Visitar(NoFoto<int>? n, int prof)
        {
            if (n is null) return;
            if (Math.Abs(n.Fator) > 1 && prof > maisFundo) { achado = n; maisFundo = prof; }
            Visitar(n.Esquerda, prof + 1);
            Visitar(n.Direita, prof + 1);
        }
        Visitar(raiz, 0);
        return achado;
    }

    private static string FormatarFator(int f) => f > 0 ? $"+{f}" : f.ToString();

    // ---------- Comandos de arquivo (formato do projeto original) ----------

    private void Executar(Comando c)
    {
        switch (c.Tipo)
        {
            case TipoComando.Inserir: Inserir(c.Valor); break;
            case TipoComando.Remover: Remover(c.Valor); break;
            case TipoComando.Buscar: Buscar(c.Valor); break;
            case TipoComando.PreOrdem:
                Registrar("Pré-ordem", Juntar(_arvore.PreOrdem()), CorInfo, QuadroAtual("Pré-ordem")); break;
            case TipoComando.Fatores:
                var fatores = _arvore.FatoresBalanceamento();
                Registrar("Fatores", fatores.Count == 0 ? "Árvore vazia" : string.Join("  ", fatores.Select(kv => $"{kv.Key}: {FormatarFator(kv.Value)}")), CorInfo, QuadroAtual("Fatores de balanceamento"));
                break;
            case TipoComando.Altura:
                Registrar("Altura", $"Altura da árvore: {_arvore.Altura}", CorInfo, QuadroAtual("Altura")); break;
        }
    }

    // ---------- Botões ----------

    private void Inserir_Click(object sender, RoutedEventArgs e) => ParaCadaValor(Inserir);
    private void Remover_Click(object sender, RoutedEventArgs e) => ParaCadaValor(Remover);
    private void Buscar_Click(object sender, RoutedEventArgs e) => ParaCadaValor(Buscar);

    private void CampoValor_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) ParaCadaValor(Remover);
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) ParaCadaValor(Buscar);
        else ParaCadaValor(Inserir);
        e.Handled = true;
    }

    private void CampoValor_TextChanged(object sender, TextChangedEventArgs e)
    {
        DicaCampo.Visibility = CampoValor.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Mensagem.Visibility = Visibility.Collapsed;
    }

    /// <summary>Lê um ou mais inteiros do campo (separados por espaço, vírgula ou ponto e vírgula).</summary>
    private void ParaCadaValor(Action<int> acao)
    {
        var partes = CampoValor.Text.Split(new[] { ' ', ',', ';', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length == 0) { Avisar("Digite um número inteiro."); return; }

        var invalidos = partes.Where(p => !int.TryParse(p, out _)).ToList();
        if (invalidos.Count > 0) { Avisar($"Não é número inteiro: {string.Join(", ", invalidos)}"); return; }

        CampoValor.Clear(); // antes das ações, para não apagar um aviso que elas mostrem
        VoltarAoAtual();
        foreach (var p in partes) acao(int.Parse(p));
        CampoValor.Focus();
    }

    private void Aleatorio_Click(object sender, RoutedEventArgs e)
    {
        if (_arvore.Quantidade >= 99) { Avisar("A árvore já tem todos os números de 1 a 99."); return; }
        int v;
        do v = _sorteio.Next(1, 100); while (_arvore.Contem(v));
        VoltarAoAtual();
        Inserir(v);
    }

    private void Limpar_Click(object sender, RoutedEventArgs e)
    {
        _arvore.Limpar();
        _registro.Clear();
        AtualizarResumo();
        Visao.MostrarFixo(QuadroAtual(""));
        AvisoHistorico.Visibility = Visibility.Collapsed;
        CampoValor.Focus();
    }

    private void AbrirArquivo_Click(object sender, RoutedEventArgs e)
    {
        var dialogo = new OpenFileDialog { Filter = "Arquivo de comandos (*.txt)|*.txt", Title = "Abrir comandos" };
        if (dialogo.ShowDialog(this) != true) return;

        if (_arvore.Quantidade > 0)
        {
            var resposta = MessageBox.Show(this, "Limpar a árvore antes de executar o arquivo?", "Abrir .txt",
                MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (resposta == MessageBoxResult.Cancel) return;
            if (resposta == MessageBoxResult.Yes) Limpar_Click(sender, e);
        }

        VoltarAoAtual();
        int linhaNum = 0;
        foreach (var linha in File.ReadAllLines(dialogo.FileName))
        {
            linhaNum++;
            if (string.IsNullOrWhiteSpace(linha)) continue;
            if (Comando.TentarLer(linha, out var comando, out var erro)) Executar(comando!);
            else Registrar("Erro", $"Linha {linhaNum}: {erro}", CorRemocao, QuadroAtual(""));
        }
    }

    /// <summary>
    /// Monta uma árvore pequena já balanceada e insere um último valor que força a rotação escolhida.
    /// Tag do botão: "valores iniciais|valor que causa a rotação".
    /// </summary>
    private void Exemplo_Click(object sender, RoutedEventArgs e)
    {
        var botao = (Button)sender;
        var partes = ((string)botao.Tag).Split('|');
        var iniciais = partes[0].Split(' ').Select(int.Parse);
        int ultimo = int.Parse(partes[1]);

        Limpar_Click(sender, e);
        foreach (var v in iniciais) _arvore.Inserir(v);
        AtualizarResumo();

        string nome = botao.Content.ToString()!;
        string titulo = $"Exemplo: rotação {char.ToLower(nome[0])}{nome[1..]}";
        var inicio = QuadroAtual($"{titulo}. Agora vamos inserir {ultimo}…");
        Registrar("Exemplo", $"{titulo}. Árvore inicial: {partes[0]}", CorInfo, inicio);
        Visao.MostrarFixo(inicio);
        Visao.Enfileirar(inicio with { MoverNos = false }); // pausa para ver a árvore antes
        Inserir(ultimo);
    }

    private void Velocidade_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (Visao is not null) Visao.Velocidade = e.NewValue;
    }

    private void Pular_Click(object sender, RoutedEventArgs e) => Visao.Pular();
    private void Centralizar_Click(object sender, RoutedEventArgs e) => Visao.Centralizar();

    // ---------- Registro e histórico ----------

    private void Registrar(string rotulo, string texto, Brush cor, Quadro quadro)
    {
        var entrada = new EntradaRegistro { Numero = _registro.Count + 1, Rotulo = rotulo, Texto = texto, Cor = cor, Quadro = quadro };
        _registro.Add(entrada);
        _ignorarSelecao = true;
        ListaRegistro.SelectedItem = null;
        _ignorarSelecao = false;
        ListaRegistro.ScrollIntoView(entrada);
    }

    private void ListaRegistro_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_ignorarSelecao || ListaRegistro.SelectedItem is not EntradaRegistro { Quadro: { } quadro }) return;
        Visao.MostrarFixo(quadro);
        AvisoHistorico.Visibility = Visibility.Visible;
    }

    private void VoltarAoAtual_Click(object sender, RoutedEventArgs e)
    {
        VoltarAoAtual();
        Visao.MostrarFixo(QuadroAtual(""));
    }

    private void VoltarAoAtual()
    {
        if (AvisoHistorico.Visibility != Visibility.Visible) return;
        AvisoHistorico.Visibility = Visibility.Collapsed;
        _ignorarSelecao = true;
        ListaRegistro.SelectedItem = null;
        _ignorarSelecao = false;
        Visao.MostrarFixo(QuadroAtual(""));
    }

    private void AtualizarResumo()
    {
        TextoNos.Text = _arvore.Quantidade.ToString();
        TextoAltura.Text = _arvore.Altura.ToString();
        TextoRaiz.Text = _arvore.Raiz?.Valor.ToString() ?? "—";
        TextoPre.Text = Juntar(_arvore.PreOrdem());
        TextoEm.Text = Juntar(_arvore.EmOrdem());
        TextoPos.Text = Juntar(_arvore.PosOrdem());
        TextoNivel.Text = Juntar(_arvore.PorNivel());
    }

    private void Avisar(string texto)
    {
        Mensagem.Text = texto;
        Mensagem.Visibility = Visibility.Visible;
    }

    private static string Juntar(IEnumerable<int> valores)
    {
        var s = string.Join(" ", valores);
        return s.Length == 0 ? "—" : s;
    }

    private static Brush Pincel(string hex)
    {
        var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        b.Freeze();
        return b;
    }
}
