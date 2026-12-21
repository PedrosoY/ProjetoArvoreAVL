using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ArvoreAVL.Core;
using Microsoft.Win32;

namespace ArvoreAVL.App;

public enum Categoria { Insercao, Remocao, Rotacao, Busca, Info, Erro }

/// <summary>Uma linha do registro. Guarda o quadro para mostrar a árvore daquele momento.
/// A cor do pontinho vem da categoria e do tema (ver MainWindow.xaml).</summary>
public sealed class EntradaRegistro
{
    /// <summary>Nome da operação (ex.: "Inserir 30"); só aparece no primeiro passo de cada operação.</summary>
    public string? Grupo { get; init; }
    public int Numero { get; init; }
    public Categoria Categoria { get; init; }
    public string Texto { get; init; } = "";
    public Quadro? Quadro { get; init; }
}

public partial class MainWindow : Window
{
    private readonly ArvoreAvl<int> _arvore = new();
    private readonly ObservableCollection<EntradaRegistro> _registro = new();
    private readonly Random _sorteio = new();
    private bool _ignorarSelecao;
    private int _indice = -1;          // passo do histórico na tela; -1 = árvore atual
    private string? _grupoPendente;    // título da operação que está começando
    private bool VendoHistorico => _indice >= 0;

    public MainWindow()
    {
        InitializeComponent();
        ListaRegistro.ItemsSource = _registro;
        Visao.LegendaMudou += texto => TextoPasso.Text = texto;
        SourceInitialized += (_, _) => BarraDeTituloEscura(true);
        Loaded += (_, _) => { AtualizarResumo(); AtualizarSetas(); Visao.MostrarFixo(QuadroAtual("")); CampoValor.Focus(); };
    }

    // ---------- Operações ----------

    // Opções do menu "Animações"
    private bool _bolaNaInsercao = true;
    private bool _procuraNaRemocao = true;

    private void Inserir(int valor)
    {
        _grupoPendente = $"Inserir {valor}";
        var antes = _arvore.Foto();
        var caminho = _arvore.Buscar(valor).Caminho;
        var r = _arvore.Inserir(valor);
        if (!r.Sucesso) { Avisar(r.Mensagem); Registrar(Categoria.Erro, r.Mensagem, QuadroAtual(r.Mensagem)); return; }
        if (_bolaNaInsercao && antes is not null) AnimarDescida(valor, antes, caminho);
        Reproduzir(r);
    }

    /// <summary>
    /// A bola com o valor começa na raiz, compara, desce para o filho certo e repete
    /// até cair no lugar vazio onde vai entrar.
    /// </summary>
    private void AnimarDescida(int valor, NoFoto<int> foto, IReadOnlyList<int> caminho)
    {
        for (int i = 0; i < caminho.Count; i++)
        {
            int no = caminho[i];
            bool esquerda = valor < no;
            var destaques = caminho.Take(i + 1).ToDictionary(v => v, _ => Destaque.Caminho);
            string comp = esquerda ? $"{valor} < {no}" : $"{valor} > {no}";
            string legenda = $"Inserindo {valor}: {comp}, vai para a {(esquerda ? "esquerda" : "direita")}";
            Visao.Enfileirar(new Quadro(foto, destaques, legenda, MoverNos: false, Bola: new Bola(valor, no, null, comp)));
            if (i == caminho.Count - 1)
                Visao.Enfileirar(new Quadro(foto, destaques, $"Inserindo {valor}: lugar vazio à {(esquerda ? "esquerda" : "direita")} de {no}",
                                            MoverNos: false, Bola: new Bola(valor, no, esquerda, "")));
        }
    }

    private void Remover(int valor)
    {
        _grupoPendente = $"Remover {valor}";
        var antes = _arvore.Foto();
        var caminho = _arvore.Buscar(valor).Caminho;
        var r = _arvore.Remover(valor);
        if (!r.Sucesso) { Avisar(r.Mensagem); Registrar(Categoria.Erro, r.Mensagem, QuadroAtual(r.Mensagem)); return; }
        if (_procuraNaRemocao && antes is not null) AnimarProcura(valor, antes, caminho);
        Reproduzir(r);
    }

    /// <summary>
    /// Remoção: o anel procura o valor; se o nó tem dois filhos, continua procurando o sucessor
    /// (um passo à direita e depois tudo à esquerda).
    /// </summary>
    private void AnimarProcura(int valor, NoFoto<int> foto, IReadOnlyList<int> caminho)
    {
        var acesos = new Dictionary<int, Destaque>();
        foreach (var no in caminho)
        {
            string legenda = no == valor ? $"Removendo {valor}: achou o {valor}"
                           : valor < no ? $"Removendo {valor}: {valor} < {no}, vai para a esquerda"
                           : $"Removendo {valor}: {valor} > {no}, vai para a direita";
            acesos[no] = no == valor ? Destaque.Remocao : Destaque.Caminho;
            Visao.Enfileirar(new Quadro(foto, new Dictionary<int, Destaque>(acesos), legenda, MoverNos: false, Cursor: no));
        }

        var alvo = Achar(foto, valor);
        if (alvo is not { Esquerda: not null, Direita: not null }) return;

        var n = alvo.Direita;
        bool primeiro = true;
        while (n is not null)
        {
            acesos[n.Valor] = Destaque.Caminho;
            string legenda = primeiro
                ? $"{valor} tem dois filhos: procura o sucessor, o menor à direita. Desce para {n.Valor}"
                : n.Esquerda is null ? $"{n.Valor} não tem filho à esquerda: é o sucessor"
                : $"Procurando o sucessor: desce à esquerda para {n.Valor}";
            Visao.Enfileirar(new Quadro(foto, new Dictionary<int, Destaque>(acesos), legenda, MoverNos: false, Cursor: n.Valor));
            primeiro = false;
            n = n.Esquerda;
        }
    }

    private static NoFoto<int>? Achar(NoFoto<int>? n, int v)
    {
        while (n is not null && n.Valor != v) n = v < n.Valor ? n.Esquerda : n.Direita;
        return n;
    }

    private void Buscar(int valor)
    {
        _grupoPendente = $"Buscar {valor}";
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
            Visao.Enfileirar(new Quadro(foto, destaques, $"Buscando {valor}: {comparacao}", Cursor: atual));
        }

        var final = busca.Caminho.ToDictionary(v => v, _ => Destaque.Caminho);
        if (busca.Encontrado) final[valor] = Destaque.Achado;
        string texto = busca.Encontrado
            ? $"{valor} encontrado em {busca.Caminho.Count} comparaç{(busca.Caminho.Count == 1 ? "ão" : "ões")}"
            : $"{valor} não está na árvore (caminho: {string.Join(" → ", busca.Caminho)})";
        var quadroFinal = new Quadro(foto, final, texto, MoverNos: false, Cursor: busca.Caminho[^1]);
        Visao.Enfileirar(quadroFinal);
        Registrar(Categoria.Busca, texto, quadroFinal);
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
            // Remoção com dois filhos: o sucessor aparece em outra cor que o nó removido.
            if (passo.Tipo == TipoPasso.Remocao && passo.Destaques.Count >= 2)
                destaques[passo.Destaques[1]] = Destaque.Caminho;

            // Mostra quem ficou desbalanceado antes da rotação.
            string legenda = passo.Descricao;
            if (passo.Tipo != TipoPasso.Rotacao && NoDesbalanceadoMaisFundo(passo.Arvore) is { } d)
                legenda += $"  ·  {d.Valor} ficou com fator {FormatarFator(d.Fator)}";

            var seta = passo.Sentido is { } sentido && passo.Destaques.Count >= 2
                ? new Seta(passo.Destaques[0], passo.Destaques[1], Horaria: sentido == Sentido.Direita)
                : null;
            var quadro = new Quadro(passo.Arvore, destaques, legenda, Seta: seta);
            Visao.Enfileirar(quadro);

            var categoria = passo.Tipo switch
            {
                TipoPasso.Insercao => Categoria.Insercao,
                TipoPasso.Remocao => Categoria.Remocao,
                TipoPasso.Rotacao => Categoria.Rotacao,
                _ => Categoria.Info,
            };
            Registrar(categoria, legenda, quadro);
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
                _grupoPendente = "Pré-ordem";
                Registrar(Categoria.Info, $"Pré-ordem: {Juntar(_arvore.PreOrdem())}", QuadroAtual("Pré-ordem")); break;
            case TipoComando.Fatores:
                _grupoPendente = "Fatores de balanceamento";
                var fatores = _arvore.FatoresBalanceamento();
                Registrar(Categoria.Info, "Fatores: " + (fatores.Count == 0 ? "árvore vazia" : string.Join("  ", fatores.Select(kv => $"{kv.Key}: {FormatarFator(kv.Value)}"))), QuadroAtual("Fatores de balanceamento"));
                break;
            case TipoComando.Altura:
                _grupoPendente = "Altura";
                Registrar(Categoria.Info, $"Altura da árvore: {_arvore.Altura}", QuadroAtual("Altura")); break;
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
        _indice = -1;
        AtualizarResumo();
        AtualizarSetas();
        Visao.MostrarFixo(QuadroAtual(""));
        AvisoHistorico.Visibility = Visibility.Collapsed;
        Mensagem.Visibility = Visibility.Collapsed;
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
            else { _grupoPendente = "Arquivo"; Registrar(Categoria.Erro, $"Linha {linhaNum}: {erro}", QuadroAtual("")); }
        }
    }

    /// <summary>
    /// Monta uma árvore pequena já balanceada e insere um último valor que força a rotação escolhida.
    /// Tag do botão: "nome|valores iniciais|valor que causa a rotação".
    /// </summary>
    private void Exemplo_Click(object sender, RoutedEventArgs e)
    {
        var partes = ((string)((Button)sender).Tag).Split('|');
        string nome = partes[0];
        var iniciais = partes[1].Split(' ').Select(int.Parse);
        int ultimo = int.Parse(partes[2]);

        Limpar_Click(sender, e);
        foreach (var v in iniciais) _arvore.Inserir(v);
        AtualizarResumo();

        string titulo = $"Exemplo de rotação {nome}";
        var inicio = QuadroAtual($"{titulo}. Agora vamos inserir {ultimo}…");
        _grupoPendente = $"Exemplo: rotação {nome}";
        Registrar(Categoria.Info, $"Árvore inicial: {partes[1]}", inicio);
        Visao.MostrarFixo(inicio);
        Visao.Enfileirar(inicio with { MoverNos = false }); // pausa para ver a árvore antes
        Inserir(ultimo);
    }

    private void OpcaoAnimacao_Changed(object sender, RoutedEventArgs e)
    {
        if (Visao is null || sender is not CheckBox { Tag: string chave } caixa) return;
        bool ligado = caixa.IsChecked == true;
        switch (chave)
        {
            case "bola": _bolaNaInsercao = ligado; break;
            case "procura": _procuraNaRemocao = ligado; break;
            case "arco": Visao.GiroEmArco = ligado; break;
            case "rastro": Visao.MostrarRastro = ligado; break;
            case "anel": Visao.MostrarAnel = ligado; break;
            case "fator": Visao.MostrarFator = ligado; break;
        }
        Visao.InvalidateVisual();
    }

    private void Pausa_Changed(object sender, RoutedEventArgs e)
    {
        if (Visao is not null) Visao.Pausada = BotaoPausa.IsChecked == true;
    }

    private void Velocidade_Checked(object sender, RoutedEventArgs e)
    {
        if (Visao is not null && sender is RadioButton { Tag: string t })
            Visao.Velocidade = double.Parse(t, System.Globalization.CultureInfo.InvariantCulture);
    }

    // ---------- Tema ----------

    private bool _temaEscuro = true;

    /// <summary>Troca o dicionário de cores do App (Temas/Escuro.xaml ou Temas/Claro.xaml).</summary>
    private void Tema_Click(object sender, RoutedEventArgs e)
    {
        _temaEscuro = !_temaEscuro;
        var tema = new ResourceDictionary { Source = new Uri($"/ArvoreAVL.App;component/Temas/{(_temaEscuro ? "Escuro" : "Claro")}.xaml", UriKind.Relative) };
        Application.Current.Resources.MergedDictionaries[0] = tema;
        BotaoTema.Content = _temaEscuro ? "Tema claro" : "Tema escuro";
        BarraDeTituloEscura(_temaEscuro);
        Visao.InvalidateVisual();
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int atributo, ref int valor, int tamanho);

    /// <summary>Pede ao Windows (10/11) a barra de título escura ou clara, para combinar com o tema.</summary>
    private void BarraDeTituloEscura(bool escura)
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        int valor = escura ? 1 : 0;
        DwmSetWindowAttribute(hwnd, 20, ref valor, sizeof(int)); // 20 = DWMWA_USE_IMMERSIVE_DARK_MODE
    }

    private void Pular_Click(object sender, RoutedEventArgs e) => Visao.Pular();
    private void Centralizar_Click(object sender, RoutedEventArgs e) => Visao.Centralizar();

    // ---------- Registro e histórico ----------

    private void Registrar(Categoria categoria, string texto, Quadro quadro)
    {
        var entrada = new EntradaRegistro
        {
            Grupo = _grupoPendente, Numero = _registro.Count + 1, Categoria = categoria, Texto = texto, Quadro = quadro,
        };
        _grupoPendente = null;
        _registro.Add(entrada);
        if (!VendoHistorico) ListaRegistro.ScrollIntoView(entrada);
        AtualizarSetas();
    }

    /// <summary>Mostra o passo i do histórico, animando a partir do que está na tela.</summary>
    private void MostrarPasso(int i)
    {
        _indice = i;
        _ignorarSelecao = true;
        ListaRegistro.SelectedIndex = i;
        _ignorarSelecao = false;
        ListaRegistro.ScrollIntoView(_registro[i]);
        Visao.IrPara(_registro[i].Quadro!);
        AvisoHistorico.Visibility = Visibility.Visible;
        AtualizarSetas();
    }

    /// <summary>Sai do histórico e volta para a árvore de agora.</summary>
    private void IrParaAtual(bool animar)
    {
        _indice = -1;
        _ignorarSelecao = true;
        ListaRegistro.SelectedItem = null;
        _ignorarSelecao = false;
        AvisoHistorico.Visibility = Visibility.Collapsed;
        var atual = QuadroAtual(_registro.Count > 0 ? "Árvore atual" : "");
        if (animar) Visao.IrPara(atual); else Visao.MostrarFixo(atual);
        AtualizarSetas();
    }

    private void Anterior_Click(object sender, RoutedEventArgs e)
    {
        int i = VendoHistorico ? _indice - 1 : _registro.Count - 1;
        // Saindo da árvore atual: se o último passo já é igual a ela, pula ele (senão nada mudaria na tela).
        if (!VendoHistorico && i >= 1 && Equals(_registro[i].Quadro?.Foto, _arvore.Foto())) i--;
        if (i >= 0) MostrarPasso(i);
    }

    private void Proximo_Click(object sender, RoutedEventArgs e)
    {
        if (!VendoHistorico) return;
        if (_indice + 1 < _registro.Count) MostrarPasso(_indice + 1);
        else IrParaAtual(animar: true);
    }

    /// <summary>Setas do teclado: ← volta, → avança, Esc volta para a árvore atual.</summary>
    private void Janela_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // No campo de texto com algo digitado, as setas movem o cursor normalmente.
        if (Keyboard.FocusedElement is TextBox { Text.Length: > 0 }) return;
        switch (e.Key)
        {
            case Key.Left: Anterior_Click(sender, e); e.Handled = true; break;
            case Key.Right: Proximo_Click(sender, e); e.Handled = true; break;
            case Key.Escape when VendoHistorico: IrParaAtual(animar: true); e.Handled = true; break;
            case Key.Space: BotaoPausa.IsChecked = BotaoPausa.IsChecked != true; e.Handled = true; break;
        }
    }

    private void AtualizarSetas()
    {
        int total = _registro.Count;
        BotaoAnterior.IsEnabled = total > 0 && _indice != 0;
        BotaoProximo.IsEnabled = VendoHistorico;
        TextoContador.Text = total == 0 ? ""
            : VendoHistorico ? $"Passo {_indice + 1} de {total}"
            : $"{total} passos no histórico";
    }

    private void ListaRegistro_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_ignorarSelecao || ListaRegistro.SelectedIndex < 0) return;
        MostrarPasso(ListaRegistro.SelectedIndex);
    }

    private void VoltarAoAtual_Click(object sender, RoutedEventArgs e) => IrParaAtual(animar: true);

    /// <summary>Antes de uma operação nova: se estiver vendo o histórico, volta para a árvore atual sem animar.</summary>
    private void VoltarAoAtual()
    {
        if (VendoHistorico) IrParaAtual(animar: false);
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
}
