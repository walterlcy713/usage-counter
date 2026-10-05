// Copied VERBATIM from branch prototype/robot, file prototypes/robot.prototype.html (<script>):
// ANIMS, FPS, pose(), painter() and CHARACTERS.D ("Mecha 96"). Only the CHARACTERS declaration and exports are added.
// ---------- animation contract (what the art brief specifies) ----------
const ANIMS = {
  idle_chill: { frames: 6, loop: true },
  idle_sweat: { frames: 6, loop: true },
  idle_panic: { frames: 6, loop: true },
  sleep:      { frames: 4, loop: true },
  hover:      { frames: 4, loop: false, hold: true },
  click:      { frames: 8, loop: false },
  talk:       { frames: 4, loop: true },
  celebrate:  { frames: 8, loop: false },
  alert:      { frames: 6, loop: false },
};
const FPS = 8;

// Per-frame pose for every animation; each character interprets the same pose.
function pose(anim, f) {
  const p = { anim, f, dx: 0, dy: 0, eyes: "normal", mouth: "smile", arms: "down", fx: [], tint: null, glow: 0 };
  switch (anim) {
    case "idle_chill": p.dy = [0, 0, -1, -1, -1, 0][f]; p.eyes = f === 4 ? "blink" : "normal"; break;
    case "idle_sweat": p.dy = [0, -1, 0, -1, 0, -1][f]; p.eyes = "worried"; p.mouth = "flat"; p.fx = [["sweat", f]]; break;
    case "idle_panic": p.dx = [-1, 1, -1, 1, -1, 1][f]; p.eyes = "wide"; p.mouth = "open"; p.arms = f % 2 ? "up" : "half"; p.tint = f % 2 ? "#ff5a5a" : null; break;
    case "sleep":      p.dy = [0, 0, 1, 1][f]; p.eyes = "closed"; p.mouth = "flat"; p.fx = [["z", f]]; p.glow = -1; break;
    case "hover":      p.dy = [0, -1, -1, -1][f]; p.eyes = ["normal", "wide", "happy", "happy"][f]; p.arms = ["down", "half", "thumb", "thumb"][f]; p.mouth = "smile"; break;
    case "click":      p.dy = [2, -2, -6, -9, -9, -6, -2, 1][f]; p.eyes = f < 1 ? "blink" : "happy"; p.mouth = "open"; p.arms = f > 1 && f < 7 ? "up" : "down"; break;
    case "talk":       p.mouth = ["open", "smile", "o", "flat"][f]; p.dy = [0, 0, -1, 0][f]; break;
    case "celebrate":  p.dy = [0, -3, -6, -8, -6, -3, 0, 0][f]; p.eyes = "happy"; p.mouth = "open"; p.arms = "up"; p.fx = [["confetti", f]]; p.glow = 1; break;
    case "alert":      p.dx = [0, -1, 1, -1, 1, 0][f]; p.eyes = "wide"; p.mouth = "o"; p.fx = [["exclaim", f]]; p.tint = f % 2 ? null : "#ffcc33"; break;
  }
  return p;
}

// ---------- tiny pixel painter ----------
function painter(ctx, ox, oy) {
  const g = {
    px: (x, y, c) => { ctx.fillStyle = c; ctx.fillRect(x + ox, y + oy, 1, 1); },
    rect: (x, y, w, h, c) => { ctx.fillStyle = c; ctx.fillRect(x + ox, y + oy, w, h); },
    box: (x, y, w, h, fill, line) => { g.rect(x, y, w, h, line); g.rect(x + 1, y + 1, w - 2, h - 2, fill); },
    disc: (cx, cy, r, c) => { for (let y = -r; y <= r; y++) for (let x = -r; x <= r; x++) if (x * x + y * y <= r * r + r * 0.6) g.px(cx + x, cy + y, c); },
    abs: (x, y, c) => { ctx.fillStyle = c; ctx.fillRect(x, y, 1, 1); },
  };
  return g;
}

const CHARACTERS = {};

// D: Walter's reference, at 96×96 — chibi mecha with white armour, blue/orange accents, fin ears,
// ear-pod lenses, visor face. Mood shows on the head screen and the chest light.
// Shading model: light from top-left; every part gets rim light, base, mid and dark tones.
CHARACTERS.D = { name: "Mecha 96", size: 96, draw(ctx, p) {
  const mix = (a, b, t) => {
    const pa = [1, 3, 5].map(i => parseInt(a.slice(i, i + 2), 16)), pb = [1, 3, 5].map(i => parseInt(b.slice(i, i + 2), 16));
    return "#" + pa.map((v, i) => Math.round(v + (pb[i] - v) * t).toString(16).padStart(2, "0")).join("");
  };
  const ramp = base => ({ hi: mix(base, "#ffffff", .45), base, mid: mix(base, "#000000", .22), dark: mix(base, "#000000", .42) });
  const C = {
    line: "#161b2c",
    white: { hi: "#ffffff", base: "#eef1f8", mid: "#cfd5e4", dark: "#9aa4bd" },
    blue: { hi: "#82b2ff", base: "#2f6fe0", mid: "#2456bd", dark: "#183c8a" },
    joint: { hi: "#565d73", base: "#3a3f50", mid: "#2b2f3d", dark: "#1d2029" },
    fist: { hi: "#868da2", base: "#5a6072", mid: "#444959", dark: "#2e323e" },
    bezel: { hi: "#465072", base: "#283048", mid: "#1f2539", dark: "#151a29" },
    orange: ramp("#ff9a1f"), yellow: "#ffd23f",
    eye: "#6ff3ff", eyeCore: "#e4feff", blush: "#ff8fa3",
  };
  const mood = p.mood ?? (p.anim?.startsWith("idle") || p.anim === "sleep" ? p.anim : "idle_chill");
  const f = p.f ?? 0, flash = f % 2 === 1;
  const g = painter(ctx, p.dx, p.dy);

  // ---- shading primitives ----
  const inRR = (px, py, w, h, r) => {
    if (px < 0 || py < 0 || px >= w || py >= h) return false;
    const cx = px < r ? r - px - .5 : px >= w - r ? px - (w - r) + .5 : 0;
    const cy = py < r ? r - py - .5 : py >= h - r ? py - (h - r) + .5 : 0;
    return !(cx && cy && cx * cx + cy * cy > r * r);
  };
  const part = (x, y, w, h, r, pal, { shadeRows = 3, line = C.line, gloss = null, fill = null } = {}) => {
    const ri = Math.max(r - 1, 0), inI = (px, py) => inRR(px - 1, py - 1, w - 2, h - 2, ri);
    for (let py = 0; py < h; py++) for (let px = 0; px < w; px++) {
      if (!inRR(px, py, w, h, r)) continue;
      if (!inI(px, py)) { if (line) g.px(x + px, y + py, line); continue; }
      if (fill) { const c = fill(px, py); if (c) { g.px(x + px, y + py, c); continue; } }
      let db = 0; while (db < shadeRows && inI(px, py + db + 1)) db++;
      let c = db < shadeRows ? pal.mid : pal.base;
      if (!inI(px, py + 1)) c = pal.dark;
      if (!inI(px + 1, py) && inI(px, py - 1)) c = pal.mid;
      if (!inI(px, py - 1) || !inI(px - 1, py)) c = pal.hi;
      if (gloss && gloss(px, py)) c = pal.hi;
      g.px(x + px, y + py, c);
    }
  };
  const sphere = (cx, cy, r, pal, line = C.line) => {
    for (let dy = -r; dy <= r; dy++) for (let dx = -r; dx <= r; dx++) {
      const d = Math.hypot(dx, dy); if (d > r + .3) continue;
      if (d > r - .7) { g.px(cx + dx, cy + dy, line); continue; }
      const lit = -.55 * dx / r - .65 * dy / r;
      g.px(cx + dx, cy + dy, lit > .45 ? pal.hi : lit > -.05 ? pal.base : lit > -.5 ? pal.mid : pal.dark);
    }
  };
  const glowRect = (x, y, w, h, color, alpha = .3) => {
    g.rect(x - 1, y, w + 2, h, color + Math.round(alpha * 255).toString(16).padStart(2, "0"));
    g.rect(x, y - 1, w, h + 2, color + Math.round(alpha * 255).toString(16).padStart(2, "0"));
  };

  // ---- mood-driven colours ----
  const chestBase = { click: C.yellow, alert: flash ? C.yellow : "#ff3b3b",
                      celebrate: ["#ff6b6b", "#ffd93d", "#6bcb77", "#4d96ff", "#c77dff"][f % 5] }[p.anim]
    ?? { idle_chill: "#ff9a1f", idle_sweat: flash ? "#ffc23f" : "#ff9a1f", idle_panic: flash ? "#ff3b3b" : "#7a1010", sleep: "#4d330f" }[mood];
  const eyeColor = mood === "idle_panic" ? "#ff5a6a" : mood === "sleep" ? "#2d7480" : p.anim === "alert" ? C.yellow : C.eye;
  const screenTop = mood === "idle_panic" && flash ? "#4a1320" : mood === "sleep" ? "#0b0f1a" : "#1a2440";
  const screenBottom = mood === "idle_panic" && flash ? "#2a0a12" : mood === "sleep" ? "#06080f" : "#0b1020";
  const lens = mood === "sleep" ? ramp("#8a5a20") : C.orange;

  // ---- ground shadow ----
  const lift = Math.max(0, -p.dy), sw = 46 - lift * 2;
  ctx.fillStyle = "rgba(0,0,0,.18)"; ctx.fillRect(48 - sw / 2, 91, sw, 3);
  ctx.fillStyle = "rgba(0,0,0,.18)"; ctx.fillRect(48 - sw / 2 + 4, 92, sw - 8, 1);

  // ---- fin ears (behind the head) ----
  for (const side of [-1, 1]) {
    for (let y = 0; y <= 22; y++) {
      const t = 22 - y, w = y < 2 ? 5 : 8, x0 = side < 0 ? 25 - Math.round(t * .7) : 64 + Math.round(t * .7) - (8 - w);
      g.rect(x0 - 1, y, w + 2, 1, C.line);
      if (y === 0) continue;
      const tip = y <= 6;
      for (let i = 0; i < w; i++) {
        const fromLight = side < 0 ? i : w - 1 - i;
        let c = tip ? (y <= 2 ? C.yellow : fromLight === 0 ? C.orange.hi : fromLight >= w - 2 ? C.orange.mid : C.orange.base)
                    : fromLight === 0 ? C.white.hi : fromLight >= w - 2 ? C.white.mid : C.white.base;
        if (!tip && (side < 0 ? i === 4 || i === 5 : i === 2 || i === 3)) c = y % 5 === 0 ? C.blue.hi : C.blue.base;
        if (y === 7) c = C.line;
        g.px(x0 + i, y, c);
      }
    }
  }

  // ---- legs and feet ----
  part(37, 72, 22, 7, 3, C.joint, { shadeRows: 2 });
  for (const x of [31, 51]) {
    part(x, 75, 14, 12, 4, C.white, { shadeRows: 3 });
    g.rect(x + 2, 82, 10, 1, C.white.mid);
    part(x + 3, 77, 6, 4, 1, C.orange, { shadeRows: 1 });
    part(x - 2, 84, 18, 9, 4, C.blue, { shadeRows: 2 });
    g.rect(x, 91, 14, 1, C.blue.dark); g.rect(x + 1, 86, 3, 1, "#b8d3ff");
  }

  // ---- torso ----
  part(31, 52, 34, 23, 7, C.white, { shadeRows: 4, gloss: (px, py) => px > 3 && px < 9 && py > 2 && py < 5 });
  part(33, 56, 6, 14, 2, C.blue, { shadeRows: 2 }); part(57, 56, 6, 14, 2, C.blue, { shadeRows: 2 });
  glowRect(39, 55, 18, 13, chestBase, .22);
  part(39, 55, 18, 13, 4, C.joint, { shadeRows: 1 });
  part(41, 57, 14, 9, 3, ramp(chestBase), { shadeRows: 2, line: mix(chestBase, "#000000", .55) });
  g.rect(43, 59, 4, 1, "#ffffffcc"); g.px(43, 60, "#ffffff99");
  part(35, 69, 26, 6, 2, C.joint, { shadeRows: 1 });
  g.rect(46, 71, 4, 2, C.yellow); g.rect(37, 71, 2, 2, C.joint.hi); g.rect(57, 71, 2, 2, C.joint.hi);
  part(39, 49, 18, 6, 2, C.joint, { shadeRows: 2 });
  g.rect(42, 51, 12, 1, C.joint.hi);

  // ---- arms ----
  const fist = (x, y, knucklesDown) => {
    part(x, y, 12, 11, 4, C.fist, { shadeRows: 2 });
    const ky = knucklesDown ? y + 6 : y + 2;
    for (const kx of [x + 3, x + 6, x + 9]) g.rect(kx, ky, 1, 3, C.fist.dark);
    g.rect(x + 2, knucklesDown ? y + 2 : y + 7, 8, 1, C.fist.hi);
  };
  const arm = (x, y, fistAbove) => {
    if (fistAbove) fist(x, y - 10, false);
    part(x + 2, y + 5, 8, 4, 1, C.joint, { shadeRows: 1 });
    part(x + 1, y + 7, 10, 7, 3, C.white, { shadeRows: 2 });
    part(x - 1, y - 2, 14, 9, 4, C.white, { shadeRows: 2 });
    part(x + 1, y + 1, 10, 3, 1, C.blue, { shadeRows: 1 });
    if (!fistAbove) fist(x, y + 13, true);
  };
  const thumbsUp = (x, y) => {
    part(x, y, 14, 10, 4, C.white, { shadeRows: 2 }); part(x + 5, y + 1, 3, 8, 1, C.blue, { shadeRows: 1 });
    part(x - 2, y - 2, 9, 12, 4, C.white, { shadeRows: 2 });
    part(x + 12, y - 7, 12, 12, 4, C.fist, { shadeRows: 2 });
    for (const ky of [y - 3, y, y + 2]) g.rect(x + 14, ky, 7, 1, C.fist.dark);
    part(x + 18, y - 15, 6, 10, 3, C.fist, { shadeRows: 2 });
    g.rect(x + 19, y - 13, 2, 2, C.fist.hi);
  };
  const thumb = ["thumb", "wave1", "wave2"].includes(p.arms);
  const raised = p.arms === "up" || p.arms === "half";
  const drawArms = () => {
    arm(...({ down: [18, 55, false], half: [12, 49, false], up: [7, 42, true] }[p.arms] ?? [18, 55, false]));
    if (!thumb) arm(...({ down: [66, 55, false], half: [72, 49, false], up: [77, 42, true] }[p.arms] ?? [66, 55, false]));
  };
  if (!raised) drawArms();

  // ---- helmet ----
  part(17, 10, 63, 46, 16, C.white, {
    shadeRows: 6,
    gloss: (px, py) => ((px - 15) / 9) ** 2 + ((py - 8) / 4) ** 2 < 1 || ((px - 26) / 3) ** 2 + ((py - 6) / 2) ** 2 < 1,
  });
  g.rect(33, 12, 1, 9, C.white.mid); g.rect(63, 12, 1, 9, C.white.mid);
  g.rect(22, 51, 53, 1, C.white.mid);
  for (const [bx, by] of [[21, 44], [75, 44], [37, 20], [59, 20]]) { g.px(bx, by, C.white.dark); g.px(bx + 1, by, C.white.mid); }
  part(35, 12, 7, 5, 2, C.blue, { shadeRows: 1 }); part(55, 12, 7, 5, 2, C.blue, { shadeRows: 1 });
  glowRect(43, 15, 11, 4, "#ffb347", .25);
  part(41, 13, 15, 8, 3, C.joint, { shadeRows: 1 });
  part(43, 15, 11, 4, 1, C.orange, { shadeRows: 1, line: C.orange.dark });
  g.rect(44, 15, 4, 1, "#fff2c2");

  // ---- visor ----
  part(23, 21, 51, 31, 10, C.bezel, { shadeRows: 2 });
  const screenFill = (px, py) => {
    const c = mix(screenTop, screenBottom, py / 26);
    return py % 2 ? mix(c, "#000000", .18) : c;
  };
  part(25, 23, 47, 27, 8, null, { fill: screenFill, line: "#0a0d16" });
  for (let i = 0; i < 5; i++) { g.px(29 + i, 28 - i, "#2c3b66"); g.px(30 + i, 28 - i, "#25325a"); }
  g.rect(36, 25, 3, 1, "#25325a"); g.rect(64, 26, 2, 1, "#25325a");

  const ex = [36, 57], ey = 29, ec = eyeColor;
  const eyeRects = (type, x, i) => ({
    normal:  [[x, ey + 1, 4, 7], [x + 1, ey, 2, 9]],
    blink:   [[x - 1, ey + 5, 6, 2]],
    closed:  [[x - 1, ey + 3, 2, 2], [x, ey + 5, 4, 2], [x + 3, ey + 3, 2, 2]],
    happy:   [[x - 1, ey + 5, 2, 2], [x, ey + 3, 2, 2], [x + 2, ey + 3, 2, 2], [x + 3, ey + 5, 2, 2]],
    worried: [[x, ey + 3, 4, 5], [x + 1, ey + 2, 2, 7],
              ...(i === 0 ? [[x - 1, ey + 1, 2, 1], [x + 1, ey, 2, 1], [x + 3, ey - 1, 2, 1]]
                          : [[x + 3, ey + 1, 2, 1], [x + 1, ey, 2, 1], [x - 1, ey - 1, 2, 1]])],
    wide:    [[x - 1, ey, 6, 9], [x - 2, ey + 1, 8, 7]],
  })[type] ?? [];
  const mouthRects = type => ({
    smile: [[43, 41, 2, 2], [45, 43, 6, 2], [51, 41, 2, 2]],
    flat:  [[45, 43, 6, 2]],
    open:  [[44, 41, 8, 5], [45, 40, 6, 1]],
    o:     [[46, 41, 4, 4]],
  })[type] ?? [];
  const glowShape = rects => {
    for (const [x, y, w, h] of rects) glowRect(x, y, w, h, ec, .28);
    for (const [x, y, w, h] of rects) g.rect(x, y, w, h, ec);
  };
  if (p.anim === "alert" && !flash) {
    glowShape([[46, 27, 5, 12], [46, 41, 5, 4]]);
  } else {
    ex.forEach((x, i) => glowShape(eyeRects(p.eyes, x, i)));
    if (p.eyes === "normal") ex.forEach(x => { g.px(x + 1, ey + 1, C.eyeCore); g.px(x + 1, ey + 2, C.eyeCore); g.px(x + 2, ey + 1, C.eyeCore); });
    if (p.eyes === "wide") ex.forEach(x => g.rect(x + 1, ey + 3, 2, 3, screenBottom));
    glowShape(mouthRects(p.mouth));
    if (p.mouth === "open") g.rect(46, 43, 4, 2, "#ff6b8b");
    if (p.mouth === "o") g.rect(47, 42, 2, 2, screenBottom);
    if (!["idle_panic", "sleep"].includes(mood)) for (const bx of [29, 63]) { g.rect(bx, 41, 5, 2, C.blush); g.px(bx + 1, 41, "#ffc2cf"); }
  }
  if (p.anim === "idle_sweat") {
    const y = 25 + f, c = "#7fd3ff";
    g.px(66, y, c); g.rect(65, y + 1, 3, 2, c); g.rect(64, y + 3, 5, 2, c); g.rect(65, y + 5, 3, 1, c); g.px(65, y + 3, "#e0f6ff");
  }
  if (p.anim === "sleep") {
    for (const i of [0, 1]) { const x = 60 + i * 4, y = 30 - ((f + i * 2) % 4) * 2, c = "#4a6aa0";
      g.rect(x, y, 4, 1, c); g.px(x + 2, y + 1, c); g.px(x + 1, y + 2, c); g.rect(x, y + 3, 4, 1, c); }
  }

  // ---- ear-pod lenses ----
  for (const cx of [16, 80]) {
    sphere(cx, 35, 10, C.white);
    sphere(cx, 35, 7, C.joint);
    sphere(cx, 35, 5, lens, C.orange.dark);
    g.rect(cx - 2, 32, 2, 2, "#fff6d6"); g.px(cx + 2, 38, lens.hi);
  }

  if (thumb) thumbsUp(64, 56);
  if (raised) drawArms();

  // ---- celebrate confetti ----
  if (p.anim === "celebrate") {
    const colors = ["#ff6b6b", "#ffd93d", "#6bcb77", "#4d96ff", "#c77dff"];
    for (let i = 0; i < 22; i++) { const x = (i * 29 + 5) % 90 + 3, y = ((i * 41) % 40) + f * 4 - 12;
      if (y > 0 && y < 90) { ctx.fillStyle = colors[i % 5]; ctx.fillRect(x, y, 2, 2); } }
  }
} };

export { ANIMS, FPS, pose, painter, CHARACTERS };
