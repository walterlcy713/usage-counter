import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { exportAll } from "./export.mjs";
import { createRaster } from "./raster.mjs";
import { encodePng, decodePng, decodePngSize } from "./png.mjs";

const EXPECTED = {
  frameSize: 96,
  fps: 8,
  animations: {
    idle_chill: { frames: 6, loop: true },
    idle_sweat: { frames: 6, loop: true },
    idle_panic: { frames: 6, loop: true },
    sleep: { frames: 4, loop: true },
    hover: { frames: 4, loop: false, holdLast: true, moodVariants: ["idle_sweat", "idle_panic"] },
    click: { frames: 8, loop: false },
    talk: { frames: 4, loop: true, moodVariants: ["idle_sweat", "idle_panic"] },
    celebrate: { frames: 8, loop: false },
    alert: { frames: 6, loop: false },
  },
};

const tmp = () => fs.mkdtempSync(path.join(os.tmpdir(), "robot-export-"));
const dirA = tmp();
exportAll(dirA);
const read = name => decodePng(fs.readFileSync(path.join(dirA, name)));
// Frames are 1-based, as in the contract: frame 1 is the leftmost cell (index 0).
const px = (img, n, x, y) => { const i = (y * img.width + (n - 1) * 96 + x) * 4; return [...img.pixels.subarray(i, i + 4)]; };
const frame = (img, n) => { const rows = []; for (let y = 0; y < 96; y++) { const s = (y * img.width + (n - 1) * 96) * 4; rows.push(Buffer.from(img.pixels.subarray(s, s + 384)).toString("hex")); } return rows.join(""); };

test("writes 14 files and the manifest matches the brief", () => {
  const files = fs.readdirSync(dirA).sort();
  assert.equal(files.length, 14);
  for (const v of ["hover@idle_sweat.png", "hover@idle_panic.png", "talk@idle_sweat.png", "talk@idle_panic.png", "robot.json"]) assert.ok(files.includes(v), v);
  const text = fs.readFileSync(path.join(dirA, "robot.json"), "utf8");
  assert.deepEqual(JSON.parse(text), EXPECTED);
  assert.equal(text, JSON.stringify(EXPECTED, null, 2) + "\n");
});

test("every PNG is RGBA, 96 high, 96*frames wide, all four corners transparent in every frame", () => {
  for (const name of fs.readdirSync(dirA).filter(n => n.endsWith(".png"))) {
    const buf = fs.readFileSync(path.join(dirA, name));
    assert.deepEqual([...buf.subarray(0, 8)], [137, 80, 78, 71, 13, 10, 26, 10]);
    assert.equal(buf[25], 6, name);
    const frames = EXPECTED.animations[name.replace(/(@.*)?\.png$/, "")].frames;
    assert.deepEqual(decodePngSize(buf), { width: 96 * frames, height: 96 });
    const img = decodePng(buf);
    for (let n = 1; n <= frames; n++) {
      for (const [x, y] of [[0, 0], [95, 0], [0, 95], [95, 95]]) assert.equal(px(img, n, x, y)[3], 0, `${name} frame ${n} (${x},${y})`);
    }
  }
});

test("frame content checks", () => {
  assert.equal(px(read("idle_chill.png"), 1, 48, 36)[3], 255);
  const hover = read("hover.png");
  assert.notEqual(frame(hover, 4), frame(hover, 1));
  const panicHover = read("hover@idle_panic.png");
  assert.notEqual(Buffer.from(panicHover.pixels).toString("hex"), Buffer.from(hover.pixels).toString("hex"));
  const panic = read("idle_panic.png");
  assert.notEqual(frame(panic, 2), frame(panic, 1));
});

test("export is deterministic", () => {
  const dirB = tmp();
  exportAll(dirB);
  for (const n of fs.readdirSync(dirA)) assert.ok(fs.readFileSync(path.join(dirA, n)).equals(fs.readFileSync(path.join(dirB, n))), n);
});

test("raster blending", () => {
  const r = createRaster(2, 2);
  r.fillStyle = "rgba(0,0,0,.5)"; r.fillRect(0, 0, 1, 1);
  assert.equal(r.pixels[3], 128);
  r.fillStyle = "#ff000080"; r.fillRect(1, 0, 1, 1);
  r.fillStyle = "#0f0"; r.fillRect(0, 0, 2, 1);
  assert.deepEqual([...r.pixels.subarray(0, 8)], [0, 255, 0, 255, 0, 255, 0, 255]);
  r.fillStyle = "#123456"; r.fillRect(-5, 1.6, 100, 1); // covers centre of row 1? 1.5 not in [1.6,2.6) -> no; 2.5 out of canvas
  assert.equal(r.pixels[11], 0);
  r.clearRect(0, 0, 2, 2);
  assert.ok(r.pixels.every(v => v === 0));
});

test("png round trip", () => {
  const rgba = new Uint8Array(3 * 2 * 4).map((_, i) => (i * 37) & 255);
  const img = decodePng(encodePng(3, 2, rgba));
  assert.equal(img.width, 3); assert.equal(img.height, 2);
  assert.deepEqual([...img.pixels], [...rgba]);
});
