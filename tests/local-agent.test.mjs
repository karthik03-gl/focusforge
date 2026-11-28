import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import test from "node:test";
import { createAgentServer } from "../apps/local-agent/server.mjs";

async function startTestAgent() {
  const tempDir = fs.mkdtempSync(path.join(os.tmpdir(), "focusforge-agent-test-"));
  const agent = createAgentServer({
    dataDirectory: tempDir,
    disableProcessMonitor: true,
    disableNetworkUpdates: true,
    requireExistingExe: false,
  });
  const addr = await agent.start(0, "127.0.0.1");
  const baseUrl = `http://127.0.0.1:${addr.port}`;
  return {
    baseUrl,
    tempDir,
    agent,
    async request(operation, payload = null) {
      const res = await fetch(`${baseUrl}/api/request`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ version: 1, operation, payload }),
      });
      return { status: res.status, json: await res.json() };
    },
    async cleanup() {
      await agent.shutdown();
      fs.rmSync(tempDir, { recursive: true, force: true });
    },
  };
}

test("local-agent supports full rules, categories, YouTube, schedules, sessions, and Locked Mode", async () => {
  const ctx = await startTestAgent();
  try {
    // 1. Health check
    const health = await ctx.request("health.get");
    assert.equal(health.status, 200);
    assert.equal(health.json.success, true);
    assert.equal(health.json.data.status, "healthy");

    // 2. Application rules (block, allow, system guard, remove)
    const sysBlocked = await ctx.request("applicationRule.upsert", {
      executablePath: "C:\\Windows\\System32\\notepad.exe",
      action: "block",
    });
    assert.equal(sysBlocked.json.success, false);

    const addBlock = await ctx.request("applicationRule.upsert", {
      executablePath: "C:\\Games\\Arcade\\game.exe",
      action: "block",
    });
    assert.equal(addBlock.json.success, true);
    assert.ok(addBlock.json.data.ruleId);

    const addAllow = await ctx.request("applicationRule.upsert", {
      executablePath: "C:\\Tools\\Editor.exe",
      action: "allow",
    });
    assert.equal(addAllow.json.success, true);

    // 3. Website rules, categories, and blocklist import
    const webAdd = await ctx.request("websiteRule.upsert", {
      kind: "domain",
      value: "distract.example",
      action: "block",
      category: "Custom",
    });
    assert.equal(webAdd.json.success, true);

    const catOn = await ctx.request("category.set", { category: "social", enabled: true });
    assert.equal(catOn.json.success, true);

    const imported = await ctx.request("blocklist.import", {
      name: "MyList",
      content: "0.0.0.0 one.example\n127.0.0.1 localhost\ntwo.example",
      action: "block",
    });
    assert.equal(imported.json.data.imported, 2);

    // 4. YouTube Study Mode + flags + allowances
    const ytSet = await ctx.request("youtube.setPolicy", {
      policy: "strict",
      viewingLimitMinutes: 30,
      hideHome: true,
      hideRecommendations: true,
      hideComments: false,
      disableAutoplay: true,
    });
    assert.equal(ytSet.json.success, true);

    const ytAllow = await ctx.request("youtube.addAllowance", { kind: "video", contentId: "dQw4w9WgXcQ" });
    assert.equal(ytAllow.json.success, true);
    assert.equal((await ctx.request("youtube.addAllowance", {
      kind: "playlist",
      contentId: "https://www.youtube.com/playlist?list=PL123_test",
    })).json.success, true);
    assert.equal((await ctx.request("youtube.addAllowance", {
      kind: "channel",
      contentId: "https://www.youtube.com/@StudyChannel",
    })).json.success, true);

    // 5. Schedules
    const sched = await ctx.request("schedule.upsert", {
      name: "Morning Focus",
      timeZoneId: "UTC",
      daysOfWeekMask: 62,
      startMinuteOfDay: 540,
      durationMinutes: 60,
      locked: false,
    });
    assert.equal(sched.json.success, true);

    // 6. Extension endpoints
    const extPolicyRes = await fetch(`${ctx.baseUrl}/api/extension/policy`);
    const extPolicy = await extPolicyRes.json();
    assert.equal(extPolicy.success, true);
    assert.equal(extPolicy.data.sessionActive, false);
    assert.equal(extPolicy.data.youTube.policy, "strict");
    assert.equal(extPolicy.data.youTube.hideComments, false);
    assert.deepEqual(extPolicy.data.youTube.allowedVideoIds, ["dQw4w9WgXcQ"]);
    assert.deepEqual(extPolicy.data.youTube.allowedPlaylistIds, ["PL123_test"]);
    assert.deepEqual(extPolicy.data.youTube.allowedChannelIds, ["@studychannel"]);

    const extBlockRes = await fetch(`${ctx.baseUrl}/api/extension/record-blocked`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ domain: "reddit.com", ruleId: null }),
    });
    assert.equal((await extBlockRes.json()).success, true);

    const extUsageRes = await fetch(`${ctx.baseUrl}/api/extension/record-usage`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ domain: "docs.example", activeSeconds: 30 }),
    });
    assert.equal((await extUsageRes.json()).success, true);

    // 7. 24/7 protection toggle
    const alwaysOn = await ctx.request("protection.setAlwaysOn", { enabled: true });
    assert.equal(alwaysOn.json.success, true);
    const extPolicyActive = await (await fetch(`${ctx.baseUrl}/api/extension/policy`)).json();
    assert.equal(extPolicyActive.data.sessionActive, true);
    await ctx.request("protection.setAlwaysOn", { enabled: false });

    // 8. Unlocked session start & stop
    const startUnlocked = await ctx.request("session.start", {
      name: "Deep Work",
      durationMinutes: 25,
      locked: false,
      preset: "Deep Work",
      goal: "Finish tests",
      focusMinutes: 0,
      breakMinutes: 0,
    });
    assert.equal(startUnlocked.json.success, true);

    const stopUnlocked = await ctx.request("session.stop");
    assert.equal(stopUnlocked.json.success, true);

    // 9. Locked Mode blocks mutations and stopping
    const startLocked = await ctx.request("session.start", {
      name: "Locked Sprint",
      durationMinutes: 25,
      locked: true,
    });
    assert.equal(startLocked.json.success, true);

    const stopLocked = await ctx.request("session.stop");
    assert.equal(stopLocked.json.success, false);
    assert.match(stopLocked.json.error, /Locked/i);

    const mutateLocked = await ctx.request("websiteRule.upsert", {
      kind: "domain",
      value: "blocked-during-lock.example",
      action: "block",
    });
    assert.equal(mutateLocked.json.success, false);
    assert.match(mutateLocked.json.error, /Locked Mode/i);

    const stopAgentLocked = await ctx.request("agent.stop");
    assert.equal(stopAgentLocked.json.success, false);

    // 10. Details & recent attempts reflect everything
    const details = await ctx.request("policy.getDetails");
    assert.equal(details.json.success, true);
    assert.equal(details.json.data.rules.length, 2);
    assert.equal(details.json.data.schedules.length, 1);
    assert.equal(details.json.data.extension.connected, true);
    assert.equal(details.json.data.analytics.websiteBlocks, 1);
    assert.equal(details.json.data.analytics.websiteUsageSeconds, 30);
    assert.equal(details.json.data.history.length, 1);
  } finally {
    await ctx.cleanup();
  }
});
