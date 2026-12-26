// Development hooks only (left out of the store copy): the screenshot test window (ClaudeShots) and the store video's driver (ClaudeDemo).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    public partial class ClaudeChatWindow
    {
        [SerializeField] private bool _forShots; // kept through a recompile, so the hook finds its own window again

        /// <summary>A floating window of its own for the screenshot hook: resizing a docked window would pull it out</summary>
        internal static ClaudeChatWindow ForShots()
        {
            ClaudeChatWindow w = Resources.FindObjectsOfTypeAll<ClaudeChatWindow>().FirstOrDefault(x => x._forShots);
            if (w != null)
            {
                return (w);
            }
            w = CreateInstance<ClaudeChatWindow>();
            w._forShots = true;
            w.titleContent = new GUIContent("Claude (screenshot test)", ClaudeMark.Icon(32));
            w.Show();
            return (w);
        }

        /// <summary>The "Drop here" outline shown or hidden, for the store video's recording of a drop</summary>
        internal void DropZoneForShot(bool on)
        {
            VisualElement zone = _chat?.Q(className: "drop-zone");
            if (zone != null)
            {
                zone.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                zone.BringToFront();
            }
        }

        /// <summary>Two messages kept for later, drawn only (never saved): the screenshot hook checks how they look</summary>
        internal void ShowKeptForShot()
        {
            _next = KeptMessages.Join(KeptMessages.Join(null, "A first message written while Claude works", new List<string>()), "And a second one, joined to it", new List<string>());
            _nextChangedAt = EditorApplication.timeSinceStartup + 600; // the server's copy (none) does not wipe it meanwhile
            RenderThread(scrollToEnd: true);
        }

        /// <summary>A turn Claude still works on, with a message it read while working (answered, the work went on) and one
        /// it has not read yet, drawn only (never saved): the screenshot hook checks how they look. The real conversation
        /// comes back at the next read</summary>
        internal void ShowWhileWorkingForShot()
        {
            long now = ClaudeText.NowMs();
            Ask fake = new Ask
            {
                id = "ask_shotworking", prompt = "Build the Android version and upload it", engine = "claude-code", status = "running", createdAt = now, updatedAt = now,
                blocks = new List<AskBlock>
                {
                    new AskBlock { kind = "thinking", text = "Starting the build" },
                    new AskBlock { kind = "tool", text = "Bash ./build.sh android" },
                    new AskBlock { kind = "asked", id = "add_shot1", text = "How long does a build take?" },
                    new AskBlock { kind = "text", text = "About 4 minutes for Android. Going on with the upload." },
                    new AskBlock { kind = "tool", text = "Bash ./upload.sh" },
                },
                added = new List<AskAdded>
                {
                    new AskAdded { id = "add_shot1", text = "How long does a build take?", at = now },
                    new AskAdded { id = "add_shot2", text = "And send me the link once it is up", at = now },
                },
            };
            _thread.Add(fake);
            _nextRefresh = EditorApplication.timeSinceStartup + 15; // read again then: the real conversation back
            _nextPoll = EditorApplication.timeSinceStartup + 30;    // never polled meanwhile (the server has no such question)
            RenderThread(scrollToEnd: true);
        }

        internal void NewConversationForShot()
        {
            NewConversation();
        }

        internal void CloseNewForShot()
        {
            CloseNew();
        }

        internal void PasteForShot()
        {
            PastePicture();
        }

        internal void OpenBoxPictureForShot()
        {
            VisualElement first = _composerPics.Query(className: MediaView.MediaClass).First();
            if (first != null)
            {
                MediaView.Open(first);
            }
        }

        /// <summary>The first picture of the box big, a circle drawn on it; <paramref name="done"/>: Done pressed too</summary>
        internal void DrawOnBoxPictureForShot(bool done)
        {
            if (rootVisualElement.Q<MediaView>() == null)
            {
                OpenBoxPictureForShot();
            }
            // once its picture is loaded
            rootVisualElement.schedule.Execute(() => rootVisualElement.Q<MediaView>()?.DrawForShot(done)).ExecuteLater(500);
        }

        /// <summary>A question as just typed (drawn only, never sent), then the server read again: it must stay</summary>
        internal void LocalQuestionThenReloadForShot()
        {
            _thread.Add(new Ask { id = "ask_test" + RandomId(8), prompt = "A question just sent (test, never sent)", status = "queued", project = _project, createdAt = ClaudeText.NowMs(), updatedAt = 0 });
            RenderThread(scrollToEnd: true);
            _ = Reload(scrollToEnd: true);
        }

        /// <summary>The newest answer of the open conversation pinned (pin a message with a link)</summary>
        internal void PinLastAnswerForShot()
        {
            Ask last = _thread.LastOrDefault(a => !IsLocal(a));
            if (last != null && !IsPinned(last.id, "a"))
            {
                _ = PinMessage(last.id, "a", true, "");
            }
            Debug.Log($"Claude chat test: pinned the answer of {last?.id} in {_root}");
        }

        /// <summary>One message pinned or unpinned by its id ("last": the newest question), as from its menu</summary>
        internal void PinForShot(string id, string side, bool on)
        {
            if (id == "last")
            {
                id = _thread.LastOrDefault(a => !IsLocal(a))?.id;
            }
            if (string.IsNullOrEmpty(id))
            {
                return;
            }
            _ = PinMessage(id, side, on, "");
            Debug.Log($"Claude chat test: {(on ? "pinned" : "unpinned")} {id} ({side}) in {_root}");
        }

        internal void OpenPinListForShot()
        {
            if (_pinBar.childCount > 1)
            {
                OpenPinList(_pinBar[1]);
            }
        }

        internal void AddFileForShot(string path)
        {
            AddFile(path);
        }

        /// <summary>A finished answer with this text, shown here only (never sent), to look at how an answer draws</summary>
        internal void AnswerForShot(string text)
        {
            _thread.Add(new Ask { id = "ask_test" + RandomId(8), prompt = "A test question (never sent)", status = "done", project = _project, createdAt = ClaudeText.NowMs(), updatedAt = ClaudeText.NowMs(), blocks = new List<AskBlock> { new AskBlock { kind = "text", text = text } } });
            RenderThread(scrollToEnd: true);
        }

        internal void VideoPeekForShot(string path)
        {
            MediaView.OpenFile(rootVisualElement, path);
            MediaView view = rootVisualElement.Q<MediaView>();
            // once the video is prepared (the hover does nothing before), then time for the preview's frame
            rootVisualElement.schedule.Execute(() => view?.PeekForShot(0.4f)).Every(250).ForDuration(2500);
        }

        internal void OpenFirstPreviewForShot()
        {
            VisualElement card = _body.Query(className: "file-preview").Last() ?? _body.Query(className: MediaView.VideoClass).Last();
            if (card != null)
            {
                MediaView.Open(card);
            }
        }

        internal void UsageForShot()
        {
            ShowPage(); // back from a connect shot; the panel places itself under the ring once the window is laid out
            UsagePanel.Open(rootVisualElement, _ring, LastContext(), () => { });
        }

        /// <summary>The connect page in the test window, as someone signed out sees it (nobody is signed out for it)</summary>
        internal void ConnectForShot()
        {
            rootVisualElement.Query(className: "proj-backdrop").ForEach(e => e.RemoveFromHierarchy()); // a panel left open by a shot before
            _signIn.style.display = DisplayStyle.Flex;
            _chat.style.display = DisplayStyle.None;
            _ = CheckConnect();
        }

        /// <summary>An empty chat: the setup card, with Unity's tools</summary>
        internal void SetupForShot()
        {
            ShowPage(); // back from a connect shot
            NewConversation();
        }

        /// <summary>The setup as proposed (a made-up answer, never sent), its Apply bar with Unity's tools under it</summary>
        internal void SetupApplyForShot()
        {
            ShowPage();
            NewConversation();
            _thread.Add(new Ask { id = "ask_test" + RandomId(8), prompt = ProjectSetup.Label(), status = "done", project = _project, createdAt = ClaudeText.NowMs(), updatedAt = ClaudeText.NowMs(), blocks = new List<AskBlock> { new AskBlock { kind = "text", text = "Here is the setup I propose (a test answer, never sent)." } } });
            RenderThread(scrollToEnd: true);
        }

        internal void KnowsForShot()
        {
            ShowPage(); // back from a connect shot
            // once the window is laid out: the panel is placed under the button
            rootVisualElement.schedule.Execute(() => ClaudeKnows.Open(rootVisualElement, _knowsButton, () => { })).StartingIn(400);
        }

        /// <summary>The record button's menu (what to film) open above it, once the window is laid out</summary>
        internal void RecordMenuForShot()
        {
            ShowPage();
            rootVisualElement.schedule.Execute(() =>
            {
                if (_recordButton != null && _recordButton.panel != null)
                {
                    OpenRecordMenu();
                }
            }).StartingIn(400);
        }

        internal void SwitchForShot(string key)
        {
            SwitchProject(key);
        }

        // ---- the store video's driver (ClaudeDemo) ----

        internal bool IsShotWindow { get { return (_forShots); } }

        internal bool IsBuilt { get { return (_input != null && _input.panel != null); } }

        internal void DemoStart()
        {
            ShowPage();
            StartLocal();
        }

        /// <summary>The question typed letter by letter, as a person would, then sent</summary>
        internal void DemoAsk(string text)
        {
            _input.Focus();
            _input.value = "";
            int at = 0;
            IVisualElementScheduledItem typing = null;
            typing = _input.schedule.Execute(() =>
            {
                at = Math.Min(text.Length, at + 2);
                _input.value = text.Substring(0, at);
                _input.SelectRange(at, at);
                if (at >= text.Length)
                {
                    typing.Pause();
                    _input.schedule.Execute(() => _ = Send()).StartingIn(500);
                }
            }).Every(45);
        }

        internal void DemoNew()
        {
            NewConversation();
        }

        internal void DemoSetup(bool apply)
        {
            if (apply)
            {
                SendSetup(apply: true);
            }
            else
            {
                StartSetup(newConversation: true);
            }
        }

        /// <summary>The drawing as the ✎ button makes it, over a capture made outside Unity, a circle drawn round a point of the
        /// screen: the picture and its note join the box</summary>
        internal void DemoDraw(string capture, Vector2 centre, float radius)
        {
            Rect button = _drawButton != null ? _drawButton.worldBound : new Rect();
            button.position += position.position;
            ScreenDrawWindow window = ScreenDrawWindow.Open(capture, (picture, note) =>
            {
                AddFile(picture);
                if (note != null)
                {
                    AddFile(note);
                }
            }, button);
            window?.DemoCircle(centre, radius, 1.6f);
        }

        internal void DemoClearBox()
        {
            _pics.Clear();
            RenderComposerPics();
            _input.value = "";
        }

        /// <summary>The words typed letter by letter, not sent (the files and the drawing join them before "send")</summary>
        internal void DemoType(string text)
        {
            _input.Focus();
            _input.value = "";
            int at = 0;
            IVisualElementScheduledItem typing = null;
            typing = _input.schedule.Execute(() =>
            {
                at = Math.Min(text.Length, at + 2);
                _input.value = text.Substring(0, at);
                _input.SelectRange(at, at);
                if (at >= text.Length)
                {
                    typing.Pause();
                }
            }).Every(45);
        }

        internal void DemoSend()
        {
            _ = Send();
        }

        /// <summary>Files arriving as dropped from the Finder: the green outline a moment, then the files in the box</summary>
        internal void DemoDrop(string[] paths)
        {
            DropZoneForShot(true);
            rootVisualElement.schedule.Execute(() =>
            {
                DropZoneForShot(false);
                foreach (string path in paths)
                {
                    AddFile(path);
                }
            }).StartingIn(900);
        }

        internal void DemoKnows()
        {
            ClaudeKnows.Open(rootVisualElement, _knowsButton, () => StartSetup(newConversation: true));
        }

        internal void TypeForShot(string words)
        {
            _input.value = words; // as typed: the draft saves it
        }

        /// <summary>Everything selected, then Down as Unity sends it: the cursor must land at the end</summary>
        /// <summary>A drag from the middle of the last answer's first text to the middle of its third, sent as the mouse
        /// sends it; what Cmd+C would copy goes to the console</summary>
        internal void SpanDragForShot()
        {
            List<TextElement> texts = _body.contentContainer.Query(className: "answer").ToList()
                .Select(a => a.Query<TextElement>().Where(t => t.selection.isSelectable && (t.ClassListContains("md-p") || t.ClassListContains("md-li-text"))).ToList())
                .LastOrDefault(l => l.Count >= 3) ?? new List<TextElement>();
            if (texts.Count < 3)
            {
                Debug.Log($"Claude chat test: span drag needs an answer with 3 texts");
                return;
            }
            _body.ScrollTo(texts[0]);
            _body.schedule.Execute(() =>
            {
                Vector2 from = texts[0].worldBound.center, to = texts[2].worldBound.center;
                // one event a frame, each sent once the one before was handled, as a hand would
                int step = 0;
                IVisualElementScheduledItem drag = null;
                drag = _body.schedule.Execute(() =>
                {
                    if (step == 0)
                    {
                        Mouse(EventType.MouseDown, from);
                    }
                    else if (step <= 8)
                    {
                        Mouse(EventType.MouseDrag, Vector2.Lerp(from, to, step / 8f));
                    }
                    else if (step == 9)
                    {
                        Mouse(EventType.MouseUp, to);
                    }
                    else
                    {
                        drag.Pause();
                        Debug.Log("Claude chat test: span copies\n" + _spanSelection.Text);
                    }
                    step++;
                }).Every(30);
            }).ExecuteLater(300);
        }

        private void Mouse(EventType type, Vector2 at)
        {
            // through the window, as the mouse comes: the label pressed captures the pointer, as it would for a hand
            SendEvent(new Event { type = type, mousePosition = at, button = 0, clickCount = 1, delta = Vector2.one });
        }

        internal void SelectAllDownForShot()
        {
            _input.SetValueWithoutNotify("one two three");
            _input.Focus();
            _input.SelectRange(0, _input.value.Length);
            using (KeyDownEvent key = KeyDownEvent.GetPooled('\0', KeyCode.DownArrow, EventModifiers.None))
            {
                key.target = _input;
                _input.SendEvent(key);
            }
            _input.schedule.Execute(() =>
            {
                Debug.Log($"Claude chat test: after Down the cursor is at {_input.cursorIndex} of {_input.value.Length}");
                _input.SetValueWithoutNotify("");
            }).ExecuteLater(200);
        }

        internal void OpenProjectsForShot()
        {
            if (_projects != null && _projectSlot.childCount > 0)
            {
                ProjectPicker.Open(rootVisualElement, _projectSlot[0], _projects, _project, ProjectKey.Current, SwitchProject);
            }
        }

        /// <summary>Shift+Enter sent as Unity sends it (the key, then its character), between two words typed in the box</summary>
        internal void ShiftEnterForShot()
        {
            _input.value = "first line";
            _input.Focus();
            _input.SelectRange(_input.value.Length, _input.value.Length);
            using (KeyDownEvent key = KeyDownEvent.GetPooled('\0', KeyCode.Return, EventModifiers.Shift))
            {
                key.target = _input;
                _input.SendEvent(key);
            }
            using (KeyDownEvent character = KeyDownEvent.GetPooled('\n', KeyCode.None, EventModifiers.Shift))
            {
                character.target = _input;
                _input.SendEvent(character);
            }
            _input.schedule.Execute(() =>
            {
                _input.value += "second line";
                Debug.Log("Claude chat test: Shift+Enter gave " + _input.value.Replace("\n", "\\n"));
            }).ExecuteLater(300);
        }

        internal void OpenLastMediaForShot()
        {
            List<VisualElement> items = _body.Query(className: MediaView.MediaClass).ToList();
            if (items.Count > 0)
            {
                MediaView.Open(items[items.Count - 1]);
            }
        }

        /// <summary>The screenshot hook scrolls as a person would, to test that a resize keeps the place read</summary>
        internal void ScrollUpForShot(float fromBottom)
        {
            _body.scrollOffset = new Vector2(0, Mathf.Max(0, _body.verticalScroller.highValue - fromBottom));
            OnUserScrolled();
        }
    }
}
