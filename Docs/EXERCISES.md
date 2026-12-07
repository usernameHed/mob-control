# Exercises 1 to 3: working notes

Ugo writes the final answers in his own words (a Google Doc or PDF for Voodoo). This file holds the plan and the
raw notes. Brief and links: `_Claude/BRIEF.md`.

Ugo's answer doc (every question, a box for his answer, Claude's suggestion under each, 2026-12-07):
https://docs.google.com/document/d/1eWb5JhzZYNpQIA4TneBho9Pm9vSo9VqvKKaBwLI5_sw/edit (his Drive).

Seen 2026-12-07 (headless phone browser): PO2_01 = donut/food arena, "Swipe to move", 30 s timer. PO2_02 = runner
intro "Choose your skin!" (cake / burger gate) then the real map, rivals, minimap, "Conquer the map!". PO2_03 = tiny
round map, "Fill the map to win", 0 to 93% in one loop, stays at 98%. Card Factory = Voodoo conveyor colour sort
("Card Factory! Relaxing Puzzle"); suggested competitors Pixel Flow!, Magic Sort, Colony Flow! (sources in the doc's research).

## Exercise 1: Paper.io 2 playable deconstruction

Play each one on a phone (open the link in Chrome on Android and Safari on iPhone) and on desktop. For each, note:

| | PO2_01 (pl14_002) | PO2_02 (pl65_021) | PO2_03 (pl63_025) |
|---|---|---|---|
| Hook: what happens in the first 3 s, before any touch | | | |
| Tutorial: how the control is taught (hand, text, none) | | | |
| Time to first reward / "aha" | | | |
| Core fantasy shown (territory grab, kill, leaderboard climb) | | | |
| Difficulty: can you fail? how fast? | | | |
| Length to end card, forced or not | | | |
| End card: CTA wording, when the store opens (first tap? end only?) | | | |
| Visual quality vs the game, readability on a small screen | | | |
| Size / load time, FPS on a low-end phone | | | |
| Fidelity to the real game (mismatch = churn) | | | |

Technical facts (downloaded 2026-12-04, AppLovin builds, single HTML with MRAID):
PO2_01 4.7 MB (25 PNG, 4 JPEG, 14 MP3 inlined), PO2_02 4.3 MB (74 PNG, 20 MP3, 2 WASM), PO2_03 3.75 MB (60 PNG,
13 MP3, 2 WASM). All close to the 5 MB ceiling. The WASM in 02 and 03 may be Luna's Physics2D (WASM since Luna 5.0) [?].

Answer format: the winner first with the reasons (performance = IPM / CTR + install quality), then per ad: works,
to improve (each improvement as a testable A/B hypothesis). The file names hint at the iteration history
(`pl14_002` vs `pl63_025` / `pl65_021`: later concepts, more variants): a concept that reached variant 21-25 was
probably iterated because it performed; say so as a hypothesis, not a fact.

## Exercise 2: 200 Card Factory playables in a month

Points to cover ("scale without chaos"):
- **Not 200 builds**: ~8-12 **concepts** (mechanic/hook) x ~4-6 **themes/art skins** x ~3-5 **parameter variants**
  (difficulty, length, CTA timing, colours, copy) via Playground fields = 200 deliverables from ~10 Unity projects.
- **Prep (week 0)**: deconstruct the game and top competitors' playables, pick concepts from data (what wins
  for the game's own ads and the category), a shared Luna template (input, tutorial hand, end card, CTA, analytics,
  localisation, size budget, QA checklist), an asset kit from the game team, naming convention and tracking board.
- **Variation vs innovation**: ~70% iterations of proven winners, ~20% adjacent ideas, ~10% bold new concepts;
  kill fast on data (IPM, CTR, engagement, completion), double down on winners each week.
- **Planning**: per-week cadence (brief Mon, build, QA, launch, read data the next week); time per item: new concept
  3-5 dev-days, new skin 0.5-1 day, parameter variant ~1 hour (mostly QA + export).
- **Team**: e.g. 3-4 playable devs (Unity + Luna), 1 tech artist / 2D-3D artist, 1 motion/UI artist, 1 QA/export
  (or shared), 1 creative strategist with UA, lead (Ugo) owning concepts, reviews and the template. Who does what.
- **Risks**: network specs (sizes, MRAID), localisation, QA on low-end devices, asset bottleneck, review loops.

Numbers to compute once the structure is fixed: total dev-days, people x days, buffer.

## Exercise 3: 3 Card Factory competitors (playables, not videos)

First: what Card Factory is (store page, genre, core loop), then pick 3 competitors by **learning value**, e.g.:
1. The category leader (same core mechanic, high ad spend): what the market standard looks like.
2. A game whose playables are known to be innovative (different hook or interaction): what to steal.
3. A rising challenger / adjacent genre winning with a twist: what is changing.

Where to find playables: AppLovin / Unity Ads ad libraries, Meta Ad Library (playables show as "playable"),
TikTok Creative Center, Sensor Tower / AppMagic creative tabs (if access), competitor HTML links like Voodoo's.
For each: why chosen, the hook, the interaction, the length, the end card, what Card Factory should test from it.
