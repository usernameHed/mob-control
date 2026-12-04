# GAME: Mob Control, what to recreate

Research of 2026-12-04 (web sources below). **[EST]** = our estimate, no published number. **[CHECK]** = from memory of
footage, confirm by playing the real game on a phone (install it, record 2-3 min) before tuning.

## The game

- Voodoo, launched 2021-04-13 (prototype by Vincent Bourcois in about a week). ~300M downloads, $200M+ yearly
  run-rate. Store pitch: "aim and shoot at gates to multiply your mob, then send Champions to break through enemy
  mobs and reach their bases". Voodoo's GM: "an oddly satisfying game where you move a cannon left to right", "one
  character can become a hundred".

## Core loop and controls

- **Portrait, one lane.** Blue cannon bottom centre, red enemy base at the top.
- **Hold anywhere = fire** a continuous stream of small blue stickmen. **Drag horizontally = slide the cannon** 1:1
  with the finger. No aim angle: shots always go straight up the lane. Lift = stop firing.
- **Champion meter**: fills while firing; when full it pulses yellow and the next release launches a giant unit
  (sources disagree: release / tap / automatic; we pick "fills while firing, launches by itself when full, or on
  release" [CHECK]).
- **Gates**: translucent panels across the lane, big white number: `x2`, `x3`, `+10`, `+20`. Every blue unit passing
  through spawns copies on the far side. Some gates slide side to side. Red gates subtract or divide. The giant is
  multiplied too. **A clone is never multiplied again by the gate that made it** (else counts explode) [CHECK].
- **Enemies**: red stickmen stream down from the base. **Blue meets red: both die, 1 for 1.** Enemy giants (big red,
  many HP) crush several small units.
- **Enemy base**: tower at the top with an HP number; each blue unit reaching it removes 1 HP [EST], giant 10-50.
  Win: HP 0, the tower collapses. Lose: red units reach the cannon line ("BATTLE FAILED").
- Extras in the real game (skip unless time): pushable blocks, moving barriers, bumpers, speed pads, several
  bases per level.

## Numbers to start from [EST]

| What | Start value |
|---|---|
| Fire rate | 6-8 units/s (a Playground parameter) |
| Blue run time over the lane | 3-4 s; red a bit slower |
| Gates per screen | 2-4, `+5..+20` and `x2..x5`; one jackpot (`x5`) behind a moving obstacle |
| Moving gate | about one lane width every 2 s |
| Units on screen | 30-80 early, 150-300 at the climax (cap what is drawn, show the true count) |
| Champion meter | full after 3-5 s of fire |
| Base HP | falls at 25-35 s with good gate choices (e.g. 300) |
| Enemy waves | 5-15 every 2-3 s, one red giant (~20 HP) around 15 s |

## Look

- Camera: fixed perspective behind and above the cannon, 45-60 degrees down, looking up a straight lane [CHECK].
  Slight push-in or shake on big moments, no rotation.
- Low poly, flat saturated colours, soft blob shadows. Blue player side vs red enemy side. Pale ground, bright sky.
- Stickmen: capsule bodies, no faces; giants are the same model ~3x.
- VFX: coloured puff where blue and red cancel; gate flash + spray of clones; base cracks, HP number shakes, base
  explodes into chunks; optional floating numbers.
- UI: level number, coins at the top; HP above the base; champion meter near the cannon; optional army count.
- Feedback: cannon scale punch per shot, gate punch + number pop, shake on giant launch and base break, short
  slow motion on the final hit.

## Ads that work (third-party estimates, 2026)

1. Cannon + `x2` gate defending against waves (~48M impressions): ends on "BATTLE FAILED" at ~35 s, cut to end card.
2. Row of `+1` gates vs a yellow `+99` behind a grey wall (~33M): "choose the right gate".
3. Giant skeleton boss, HP 9999 draining (~20M): fails with 4105 left, end card.

Pattern: a near miss with a big number left over ("I could do better"). Voodoo says low-production creatives often
beat polished ones on CPI; Unity Ads standalone playables converted best for Mob Control.

## Our playable script (proposal, ~30-40 s)

| Time | What happens |
|---|---|
| 0-3 s | Something moves before the first touch: a few blue units already running. Hand cursor "HOLD & DRAG" toward an `x3` gate. |
| 3-15 s | Player fires. A moving `x2`, a `+10`, a red `-5`. Red waves come down. |
| ~12 s | Champion meter full, "RELEASE!", the giant goes through a gate and becomes several giants. |
| 15-30 s | A red giant. A jackpot `x5` behind a moving barrier. |
| 30-40 s | Base HP drains, slow motion on the last hit, base explodes, "WIN", coins fly, end card + CTA. |

Fallback: idle or timer -> "BATTLE FAILED, TRY AGAIN?" -> CTA. Variant to A/B later: 5 s AI fail first, then "Your turn!".

## End card

Logo (in the assets), hero shot of a big blue crowd vs the red base, one big pulsing button "PLAY NOW", whole screen
tappable after the win. 2-4 words of copy at most (players read end cards ~0.7 s).

## Sources

- https://apps.apple.com/us/app/mob-control/id1562817072
- https://www.pocketgamer.biz/mob-control-hybridising-a-hypercasual-hit/
- https://naavik.co/podcast/inside-voodoos-1-hit-the-story-of-mob-controls-200m-rise/
- https://www.blog.udonis.co/mobile-marketing/mobile-games/mob-control
- https://www.baijing.cn/article/57328 (creative ranking)
- https://voodoo.io/join-our-creative-team
- https://unity.com/resources/voodoo
- https://docs.unity.com/acquire/en-us/manual/end-cards-playable
- https://mobcontrolonline.com/ , https://www.yunnx.com/games/2277.html (fan descriptions of the controls)
- Reference videos to pull: https://ads.tiktok.com/business/creativecenter/inspiration/topads/pc/en
