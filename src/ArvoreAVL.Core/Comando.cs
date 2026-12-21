namespace ArvoreAVL.Core;

public enum TipoComando { Inserir, Remover, Buscar, PreOrdem, Fatores, Altura }

/// <summary>
/// Uma linha do arquivo .txt (mesmo formato do projeto original):
/// I n, R n, B n, P, F, A (ou H).
/// </summary>
public sealed record Comando(TipoComando Tipo, int Valor = 0)
{
    public static bool TentarLer(string? linha, out Comando? comando, out string erro)
    {
        comando = null;
        erro = "";
        var partes = (linha ?? "").Split(' ', '\t', StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length == 0) { erro = "Linha vazia"; return false; }

        string acao = partes[0].ToUpperInvariant();
        if (acao is "I" or "R" or "B")
        {
            if (partes.Length < 2 || !int.TryParse(partes[1], out int valor))
            {
                erro = $"Faltou um número inteiro em \"{linha!.Trim()}\"";
                return false;
            }
            comando = new Comando(acao switch { "I" => TipoComando.Inserir, "R" => TipoComando.Remover, _ => TipoComando.Buscar }, valor);
            return true;
        }

        comando = acao switch
        {
            "P" => new Comando(TipoComando.PreOrdem),
            "F" => new Comando(TipoComando.Fatores),
            "A" or "H" => new Comando(TipoComando.Altura),
            _ => null,
        };
        if (comando is null) erro = $"Comando desconhecido: \"{linha!.Trim()}\"";
        return comando is not null;
    }
}
