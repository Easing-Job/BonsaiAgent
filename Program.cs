using BonsaiAgent.Agent;
using BonsaiAgent.Api;
using BonsaiAgent.Configuration;
using BonsaiAgent.Gpu;
using BonsaiAgent.Llm;
using BonsaiAgent.Logging;
using BonsaiAgent.Processes;
using BonsaiAgent.Stores;
using BonsaiAgent.Tools;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://127.0.0.1:5085");

builder.Services.Configure<AgentOptions>(builder.Configuration.GetSection("Agent"));
builder.Services.AddSingleton<ContextDirsStore>();
builder.Services.AddSingleton<LogHub>();
builder.Services.AddSingleton<ConversationStore>();
builder.Services.AddSingleton<ServiceSettingsStore>();
builder.Services.AddSingleton<ServiceManager>();
builder.Services.AddSingleton<WorkspaceTools>();
builder.Services.AddSingleton<BrowserTools>();
builder.Services.AddSingleton<GpuThermalGuard>();
builder.Services.AddSingleton<AgentRunner>();
builder.Services.AddHttpClient<LlmClient>(c => c.Timeout = TimeSpan.FromMinutes(15));
builder.Services.AddHttpClient("camofox", c => c.Timeout = TimeSpan.FromSeconds(45));
builder.Services.AddHttpClient("service-health", c => c.Timeout = TimeSpan.FromSeconds(5));
builder.Services.AddHttpClient("web", c =>
{
    c.Timeout = TimeSpan.FromSeconds(30);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 BonsaiAgent/0.1");
});

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapContextDirs();
app.MapServiceControl();
app.MapConversations();
app.MapTerminal();

app.Services.GetRequiredService<LogHub>().Write("agente", "Bonsai Agent iniciado em http://127.0.0.1:5085");
app.Services.GetRequiredService<LogHub>().Write("bonsai", "Pronto para enviar requisições ao llama-server em http://127.0.0.1:8080");

app.Run();
