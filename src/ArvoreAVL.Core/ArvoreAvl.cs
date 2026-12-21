namespace ArvoreAVL.Core;

/// <summary>
/// Árvore AVL sem valores repetidos. Inserir e Remover devolvem os passos
/// (fotos da árvore) para a interface animar o que aconteceu.
/// </summary>
public sealed class ArvoreAvl<T> where T : IComparable<T>
{
    public NoAvl<T>? Raiz { get; private set; }
    public int Quantidade { get; private set; }
    public int Altura => Raiz?.Altura ?? 0;

    // ---------- Inserção ----------

    public ResultadoOperacao<T> Inserir(T valor)
    {
        NoAvl<T>? pai = null;
        var atual = Raiz;
        while (atual is not null)
        {
            int cmp = valor.CompareTo(atual.Valor);
            if (cmp == 0)
                return Falha($"O valor {valor} já está na árvore.");
            pai = atual;
            atual = cmp < 0 ? atual.Esquerda : atual.Direita;
        }

        var novo = new NoAvl<T>(valor) { Pai = pai };
        if (pai is null) Raiz = novo;
        else if (valor.CompareTo(pai.Valor) < 0) pai.Esquerda = novo;
        else pai.Direita = novo;
        Quantidade++;

        var resultado = new ResultadoOperacao<T> { Sucesso = true, Mensagem = $"Inserido {valor}" };
        resultado.Passos.Add(new Passo<T>(TipoPasso.Insercao, $"Inserido {valor}", Foto(), new[] { valor }));
        Rebalancear(pai, resultado);
        return resultado;
    }

    // ---------- Remoção ----------

    public ResultadoOperacao<T> Remover(T valor)
    {
        var no = Encontrar(valor);
        if (no is null)
            return Falha($"O valor {valor} não está na árvore.");

        var resultado = new ResultadoOperacao<T> { Sucesso = true, Mensagem = $"Removido {valor}" };

        if (no.Esquerda is not null && no.Direita is not null)
        {
            // Dois filhos: o sucessor (menor da subárvore direita) ocupa o lugar do nó.
            var sucessor = no.Direita;
            while (sucessor.Esquerda is not null) sucessor = sucessor.Esquerda;
            resultado.Passos.Add(new Passo<T>(TipoPasso.Remocao,
                $"{valor} tem dois filhos: o sucessor {sucessor.Valor} toma o lugar dele",
                Foto(), new[] { valor, sucessor.Valor }));
            no.Valor = sucessor.Valor;
            no = sucessor;
        }

        // Aqui o nó tem no máximo um filho.
        var filho = no.Esquerda ?? no.Direita;
        var pai = no.Pai;
        if (filho is not null) filho.Pai = pai;
        TrocarFilho(pai, no, filho);
        Quantidade--;

        resultado.Passos.Add(new Passo<T>(TipoPasso.Remocao, $"Removido {valor}", Foto(), Array.Empty<T>()));
        Rebalancear(pai, resultado);
        return resultado;
    }

    // ---------- Busca ----------

    public bool Contem(T valor) => Encontrar(valor) is not null;

    public ResultadoBusca<T> Buscar(T valor)
    {
        var caminho = new List<T>();
        var atual = Raiz;
        while (atual is not null)
        {
            caminho.Add(atual.Valor);
            int cmp = valor.CompareTo(atual.Valor);
            if (cmp == 0) return new ResultadoBusca<T> { Encontrado = true, Caminho = caminho };
            atual = cmp < 0 ? atual.Esquerda : atual.Direita;
        }
        return new ResultadoBusca<T> { Encontrado = false, Caminho = caminho };
    }

    public void Limpar()
    {
        Raiz = null;
        Quantidade = 0;
    }

    // ---------- Percursos ----------

    public List<T> PreOrdem() { var l = new List<T>(); Pre(Raiz, l); return l; }
    public List<T> EmOrdem() { var l = new List<T>(); Em(Raiz, l); return l; }
    public List<T> PosOrdem() { var l = new List<T>(); Pos(Raiz, l); return l; }

    public List<T> PorNivel()
    {
        var lista = new List<T>();
        if (Raiz is null) return lista;
        var fila = new Queue<NoAvl<T>>();
        fila.Enqueue(Raiz);
        while (fila.Count > 0)
        {
            var no = fila.Dequeue();
            lista.Add(no.Valor);
            if (no.Esquerda is not null) fila.Enqueue(no.Esquerda);
            if (no.Direita is not null) fila.Enqueue(no.Direita);
        }
        return lista;
    }

    private static void Pre(NoAvl<T>? n, List<T> l) { if (n is null) return; l.Add(n.Valor); Pre(n.Esquerda, l); Pre(n.Direita, l); }
    private static void Em(NoAvl<T>? n, List<T> l) { if (n is null) return; Em(n.Esquerda, l); l.Add(n.Valor); Em(n.Direita, l); }
    private static void Pos(NoAvl<T>? n, List<T> l) { if (n is null) return; Pos(n.Esquerda, l); Pos(n.Direita, l); l.Add(n.Valor); }

    /// <summary>Fator de balanceamento de cada nó (altura esquerda - altura direita), em pré-ordem.</summary>
    public List<KeyValuePair<T, int>> FatoresBalanceamento()
    {
        var lista = new List<KeyValuePair<T, int>>();
        void Visitar(NoAvl<T>? n)
        {
            if (n is null) return;
            lista.Add(new(n.Valor, Fator(n)));
            Visitar(n.Esquerda);
            Visitar(n.Direita);
        }
        Visitar(Raiz);
        return lista;
    }

    /// <summary>Cópia imutável da árvore inteira. Altura e fator são recalculados da estrutura.</summary>
    public NoFoto<T>? Foto() => Fotografar(Raiz);

    private static NoFoto<T>? Fotografar(NoAvl<T>? n)
    {
        if (n is null) return null;
        var e = Fotografar(n.Esquerda);
        var d = Fotografar(n.Direita);
        int he = e?.Altura ?? 0, hd = d?.Altura ?? 0;
        return new NoFoto<T>(n.Valor, 1 + Math.Max(he, hd), he - hd, e, d);
    }

    // ---------- Balanceamento ----------

    private void Rebalancear(NoAvl<T>? no, ResultadoOperacao<T> resultado)
    {
        while (no is not null)
        {
            AtualizarAltura(no);
            int fator = Fator(no);

            if (fator > 1)
            {
                if (Fator(no.Esquerda!) >= 0)
                {
                    Registrar(resultado, new Rotacao<T>(TipoRotacao.SimplesDireita, no.Valor));
                    var desceu = no;
                    no = RotacionarDireita(no);
                    PassoRotacao(resultado, resultado.Rotacoes[^1].Descricao, no, desceu, Sentido.Direita);
                }
                else
                {
                    var rot = new Rotacao<T>(TipoRotacao.DuplaEsquerdaDireita, no.Valor);
                    Registrar(resultado, rot);
                    var filho = no.Esquerda!;
                    RotacionarEsquerda(filho);
                    PassoRotacao(resultado, $"{rot.Descricao}: 1ª parte, à esquerda em {filho.Valor}", no.Esquerda!, filho, Sentido.Esquerda);
                    var desceu = no;
                    no = RotacionarDireita(no);
                    PassoRotacao(resultado, $"{rot.Descricao}: 2ª parte, à direita em {rot.No}", no, desceu, Sentido.Direita);
                }
            }
            else if (fator < -1)
            {
                if (Fator(no.Direita!) <= 0)
                {
                    Registrar(resultado, new Rotacao<T>(TipoRotacao.SimplesEsquerda, no.Valor));
                    var desceu = no;
                    no = RotacionarEsquerda(no);
                    PassoRotacao(resultado, resultado.Rotacoes[^1].Descricao, no, desceu, Sentido.Esquerda);
                }
                else
                {
                    var rot = new Rotacao<T>(TipoRotacao.DuplaDireitaEsquerda, no.Valor);
                    Registrar(resultado, rot);
                    var filho = no.Direita!;
                    RotacionarDireita(filho);
                    PassoRotacao(resultado, $"{rot.Descricao}: 1ª parte, à direita em {filho.Valor}", no.Direita!, filho, Sentido.Direita);
                    var desceu = no;
                    no = RotacionarEsquerda(no);
                    PassoRotacao(resultado, $"{rot.Descricao}: 2ª parte, à esquerda em {rot.No}", no, desceu, Sentido.Esquerda);
                }
            }

            no = no.Pai;
        }
    }

    private static void Registrar(ResultadoOperacao<T> r, Rotacao<T> rot) => r.Rotacoes.Add(rot);

    private void PassoRotacao(ResultadoOperacao<T> r, string descricao, NoAvl<T> subiu, NoAvl<T> desceu, Sentido sentido)
        => r.Passos.Add(new Passo<T>(TipoPasso.Rotacao, descricao, Foto(), new[] { subiu.Valor, desceu.Valor }, sentido));

    private NoAvl<T> RotacionarDireita(NoAvl<T> y)
    {
        var x = y.Esquerda!;
        var pai = y.Pai;
        y.Esquerda = x.Direita;
        if (x.Direita is not null) x.Direita.Pai = y;
        x.Direita = y;
        y.Pai = x;
        x.Pai = pai;
        TrocarFilho(pai, y, x);
        AtualizarAltura(y);
        AtualizarAltura(x);
        return x;
    }

    private NoAvl<T> RotacionarEsquerda(NoAvl<T> x)
    {
        var y = x.Direita!;
        var pai = x.Pai;
        x.Direita = y.Esquerda;
        if (y.Esquerda is not null) y.Esquerda.Pai = x;
        y.Esquerda = x;
        x.Pai = y;
        y.Pai = pai;
        TrocarFilho(pai, x, y);
        AtualizarAltura(x);
        AtualizarAltura(y);
        return y;
    }

    private void TrocarFilho(NoAvl<T>? pai, NoAvl<T> antigo, NoAvl<T>? novo)
    {
        if (pai is null) Raiz = novo;
        else if (pai.Esquerda == antigo) pai.Esquerda = novo;
        else pai.Direita = novo;
    }

    private static int AlturaDe(NoAvl<T>? n) => n?.Altura ?? 0;
    private static int Fator(NoAvl<T> n) => AlturaDe(n.Esquerda) - AlturaDe(n.Direita);
    private static void AtualizarAltura(NoAvl<T> n) => n.Altura = 1 + Math.Max(AlturaDe(n.Esquerda), AlturaDe(n.Direita));

    private NoAvl<T>? Encontrar(T valor)
    {
        var atual = Raiz;
        while (atual is not null)
        {
            int cmp = valor.CompareTo(atual.Valor);
            if (cmp == 0) return atual;
            atual = cmp < 0 ? atual.Esquerda : atual.Direita;
        }
        return null;
    }

    private static ResultadoOperacao<T> Falha(string mensagem) => new() { Sucesso = false, Mensagem = mensagem };
}
