// Renders the placeholder Robot "Mecha 96" into PNG strips + robot.json.
// Usage: node tools/robot-export/export.mjs [outDir]   (default: <repo>/assets/robot)
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { ANIMS, FPS, pose, CHARACTERS } from "./robot-d.mjs";
import { createRaster } from "./raster.mjs";
import { encodePng } from "./png.mjs";

const SIZE = 96;
const MOOD_ANIMS = ["idle_chill", "idle_sweat", "idle_panic", "sleep"];
const MOOD_VARIANT_ANIMS = ["hover", "talk"];
const MOOD_VARIANTS = ["idle_sweat", "idle_panic"];

function renderStrip(anim, mood) {
  const frames = ANIMS[anim].frames, strip = createRaster(SIZE * frames, SIZE);
  for (let f = 0; f < frames; f++) {
    const frame = createRaster(SIZE, SIZE);
    CHARACTERS.D.draw(frame, { ...pose(anim, f), mood });
    for (let y = 0; y < SIZE; y++) strip.pixels.set(frame.pixels.subarray(y * SIZE * 4, (y + 1) * SIZE * 4), (y * strip.width + f * SIZE) * 4);
  }
  return strip;
}

export function manifest() {
  const animations = {};
  for (const [name, a] of Object.entries(ANIMS)) {
    const entry = { frames: a.frames, loop: a.loop };
    if (a.hold) entry.holdLast = true;
    if (MOOD_VARIANT_ANIMS.includes(name)) entry.moodVariants = [...MOOD_VARIANTS];
    animations[name] = entry;
  }
  return { frameSize: SIZE, fps: FPS, animations };
}

export function exportAll(outDir) {
  fs.mkdirSync(outDir, { recursive: true });
  const written = [];
  const write = (name, strip) => {
    fs.writeFileSync(path.join(outDir, name), encodePng(strip.width, strip.height, strip.pixels));
    written.push(`${name} ${strip.width}x${strip.height}`);
  };
  for (const anim of Object.keys(ANIMS)) {
    write(`${anim}.png`, renderStrip(anim, MOOD_ANIMS.includes(anim) ? anim : "idle_chill"));
    if (MOOD_VARIANT_ANIMS.includes(anim)) for (const mood of MOOD_VARIANTS) write(`${anim}@${mood}.png`, renderStrip(anim, mood));
  }
  fs.writeFileSync(path.join(outDir, "robot.json"), JSON.stringify(manifest(), null, 2) + "\n");
  written.push("robot.json");
  return written;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..", "..");
  const outDir = process.argv[2] ? path.resolve(process.argv[2]) : path.join(repoRoot, "assets", "robot");
  for (const line of exportAll(outDir)) console.log(line);
}
