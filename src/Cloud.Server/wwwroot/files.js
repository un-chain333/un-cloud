"use strict";
// The Files tab: browse, upload, download, create folders, rename and move.
window.cloudFiles = (() => {
  const $ = id => document.getElementById(id);
  let folder = "";
  let selected = null;

  function fail(message) {
    $("error").textContent = message;
    $("error").hidden = !message;
  }

  async function call(url, body) {
    const response = await fetch(url, body && {
      method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(body),
    });
    if (!response.ok) throw new Error((await response.json().catch(() => ({}))).error || "The request failed.");
    return response.json();
  }

  async function run(action) {
    try {
      fail("");
      await action();
      await load();
    } catch (error) {
      fail(error.message);
    }
  }

  async function load() {
    try {
      let entries;
      try {
        entries = await call("/api/files?path=" + encodeURIComponent(folder));
      } catch (error) {
        if (!folder) throw error;
        folder = "";  // The open folder was moved or deleted.
        entries = await call("/api/files?path=");
      }
      render(entries);
    } catch (error) {
      fail(error.message);
    }
  }

  function node(tag, className, text) {
    const element = document.createElement(tag);
    if (className) element.className = className;
    if (text !== undefined) element.textContent = text;
    return element;
  }

  function size(bytes) {
    const units = ["B", "KB", "MB", "GB", "TB"];
    let unit = 0;
    while (bytes >= 1024 && unit < units.length - 1) { bytes /= 1024; unit++; }
    return `${unit ? bytes.toFixed(1) : bytes} ${units[unit]}`;
  }

  function crumb(name, path) {
    const button = node("button", "", name);
    button.type = "button";
    button.addEventListener("click", () => { folder = path; load(); });
    return button;
  }

  function render(entries) {
    const parts = folder ? folder.split("/") : [];
    $("crumbs").replaceChildren(crumb("un-cloud", ""),
      ...parts.map((part, i) => crumb("/ " + part, parts.slice(0, i + 1).join("/"))));
    $("files-empty").hidden = entries.length > 0;
    $("file-list").replaceChildren(...entries.map(entry => {
      const open = node("button");
      const what = node("span", "what");
      what.append(node("strong", "", entry.name),
        node("small", "", (entry.isFolder ? "Folder" : size(entry.size)) + " · " + new Date(entry.added).toLocaleDateString()));
      open.append(node("span", "icon " + (entry.isFolder ? "folder-icon" : "file-icon")), what);
      const more = node("span", "icon info-icon");
      open.append(more);
      open.addEventListener("click", event => {
        // A folder opens; its info mark shows the actions instead.
        if (entry.isFolder && event.target !== more) { folder = entry.path; load(); }
        else actions(entry);
      });
      const item = node("li");
      item.append(open);
      return item;
    }));
  }

  async function actions(entry) {
    selected = entry;
    $("file-title").textContent = entry.name;
    $("download").hidden = entry.isFolder;
    $("download").href = "/api/files/content?path=" + encodeURIComponent(entry.path);
    try {
      const folders = await call("/api/files/folders");
      $("move-to").replaceChildren(...folders
        .filter(path => path !== entry.path && !path.startsWith(entry.path + "/"))
        .map(path => new Option(path || "un-cloud", path)));
      $("file-dialog").showModal();
    } catch (error) {
      fail(error.message);
    }
  }

  function send(file, label) {
    return new Promise((resolve, reject) => {
      const request = new XMLHttpRequest();
      request.open("PUT", `/api/files/content?folder=${encodeURIComponent(folder)}&name=${encodeURIComponent(file.name)}`);
      request.upload.onprogress = e => {
        if (e.lengthComputable) $("progress").textContent = `${label}: ${Math.floor(e.loaded / e.total * 100)}%`;
      };
      request.onload = () => request.status === 200 ? resolve() : reject(new Error(`Could not upload ${file.name}.`));
      request.onerror = () => reject(new Error(`Connection lost while uploading ${file.name}.`));
      request.send(file);
    });
  }

  $("upload").addEventListener("click", () => $("picker").click());
  $("picker").addEventListener("change", () => run(async () => {
    const files = [...$("picker").files];
    $("progress").hidden = false;
    $("upload").disabled = true;
    try {
      for (const [i, file] of files.entries()) await send(file, `${i + 1}/${files.length} ${file.name}`);
    } finally {
      $("progress").hidden = true;
      $("upload").disabled = false;
      $("picker").value = "";
    }
  }));
  $("new-folder").addEventListener("click", () => {
    const name = prompt("Folder name");
    if (name) run(() => call("/api/files/folder", { folder, name: name.trim() }));
  });
  $("rename").addEventListener("click", () => {
    const name = prompt("New name", selected.name);
    $("file-dialog").close();
    if (name) run(() => call("/api/files/rename", { path: selected.path, name: name.trim() }));
  });
  $("move").addEventListener("click", () => {
    $("file-dialog").close();
    run(() => call("/api/files/move", { path: selected.path, folder: $("move-to").value }));
  });
  $("download").addEventListener("click", () => $("file-dialog").close());

  return { load };
})();
