import assert from "node:assert/strict";
import test from "node:test";
import { normalizeYouTubeAllowance } from "../apps/desktop-ui/src/youtube.ts";

test("normalizes common YouTube video links", () => {
  assert.equal(normalizeYouTubeAllowance("video", "https://www.youtube.com/watch?v=dQw4w9WgXcQ&t=10"), "dQw4w9WgXcQ");
  assert.equal(normalizeYouTubeAllowance("video", "https://youtu.be/dQw4w9WgXcQ?si=test"), "dQw4w9WgXcQ");
  assert.equal(normalizeYouTubeAllowance("video", "youtube.com/shorts/dQw4w9WgXcQ"), "dQw4w9WgXcQ");
});

test("normalizes YouTube playlist links", () => {
  assert.equal(normalizeYouTubeAllowance("playlist", "https://www.youtube.com/playlist?list=PL123_test"), "PL123_test");
  assert.equal(normalizeYouTubeAllowance("playlist", "https://www.youtube.com/watch?v=abc&list=PL123_test"), "PL123_test");
});

test("normalizes YouTube channel links and handles", () => {
  assert.equal(normalizeYouTubeAllowance("channel", "https://www.youtube.com/channel/UC123_test"), "UC123_test");
  assert.equal(normalizeYouTubeAllowance("channel", "https://www.youtube.com/@StudyChannel"), "@studychannel");
  assert.equal(normalizeYouTubeAllowance("channel", "@StudyChannel"), "@studychannel");
});

test("rejects a link that does not match the selected allowance kind", () => {
  assert.throws(
    () => normalizeYouTubeAllowance("playlist", "https://www.youtube.com/watch?v=dQw4w9WgXcQ"),
    /playlist ID/,
  );
});
