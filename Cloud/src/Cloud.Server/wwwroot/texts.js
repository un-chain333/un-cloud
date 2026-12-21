"use strict";
// The Texts tab: save a note or a link for the computer, copy what is already there.
window.cloudTexts = (() => {
  const $ = id => document.getElementById(id);
  const limit = 4000;

  function fail(message) {
    $("error").textContent = message;
    $("error").hidden = !message;
  }

  function node(tag, className, text) {
    const element = document.createElement(tag);
    if (className) element.className = className;
    if (text !== undefined) element.textContent = text;
    return element;
  }

  async function call(url, options) {
    const response = await fetch(url, options);
    if (!response.ok && response.status !== 404) {
      throw new Error((await response.json().catch(() => ({}))).error || "The request failed.");
    }
    return response;
  }

  async function load() {
    try {
      const response = await call("/api/texts");
      render(await response.json());
    } catch (error) {
      fail(error.message);
    }
  }

  // The clipboard API needs a trusted connection, which a local certificate may not give.
  async function copy(text) {
    try {
      await navigator.clipboard.writeText(text);
      return true;
    } catch {
      const area = node("textarea");
      area.value = text;
      area.style.cssText = "position:fixed;opacity:0";
      document.body.append(area);
      area.select();
      const done = document.execCommand("copy");
      area.remove();
      return done;
    }
  }

  function safeLink(text) {
    try {
      const url = new URL(text);
      return url.protocol === "https:" || url.protocol === "http:" ? url.href : null;
    } catch {
      return null;
    }
  }

  function render(items) {
    $("texts-empty").hidden = items.length > 0;
    $("text-list").replaceChildren(...items.map(item => {
      const body = node("div", "body");
      const href = item.kind === "Link" ? safeLink(item.content) : null;
      if (href) {
        const link = node("a", "", item.content);
        link.href = href;
        link.target = "_blank";
        link.rel = "noopener noreferrer";
        body.append(link);
      } else {
        body.textContent = item.content;
      }

      const row = node("div", "row");
      row.append(node("small", "", `${item.from} · ${new Date(item.added).toLocaleString()}`));
      const copyButton = node("button", "", "Copy");
      copyButton.type = "button";
      copyButton.addEventListener("click", async () => {
        copyButton.textContent = (await copy(item.content)) ? "Copied" : "Press and hold to copy";
        setTimeout(() => { copyButton.textContent = "Copy"; }, 1500);
      });
      row.append(copyButton);
      if (item.mine) {
        const remove = node("button", "danger", "Delete");
        remove.type = "button";
        remove.addEventListener("click", async () => {
          try { fail(""); await call("/api/texts/" + item.id, { method: "DELETE" }); await load(); }
          catch (error) { fail(error.message); }
        });
        row.append(remove);
      }
      const li = node("li");
      li.append(body, row);
      return li;
    }));
  }

  $("text-input").addEventListener("input", () => {
    const length = $("text-input").value.length;
    $("text-count").textContent = length > limit * 0.8 ? `${length}/${limit}` : "";
  });
  $("text-form").addEventListener("submit", async event => {
    event.preventDefault();
    const content = $("text-input").value.trim();
    if (!content) return;
    const button = event.submitter;
    button.disabled = true;
    try {
      fail("");
      await call("/api/texts", {
        method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ content }),
      });
      $("text-input").value = "";
      $("text-count").textContent = "";
      await load();
    } catch (error) {
      fail(error.message);
    } finally {
      button.disabled = false;
    }
  });
  $("text-input").maxLength = limit;

  return { load };
})();
