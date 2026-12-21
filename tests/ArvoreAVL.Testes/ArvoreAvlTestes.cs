using ArvoreAVL.Core;

namespace ArvoreAVL.Testes;

public class ArvoreAvlTestes
{
    /// <summary>Confere tudo que uma AVL tem que garantir: ordem de BST, |fator| ≤ 1, alturas e pais corretos.</summary>
    private static void ConferirInvariantes(ArvoreAvl<int> arvore)
    {
        int contados = 0;
        int Verificar(NoAvl<int>? no, NoAvl<int>? paiEsperado, long min, long max)
        {
            if (no is null) return 0;
            contados++;
            Assert.Same(paiEsperado, no.Pai);
            Assert.InRange(no.Valor, min, max);
            int he = Verificar(no.Esquerda, no, min, (long)no.Valor - 1);
            int hd = Verificar(no.Direita, no, (long)no.Valor + 1, max);
            Assert.InRange(he - hd, -1, 1);
            Assert.Equal(1 + Math.Max(he, hd), no.Altura);
            return no.Altura;
        }
        Verificar(arvore.Raiz, null, long.MinValue, long.MaxValue);
        Assert.Equal(arvore.Quantidade, contados);
        Assert.Equal(arvore.EmOrdem().OrderBy(v => v), arvore.EmOrdem());
    }

    private static ArvoreAvl<int> Criar(params int[] valores)
    {
        var a = new ArvoreAvl<int>();
        foreach (var v in valores) a.Inserir(v);
        return a;
    }

    // ---------- Rotações na inserção ----------

    [Fact]
    public void Insercao_caso_LL_faz_rotacao_simples_a_direita()
    {
        var a = new ArvoreAvl<int>();
        a.Inserir(30); a.Inserir(20);
        var r = a.Inserir(10);

        Assert.Equal(new[] { new Rotacao<int>(TipoRotacao.SimplesDireita, 30) }, r.Rotacoes);
        Assert.Equal(new[] { 20, 10, 30 }, a.PreOrdem());
        ConferirInvariantes(a);
    }

    [Fact]
    public void Insercao_caso_RR_faz_rotacao_simples_a_esquerda()
    {
        var a = new ArvoreAvl<int>();
        a.Inserir(10); a.Inserir(20);
        var r = a.Inserir(30);

        Assert.Equal(new[] { new Rotacao<int>(TipoRotacao.SimplesEsquerda, 10) }, r.Rotacoes);
        Assert.Equal(new[] { 20, 10, 30 }, a.PreOrdem());
        ConferirInvariantes(a);
    }

    [Fact]
    public void Insercao_caso_LR_faz_rotacao_dupla_esquerda_direita()
    {
        var a = new ArvoreAvl<int>();
        a.Inserir(30); a.Inserir(10);
        var r = a.Inserir(20);

        Assert.Equal(new[] { new Rotacao<int>(TipoRotacao.DuplaEsquerdaDireita, 30) }, r.Rotacoes);
        Assert.Equal(new[] { 20, 10, 30 }, a.PreOrdem());
        ConferirInvariantes(a);
    }

    [Fact]
    public void Insercao_caso_RL_faz_rotacao_dupla_direita_esquerda()
    {
        var a = new ArvoreAvl<int>();
        a.Inserir(10); a.Inserir(30);
        var r = a.Inserir(20);

        Assert.Equal(new[] { new Rotacao<int>(TipoRotacao.DuplaDireitaEsquerda, 10) }, r.Rotacoes);
        Assert.Equal(new[] { 20, 10, 30 }, a.PreOrdem());
        ConferirInvariantes(a);
    }

    [Fact]
    public void Rotacao_no_meio_da_arvore_mantem_o_resto_ligado()
    {
        // 50 fica na raiz; a rotação acontece embaixo, em 20.
        var a = Criar(50, 20, 70, 10, 30, 80, 5);
        var r = a.Inserir(1);

        Assert.Equal(new[] { new Rotacao<int>(TipoRotacao.SimplesDireita, 10) }, r.Rotacoes);
        Assert.Equal(50, a.Raiz!.Valor);
        ConferirInvariantes(a);
    }

    [Fact]
    public void Insercao_sem_desbalancear_nao_rotaciona()
    {
        var a = Criar(20, 10);
        var r = a.Inserir(30);
        Assert.Empty(r.Rotacoes);
        ConferirInvariantes(a);
    }

    [Fact]
    public void Rotacao_dupla_gera_dois_passos_de_animacao()
    {
        var a = Criar(30, 10);
        var r = a.Inserir(20);
        // inserção + 1ª parte + 2ª parte
        Assert.Equal(new[] { TipoPasso.Insercao, TipoPasso.Rotacao, TipoPasso.Rotacao }, r.Passos.Select(p => p.Tipo));
        // A foto logo após inserir ainda mostra o desbalanceamento (fator 2 em 30).
        Assert.Equal(2, r.Passos[0].Arvore!.Fator);
        Assert.Equal(0, r.Passos[^1].Arvore!.Fator);
    }

    [Theory]
    [InlineData(new[] { 30, 20, 10 }, new[] { Sentido.Direita })]
    [InlineData(new[] { 10, 20, 30 }, new[] { Sentido.Esquerda })]
    [InlineData(new[] { 30, 10, 20 }, new[] { Sentido.Esquerda, Sentido.Direita })]
    [InlineData(new[] { 10, 30, 20 }, new[] { Sentido.Direita, Sentido.Esquerda })]
    public void Passos_de_rotacao_dizem_o_sentido_e_quem_subiu(int[] valores, Sentido[] sentidos)
    {
        var a = Criar(valores[..^1]);
        var r = a.Inserir(valores[^1]);
        var rotacoes = r.Passos.Where(p => p.Tipo == TipoPasso.Rotacao).ToList();

        Assert.Equal(sentidos, rotacoes.Select(p => p.Sentido!.Value));
        // Na última rotação quem sobe é a nova raiz (20).
        Assert.Equal(20, rotacoes[^1].Destaques[0]);
    }

    // ---------- Repetidos ----------

    [Fact]
    public void Valor_repetido_nao_e_inserido()
    {
        var a = Criar(10, 20, 30);
        var antes = a.PreOrdem();

        var r = a.Inserir(20);

        Assert.False(r.Sucesso);
        Assert.Empty(r.Passos);
        Assert.Equal(3, a.Quantidade);
        Assert.Equal(antes, a.PreOrdem());
        ConferirInvariantes(a);
    }

    // ---------- Remoção ----------

    [Fact]
    public void Remover_folha()
    {
        var a = Criar(20, 10, 30);
        Assert.True(a.Remover(10).Sucesso);
        Assert.Equal(new[] { 20, 30 }, a.PreOrdem());
        ConferirInvariantes(a);
    }

    [Fact]
    public void Remover_no_com_um_filho()
    {
        var a = Criar(20, 10, 30, 40);
        a.Remover(30);
        Assert.Equal(new[] { 20, 10, 40 }, a.PreOrdem());
        ConferirInvariantes(a);
    }

    [Fact]
    public void Remover_no_com_dois_filhos_usa_o_sucessor()
    {
        var a = Criar(50, 30, 70, 20, 40, 60, 80, 65);
        var r = a.Remover(50);

        Assert.True(r.Sucesso);
        Assert.Equal(60, a.Raiz!.Valor); // 60 é o menor da subárvore direita
        Assert.False(a.Contem(50));
        Assert.Equal(new[] { 20, 30, 40, 60, 65, 70, 80 }, a.EmOrdem());
        ConferirInvariantes(a);
    }

    [Fact]
    public void Remover_raiz_unica_esvazia_a_arvore()
    {
        var a = Criar(7);
        a.Remover(7);
        Assert.Null(a.Raiz);
        Assert.Equal(0, a.Altura);
        Assert.Equal(0, a.Quantidade);
    }

    [Fact]
    public void Remover_valor_inexistente_nao_muda_nada()
    {
        var a = Criar(10, 20, 30);
        var r = a.Remover(99);
        Assert.False(r.Sucesso);
        Assert.Equal(3, a.Quantidade);
        ConferirInvariantes(a);
    }

    [Fact]
    public void Remocao_que_desbalanceia_faz_rotacao_simples()
    {
        // Remover 10 deixa 20 com fator -2; o filho direito 30 tem fator 0 → rotação simples.
        var a = Criar(20, 10, 30, 25, 35);
        var r = a.Remover(10);

        Assert.Equal(new[] { new Rotacao<int>(TipoRotacao.SimplesEsquerda, 20) }, r.Rotacoes);
        Assert.Equal(30, a.Raiz!.Valor);
        ConferirInvariantes(a);
    }

    [Fact]
    public void Remocao_que_desbalanceia_faz_rotacao_dupla()
    {
        var a = Criar(20, 10, 30, 25);
        var r = a.Remover(10);

        Assert.Equal(new[] { new Rotacao<int>(TipoRotacao.DuplaDireitaEsquerda, 20) }, r.Rotacoes);
        Assert.Equal(new[] { 25, 20, 30 }, a.PreOrdem());
        ConferirInvariantes(a);
    }

    [Fact]
    public void Remocao_pode_rotacionar_em_mais_de_um_nivel()
    {
        // Árvore de Fibonacci: remover o nó certo causa rotações subindo até a raiz.
        var a = Criar(8, 5, 11, 3, 7, 10, 12, 2, 4, 6, 9, 1);
        var r = a.Remover(12);
        Assert.True(r.Rotacoes.Count >= 2);
        ConferirInvariantes(a);
    }

    // ---------- Busca e percursos ----------

    [Fact]
    public void Busca_devolve_o_caminho_percorrido()
    {
        var a = Criar(20, 10, 30, 25, 35);
        var achou = a.Buscar(25);
        var naoAchou = a.Buscar(27);

        Assert.True(achou.Encontrado);
        Assert.Equal(new[] { 20, 30, 25 }, achou.Caminho);
        Assert.False(naoAchou.Encontrado);
        Assert.Equal(new[] { 20, 30, 25 }, naoAchou.Caminho);
    }

    [Fact]
    public void Percursos_e_altura()
    {
        var a = Criar(20, 10, 30, 5, 15);
        Assert.Equal(new[] { 20, 10, 5, 15, 30 }, a.PreOrdem());
        Assert.Equal(new[] { 5, 10, 15, 20, 30 }, a.EmOrdem());
        Assert.Equal(new[] { 5, 15, 10, 30, 20 }, a.PosOrdem());
        Assert.Equal(new[] { 20, 10, 30, 5, 15 }, a.PorNivel());
        Assert.Equal(3, a.Altura);
        Assert.Equal(new KeyValuePair<int, int>(20, 1), a.FatoresBalanceamento()[0]);
    }

    // ---------- Teste grande aleatório ----------

    [Fact]
    public void Mil_operacoes_aleatorias_mantem_a_arvore_balanceada()
    {
        var rnd = new Random(42);
        var a = new ArvoreAvl<int>();
        var conjunto = new SortedSet<int>();

        for (int i = 0; i < 1000; i++)
        {
            int v = rnd.Next(0, 300);
            if (rnd.Next(3) == 0)
                Assert.Equal(conjunto.Remove(v), a.Remover(v).Sucesso);
            else
                Assert.Equal(conjunto.Add(v), a.Inserir(v).Sucesso);
            ConferirInvariantes(a);
        }

        Assert.Equal(conjunto, a.EmOrdem());
        // Altura de AVL: no máximo ~1,44·log2(n+2)
        Assert.True(a.Altura <= 1.45 * Math.Log2(a.Quantidade + 2));
    }

    // ---------- Comandos do arquivo .txt ----------

    [Theory]
    [InlineData("I 10", TipoComando.Inserir, 10)]
    [InlineData("r 5", TipoComando.Remover, 5)]
    [InlineData("B -3", TipoComando.Buscar, -3)]
    [InlineData("P", TipoComando.PreOrdem, 0)]
    [InlineData("F", TipoComando.Fatores, 0)]
    [InlineData("A", TipoComando.Altura, 0)]
    [InlineData("H", TipoComando.Altura, 0)]
    public void Le_comandos_validos(string linha, TipoComando tipo, int valor)
    {
        Assert.True(Comando.TentarLer(linha, out var c, out _));
        Assert.Equal(new Comando(tipo, valor), c);
    }

    [Theory]
    [InlineData("I")]
    [InlineData("I abc")]
    [InlineData("X 1")]
    [InlineData("")]
    public void Recusa_comandos_invalidos(string linha)
    {
        Assert.False(Comando.TentarLer(linha, out _, out var erro));
        Assert.NotEmpty(erro);
    }
}
