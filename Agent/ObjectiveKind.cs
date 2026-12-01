using System.Text.RegularExpressions;

namespace BonsaiAgent.Agent;

// O objetivo pede arquivo no disco quando o texto manda criar, copiar, portar ou alterar.
// Pergunta só de explicação não entra aqui: a resposta em texto pode encerrar a execução.
static class ObjectiveKind
{
    private static readonly Regex FileWork = new(
        @"\b(crie|cria|criar|copie|copiar|implemente|implementa|implementar|escreva|escrever|grave|gravar|adicione|adicionar|corrija|corrigir|refatore|refatorar|migre|migrar|porte|portar|reescreva|reescrever|replique|replicar|clone|clonar|atualize|atualizar|conserte|consertar|ajuste|ajustar|insira|inserir|remova|remover|apague|apagar|substitua|substituir|renomeie|renomear|coloque|colocar|ponha|botar|gere|gerar|gera|implement|create|copy|write|refactor|update|port|fix)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex CopyPhrase = new(
        @"\b(uma|dessa|deste|desta)\s+copia\b|copia fiel",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool NeedsFiles(string? objective)
    {
        if (string.IsNullOrWhiteSpace(objective)) return false;
        var text = Fold(objective);
        return FileWork.IsMatch(text) || CopyPhrase.IsMatch(text);
    }

    private static string Fold(string value)
    {
        var chars = value.ToLowerInvariant().ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = chars[i] switch
            {
                'á' or 'à' or 'ã' or 'â' => 'a',
                'é' or 'ê' => 'e',
                'í' => 'i',
                'ó' or 'õ' or 'ô' => 'o',
                'ú' => 'u',
                'ç' => 'c',
                _ => chars[i]
            };
        }
        return new string(chars);
    }
}
