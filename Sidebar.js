(() => {
  if (window !== window.top || location.origin !== __ORIGIN__) return;
  const settings = () => window.chrome.webview.postMessage("homedesk.settings");
  window.addEventListener("keydown", e => {
    if (e.isTrusted && e.ctrlKey && e.code === "Comma" && !e.repeat) {
      e.preventDefault();
      settings();
    }
  }, true);
  function attach() {
    const app = document.querySelector("home-assistant")?.shadowRoot;
    const main = app?.querySelector("home-assistant-main")?.shadowRoot;
    const side = main?.querySelector("ha-sidebar");
    const root = side?.shadowRoot;
    if (!root) return;
    let button = root.getElementById("homedesk-settings");
    if (!button) {
      const anchor = root.querySelector(".configuration, .notifications");
      const list = root.querySelector(".panels-list");
      if (!anchor && !list) return;
      button = document.createElement("button");
      button.id = "homedesk-settings";
      button.type = "button";
      button.title = "Configurar HomeDesk (Ctrl + ,)";
      button.setAttribute("aria-label", "Configuración de HomeDesk");
      button.style.cssText = "display:flex;align-items:center;gap:16px;padding:0 16px;min-height:48px;width:100%;box-sizing:border-box;border:0;border-radius:12px;background:transparent;color:var(--sidebar-text-color,currentColor);font:inherit;font-size:14px;cursor:pointer";
      const icon = document.createElement("ha-icon");
      icon.setAttribute("icon","mdi:monitor-dashboard");
      icon.style.color = "var(--sidebar-icon-color,currentColor)";
      const label = document.createElement("span");
      label.textContent = "HomeDesk";
      button.append(icon,label);
      button.onmouseenter = () => button.style.background = "var(--secondary-background-color)";
      button.onmouseleave = () => button.style.background = "transparent";
      button.onclick = e => {e.stopPropagation();settings();};
      if (anchor) anchor.before(button); else list.append(button);
    }
    const collapsed = side.getBoundingClientRect().width < 140;
    if (button.lastElementChild.hidden !== collapsed) button.lastElementChild.hidden = collapsed;
  }
  document.addEventListener("DOMContentLoaded", attach, {once:true});
  window.setInterval(() => {if (!document.hidden) attach();}, 1500);
})();