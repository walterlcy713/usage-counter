---
id: 009
title: What should the Robot look like, and what's the art brief?
labels: [wayfinder:prototype]
parent: map
status: closed
assignee: Walter
blocked_by: []
---

## Question

Produce a rough placeholder Robot (64×64 pixel-art PNG strips for all nine animations from "What is QuotaBot's product shape?") and a standalone AI-generation brief Walter can use to replace it: palette limits, canvas/pivot/baseline rules, transparency, per-animation frame-by-frame beats, file naming, strip layout, and consistency tips for AI-generated frames. Walter reacts; the decision is the Robot's character design and the asset contract the app will load.

## Resolution

Walter, 2026-10-05.

**The Robot is "Mecha 96"**, a chibi mecha based on Walter's reference image:
- white armour with blue and orange accents;
- V fin ears;
- ear-pod lenses;
- a visor face screen;
- a chest light.

**Decisions**
- Source frames are **96 × 96** (Q39), displayed at 1× (default) or 2×.
- Mood shows **only on the visor face and the chest light** (Q40).
- `hover` ends in a thumbs-up and `celebrate` is a two-arm cheer (Q41).
- v1 ships with the code-drawn placeholder D, exported to PNG strips at build time. AI-generated art replaces it later, using the same contract.

**Assets**
- Prototype (characters A–D, nine animations, frame sheet): branch `prototype/robot`, file `prototypes/robot.prototype.html`.
- Asset contract and AI art brief: [`docs/robot-art-brief.md`](../../robot-art-brief.md). It covers the strip format, `robot.json` manifest, registration, palette, mood colours, frame-by-frame beats, AI workflow, prompt and acceptance checklist.
