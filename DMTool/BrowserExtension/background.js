const APP = "http://127.0.0.1:47821";
const MENU = "send";

function post(path, type, body, timeout) {
  return fetch(`${APP}/${path}`, {
    method: "POST",
    headers: type ? { "Content-Type": type } : {},
    body,
    signal: AbortSignal.timeout(timeout)
  });
}

// Den Menüeintrag nur anbieten, solange DM Tool läuft
async function refreshMenu() {
  let running = false;
  try {
    running = (await post("ping", null, null, 1500)).ok;
  } catch { /* läuft nicht */ }
  try {
    await chrome.contextMenus.update(MENU, { visible: running });
  } catch { /* Menü noch nicht angelegt */ }
  return running;
}

// Der Browser kennt Anmeldung und Cookies der Seite. Darf er das Bild nicht lesen, lädt DM Tool es selbst.
async function readImage(url) {
  try {
    const response = await fetch(url, { signal: AbortSignal.timeout(15000) });
    const blob = await response.blob();
    return response.ok && blob.type.startsWith("image/") && blob.type !== "image/svg+xml" ? blob : null;
  } catch {
    return null;
  }
}

async function send(url, page) {
  const image = await readImage(url);
  if (image && (await post("image", image.type, image, 30000)).ok) return true;
  return (await post("link", "application/json", JSON.stringify({ url, page }), 30000)).ok;
}

async function report(ok, text) {
  await chrome.action.setBadgeBackgroundColor({ color: ok ? "#4f7d4f" : "#a33c32" });
  await chrome.action.setBadgeText({ text: ok ? "OK" : "!" });
  await chrome.action.setTitle({ title: text });
  setTimeout(() => chrome.action.setBadgeText({ text: "" }), ok ? 2000 : 8000);
}

async function onClicked(info) {
  try {
    const ok = await send(info.srcUrl, info.frameUrl ?? info.pageUrl);
    await report(ok, ok ? "Bild gesendet" : "Dieses Bild ließ sich nicht lesen. „Bild kopieren“ und Strg+Alt+V hilft meistens.");
  } catch {
    await report(false, "DM Tool antwortet nicht. Läuft es?");
    await refreshMenu();
  }
}

chrome.runtime.onInstalled.addListener(async () => {
  await chrome.contextMenus.removeAll();
  chrome.contextMenus.create({ id: MENU, title: "Sende an DM-Tool", contexts: ["image"], visible: false }, refreshMenu);
  await chrome.alarms.create("refresh", { periodInMinutes: 0.5 });
});
chrome.runtime.onStartup.addListener(async () => {
  await chrome.alarms.create("refresh", { periodInMinutes: 0.5 });
  await refreshMenu();
});
chrome.contextMenus.onClicked.addListener(onClicked);
chrome.alarms.onAlarm.addListener(refreshMenu);
chrome.tabs.onActivated.addListener(refreshMenu);
chrome.windows.onFocusChanged.addListener(refreshMenu);
chrome.tabs.onUpdated.addListener((_, change) => { if (change.status === "complete") refreshMenu(); });
