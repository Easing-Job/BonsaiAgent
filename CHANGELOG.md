# Changelog

## 1.0.0

Primeira release do Bonsai Agent.

- Interface local em `http://127.0.0.1:5085` para conversar com o modelo Bonsai servido pelo llama-server.
- Uma execução por vez, com pausa e retomada a partir do ponto salvo.
- Leitura, busca, criação, edição, exclusão e PowerShell apenas dentro dos diretórios permitidos.
- Navegação pelo CamoFox: abrir página, snapshot, acessibilidade, clique, preenchimento, tecla, rolagem e voltar.
- Recorte do histórico para caber na janela do modelo e reenvio em partes menores quando o prompt estoura o contexto.
- Leitura da temperatura da GPU e interrupção da geração quando a placa passa do limite.
- Tela de serviços para configurar, testar, iniciar e parar o llama-server e o CamoFox iniciados pelo próprio agente.
- Resposta do modelo lida em stream; cancelar a execução fecha a conexão.

Para executar: `dotnet run --project BonsaiAgent.csproj` e abrir `http://127.0.0.1:5085`. Requisitos e configuração estão no [README](README.md).
