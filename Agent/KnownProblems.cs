namespace BonsaiAgent.Agent;

// Erros que o llama-server devolve prontos, e paradas em que o modelo encerra sem ter feito o pedido.
// O código reconhece o caso e aplica o remédio. O modelo só recebe a instrução e continua em pedaços menores.
static class KnownProblems
{
    public const string ContinueMark = "[continuar]";

    public static string ContextOverflow(int promptTokens, int contextTokens) =>
        $"""
        [excesso de tokens] O último pedido tinha {promptTokens} tokens e a janela é de {contextTokens}. Essa chamada não chegou a ser executada.
        Continue de onde parou, em partes: no máximo uma página de read_file (até 80 linhas) ou um arquivo por write_file.
        Não releia o que já foi gravado e não recarregue o projeto inteiro.
        """;

    public static string EmptyAnswer() =>
        $"""
        {ContinueMark} A última resposta veio vazia, sem texto e sem ferramenta. Isso não conclui o objetivo.
        Continue do ponto em que parou e chame a próxima ferramenta.
        Se o pedido é copiar, portar ou implementar, grave agora um arquivo com write_file ou edit_file.
        Um arquivo por vez: leia só a origem desse passo, grave o destino, e não releia o projeto inteiro.
        """;

    public static string FilesNotWritten() =>
        $"""
        {ContinueMark} O objetivo pede criar ou alterar arquivos e nenhuma gravação teve sucesso ainda. Texto sem ferramenta não encerra esse pedido.
        A próxima ação tem de ser write_file, edit_file ou create_folder. Não responda só com o plano.
        Leia só o arquivo de origem desse passo, grave o destino, e só então passe ao próximo.
        Caminhos com barra normal. Conteúdo grande: divida em mais de um write_file.
        Siga a linguagem e o padrão do diretório de destino.
        """;

    public static string BriefClose() =>
        $"""
        {ContinueMark} A resposta ficou curta demais para encerrar um pedido de criar ou alterar arquivos.
        Se ainda falta algum arquivo, grave o próximo agora, um por vez.
        Se tudo o que foi pedido já está no disco, responda de novo listando os caminhos gravados.
        """;
}
