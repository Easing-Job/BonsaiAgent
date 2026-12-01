const byId = id => document.getElementById(id);
const title = byId("conversation-heading");
const transcript = byId("transcript");
const messages = byId("message-column");
const objective = byId("objective");
const send = byId("send");
const notice = byId("composer-notice");
const search = byId("history-search");
const panel = byId("progress-body");
const contextList = byId("context-list");
const contextInput = byId("context-path");
const contextError = byId("context-error");

const state = {
  id: urlConversation(), screen: urlScreen(), items: [], olderItems: [], runs: [], olderRuns: [],
  contextDirs: [], moreHistory: false, moreMessages: false, execution: null,
  loaded: false, loading: false, action: false
};
const rendered = { history: "", messages: "", plan: "", contextDirs: "" };
const dates = new Intl.DateTimeFormat("pt-BR", { day: "2-digit", month: "short" });
const times = new Intl.DateTimeFormat("pt-BR", { hour: "2-digit", minute: "2-digit" });
const offlineNotice = "Não foi possível acessar o agente. A interface tentará reconectar.";
let requestVersion = 0;
let drawerButton;
let servicesLoaded = false;
let servicesDirty = false;
let serviceBusy = false;

function urlConversation() {
  const id = new URL(location.href).searchParams.get("conversa");
  return id && /^[a-f\d]{32}$/.test(id) ? id : null;
}

function urlScreen() {
  const screen = new URL(location.href).searchParams.get("tela");
  return screen === "terminal" || screen === "services" ? screen : "chat";
}

function make(tag, className, text) {
  const element = document.createElement(tag);
  if (className) element.className = className;
  if (text !== undefined) element.textContent = text;
  return element;
}

function combine(primary, secondary) {
  return Array.from(new Map([...secondary, ...primary].map(item => [item.id, item])).values());
}

function latest() {
  return state.runs.at(-1);
}

function isOpen(run) {
  return run && (run.status === "planning" || run.status === "running");
}

async function api(path, options = {}) {
  const response = await fetch(path, options);
  const text = await response.text();
  let data = null;
  if (text && response.headers.get("content-type")?.includes("json")) data = JSON.parse(text);
  if (!response.ok) {
    const error = new Error(data?.error ?? "A interface não conseguiu concluir a solicitação.");
    error.status = response.status;
    throw error;
  }
  return data;
}

function showNotice(text = "") {
  notice.textContent = text;
  notice.hidden = !text;
}

function showContextError(text = "") {
  contextError.textContent = text;
  contextError.hidden = !text;
}

function updateComposer() {
  const run = latest();
  send.disabled = state.action || state.loading || !state.loaded || Boolean(state.execution) ||
    Boolean(isOpen(run)) || objective.value.trim().length === 0;
  send.textContent = state.id ? "Enviar mensagem" : "Enviar objetivo";
  objective.placeholder = state.id ? "Continue a conversa…" : "Descreva o que o agente deve fazer…";
}

function renderContextDirs() {
  const key = JSON.stringify(state.contextDirs);
  if (key === rendered.contextDirs) return;
  rendered.contextDirs = key;
  contextList.replaceChildren();
  if (!state.contextDirs.length) {
    contextList.append(make("li", "rail-hint", "Nenhum diretório autorizado."));
    return;
  }
  for (const dir of state.contextDirs) {
    const li = make("li", "context-item");
    const label = make("span", "", dir);
    label.title = dir;
    const remove = make("button", "", "×");
    remove.type = "button";
    remove.title = `Remover ${dir}`;
    remove.setAttribute("aria-label", `Remover ${dir}`);
    remove.addEventListener("click", () => removeContextDir(dir));
    li.append(label, remove);
    contextList.append(li);
  }
}

async function addContextDir(path) {
  showContextError();
  try {
    const res = await api("/api/context-dirs", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ path })
    });
    state.contextDirs = res.dirs;
    contextInput.value = "";
    render();
  } catch (error) {
    showContextError(error.message);
  }
}

async function removeContextDir(path) {
  showContextError();
  try {
    const res = await api(`/api/context-dirs?path=${encodeURIComponent(path)}`, { method: "DELETE" });
    state.contextDirs = res.dirs;
    render();
  } catch (error) {
    showContextError(error.message);
  }
}

function renderHistory() {
  const active = state.execution?.runId;
  const entries = combine(state.olderItems, state.items).sort((a, b) => b.updated.localeCompare(a.updated));
  const query = search.value.trim().toLocaleLowerCase("pt-BR");
  const matches = entries.filter(item => item.title.toLocaleLowerCase("pt-BR").includes(query));
  const key = JSON.stringify([state.id, state.loaded, active, matches, state.moreHistory]);
  if (key === rendered.history) return;
  rendered.history = key;
  const list = byId("history-list");
  const focusId = list.contains(document.activeElement) ? document.activeElement.dataset.id : null;
  const scroll = list.scrollTop;
  list.replaceChildren();
  for (const item of matches) {
    const button = make("button", "history-item");
    button.type = "button";
    button.title = item.title;
    button.dataset.id = item.id;
    if (state.id === item.id) button.setAttribute("aria-current", "true");
    const date = item.runId === active ? "Em execução" : dates.format(new Date(item.updated));
    button.append(make("span", "history-title", item.title), make("span", "history-date", date));
    button.addEventListener("click", () => selectConversation(item.id));
    list.append(button);
  }
  if (!matches.length) list.append(make("p", "rail-hint", query ? "Nenhuma conversa encontrada." :
    state.loaded ? "Suas conversas aparecem aqui." : "Carregando histórico…"));
  list.scrollTop = scroll;
  if (focusId) [...list.children].find(button => button.dataset.id === focusId)?.focus({ preventScroll: true });
  byId("more-history").hidden = !state.moreHistory;
}

function message(author, when) {
  const own = author === "Você";
  const node = make("article", own ? "message user" : "message agent");
  const avatar = make("span", "message-avatar", own ? "V" : "B");
  avatar.setAttribute("aria-hidden", "true");
  const inner = make("div");
  const header = make("header", "message-header");
  header.append(make("strong", "", author));
  if (when) {
    const timestamp = make("time", "message-time", times.format(new Date(when)));
    timestamp.dateTime = when;
    header.append(timestamp);
  }
  inner.append(header);
  const content = make("div");
  inner.append(content);
  node.append(avatar, inner);
  return { node, content };
}

function renderMessages() {
  const runs = combine(state.runs, state.olderRuns);
  const active = state.execution?.runId;
  const key = JSON.stringify([state.id, state.loading, state.moreMessages, active, runs.map(run =>
    [run.id, run.status, isOpen(run) ? run.reason : run.tasks.map(t => t.result), isOpen(run) ? "" : run.updated])]);
  title.textContent = state.items.find(item => item.id === state.id)?.title ??
    state.olderItems.find(item => item.id === state.id)?.title ?? runs[0]?.objective ?? (state.id ? "Conversa" : "Nova conversa");
  title.title = title.textContent;
  byId("welcome").hidden = Boolean(state.id);
  if (rendered.messages === key) return;
  rendered.messages = key;
  const nearEnd = transcript.scrollHeight - transcript.scrollTop - transcript.clientHeight < 100;
  messages.replaceChildren();
  if (state.moreMessages) {
    const more = make("button", "more-button", "Carregar mensagens anteriores");
    more.type = "button";
    more.addEventListener("click", loadOlderMessages);
    messages.append(more);
  }
  if (state.loading && !runs.length) messages.append(make("p", "message-state", "Carregando conversa…"));
  for (const run of runs) {
    const user = message("Você");
    user.content.append(make("p", "message-text", run.objective));
    messages.append(user.node);

    const agent = message("Bonsai Agent", isOpen(run) ? null : run.updated);
    if (isOpen(run) && active === run.id) {
      agent.content.append(make("p", "message-state", "O agente está trabalhando neste objetivo."));
    } else if (isOpen(run)) {
      agent.content.append(make("p", "message-state", run.reason ?? "O progresso foi salvo. Retome pelo painel de progresso."));
    } else {
      if (run.status === "blocked")
        agent.content.append(make("p", "message-state error", run.reason ?? "O agente encontrou um impedimento neste objetivo."));
      const results = run.tasks.filter(task => task.result);
      for (const task of results) {
        if (results.length > 1) agent.content.append(make("h3", "", task.objective));
        agent.content.append(make("p", "message-text", task.result));
      }
      if (run.status === "completed" && results.length === 0)
        agent.content.append(make("p", "message-state", "Objetivo concluído."));
    }
    messages.append(agent.node);
  }
  if (nearEnd) transcript.scrollTop = transcript.scrollHeight;
}

function renderPlan() {
  const run = latest();
  const execution = state.execution?.runId === run?.id ? state.execution : null;
  const key = JSON.stringify([run?.id, run?.status, execution ? true : false, execution?.stopping,
    Boolean(state.execution), state.action, run?.tasks.map(task => [task.id, task.status, task.objective])]);
  if (key !== rendered.plan) {
    rendered.plan = key;
    panel.replaceChildren();
    if (!run) {
      panel.append(byId("empty-plan").content.cloneNode(true));
      byId("progress-announcement").textContent = "";
    } else {
      const tasks = run.tasks;
      const completed = tasks.filter(task => task.status === "completed").length;
      const summary = make("div", "plan-summary");
      const label = tasks.length ? `${completed} de ${tasks.length} ${tasks.length === 1 ? "etapa concluída" : "etapas concluídas"}` :
        execution ? "Consultando Bonsai…" : run.status === "blocked" ? "Objetivo bloqueado" : "Plano pendente";
      const detail = make("p", "plan-detail");
      detail.id = "plan-detail";
      const bar = make("progress");
      bar.value = completed;
      bar.max = Math.max(1, tasks.length);
      bar.setAttribute("aria-label", "Progresso das etapas");
      summary.append(make("p", "plan-label", label), detail, bar);
      panel.append(summary);
      const steps = make("ol", "steps");
      for (const task of tasks) {
        const effective = task.status === "running" && !execution ? "paused" : task.status;
        const caption = { completed: "Concluída", running: "Em andamento", blocked: "Bloqueada", paused: "Pausada", pending: "Pendente" }[effective];
        const row = make("li", `step ${effective}`);
        const icon = make("span", "step-icon");
        icon.setAttribute("aria-hidden", "true");
        const text = make("div");
        text.append(make("strong", "", task.objective), make("small", "", caption));
        row.append(icon, text);
        steps.append(row);
      }
      panel.append(steps);
      if (execution) {
        const button = make("button", "secondary-button", execution.stopping ? "Pausando…" : "Pausar execução");
        button.type = "button";
        button.disabled = execution.stopping || state.action;
        button.addEventListener("click", () => changeExecution("pause", run.id));
        panel.append(button);
      } else if (isOpen(run)) {
        const button = make("button", "secondary-button", "Retomar objetivo");
        button.type = "button";
        button.disabled = Boolean(state.execution) || state.action;
        button.addEventListener("click", () => changeExecution("resume", run.id));
        panel.append(button);
      }
      byId("progress-announcement").textContent = label;
    }
  }
  if (run && byId("plan-detail")) {
    byId("plan-detail").textContent = execution?.stage ??
      { completed: "Objetivo concluído", blocked: "Objetivo bloqueado" }[run.status] ?? "Execução pausada";
  }
}

function render() {
  renderContextDirs();
  renderHistory();
  renderMessages();
  renderPlan();
  updateComposer();
  const mode = byId("workspace-mode");
  mode.hidden = !state.loaded;
  const count = state.contextDirs.length;
  mode.classList.toggle("experimental", count > 0);
  mode.textContent = count === 0
    ? "Sem diretórios permitidos"
    : `${count} ${count === 1 ? "diretório permitido" : "diretórios permitidos"}`;
}

async function refresh() {
  const version = ++requestVersion;
  const id = state.id;
  const [history, dirsRes, conversation] = await Promise.all([
    api("/api/conversations"),
    api("/api/context-dirs"),
    id ? api(`/api/conversations/${id}`).catch(error => error.status === 404 ? null : Promise.reject(error)) : null
  ]);
  if (version !== requestVersion) return;
  state.items = history.items;
  state.contextDirs = dirsRes.dirs ?? [];
  if (!state.olderItems.length) state.moreHistory = history.hasMore;
  state.execution = conversation?.execution ?? history.execution;
  state.loaded = true;
  state.loading = false;
  if (id && !conversation) {
    state.id = null;
    state.runs = [];
    state.olderRuns = [];
    state.moreMessages = false;
    setUrl(null, true);
    showNotice("Conversa não encontrada.");
  } else if (conversation) {
    state.runs = conversation.runs;
    if (!state.olderRuns.length) state.moreMessages = conversation.hasMore;
  }
  render();
}

function setUrl(id, replace = false) {
  const url = new URL(location.href);
  if (id) url.searchParams.set("conversa", id);
  else url.searchParams.delete("conversa");
  if (state.screen !== "chat") url.searchParams.set("tela", state.screen);
  else url.searchParams.delete("tela");
  if (url.href !== location.href) history[replace ? "replaceState" : "pushState"](null, "", url);
}

function showScreen(screen) {
  closeDrawer(false);
  const terminal = screen === "terminal";
  const services = screen === "services";
  state.screen = screen;
  document.body.dataset.screen = screen;
  byId("chat-screen").hidden = terminal || services;
  byId("progress-panel").hidden = terminal || services;
  byId("terminal-screen").hidden = !terminal;
  byId("services-screen").hidden = !services;
  for (const [id, active] of [["open-terminal", terminal], ["open-services", services]]) {
    if (active) byId(id).setAttribute("aria-current", "page");
    else byId(id).removeAttribute("aria-current");
  }
  terminalView.setVisible(terminal);
  if (services) void refreshServices();
}

function showServicesNotice(text = "", error = false) {
  const node = byId("services-notice");
  node.textContent = text;
  node.hidden = !text;
  node.classList.toggle("error", error);
}

function fillServiceConfig(config) {
  byId("llama-url").value = config.llamaUrl ?? "";
  byId("llama-model").value = config.modelName ?? "";
  byId("llama-launcher").value = config.llamaLauncherPath ?? "";
  byId("llama-arguments").value = (config.llamaArguments ?? []).join("\n");
  byId("camofox-url").value = config.camoFoxUrl ?? "";
  byId("camofox-directory").value = config.camoFoxProjectDirectory ?? "";
  byId("camofox-user").value = config.camoFoxUserId ?? "";
  byId("camofox-session").value = config.camoFoxSessionKey ?? "";
  byId("camofox-key").value = "";
  byId("camofox-key").placeholder = config.hasCamoFoxAccessKey
    ? "Chave salva; deixe vazio para manter"
    : "Nenhuma chave salva";
  byId("camofox-clear-key").checked = false;
  servicesLoaded = true;
  servicesDirty = false;
}

function renderServiceStatus(name, status) {
  const badge = byId(`${name}-status`);
  const detail = byId(`${name}-detail`);
  const owner = byId(`${name}-owner`);
  const stateName = status.online ? "online" : status.starting ? "starting" : "offline";
  badge.className = `service-status ${stateName}`;
  badge.querySelector("strong").textContent =
    status.online ? "Online" : status.starting ? "Iniciando…" : "Offline";
  detail.textContent = `${status.url} · ${status.detail}`;
  owner.textContent = status.managed
    ? `Gerenciado pelo Agent${status.pid ? ` · PID ${status.pid}` : ""}`
    : status.online ? "Processo externo" : "Não iniciado";

  const card = document.querySelector(`[data-service-card="${name}"]`);
  for (const button of card.querySelectorAll("[data-service-action]")) {
    const action = button.dataset.serviceAction;
    button.disabled = serviceBusy ||
      (action === "start" && (status.online || status.starting)) ||
      ((action === "stop" || action === "restart") && !status.managed);
    if (!status.managed && status.online && (action === "stop" || action === "restart"))
      button.title = "Por segurança, processos externos devem ser encerrados manualmente.";
    else button.removeAttribute("title");
  }
}

async function refreshServices(forceConfig = false) {
  try {
    const data = await api("/api/services");
    if (forceConfig || !servicesLoaded || !servicesDirty) fillServiceConfig(data.config);
    renderServiceStatus("llama", data.services.llama);
    renderServiceStatus("camofox", data.services.camofox);
    if (!serviceBusy && byId("services-notice").textContent === "Atualizando status…")
      showServicesNotice();
  } catch (error) {
    showServicesNotice(error.message, true);
  }
}

async function serviceAction(service, action) {
  serviceBusy = true;
  showServicesNotice(`${action === "test" ? "Testando" : "Executando ação em"} ${service}…`);
  document.querySelectorAll("[data-service-action], #save-services").forEach(button => button.disabled = true);
  try {
    await api(`/api/services/${service}/${action}`, { method: "POST" });
    showServicesNotice(action === "test" ? "Teste concluído." : "Ação enviada; atualizando status…");
    await refreshServices();
  } catch (error) {
    showServicesNotice(error.message, true);
  } finally {
    serviceBusy = false;
    await refreshServices();
    byId("save-services").disabled = false;
  }
}

async function selectConversation(id, updateUrl = true, screen = "chat") {
  showScreen(screen);
  state.id = id;
  state.runs = [];
  state.olderRuns = [];
  state.loading = Boolean(id);
  state.moreMessages = false;
  objective.value = "";
  if (updateUrl) setUrl(id);
  showNotice();
  render();
  if (!id && updateUrl && screen === "chat") objective.focus();
  try {
    await refresh();
    transcript.scrollTop = transcript.scrollHeight;
  } catch (error) {
    showNotice(error.message);
  }
}

async function loadOlderMessages() {
  const id = state.id;
  const offset = combine(state.runs, state.olderRuns).length;
  const remainingDistance = transcript.scrollHeight - transcript.scrollTop;
  try {
    const older = await api(`/api/conversations/${id}?offset=${offset}`);
    if (id !== state.id) return;
    state.olderRuns = combine(state.olderRuns, older.runs);
    state.moreMessages = older.hasMore;
    renderMessages();
    transcript.scrollTop = transcript.scrollHeight - remainingDistance;
  } catch (error) {
    showNotice(error.message);
  }
}

byId("context-form").addEventListener("submit", event => {
  event.preventDefault();
  const path = contextInput.value.trim();
  if (path) void addContextDir(path);
});

byId("more-history").addEventListener("click", async () => {
  const offset = combine(state.items, state.olderItems).length;
  try {
    const older = await api(`/api/conversations?offset=${offset}`);
    state.olderItems = combine(older.items, state.olderItems);
    state.moreHistory = older.hasMore;
    renderHistory();
  } catch (error) {
    showNotice(error.message);
  }
});

async function changeExecution(action, id) {
  state.action = true;
  render();
  try {
    await api(`/api/runs/${id}/${action}`, { method: "POST" });
    await refresh();
  } catch (error) {
    showNotice(error.message);
  } finally {
    state.action = false;
    render();
  }
}

byId("composer").addEventListener("submit", async event => {
  event.preventDefault();
  if (send.disabled) return;
  const original = objective.value;
  const id = state.id;
  state.action = true;
  showNotice();
  updateComposer();
  try {
    const response = await api(id ? `/api/conversations/${id}/messages` : "/api/conversations", {
      method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ objective: original.trim() })
    });
    if (state.id === id) {
      objective.value = "";
      if (response.id !== id) {
        state.id = response.id;
        state.runs = [];
        state.olderRuns = [];
        setUrl(state.id);
      }
    }
    await refresh();
    if (state.id === response.id) transcript.scrollTop = transcript.scrollHeight;
  } catch (error) {
    showNotice(error.message);
  } finally {
    state.action = false;
    updateComposer();
  }
});

objective.addEventListener("input", updateComposer);
objective.addEventListener("keydown", event => {
  if (event.key === "Enter" && !event.shiftKey && !event.isComposing) {
    event.preventDefault();
    if (!send.disabled) byId("composer").requestSubmit();
  }
});
byId("new-conversation").addEventListener("click", () => selectConversation(null));
byId("open-terminal").addEventListener("click", () => {
  showScreen("terminal");
  setUrl(state.id);
  byId("terminal-title").focus();
});
byId("open-services").addEventListener("click", () => {
  showScreen("services");
  setUrl(state.id);
  byId("services-title").focus();
});
byId("back-to-chat").addEventListener("click", () => {
  showScreen("chat");
  setUrl(state.id);
  objective.focus();
});
byId("back-from-services").addEventListener("click", () => {
  showScreen("chat");
  setUrl(state.id);
  objective.focus();
});

byId("services-form").addEventListener("input", () => { servicesDirty = true; });
byId("services-form").addEventListener("submit", async event => {
  event.preventDefault();
  if (serviceBusy) return;
  serviceBusy = true;
  byId("save-services").disabled = true;
  showServicesNotice("Salvando configurações…");
  try {
    const payload = {
      llamaUrl: byId("llama-url").value.trim(),
      modelName: byId("llama-model").value.trim(),
      llamaLauncherPath: byId("llama-launcher").value.trim(),
      llamaArguments: byId("llama-arguments").value.split(/\r?\n/).map(x => x.trim()).filter(Boolean),
      camoFoxUrl: byId("camofox-url").value.trim(),
      camoFoxProjectDirectory: byId("camofox-directory").value.trim(),
      camoFoxUserId: byId("camofox-user").value.trim(),
      camoFoxSessionKey: byId("camofox-session").value.trim(),
      camoFoxAccessKey: byId("camofox-key").value,
      clearCamoFoxAccessKey: byId("camofox-clear-key").checked
    };
    const response = await api("/api/services/config", {
      method: "PUT",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(payload)
    });
    fillServiceConfig(response.config);
    showServicesNotice("Configurações salvas. Os serviços não foram reiniciados.");
    await refreshServices();
  } catch (error) {
    showServicesNotice(error.message, true);
  } finally {
    serviceBusy = false;
    byId("save-services").disabled = false;
  }
});
document.querySelectorAll("[data-service-action]").forEach(button =>
  button.addEventListener("click", () => void serviceAction(button.dataset.service, button.dataset.serviceAction)));

search.addEventListener("input", renderHistory);
document.querySelectorAll("[data-suggestion]").forEach(button => button.addEventListener("click", () => {
  objective.value = button.dataset.suggestion;
  objective.focus();
  updateComposer();
}));

function closeDrawer(restoreFocus = true) {
  if (!document.body.dataset.panel) return;
  delete document.body.dataset.panel;
  byId("backdrop").hidden = true;
  drawerButton?.setAttribute("aria-expanded", "false");
  document.querySelectorAll(".workspace > [inert]").forEach(element => element.inert = false);
  if (restoreFocus) drawerButton?.focus();
  drawerButton = null;
}

document.querySelectorAll("[data-panel-toggle]").forEach(button => button.addEventListener("click", () => {
  if (drawerButton === button) return closeDrawer();
  closeDrawer(false);
  drawerButton = button;
  const panelName = button.dataset.panelToggle;
  document.body.dataset.panel = panelName;
  document.querySelectorAll(".workspace > main, .workspace > aside").forEach(element => {
    element.inert = element.id !== `${panelName}-panel`;
  });
  byId("backdrop").hidden = false;
  button.setAttribute("aria-expanded", "true");
  if (button.dataset.panelToggle === "history") search.focus();
  else {
    const heading = byId("progress-title");
    heading.tabIndex = -1;
    heading.focus();
  }
}));
byId("backdrop").addEventListener("click", () => closeDrawer());
document.querySelectorAll("[data-close-panel]").forEach(button => button.addEventListener("click", () => closeDrawer()));
window.addEventListener("keydown", event => {
  if (event.key === "Escape") closeDrawer();
});
for (const [query, name] of [["(max-width: 43rem)", "history"], ["(max-width: 64rem)", "progress"]]) {
  window.matchMedia(query).addEventListener("change", event => {
    if (!event.matches && document.body.dataset.panel === name) closeDrawer(false);
  });
}
window.addEventListener("popstate", () => {
  const id = urlConversation();
  const screen = urlScreen();
  if (id === state.id) showScreen(screen);
  else void selectConversation(id, false, screen);
});

async function poll() {
  try {
    await refresh();
    if (state.screen === "services") await refreshServices();
    if (notice.textContent === offlineNotice) showNotice();
  } catch {
    showNotice(offlineNotice);
  } finally {
    window.setTimeout(poll, state.execution ? 950 : 3000);
  }
}

state.loading = Boolean(state.id);
showScreen(state.screen);
render();
poll();
