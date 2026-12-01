# Bonsai Agent

Versão atual: **1.0.0**. O histórico fica em [CHANGELOG.md](CHANGELOG.md).

Agente local de desenvolvimento e pesquisa. A interface web conversa com um modelo Bonsai servido pelo `llama-server`, executa ferramentas só dentro dos diretórios autorizados e, quando precisa da web, controla o navegador [CamoFox](README-browser.md) por HTTP.

A aplicação escuta em `http://127.0.0.1:5085`.

## O que ele faz

- Mantém conversas e execuções que podem ser pausadas e retomadas do ponto salvo.
- Lê, busca, cria, edita e apaga arquivos, e roda PowerShell, apenas dentro dos diretórios permitidos na interface.
- Navega com o CamoFox (`browser_open`, snapshot, clique, preenchimento e rolagem).
- Recorta o histórico para caber na janela do modelo e continua o objetivo em partes menores.
- Mede a temperatura da GPU com `nvidia-smi` e espera a placa esfriar antes de seguir gerando.
- Liga, desliga e testa os processos locais do llama-server e do CamoFox pela tela Serviços.

## Requisitos

- [.NET 10](https://dotnet.microsoft.com/)
- `llama-server` compatível com a API OpenAI (`/v1/chat/completions`), por padrão em `http://127.0.0.1:8080`
- [camofox-browser](https://github.com/jo-inc/camofox-browser), por padrão em `http://127.0.0.1:9377`, para as ferramentas de navegador
- `nvidia-smi` no PATH se o limite térmico da GPU estiver ativo

## Como executar

Na pasta do projeto:

```powershell
dotnet run --project BonsaiAgent.csproj
```

Abra `http://127.0.0.1:5085`, adicione ao menos um diretório permitido e descreva o objetivo. Sem diretório permitido, o agente não lê nem grava arquivos.

O llama-server e o CamoFox podem ser iniciados pela tela Serviços, desde que os caminhos em `appsettings.json` apontem para o script do modelo e para o diretório do CamoFox nesta máquina. O detalhe do navegador está em [README-browser.md](README-browser.md).

## Configuração

Os valores iniciais ficam na seção `Agent` de `appsettings.json`: URL e nome do modelo, tamanho da janela (`ContextTokens`), limites de temperatura da GPU e caminhos do llama-server e do CamoFox.

Alterações feitas na tela Serviços são gravadas em `%LOCALAPPDATA%\BonsaiAgent\service-settings.json` e passam a valer no lugar dos padrões do `appsettings.json`. A chave de acesso do CamoFox, quando existir, fica só nesse arquivo e não volta na API.

A lista de diretórios permitidos fica em `context-dirs.json`, na raiz do projeto. Esse arquivo é local e não entra no Git.

## Arquitetura

| Pasta | Responsabilidade |
|---|---|
| `Api/` | Rotas HTTP da interface: conversas, diretórios, serviços e terminal |
| `Agent/` | Loop de execução, prompt, janela de contexto e retomada |
| `Domain/` | Conversa, execução e mensagens |
| `Stores/` | Conversas em memória, diretórios permitidos e configuração salva |
| `Llm/` | Cliente do llama-server, stream e erros de contexto ou JSON |
| `Tools/` | Arquivos, comandos e navegador |
| `Processes/` | Start, stop e health check do llama-server e do CamoFox |
| `Gpu/` | Leitura de temperatura e corte da geração |
| `Logging/` | Logs ao vivo da aba Terminal |
| `Configuration/` | Opções lidas do `appsettings.json` |
| `wwwroot/` | Interface estática |

`Program.cs` só sobe o host, registra os serviços e mapeia as rotas.

## Interface

- **Conversa:** envia o objetivo e mostra a resposta. Uma execução por vez.
- **Progresso:** etapas das ferramentas, com pausa e retomada.
- **Diretórios permitidos:** limite de leitura, escrita e comandos.
- **Terminal:** stream NDJSON de `bonsai`, `agente` e `camofox`.
- **Serviços:** URL, caminhos, teste de saúde e controle dos processos iniciados pelo próprio agente. Processo que já estava rodando fora do agente não é encerrado por ele.
