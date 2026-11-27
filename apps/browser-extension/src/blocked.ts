const params = new URLSearchParams(location.search);
const reason = params.get("reason") ?? "This site is blocked during your focus session.";
const ruleId = params.get("ruleId") ?? "unknown";
const attemptedUrl = params.get("url");
const session = params.get("session") ?? "Focus session";
const endsAt = params.get("endsAt");

document.getElementById("reason")!.textContent = reason;
document.getElementById("session")!.textContent = session;
if (attemptedUrl) {
  try { document.getElementById("site")!.textContent = new URL(attemptedUrl).hostname; } catch { /* keep fallback */ }
} else {
  void chrome.storage.session.get(`focusForgeBlocked:${ruleId}`).then((stored) => {
    const domain = stored[`focusForgeBlocked:${ruleId}`];
    if (typeof domain === "string") document.getElementById("site")!.textContent = domain;
  });
}
const remaining = document.getElementById("remaining")!;
function updateRemaining(): void {
  if (!endsAt) { remaining.textContent = "Protection remains active"; return; }
  const seconds = Math.max(0, Math.ceil((new Date(endsAt).getTime() - Date.now()) / 1000));
  remaining.textContent = `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, "0")} remaining`;
}
updateRemaining();
window.setInterval(updateRemaining, 1000);
document.getElementById("close")!.addEventListener("click", () => {
  window.close();
  window.setTimeout(() => {
    if (!window.closed) {
      if (history.length > 1) history.back();
      else location.href = "about:blank";
    }
  }, 150);
});
