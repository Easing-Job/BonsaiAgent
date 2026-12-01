# Navegador CamoFox

O agente controla um serviço [camofox-browser](https://github.com/jo-inc/camofox-browser)
pela API HTTP. O projeto .NET não inicia um Chromium e não depende de
`Microsoft.Playwright`.

## Configuração

As opções ficam na seção `Agent` de `appsettings.json`:

- `CamoFoxUrl`: endereço do serviço, por padrão `http://127.0.0.1:9377`.
- `CamoFoxUserId`: identificador da sessão do agente.
- `CamoFoxSessionKey`: grupo persistente da aba.
- `CamoFoxAccessKey`: bearer token opcional quando o serviço usa `CAMOFOX_ACCESS_KEY`.

Inicie o CamoFox antes do agente:

```powershell
cd C:\GitHub\camofox-browser
npm install --omit=dev
$env:CAMOFOX_CRASH_REPORT_ENABLED = "false"
npm start
```

Depois, em outro terminal:

```powershell
cd C:\GitHub\Teste_agente
dotnet run --project BonsaiAgent\BonsaiAgent.csproj
```

## Ferramentas

O cliente implementa `browser_open`, `browser_snapshot`, `browser_ax`,
`browser_actionables`, `browser_click`, `browser_fill`, `browser_type`
(alias compatível), `browser_press`, `browser_scroll` e `browser_back`.

Os snapshots são paginados. Use `next_start_char` para continuar a leitura.
Referências `eN` podem expirar depois de navegação ou interação; nesse caso,
obtenha um novo `browser_snapshot`. Quando um conteúdo visível não aparecer no
snapshot resumido, use `browser_ax` como leitura completa paginada. Para
interações ambíguas, `browser_actionables` lista os candidatos antes da ação.
Erros de aba expirada (`404`/`410`) limpam o estado local para que o próximo
`browser_open` recrie a aba.
