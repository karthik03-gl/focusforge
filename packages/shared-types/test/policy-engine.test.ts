import assert from "node:assert/strict";
import test from "node:test";
import {
  decideApplication,
  decideWebsite,
  type PolicySnapshot,
} from "../src/index.ts";

const policy: PolicySnapshot = {
  revision: 1,
  sessionActive: true,
  websiteRules: [
    { id: "reddit", kind: "domain", value: "reddit.com", action: "block", enabled: true },
    { id: "allowed", kind: "url-prefix", value: "https://reddit.com/r/learn/", action: "allow", enabled: true },
    { id: "shorts", kind: "wildcard", value: "https://www.youtube.com/shorts/*", action: "block", enabled: true },
  ],
  applicationRules: [
    { id: "game", executablePath: "C:\\Games\\Arcade\\game.exe", action: "block", enabled: true },
    { id: "work", executablePath: "C:\\Games\\Arcade\\work.exe", action: "allow", enabled: true },
  ],
};

test("domain rules include subdomains but reject deceptive suffixes", () => {
  assert.equal(decideWebsite("https://old.reddit.com/r/all", policy).action, "block");
  assert.equal(decideWebsite("https://notreddit.com", policy).action, "allow");
});

test("an explicit URL exception has priority over a domain block", () => {
  const decision = decideWebsite("https://reddit.com/r/learn/topic", policy);
  assert.equal(decision.action, "allow");
  assert.equal(decision.ruleId, "allowed");
});

test("wildcard rules match a YouTube Shorts path", () => {
  assert.equal(decideWebsite("https://www.youtube.com/shorts/abc", policy).action, "block");
  assert.equal(decideWebsite("https://www.youtube.com/watch?v=abc", policy).action, "allow");
});

test("application rules require an exact normalized executable path", () => {
  assert.equal(decideApplication("c:/games/arcade/GAME.exe", policy).action, "block");
  assert.equal(decideApplication("C:\\Other\\game.exe", policy).action, "allow");
  assert.equal(decideApplication("C:\\Games\\Arcade\\game.exe.bak", policy).action, "allow");
});

test("system exclusions and inactive sessions always allow", () => {
  assert.equal(decideApplication("C:\\Games\\Arcade\\game.exe", policy, () => true).action, "allow");
  assert.equal(decideWebsite("https://reddit.com", { ...policy, sessionActive: false }).action, "allow");
});

test("malformed and non-web URLs fail open", () => {
  assert.equal(decideWebsite("not a url", policy).action, "allow");
  assert.equal(decideWebsite("chrome://settings", policy).action, "allow");
});

