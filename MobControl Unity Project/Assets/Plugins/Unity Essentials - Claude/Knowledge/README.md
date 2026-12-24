# Knowledge: what Claude learnt working in Unity

Notes Claude keeps for itself, learnt by trial and error while working in Unity projects: how to test, how to drive the
editor, how to film it. The chat window tells Claude they are here; they apply to any Unity project.

- `UNITY-TESTING.md`: testing and checking work in Unity (copies of the project, Play mode, crashes, the editor's UI,
  render pipelines, performance).
- `UNITY-EDITOR-TOOLS.md`: making editor tools (version differences, data safety, secrets, editor performance, Scene view
  and inspector behaviour, running processes on macOS and Windows).
- `UNITY-ASSET-STORE.md`: building, uploading and updating an Asset Store package, review, the store page and its media.
- `UNITY-WEBGL.md`: making a WebGL build small and smooth (what weighs, draws, frame clock, code stripping, assets).
- `UNITY-VIDEO.md`: filming the Unity editor and a game for a video (capture, timing, the mouse, captions, delivery).

## The rule: save what you learn, as you learn it
Whenever something costs a retry (a test that hung, a popup, a crash, a wrong assumption about Unity, a fix the user had to
ask for twice), add one short line to the right file **in the same session**, before moving on: what happened, and what to
do instead. Plain words, one fact a line, no project or person names (these notes ship with the plugin). Remove a line once
it turns out wrong. A note written now saves the next session from the same mistake; a note forgotten is paid for again.
