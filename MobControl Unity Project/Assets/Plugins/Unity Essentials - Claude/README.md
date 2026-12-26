# Claude in Unity (UnityEssentials - Claude chat)

Claude's chat inside the Unity editor. Ask in plain words, show it a drawing, a picture or a file: Claude Code reads your
project, edits the scripts, and checks its work in the editor (it recompiles, runs your tests, reads the console, plays the
game). Editor only: nothing of it goes into your builds.

## What you need
- Unity 6 (6000.0 or newer).
- Claude Code, Anthropic's command line tool, on this computer.
- A Claude plan (Pro or Max), or an Anthropic API key (you pay for what you use).

## Get started (once)
1. Open the window: the Claude button on the main toolbar, or the menu Unity Essentials > Claude > Open (Ctrl/Cmd+Shift+K).
2. The connect page walks you through three steps:
   - **Install Claude Code**: "Install it for me" opens a terminal running Anthropic's own installer
     (https://code.claude.com/docs/en/setup).
   - **Choose how Claude is paid**: "Sign in to Claude" (a terminal runs `claude auth login`, your browser asks you to
     allow it), or paste an API key (create one at https://platform.claude.com/settings/keys).
   - **Start chatting**.
3. On a first chat in a project, Claude offers to write a short `CLAUDE.md` about your project, so it knows it from then on.
   Read it, then Apply (or skip).

## Using it
- Type and press Enter (Shift+Enter for a new line). Each conversation is a tab; the "+" by the tabs starts a new one.
- **Pictures and files**: paste a picture (Ctrl/Cmd+V), drop files or videos anywhere on the chat, or use the "+" by the box.
- **Draw** (✎): draw on your screen to show Claude where; it gets the drawing and what was under it.
  On a picture of the chat or of the box: click it to see it big, then ✎ to draw on it; the drawn copy joins your question.
  Copy it (Ctrl/Cmd+C, or the two sheets) to paste it in any app, or save it (↓) as a PNG.
- **Record a clip** (●, Mac and Windows): films the Unity editor's window for up to a minute (click again to stop); the clip
  joins your question like a dropped video. The first time, macOS asks to let "Unity Essentials Capture" record the screen;
  on Windows nothing to install (Windows PowerShell films, Unity encodes the clip), a red outline shows while it films.
- **✦ panel**: what Claude knows and can do here: the files it reads, its skills, its connections (the Unity editor, the
  editor bridge, builds, Chrome, MCP servers).
- **Usage ring**: your plan's weekly use, the model and the effort Claude uses.
- **Stop** (■) stops Claude at any time.
- **Where you are**: one quiet line above the box, like Unity's status bar: the mode (Editor, Play, paused, compiling, shown with Unity's Play and Pause icons; the
  frame rate and the time scale in Play), a prefab open in isolation, the open scenes (the active one brighter, ● when
  unsaved; 2 or more fold into one list, a pick selects the scene), the selection, the console's errors and warnings, the profiler, the git branch and how many files changed, the
  build target and the render pipeline. Faint when all is normal, coloured when something matters; each chip opens or
  pings its thing. Claude gets the same facts with every question. Right-click a part to hide it (Undo brings it back, the menu also opens Settings;
  Settings shows or hides each part).
- Settings: Project Settings > UnityEssentials > Claude (text size, let Claude run commands or only edit files).
  Right-click the main toolbar to show, hide or move the Claude button.
- To keep Claude from changing a project, put an empty file named `.claude-read-only` at its root: it then only reads.

## Privacy
Everything runs through your own Claude Code, with your own Claude account or API key. This package has no server: nothing
is sent to us. Your questions and files go only where Claude Code itself sends them (Anthropic, under your account's
terms). Your chats stay in this project's `Library` folder; an API key typed here is kept in this computer's editor
preferences, never in the project.

Claude edits files in your project: use version control (git) so you can always look at and undo its changes.

## Versions
The version and an About box: Project Settings > UnityEssentials > Claude, the window tab's menu (its "..."), or
Unity Essentials > Claude > About.
- 1.1.0: better click to talk: Whisper on this computer, any language, offline and free (an optional one-time download of
  about 600 MB, offered by the microphone or the setup card: whisper.cpp from GitHub and OpenAI's Whisper model from
  Hugging Face, both MIT licensed, checked against fixed SHA-256 hashes, kept in your user folder for every project);
  right-click a message to Reply with a quote; right-click a tab to Rename it or open the conversation in the
  terminal or VS Code; while Unity is busy (compiling, importing), a small Claude button keeps the chat at hand; an
  Install button per Unity tool on the ✦ panel; bold or italic links show as links; Windows: screen capture, clip
  recording and draft file names fixed.
- 1.0.0: first release.

## Support
Unity Essentials, by UsernameHed: ask on the package's page on the Unity Asset Store.
