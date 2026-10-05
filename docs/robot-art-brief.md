# QuotaBot Robot: art brief and asset contract

This brief is for anyone producing the Robot's final sprites, whether hand-drawn or AI-generated. v1 ships with the code-drawn placeholder "Mecha 96" (character D in `prototypes/robot.prototype.html` on branch `prototype/robot`). That placeholder is the **template**: final art must match its proportions, layout, palette roles, and every pose listed below.

Decided in "What should the Robot look like, and what's the art brief?" (`docs/wayfinder/tickets/009-robot-art-brief.md`).

---

## 1. Asset contract (what the app loads)

| Item | Rule |
|---|---|
| Frame size | **96 × 96 px**, one frame per cell |
| File per animation | `assets/robot/<animation>.png`, a horizontal strip with frame 1 on the left, width = 96 × frame count, height = 96 |
| Format | PNG-32 (RGBA) with a **transparent background** |
| Pixels | Hard edges, no anti-aliasing. Alpha is 0 or 255, except glow halos and the ground shadow, which may be semi-transparent |
| Registration | Character centred on **x = 48**. Feet touch the ground at **y = 92**. The ground shadow sits at y 90–93 and is part of the art |
| Headroom | Jumps may lift the character up to 9 px. Keep fin tips inside the frame at the highest jump pose |
| Playback | 8 fps. The app scales by whole numbers only (1× = 96 px, 2× = 192 px) with nearest-neighbour sampling |
| Manifest | `assets/robot/robot.json` lists the animations (below). The app reads frame counts and loop flags from it, so art can change without code changes |
| Mood variants | `hover` and `talk` follow the current Mood, so they also ship as `<anim>@idle_sweat.png` and `<anim>@idle_panic.png`. The base file is the chill version; sleep uses the base |

```json
{
  "frameSize": 96,
  "fps": 8,
  "animations": {
    "idle_chill": { "frames": 6, "loop": true },
    "idle_sweat": { "frames": 6, "loop": true },
    "idle_panic": { "frames": 6, "loop": true },
    "sleep":      { "frames": 4, "loop": true },
    "hover":      { "frames": 4, "loop": false, "holdLast": true, "moodVariants": ["idle_sweat", "idle_panic"] },
    "click":      { "frames": 8, "loop": false },
    "talk":       { "frames": 4, "loop": true, "moodVariants": ["idle_sweat", "idle_panic"] },
    "celebrate":  { "frames": 8, "loop": false },
    "alert":      { "frames": 6, "loop": false }
  }
}
```

## 2. Character design

**Concept**: a cute chibi mecha robot, about 1:1 head-to-body ratio, friendly and slightly heroic. It is based on Walter's reference image.

Parts, top to bottom:

- **Fin ears**: two blade-like fins rising from the top corners of the helmet in a V. White, with a blue inner stripe and orange-to-yellow tips.
- **Helmet**: a big rounded white helmet with panel seams, small bolts, two small blue plates on top, and an orange **forehead lamp** in a dark frame.
- **Visor (the face screen)**: a wide dark navy screen with a thick dark bezel, faint scanlines and a diagonal glass glint at the top left. The face is drawn *on the screen* as glowing pixels:
  - cyan pill-shaped eyes;
  - a small glowing mouth;
  - pink blush marks under the eyes.
- **Ear pods**: round white housings on both sides of the helmet. Each holds an orange spherical lens with a bright specular dot.
- **Torso**: a white chest plate with blue side armour and a large **chest light** (glass lens in a dark frame). Below it, a dark belt with a small yellow light.
- **Arms**: white shoulder pads with a blue band, dark elbow joints, white forearms, and dark grey fists with knuckle lines.
- **Legs**: a dark hip joint, short white legs with orange knee plates, and chunky blue boots with dark soles.

**Mood is shown only through the visor face and the chest light**, never through body colour changes. Ear-pod lenses dim only when asleep.

## 3. Palette

Keep to these roles; exact shades may be refined. Light comes from the **top left**: highlight on top and left edges, shadow on bottom and right.

| Role | Hi | Base | Mid | Dark |
|---|---|---|---|---|
| White armour | `#ffffff` | `#eef1f8` | `#cfd5e4` | `#9aa4bd` |
| Blue armour | `#82b2ff` | `#2f6fe0` | `#2456bd` | `#183c8a` |
| Joints / frames | `#565d73` | `#3a3f50` | `#2b2f3d` | `#1d2029` |
| Fists | `#868da2` | `#5a6072` | `#444959` | `#2e323e` |
| Visor bezel | `#465072` | `#283048` | `#1f2539` | `#151a29` |
| Orange lights | lighter `#ff9a1f` | `#ff9a1f` | darker | darkest |

- Outline: `#161b2c`.
- Accent yellow: `#ffd23f`.
- Visor screen: `#1a2440` at the top, fading to `#0b1020` at the bottom.
- Eye glow: `#6ff3ff`, with a `#e4feff` core.
- Blush: `#ff8fa3`.

## 4. Mood and state colours

| State | Visor face | Chest light |
|---|---|---|
| `idle_chill` (5h Usage < 50%) | cyan pill eyes, smile, blush | steady orange `#ff9a1f` |
| `idle_sweat` (50–80%) | cyan worried eyes with brows angled up toward the centre, flat mouth, a light-blue sweat drop sliding down the screen's right side, blush | slow pulse, alternating orange and `#ffc23f` |
| `idle_panic` (≥ 80%) | **red** `#ff5a6a` wide eyes with dark pupils, open mouth; the screen background flashes dark red on alternate frames; no blush | fast flash, alternating red `#ff3b3b` and dark red `#7a1010` |
| `sleep` (no data) | dim teal closed eyes (downward arcs), flat mouth, two small "z" glyphs drifting up the screen; screen darker; no blush | dim brown `#4d330f`; ear-pod lenses dimmed |
| `alert` (threshold crossed) | alternates each frame between a big glowing yellow **"!"** filling the screen and wide yellow eyes with an "o" mouth | alternating yellow and red |
| `celebrate` (Reset) | happy `^ ^` eyes, open mouth, blush | cycles red → yellow → green → blue → violet |
| `click` | happy `^ ^` eyes, open mouth | bright yellow |
| `hover`, `talk` | follow the current mood's colours | follow the current mood |

## 5. Animations, frame by frame

dx and dy are pixel offsets of the whole body; negative dy means up. "Arms down" means fists hang beside the torso.

**`idle_chill`** — 6 frames, loop
- Breathing bob, dy = 0, 0, −1, −1, −1, 0.
- Eyes open on every frame except frame 5, which is a blink.
- Smile throughout. Arms down.

**`idle_sweat`** — 6 frames, loop
- Nervous bob, dy = 0, −1, 0, −1, 0, −1.
- Worried eyes and a flat mouth throughout.
- The sweat drop on the screen moves down 1 px per frame.
- Arms down.

**`idle_panic`** — 6 frames, loop
- Shake, dx = −1, +1, −1, +1, −1, +1.
- Wide red eyes and an open mouth.
- Arms alternate half-raised and fully raised.
- The screen flashes on odd frames.

**`sleep`** — 4 frames, loop
- Slow sink, dy = 0, 0, +1, +1.
- Closed eyes. The two "z" glyphs rise 2 px per frame, staggered.

**`hover`** — 4 frames, plays once, then holds frame 4 while the pointer stays
1. Neutral.
2. Notices the pointer: dy −1, eyes go wide, both arms half-raised.
3. Happy `^ ^` eyes, smile, and the right arm swings forward into a **thumbs-up** beside the head.
4. Holds the thumbs-up, the signature pose from the reference.

**`click`** — 8 frames, plays once
- A jump, dy = +2 (squash), −2, −6, −9, −9, −6, −2, +1 (land).
- Frame 1 is a blink. Frames 2–8 have happy eyes and an open mouth.
- Arms go up during frames 3–7.

**`talk`** — 4 frames, loop. Plays while a speech bubble shows.
- Mouth cycles open → smile → "o" → flat.
- Tiny bob on frame 3.

**`celebrate`** — 8 frames, plays once
- A double-arm cheer jump, dy = 0, −3, −6, −8, −6, −3, 0, 0.
- Happy eyes, open mouth, both arms up.
- Confetti (2×2 px, five colours) falls across the frame.
- The chest light cycles colours.

**`alert`** — 6 frames, plays once
- Shake, dx = 0, −1, +1, −1, +1, 0.
- The screen alternates between "!" and wide yellow eyes.
- The chest light flashes.

## 6. Producing the final art with AI image tools

AI generators make "pixel-art-looking" images at high resolution, with pixels of inconsistent size and character drift between frames. This workflow keeps the frames consistent.

1. **Lock the character first.** Generate a clean **reference sheet**: front view, neutral pose, flat background, using the reference image as an image prompt. Iterate until it matches §2–§3. Every later step reuses this image as the identity reference.
2. **Use the placeholder frames as pose guides.** Export the placeholder strips from the prototype; each frame is exact in pose and registration. For each frame, run image-to-image (or ControlNet / pose reference), with the placeholder frame as the structure input and the reference sheet as the identity input. Use a moderate strength (about 0.45–0.6) so pose and position survive and only the rendering changes.
3. **Generate on a flat key colour** (pure `#00ff00`) at a whole multiple of 96, for example 768 × 768 (8×).
4. **Downscale to 96 × 96 with nearest-neighbour or a pixel-art downscaler**, never bilinear. Then **quantise to the palette** in §3.
5. **Remove the key colour** to make it transparent. Keep the semi-transparent ground shadow and glow halos only.
6. **Clean up by hand** in Aseprite or LibreSprite (free). Fix stray pixels, align the feet to y = 92, and check that frame-to-frame differences are *only* what §5 describes.
7. **Assemble the strips** and check them in the prototype or the app at 1× and 2× on dark and light desktops.

### Reusable prompt block

> pixel art sprite, 96x96, cute chibi mecha robot, big rounded white helmet with V-shaped fin ears with blue stripes and orange tips, wide dark navy visor screen face showing glowing cyan pill-shaped eyes and a small glowing smile, pink blush marks on the screen, round white ear pods with glowing orange spherical lenses, orange forehead lamp, white chest armour with a large orange glowing chest light, blue side armour, dark grey fists, short white legs with orange knee plates, chunky blue boots, clean dark navy outline, light from top left, limited palette, full body, front view, centred, standing on the ground, flat solid #00ff00 background

Negative prompt: blurry, anti-aliasing, gradient background, scenery, text, watermark, extra limbs, realistic, 3d render, cropped, multiple characters.

For each animation frame, append the pose line from §5, for example "thumbs-up with right hand beside head, happy closed-arc eyes on the screen, smiling".

### Acceptance checklist

- [ ] 9 strips with the exact frame counts, every frame 96 × 96, transparent background.
- [ ] Feet on y = 92 in grounded frames; centred on x = 48.
- [ ] Only palette colours, apart from semi-transparent glow and shadow.
- [ ] Mood is readable at 1× (96 px) from the visor and chest light alone.
- [ ] No silhouette drift between consecutive frames beyond the specified motion.
- [ ] `robot.json` matches the strips.
