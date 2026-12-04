# SESSION LOG

Newest entry at the top, five lines at most per entry. This file loads in every session: keep it short. Past
about 300 lines, move the oldest entries word for word to `SESSION_HISTORY.md` (not loaded at start: grep it).

## Where things stand

- Step 0 (setup) done on our side: docs, Unity 6000.0.85f2 project with URP and WebGL target, raw assets local.
- **Waiting on Ugo**: free Playworks account (https://playground.lunalabs.io/), plugin unzipped in
  `/Users/hed/GIT/Unity/Luna/`, confirm 6.0 LTS instead of 6.6, confirm the start date (7 days).
- Next: Step 1, the Luna spike (empty build on a phone, then 300 crowd units in one combined mesh).

---

## 2026-12-04: project set up

- Ugo: prepare the repo and a Unity project for the Mob Control playable, help with Luna, reuse Burst's lessons.
- Done: read the brief (4 exercises), researched Luna (plugin 7.2.0) and Mob Control, distilled Burst; wrote
  CLAUDE.md, BRIEF, LUNA (step by step), GAME, ASSETS, CTO plan, STEPS, Docs/EXERCISES; downloaded Voodoo's assets.
- Decision: **Unity 6000.0 LTS, not 6.6**: Luna supports up to 6000.0 only. No Burst/Jobs/instancing in Luna: crowd in
  plain arrays + dense grid, drawn as one CPU-combined mesh per team (Plans B/C in AGENT_CTO.md).
