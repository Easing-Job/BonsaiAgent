const terminalView = (() => {
  const buttons = [...document.querySelectorAll("[data-log-source]")];
  const panel = document.getElementById("terminal-log");
  const status = document.getElementById("terminal-status");
  const output = document.getElementById("terminal-output");
  const retry = document.getElementById("terminal-retry");
  const rows = [];
  let visible = false;
  let selected = "bonsai";
  let request = null;

  function disconnect() {
    request?.abort();
    request = null;
    rows.length = 0;
    output.textContent = "";
    status.textContent = "";
    status.classList.remove("live");
    retry.hidden = true;
  }

  function update(data) {
    if (data.state) {
      status.classList.toggle("live", data.state === "live");
      status.textContent = data.state === "live" ? "Ao vivo · exibindo novas linhas" : data.message;
    }
    if (data.lines?.length) {
      const follow = output.scrollHeight - output.scrollTop - output.clientHeight < 36;
      for (const line of data.lines)
        rows.push(line.replace(/\x1B\[[0-?]*[ -/]*[@-~]/g, ""));
      if (rows.length > 200) rows.splice(0, rows.length - 200);
      output.textContent = rows.join("\n");
      if (follow) output.scrollTop = output.scrollHeight;
    }
  }

  async function read(controller, source) {
    try {
      const response = await fetch(`/api/terminal/${source}`, { signal: controller.signal });
      if (!response.ok || !response.body) throw new Error();
      const decoder = new TextDecoder();
      const reader = response.body.getReader();
      let text = "";
      try {
        while (request === controller) {
          const { value, done } = await reader.read();
          if (done || request !== controller) break;
          text += decoder.decode(value, { stream: true });
          const packets = text.split("\n");
          text = packets.pop();
          if (text.length > 128 * 1024) throw new Error();
          for (const packet of packets) if (packet) update(JSON.parse(packet));
        }
      } finally {
        reader.releaseLock();
      }
      if (request === controller) throw new Error();
    } catch {
      if (request !== controller) return;
      controller.abort();
      request = null;
      status.classList.remove("live");
      status.textContent = "A transmissão foi interrompida.";
      retry.hidden = false;
    }
  }

  function connect() {
    disconnect();
    if (!visible || document.hidden) return;
    const controller = new AbortController();
    request = controller;
    status.textContent = "Conectando ao log…";
    void read(controller, selected);
  }

  function select(button) {
    if (selected === button.dataset.logSource) return;
    selected = button.dataset.logSource;
    for (const tab of buttons) {
      const active = tab === button;
      tab.tabIndex = active ? 0 : -1;
      tab.setAttribute("aria-selected", String(active));
    }
    panel.setAttribute("aria-labelledby", button.id);
    connect();
  }

  buttons.forEach((button, index) => {
    button.addEventListener("click", () => select(button));
    button.addEventListener("keydown", event => {
      const target = { ArrowLeft: index - 1, ArrowRight: index + 1, Home: 0, End: buttons.length - 1 }[event.key];
      if (target === undefined) return;
      event.preventDefault();
      const next = buttons[(target + buttons.length) % buttons.length];
      select(next);
      next.focus();
    });
  });
  retry.addEventListener("click", connect);
  document.addEventListener("visibilitychange", () => {
    if (document.hidden) disconnect();
    else if (visible) connect();
  });
  window.addEventListener("pagehide", disconnect);
  window.addEventListener("pageshow", () => { if (visible && !request) connect(); });

  return {
    setVisible(value) {
      if (value === visible) return;
      visible = value;
      if (visible) connect();
      else disconnect();
    }
  };
})();
