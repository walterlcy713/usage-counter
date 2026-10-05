// Minimal canvas-2D stand-in: fillStyle, fillRect (straight-alpha source-over), clearRect.
// A pixel is filled iff its centre lies inside the rect.

export function parseColor(s) {
  s = s.trim();
  if (s[0] === "#") {
    let h = s.slice(1);
    if (h.length === 3 || h.length === 4) h = [...h].map(c => c + c).join("");
    const n = i => parseInt(h.slice(i, i + 2), 16);
    return [n(0), n(2), n(4), h.length === 8 ? n(6) : 255];
  }
  const m = s.match(/^rgba?\(([^)]*)\)$/);
  if (!m) throw new Error(`unsupported colour: ${s}`);
  const [r, g, b, a = "1"] = m[1].split(",").map(v => v.trim());
  return [+r, +g, +b, Math.round(parseFloat(a) * 255)];
}

export function createRaster(width, height) {
  const pixels = new Uint8Array(width * height * 4);
  let rgba = [0, 0, 0, 255];
  const span = (start, size, max) => [Math.max(0, Math.ceil(start - 0.5)), Math.min(max, Math.ceil(start + size - 0.5))];
  const each = (x, y, w, h, fn) => {
    const [x0, x1] = span(x, w, width), [y0, y1] = span(y, h, height);
    for (let py = y0; py < y1; py++) for (let px = x0; px < x1; px++) fn((py * width + px) * 4);
  };
  return {
    width, height, pixels,
    get fillStyle() { return rgba; },
    set fillStyle(v) { rgba = parseColor(v); },
    fillRect(x, y, w, h) {
      const [sr, sg, sb, sa] = rgba;
      if (sa === 0) return;
      each(x, y, w, h, i => {
        const da = pixels[i + 3], as = sa / 255, ad = da / 255, ao = as + ad * (1 - as);
        const ch = (s, d) => Math.round((s * as + d * ad * (1 - as)) / ao);
        pixels[i] = ch(sr, pixels[i]); pixels[i + 1] = ch(sg, pixels[i + 1]); pixels[i + 2] = ch(sb, pixels[i + 2]);
        pixels[i + 3] = Math.round(ao * 255);
      });
    },
    clearRect(x, y, w, h) { each(x, y, w, h, i => pixels.fill(0, i, i + 4)); },
  };
}
