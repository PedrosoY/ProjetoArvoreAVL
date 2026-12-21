namespace ArvoreAVL.Core;

/// <summary>Nó interno da árvore. Guarda o pai para que cada rotação deixe a árvore inteira consistente na hora.</summary>
public sealed class NoAvl<T> where T : IComparable<T>
{
    public T Valor { get; internal set; }
    public NoAvl<T>? Esquerda { get; internal set; }
    public NoAvl<T>? Direita { get; internal set; }
    public NoAvl<T>? Pai { get; internal set; }
    public int Altura { get; internal set; } = 1;

    internal NoAvl(T valor) => Valor = valor;
}

/// <summary>Cópia imutável de um nó, com altura e fator calculados no momento da captura.</summary>
public sealed record NoFoto<T>(T Valor, int Altura, int Fator, NoFoto<T>? Esquerda, NoFoto<T>? Direita);

public enum TipoRotacao
{
    SimplesDireita,         // caso LL
    SimplesEsquerda,        // caso RR
    DuplaEsquerdaDireita,   // caso LR
    DuplaDireitaEsquerda,   // caso RL
}

public sealed record Rotacao<T>(TipoRotacao Tipo, T No)
{
    public string Descricao => Tipo switch
    {
        TipoRotacao.SimplesDireita => $"Rotação simples à direita (LL) no nó {No}",
        TipoRotacao.SimplesEsquerda => $"Rotação simples à esquerda (RR) no nó {No}",
        TipoRotacao.DuplaEsquerdaDireita => $"Rotação dupla esquerda-direita (LR) no nó {No}",
        _ => $"Rotação dupla direita-esquerda (RL) no nó {No}",
    };
}

public enum TipoPasso { Insercao, Remocao, Rotacao, Busca, Aviso }

public enum Sentido { Direita, Esquerda }

/// <summary>Um momento da operação: a árvore naquele instante e os nós que devem aparecer em destaque.
/// Em rotações, Sentido diz para que lado girou e Destaques[0] é o nó que subiu, Destaques[1] o que desceu.</summary>
public sealed record Passo<T>(TipoPasso Tipo, string Descricao, NoFoto<T>? Arvore, IReadOnlyList<T> Destaques, Sentido? Sentido = null);

public sealed class ResultadoOperacao<T>
{
    public bool Sucesso { get; init; }
    public string Mensagem { get; init; } = "";
    public List<Passo<T>> Passos { get; } = new();
    public List<Rotacao<T>> Rotacoes { get; } = new();
}

public sealed class ResultadoBusca<T>
{
    public bool Encontrado { get; init; }
    public IReadOnlyList<T> Caminho { get; init; } = Array.Empty<T>();
}
