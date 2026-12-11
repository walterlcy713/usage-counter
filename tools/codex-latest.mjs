// Independent reference for `UsageCounter.Probe --codex-once`: scans every Codex rollout fully,
// forward, and prints the greatest-timestamp qualifying token_count as one JSON line.
//
//   node tools/codex-latest.mjs [codexHome]

import { createReadStream, existsSync, readdirSync } from "node:fs";
import { homedir } from "node:os";
import { join } from "node:path";
import { createInterface } from "node:readline";

const home = process.argv[2] || process.env.CODEX_HOME || join(homedir(), ".codex");

function rollouts(dir, recursive) {
  if (!existsSync(dir)) return [];
  const out = [];
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    const path = join(dir, entry.name);
    if (entry.isDirectory()) {
      if (recursive) out.push(...rollouts(path, true));
    } else if (entry.isFile() && entry.name.startsWith("rollout-") && entry.name.endsWith(".jsonl")) {
      out.push(path);
    }
  }
  return out;
}

function idFor(minutes) {
  if (Math.abs(minutes - 300) <= 15) return "five_hour";
  if (Math.abs(minutes - 10080) <= 504) return "seven_day";
  return `window_${minutes}`;
}

function qualifying(event) {
  const payload = event?.payload;
  if (payload?.type !== "token_count") return null;
  const limits = payload.rate_limits;
  if (limits === null || typeof limits !== "object" || Array.isArray(limits)) return null;
  if (limits.limit_id != null && limits.limit_id !== "codex") return null;
  const at = Date.parse(event.timestamp);
  if (Number.isNaN(at)) return null;
  const windows = [];
  for (const slot of [limits.primary, limits.secondary]) {
    if (!slot || typeof slot !== "object" || typeof slot.window_minutes !== "number" || typeof slot.used_percent !== "number") continue;
    windows.push({
      id: idFor(slot.window_minutes),
      usedPercent: slot.used_percent,
      resetsAt: typeof slot.resets_at === "number" ? new Date(slot.resets_at * 1000).toISOString() : null,
      lengthMinutes: slot.window_minutes,
    });
  }
  return { at, observedAt: new Date(at).toISOString(), windows };
}

let best = null;
const files = [...rollouts(join(home, "sessions"), true), ...rollouts(join(home, "archived_sessions"), false)];
for (const file of files) {
  const lines = createInterface({ input: createReadStream(file), crlfDelay: Infinity });
  for await (const line of lines) {
    if (!line.includes("token_count")) continue;
    let event;
    try { event = JSON.parse(line); } catch { continue; }
    const found = qualifying(event);
    if (found && (!best || found.at > best.at)) best = found;
  }
}

console.log(best ? JSON.stringify({ observedAt: best.observedAt, windows: best.windows }) : "null");
