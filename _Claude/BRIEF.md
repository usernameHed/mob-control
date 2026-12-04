# BRIEF: Voodoo, "Playable Ads Chapter - Technical Case Study"

Summary of the Google Doc Voodoo sent (the doc and its JSON copy stay local in `_Claude/brief/`, git-ignored).
Received 2026-12-04. **7 days from the agreed start** (due about 2026-12-11; confirm the exact start with Ugo).
Answers go to the Talent Acquisition Manager. Clarification questions are allowed during the 7 days.

The role: "Playable chapter" lead: ideate and handle production, organise team processes and production, coach
individual contributors, lead innovation on playables. So the written exercises matter as much as the build.

## Exercise 1: Playable deconstruction (Paper.io 2)

Three playables (open in a browser):
- PO2_01: https://vgp-assets.voodoo.io/business/1273cc72-8114-4a03-9f7a-112941b16638/assets/86ee5d57-2c9b-4419-a5a9-bf40d29f5bb3/variants/60129bf1-edbf-4776-bc33-fdd471f27b9e/po2_pl14_002_applovin_en.html
- PO2_02: https://vgp-assets.voodoo.io/business/1273cc72-8114-4a03-9f7a-112941b16638/assets/4adf73ae-cc47-42f6-8d11-dc87da1aa4ec/variants/202ee415-a40c-4717-b870-4a7bceb220c1/po2_pl65_021_applovin_en.html
- PO2_03: https://vgp-assets.voodoo.io/business/1273cc72-8114-4a03-9f7a-112941b16638/assets/c0ed6ce8-e773-4823-87bd-25bdf7c16bb5/variants/9642cad6-b9be-43bf-a0e4-fb8c87d59023/po2_pl63_025_applovin_en.html

Task: which one performed best? Deconstruct each: what works, what to improve.

## Exercise 2: Production planning at scale

200 playables for **Card Factory** in one month. Explain: concrete repartition, planning and time estimates
("scale without chaos"); prep work; concepts (themes, art direction), variation vs innovation balance; end-to-end
duration; how many people, which skills, who does what.

## Exercise 3: Competitive benchmark

3 competitors of Card Factory, **playable ads only** (not videos). Selection criteria for each.
"Focus on learning value, not exhaustiveness."

## Exercise 4: Playable production (Mob Control)

- **Tech**: Luna + Unity (Luna Free Tier if no licence: https://docs.lunalabs.io/docs/playable/pricing) or any other tech.
- **Constraints (ad networks)**:
  1. Final HTML **under 5 MB**.
  2. Runs flawlessly on all devices, **low-end Android in the browser** especially.
  3. Unity project extremely lightweight: textures compressed, low poly.
- **Brief**: a small, fun, lightweight Mob Control. Inspiration: top-performing videos, competitors, the store page.
  - App Store: https://apps.apple.com/us/app/mob-control/id1562817072
  - Google Play: https://play.google.com/store/apps/details?id=com.vincentb.MobControl
  - Assets (Voodoo's Drive): https://drive.google.com/drive/folders/1PXNmyhhnwLgQ4n24MuYa6G8y8u4E8wRf
    (local copy in `_Claude/brief/assets_raw/`, see `ASSETS.md`)
- **Graded on**: gameplay (same feeling, controls and balancing as the game) and visual quality (animations,
  lighting, camera angles, shadows as close to the reference as performance allows).

### Deliverables (Luna route)

- [ ] The Unity project, **zipped without `Library/` and `Temp/`**.
- [ ] A short **gameplay video** (screen recording of the playable).
- [ ] The **"Unity Ads" build**: the single `.html` downloaded from Luna for Unity Ads.
- [ ] The **Luna Playground build**: the folder Luna generates (`LunaTemp/Stage4` or similar) with everything needed
      to launch the local playground, so they can test the **exposed parameters** in their browser.

(Other tech: zipped source, one drag-and-drop HTML file, video.)

## Before sending (checklist)

- [ ] HTML under 5 MB (check the real file size, not Luna's estimate).
- [ ] Tested in Chrome on a low-end Android (or Chrome DevTools CPU x6 throttle + a mid phone), iPhone Safari,
      desktop Chrome; portrait and landscape; 60 or at least a steady 30 FPS.
- [ ] Exposed parameters work in the Playground (gate values, fire rate, enemy count, colours, end-card timing...).
- [ ] CTA works (install call) from the end card and from a mid-game tap if used.
- [ ] Exercises 1 to 3 written (a doc or PDF), Ugo's own words.
- [ ] Nothing in the zip from `Library/`, `Temp/`, `Logs/`, `UserSettings/`.
