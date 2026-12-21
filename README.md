# Árvore AVL (WPF)

Simulação visual de uma Árvore AVL em C#/WPF. A árvore é desenhada na tela e
cada inserção, remoção e busca é animada passo a passo, mostrando qual rotação
aconteceu e em qual nó.

**Desenvolvedores:** Pedro Junior (113538) e Gustavo Tesche (113265)
**Faculdade:** FHO (Fundação Hermínio Ometto)
**Disciplina:** Análise e Projetos Orientados a Objetos I (APOO 1)

## Como rodar

Precisa do [.NET 10 SDK](https://dotnet.microsoft.com/download) no Windows.

```
dotnet run --project src/ArvoreAVL.App
```

Ou abra `ArvoreAVL.sln` no Visual Studio 2022 e aperte F5.

Testes:

```
dotnet test
```

## Como usar

- Digite um ou mais números (`10 20 30`) e aperte **Enter** para inserir.
  **Shift+Enter** remove, **Ctrl+Enter** busca.
- O número pequeno ao lado de cada nó é o fator de balanceamento
  (altura esquerda − altura direita). Fica vermelho quando passa de ±1,
  logo antes da rotação.
- O app abre no tema escuro; o botão **Tema claro**, no canto de cima, troca.
- **Ver uma rotação** mostra um exemplo pronto de cada caso (simples à direita/esquerda,
  dupla à direita/esquerda). Durante a rotação uma seta curva mostra o sentido do giro.
- O **Histórico**, na direita, lista cada passo agrupado por operação. Clique num
  passo para ver a árvore naquele momento, ou use as setas ◀ ▶ nos lados do desenho
  (ou ← → no teclado). **Esc** volta para a árvore atual.
- Roda do mouse dá zoom, arrastar move o desenho, **Centralizar** volta ao normal.
- **Velocidade** (0,5x / 1x / 2x) controla a animação; o botão ❚❚ ao lado (ou Espaço, com o campo vazio) pausa e continua; **Pular animação** vai direto ao fim.
- **Animações ▾** (no topo) liga ou desliga cada parte: o valor descendo e comparando na inserção, a procura do nó e do sucessor na remoção, o giro em arco, o rastro, o anel vermelho e os fatores.
- **Abrir .txt** executa um arquivo de comandos (veja `exemplo.txt`):

```
I n   inserir        R n   remover        B n   buscar
P     pré-ordem      F     fatores        A     altura
```

## Estrutura

```
src/ArvoreAVL.Core      lógica da AVL, sem nada de interface
  ArvoreAvl.cs          inserir, remover, buscar, percursos, rotações
  Modelos.cs            nó, foto da árvore, passos e rotações
  Comando.cs            leitura das linhas do .txt
src/ArvoreAVL.App       janela WPF
  VisaoArvore.cs        desenho e animação da árvore
  MainWindow.xaml       tela
  Temas/                cores do tema escuro e do claro
tests/ArvoreAVL.Testes  testes (xUnit)
```

Cada operação da árvore devolve uma lista de *passos* (uma foto da árvore
em cada momento: depois de inserir, depois de cada rotação). A interface só
anima de uma foto para a outra, então a lógica não depende da tela.
