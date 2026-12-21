"use strict";
(() => {
  const $ = id => document.getElementById(id);
  const views = ["loading", "unpaired", "confirm", "pending", "disconnected", "devices", "files", "texts"];
  let tab = "devices";
  let token = new URLSearchParams(location.hash.slice(1)).get("pair");
  // Remove the one-time token from the address bar and history at once.
  if (location.hash) history.replaceState(null, "", location.pathname);

  let devices = [];
  let hub = null;
  let timer = 0;

  function show(name) {
    for (const view of views) $("view-" + view).hidden = view !== name;
    $("tabs").hidden = !["devices", "files", "texts"].includes(name);
    if ($("tabs").hidden) { $("details").close(); $("file-dialog").close(); }
  }

  function fail(message) {
    $("error").textContent = message;
    $("error").hidden = !message;
  }

  const post = (url, body) => fetch(url, {
    method: "POST",
    headers: body ? { "Content-Type": "application/json" } : {},
    body: body && JSON.stringify(body),
  });

  function suggestedName() {
    const agent = navigator.userAgent;
    if (/iPhone/.test(agent)) return "iPhone";
    if (/iPad/.test(agent)) return "iPad";
    const model = agent.match(/Android [^;]+; ([^;)]+)/);
    if (model && model[1] !== "K") return model[1];
    return /Android/.test(agent) ? "Android phone" : "Computer";
  }

  async function refresh() {
    clearTimeout(timer);
    try {
      const response = await fetch("/api/me");
      fail("");
      if (response.status === 401) {
        await stopHub();
        $("details").close();
        show(token ? "confirm" : "unpaired");
        return;
      }
      const me = await response.json();
      if (me.state === "pending") {
        $("code").textContent = me.code;
        show("pending");
        timer = setTimeout(refresh, 1500);
      } else if (me.state === "disconnected") {
        await stopHub();
        $("details").close();
        show("disconnected");
      } else {
        await startHub();
        await loadDevices();
        show(tab);
        if (tab === "files") cloudFiles.load();
        if (tab === "texts") cloudTexts.load();
      }
    } catch {
      fail("The computer is not reachable. Retrying…");
      timer = setTimeout(refresh, 3000);
    }
  }

  async function loadDevices() {
    const response = await fetch("/api/devices");
    if (!response.ok) throw new Error("list failed");
    devices = await response.json();
    render();
  }

  function element(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text !== undefined) node.textContent = text;
    return node;
  }

  function render() {
    const query = $("search").value.trim().toLowerCase();
    const matching = devices.filter(d =>
      [d.name, d.systemName, d.os, d.ip, d.status].some(v => v.toLowerCase().includes(query)));
    $("count").textContent = devices.length;
    $("empty").hidden = matching.length > 0;
    $("list").replaceChildren(...matching.map(device => {
      const button = element("button");
      const what = element("span", "what");
      what.append(element("strong", "", device.name), element("small", "", `${device.os} · ${device.ip}`));
      button.append(
        element("span", "icon kind-" + device.kind), what,
        element("span", "status " + device.status, device.status),
        element("span", "icon info-icon"));
      button.addEventListener("click", () => openDetails(device));
      const item = element("li");
      item.append(button);
      return item;
    }));
  }

  function openDetails(device) {
    $("details-title").textContent = device.name;
    const rows = [
      ["System name", device.systemName], ["Type", device.kind], ["Operating system", device.os],
      ["IP address", device.ip], ["Status", device.status],
      ["Last activity", new Date(device.lastActivity).toLocaleString()],
    ];
    $("details-list").replaceChildren(...rows.flatMap(([k, v]) => [element("dt", "", k), element("dd", "", v)]));
    $("details").showModal();
  }

  async function startHub() {
    if (hub) return;
    const connection = new signalR.HubConnectionBuilder().withUrl("/hubs/cloud").build();
    connection.on("devicesChanged", () => loadDevices().catch(refresh));
    connection.onclose(() => {
      if (hub !== connection) return;
      hub = null;
      $("live").hidden = false;
      timer = setTimeout(refresh, 1000);
    });
    connection.on("filesChanged", () => { if (tab === "files") cloudFiles.load(); });
    connection.on("textsChanged", () => { if (tab === "texts") cloudTexts.load(); });
    hub = connection;
    try {
      await connection.start();
      $("live").hidden = true;
    } catch (error) {
      hub = null;
      throw error;
    }
  }

  async function stopHub() {
    const connection = hub;
    hub = null;
    if (connection) await connection.stop();
  }

  for (const name of ["devices", "files", "texts"]) {
    $("tab-" + name).addEventListener("click", () => {
      tab = name;
      for (const other of ["devices", "files", "texts"]) $("tab-" + other).toggleAttribute("aria-current", other === name);
      show(name);
      if (name === "files") cloudFiles.load();
      if (name === "texts") cloudTexts.load();
    });
  }
  $("name").value = suggestedName();
  $("search").addEventListener("input", render);
  $("reconnect").addEventListener("click", async () => { await post("/api/reconnect").catch(() => {}); refresh(); });
  $("pair-form").addEventListener("submit", async event => {
    event.preventDefault();
    const button = event.submitter;
    button.disabled = true;
    try {
      const response = await post("/api/pair", { token, name: $("name").value });
      if (response.ok) {
        token = null;
        await refresh();
      } else {
        token = null;
        show("unpaired");
        fail(response.status === 401
          ? "This link has expired or was already used. Create a new one on the computer."
          : "Too many attempts. Wait a minute and create a new link.");
      }
    } catch {
      fail("The computer is not reachable.");
    } finally {
      button.disabled = false;
    }
  });

  // A link opened in an already loaded tab only changes the fragment.
  addEventListener("hashchange", () => location.reload());
  document.addEventListener("visibilitychange", () => { if (!document.hidden) refresh(); });
  refresh();
})();
