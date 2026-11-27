/// <reference path="./types.ts" />

async function render(): Promise<void> {
  const stored = await chrome.storage.local.get("focusForgeState");
  const state = stored.focusForgeState as ExtensionState | undefined;
  const status = document.getElementById("status")!;
  status.textContent = state?.connected ? "Connected" : "Service unavailable";
  status.className = state?.connected ? "connected" : "disconnected";
  document.getElementById("sync")!.textContent = state?.lastSyncUtc
    ? `Last sync ${new Date(state.lastSyncUtc).toLocaleTimeString()}`
    : "Not synchronized";
  const policy = state?.policy?.youTube;
  const mode = policy ? (typeof policy.policy === "number" ? ["Off", "Strict", "Guided"][policy.policy] : policy.policy) : "Unknown";
  document.getElementById("mode")!.textContent = `YouTube: ${mode}`;
}

document.getElementById("refresh")!.addEventListener("click", () => {
  void chrome.runtime.sendMessage({ type: "syncPolicy" }).then(render);
});
void render();

