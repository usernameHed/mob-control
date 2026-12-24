# Filming Unity for a video: lessons learnt by trial and error

Read before filming or cutting a video of the Unity editor or a game. Add a line when you learn something new (see
README.md).

## 1. Filming setup
- Film in a throwaway project in /tmp that has only the buyer's package imported (a copy of the import-test project).
  Never film in the user's open editor: their layout, scenes and EditorPrefs stay untouched, and the video shows what a
  buyer gets. When the package changes, rsync only the plugin folder and keep Library and the layout.
- Drive the editor with a `[InitializeOnLoad]` driver script that reads request files (`Library/<x>drive/cmd`, one command
  per line, `done` and `errors` files back). Send the real events to the real controls (mclick/mdrag/key/drop), and log a
  mark at each action into `marks.txt`. The drawn mouse is placed on those marks.
- Capture the editor's own pixels (`GUIView.GrabPixels` of every view, popups too, pasted in paint order, JPEG encoding
  off the main thread). Don't record the screen. This works with the editor hidden or behind other apps, with the user at the
  Mac and with other sessions filming on the same screen. Launch the editor hidden: `open -g -j` or a Unity process in
  the background.
- A locked Mac freezes Unity's edit-mode player loop (Time.frameCount stops). Fix: a `manual` mode that runs the needed
  PlayerLoop systems by hand once per editor update (TimeUpdate, Update/LateUpdate, DelayedTasks, Director, Canvases,
  Renderers), plus `Time.captureFramerate = 30`. Each grabbed frame is then exactly 1/30 s, so the clip is a steady
  30 fps however slowly the grab runs (about 6 updates/s while locked). Run the manual pass only when Unity's own loop
  did not run (the Mac may wake up mid-take). Stamp frames by player frames counted.
- Play mode inside a locked editor is unreliable (blank frames, frozen time, one crash). For game montages, make a
  player build with a capture script (`Time.captureFramerate` 30, the camera into a 1920x1080 RenderTexture, overlay
  canvases switched to Screen Space - Camera, scene changes on set frames). Another option is a PlayMode test that saves
  frames.
- Stage Manager resizes windows when they open (one opened at 1611 instead of 1686 wide). Add a `winpos x y w h` command,
  set the size and check it against an old take's frame before filming, otherwise every position in the take is off.
- Check which Unity versions are installed before planning (`ls` the Hub's Editor folder): versions get removed, and
  check scripts must skip the missing ones.
- Never move a native macOS dialog or file panel on camera. Set the value the way the dialog or picker would, and cut
  the dialog out (a dip to black over a reimport).

- Say what you do with the Mac, only while you do it: "taking control" (mouse, keys, focus: hands off), "filming this window" (an outline round just it), "filming in the background" (the Mac stays free), "waiting for you" when the person is busy. A label left on after a step (a run cut off) misleads: make labels expire on their own.

## 2. Capture and encode pitfalls
- Frame-rate rounding: times.txt had 3 decimals (0.067 > 2/30). Every 3rd frame was a copy and the next one was skipped,
  so every take had a 20 fps judder that the user saw as "laggy" animations. Compare with a half-frame margin
  (`t <= i/30 + 0.5/30`). When motion looks jerky, step through the clip frame by frame and look for duplicated frames.
- macOS menus (GenericMenu, popup fields) are native NSMenus: no editor grab or locked screen sees them. Build the real
  menu (Unity's own menu builder), show its items in Unity's UIElements `GenericDropdownMenu` inside the view, and have
  the pick call the real item's callback. Tell the user the menu has Unity's dropdown look. Another option is to draw it from
  the real entries.
- Blur or paint out what doesn't belong in a buyer's view: the toolbar's account initials, the status bar's last console
  line (import warnings of the throwaway project), the first cyan Play frame (URP compiling), and stats/FPS HUDs (under a
  fixed capture clock they show the capture's speed).
- A typed value can be lost when the key arrives in the same update as the focus click (worldUp "1" stayed 0 twice).
  Wait about 8-14 frames after a click before typing, and check the field in the last frame of the take.
- Popups first: when popups are searched first for input, keys go to a popup that isn't open, and the "close popups"
  command once closed a docked window. Route keys to the focused window. Close popups only by type (Color Picker, Add
  Component).
- Stop an animation before it loops: a Stop after the loop restarted left the object at its max scale.
- Things the driver changes stay changed: EditorPrefs are global (`ComponentSearchString`). Note them and put them back.
- Finder (or any app driven by script) moves its window on each scripted select. Keep one still per state and line them
  up with phase correlation.
- A driver that forces editor updates can expose real bugs, for example an intermittent empty bake that showed up only
  while filming. Note it in the plugin's audit notes and don't hide it in the cut.
- When the screen recording catches the user's still pointer, paint it out. The mouse is always drawn.

## 3. A reviewer's recurring notes, as rules (apply before they have to say them)
- After a scene or part appears, hold 0.5-1.5 s before the mouse moves. After a caption appears, wait 1.5 s before moving.
- After a click the mouse never goes back. It waits or moves on to the next target. Check every mouse path by script
  (no back-and-forth without a click in between).
- The mouse stays still while typing.
- Every drag shows what is dragged under the cursor (icon + name, like Unity's drag ghost) all the way to the drop. A
  special drag gets a coloured label ("from other scene") and goes a bit slower.
- On a + button: the click feedback first, the new item appears at once, a ~1 s rest, then the mouse moves. When a long
  trip comes next, go at once and faster.
- Fast glides for routine steps (picking from a list, drag after a menu pick). Slow down only for the key moment.
- Don't zoom out and back in for one drag. Let the mouse leave the zoomed frame and show the drag ending in it. Zoom out
  before the mouse moves, never during.
- Zoom first, hold until the zoom ends, then start the effect, even if the click happened before. Play can start just
  before the zoom ends, with that stretch slightly faster.
- Let animations finish (to the last key, e.g. 2.4 s) before the mouse moves again. Don't wait too long between an
  unfold and the next click.
- Captions go centred low, never over the UI being used or over an open menu. Hide them while a menu is open.
- No inset that repeats a view already on screen. Show the whole editor, then zoom on the Game view for the result.
- If the video needs a workaround, fix the product. For example Animate now fills its own empty target when added, and
  the demo's Invoke switches Runtime Only calls to Editor And Runtime. Then film the simpler real flow.
- Demo effects must be big enough to read at video size (pops, flashes, a light in a doorway). Make small, true effects
  bigger in the demo scene rather than cutting them.
- Order: first part very simple (one object, one component, a curve preset), then the breadth (a montage of 2 scenes,
  ~5 s each), then the key feature explained slowly with highlights (outline blinking twice, then the caption).
- Use red BEFORE / green AFTER only when the user asks for it. Show the competitor's real behaviour only (Unity's real
  UnityEvent menu, real refusals), checked first. Never draw a fake failure. When in doubt, drop the comparison.
- A code card shows the real public API, compile-checked in the film project, plus the list of scripts it covers. Measure menu item positions from the real highlight, never guess them.

## 4. Demo scenes made for videos
- Build demo scenes with a batch builder script, test them (EditMode + PlayMode), and ship them in the package so buyers
  see the same thing. Add a Previous / Next bar between scenes (keys too).
- Keep a "take-start" copy of the scene in the state where the take begins (component removed, event emptied), and put
  it over the package's copy in the film project only. Keep the .meta GUIDs.
- Unity's Default-Material is pink in URP. Use the demo's own shader or material and check with a render.
- Renames keep GUIDs (.cs and .meta). A rebuild may churn fileIDs in other scenes: restore those from git.
- Keep personal or game names out of demo and test text: plain words.

## 5. Review loop
- Keep one script per version (each imports the previous one and overrides only what changed), renders of one part
  at a time, a script writing the take's commands, one notes file per round (the reviewer's notes word for word with their timestamps), and a progress file with "IN PROGRESS / NEXT" steps so a cut-off run can resume.
- Never overwrite a take's clip that an older version used: give new takes new names.
- Before changing anything, look at the old version's frames at each note's time. After the render, make sheets at
  0.25-0.5 s around every note plus full-size frames, and scan the whole video at 1 s.
- Long takes and renders: run agents in the foreground or keep them reachable (SendMessage). Background agents die when a
  dashboard or Unity answer ends.
- At the end, list what is real and what is drawn (mouse, drag labels, outlines, zooms, captions, code card).

## 6. Delivery
- `![name](absolute path.mp4)` in the answer (the dashboard makes it a playable card), plus the sheet PNG, the length,
  and what changed per note.
- YouTube: upload as Unlisted (making it Public is the user's click; Claude's safety rules block it anyway). Use the store
  cover as the thumbnail and put the store link first in the description, and the video first in the store page's
  gallery. The gallery refuses GIFs.
- A new upload means a new link: replace it in the draft and remove the old one there. Delete old videos only when the user
  asks.

## 7. More pitfalls found later
- Screen recordings have a variable frame rate (a still screen = no frames). Read them with a seek about 10 s early and `fps=30`, then skip up to the time; never a plain seek.
- YouTube's player draws its like / share buttons over the bottom-right corner. Put captions bottom left or centred, and check a frame of the published video.
- Before filming Chrome, hide the bookmarks bar or use a fresh profile (`--user-data-dir`, no extensions). On clips already filmed, paint the toolbar over.
- Headless Chrome renders can come out with a white strip at the bottom, and sometimes hang. Check the bottom rows of every card, kill and render again (up to 3 tries).
- Music never loops. If the video is longer than the track, slow the track slightly (`atempo`, pitch kept, not below about 0.85). Otherwise cut it with a 3 s fade.
- To shorten a whole video by a few seconds, speed every frame evenly (`setpts`), then fit the music after.
- Scripted type-then-send: wait until the typing ends before Send, or a cut message goes out.
- When the real prompt must say more than the video shows, put the shown words first, a blank line, then the rest; crop the bubble with its own pixels.
- Clips cut to another size need their own crop when read: a crop meant for another size is silently clamped and shifts the picture.
- Show the user you are filming: a red outline and a "REC" label on every screen for the whole take. Before each step, wait until keyboard and mouse have been idle about 20 s. Never film over the person. Post one progress line per step.
- A locked Mac stops the editor taking request files. Finish every Unity-side step before long renders, and keep the screen awake (`caffeinate -dis`).
- Keep every script compiling during a take (watch the log for `error CS`): a broken script can push Unity into Safe Mode.
- While the Mac is locked, key events do not reach fields. Write the letters into the field's own data, one per editor update (same letters, no caret), and say so.
- Unity's own Scene-view click selection could not be replayed by sent events: set the selection from the take script and say so.
- Another agent may film on the same screen: capture the window by id or with `GrabPixels`, make an overview sheet (a frame every 5 s) and use only clean stretches.
- When an AI tool's real answer is filmed, move aside project notes that reveal the demo is staged (a planted bug); otherwise the AI says so in its answer. Put them back after.
- For screenshots without personal config (global skills, account), start Unity with a clean HOME (links to the real one without the personal folder).
- On a 1x screen the editor is at most about 1920x946: take window shots 1:1 at the largest size that fits, never scaled.
- A game shot that looks wrong in a build: play the scene in Play mode with a temporary driver script (smooth path, slow follow camera) that saves each frame from a RenderTexture at the exact target size, with `captureFramerate = 30`. Paste it into the real frame, then delete the script.
- After filming, restore the editor layout, the scene (git, only once the editor has unloaded it), the platform / build target and the build-hook settings you changed. Kill your servers, close your windows, and diff `git status` against the start.
- Draw a native macOS popup menu from its real entries: it opens over the field with the ticked entry on top of the field's text, and is as wide as the popup.
- A YouTube thumbnail is the store cover cropped to 1280x720. For a browser-driven upload, re-encode a copy under about 10 MB.
  When it is only a little over, copy the video stream and lower the audio bitrate (96k): the picture stays identical.
- Countless small objects (100k-1M balls) read as a flat carpet from afar. In the film copy only, make them bigger, start the camera close over the pour so single objects read, then pull back slowly to show the scale; keep the close part at least 3 s in the cut.
- A git host may refuse files over 100 MB, and crf 23 is not enough for noisy footage (thousands of balls: 113 MB for 2 min). Encode in two passes at a fixed bitrate (5.2 Mbit/s = about 85 MB for 2 min at 1080p) and check the size before committing.
- A run cut off mid-way: list the take folders in /tmp and make a sheet of each before filming again. Frames plus their times and marks files are enough to reuse a take.
- Play after an editor part: copy the Scene view camera (position, rotation, field of view) onto the game camera before Play and keep the cut's zoom rect the same across the Scene-to-Game switch, so the game opens on the same angle. Keep the moved object selected through a rebake: deselecting reflows the Inspector and the overlay panel, which reads as a jump cut just before the click.
- Windows screen capture in a Windows PowerShell 5.1 (.NET Framework) helper: Graphics.CopyFromScreen throws on SourceCopy | CaptureBlt ("not a valid value for the enum CopyPixelOperation"). Call BitBlt from GetDC(0) with 0x00CC0020 | 0x40000000 instead.

- Filming UI into a render texture: move every Overlay canvas to Screen Space - Camera on a camera of its own, placed near the origin (a camera 100,000 units away garbles text: float precision), then rebuild the texts and layouts once (TMP_Text.ForceMeshUpdate, LayoutRebuilder) or they keep the old scale.
- A floating editor popup (a window shown with ShowPopup) does not get clicks sent to the main window: send the mouse events to that window itself (EditorWindow.SendEvent with its local point). Popups that toggle from a menu item: open them only when they are not already open.
- A hidden editor (opened in the background) does not reimport a changed script by itself: run the Assets/Refresh menu item, then wait for the new assembly before sending commands that use it.
- Unity 6.6 has a new Hierarchy window (no SceneHierarchyWindow, no m_SceneHierarchy): code that folds scenes through the old one does nothing there; check the window type before relying on it.
- A hidden editor in Play runs its player loop very fast (deltaTime ~0.001 s): a take graded per editor update shows the game in slow motion. Set Time.captureFramerate = 30 right after entering Play (entering Play resets it): one game frame = 1/30 s, real time on the film.
- A hidden editor's main window snaps to the screen it opens on (a 1920 px size on a 1728 px laptop screen comes back as 1726): read the real size (window rects) before writing click coordinates.
