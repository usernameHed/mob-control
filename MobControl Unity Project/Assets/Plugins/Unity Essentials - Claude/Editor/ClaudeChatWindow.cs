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
    /// <summary>
    /// The Claude chat inside Unity: questions about this project answered by Claude Code on this computer, with the
    /// user's own Claude plan or API key (GuestChat), in conversation tabs, with pictures, files and drawings sent along,
    /// pinned messages and a one-click project setup. The same window can also show an optional owner dashboard's
    /// conversations instead. Split in partial files: SignIn, Composer, Sync, Send, Attachments, Tabs, Scroll, Turns,
    /// Setup, Pins (and Hooks: screenshot and video hooks, not in the store copy).
    /// </summary>
    public partial class ClaudeChatWindow : EditorWindow, IHasCustomMenu
    {
        private const double POLL_WORKING = 1.0;  // the web app reads a question in progress each second (src/lib/ask.ts follow)
        private const double REFRESH_FOCUSED = 5.0, REFRESH_IDLE = 20.0, OUTBOX_RETRY = 15.0;
        // no dashboard (no network, VPN off): asked again after 10 s, then 20, 40... up to 2 minutes, so the chat comes back
        // by itself without asking every few seconds all night
        private const double OFFLINE_RETRY = 10.0, OFFLINE_RETRY_MAX = 120.0;

        private string _project;             // the project shown: this Unity project's own, or another picked in the list
        private List<ProjectInfo> _projects; // every project Claude works in, for the picker
        private double _nextProjects;
        private VisualElement _projectSlot;
        private AsksList _list;
        // kept through a recompile with the window, so its draft can be read back at once (the draft's key is made of it)
        [SerializeField] private string _root; // the open conversation's first question; empty: none yet
        // "+" pressed: a new conversation, empty until its first question is sent. Its own flag, not an empty _root: the
        // refresh opens the latest conversation when none is open, and took the new one for that
        [SerializeField] private bool _startingNew;
        private readonly List<Ask> _thread = new List<Ask>();
        private List<PinInfo> _pins = new List<PinInfo>(); // the open conversation's pinned messages, the oldest first
        private VisualElement _pinBar;
        private int _pinAt = -1;             // the pin the bar shows; -1: the newest
        private KeptNext _next;              // the message kept for when Claude is done in this conversation, as on the dashboard
        private int _keptSaving;             // saves of the kept message still on their way: the server's copy is older
        private double _nextChangedAt;       // changed here: the server's older copy is not taken back for a few seconds
        private double _nextTakeAt;
        private bool _sendNowArmed;
        private bool _offline, _loading, _polling, _sending;
        private double _nextPoll, _nextRefresh, _nextOutbox;
        private int _loadId;                 // the read under way: one given up by Tick is told apart from the next
        private double _loadingSince;
        private int _failedReads;            // reads failed in a row: the next try waits longer (OfflineRetry)
        private bool _visible = true;        // false while docked behind another tab or minimised: no full refresh then
        private string _loadError;           // why the last read failed; null once one worked
        private VisualElement _waiting;      // nothing read yet: Claude's mark spinning and what is happening, not a blank chat
        private ClaudeMark _waitingMark;
        private Label _waitingText;
        private readonly HashSet<string> _openFolds = new HashSet<string>();
        private readonly Dictionary<string, VisualElement> _turnViews = new Dictionary<string, VisualElement>();
        private VisualElement _applyBar; // the setup's Apply button under the last answer, when shown
        private readonly List<string> _pics = new List<string>();
        // the last questions only, as a chat shows them; more come in when scrolled to the top
        // a long chat opens on its last few questions; more come by 8 when scrolled to the top (12 made a
        // tiny scrollbar)
        private const int FIRST_SHOWN = 4, PAGE_SIZE = 8;
        private int _shown = FIRST_SHOWN;
        private VisualElement _toEnd;        // scrolled up: Claude's mark and an arrow, back to the end (dashboard ToEnd)
        private ClaudeMark _toEndMark;
        private bool _wasWorking, _answerReady;
        private bool _stick = true;          // at the bottom: stays there while answers grow and the window resizes
        private float _anchorFromEnd = -1;   // after older questions came in: keep what was on screen in place
        private readonly List<int> _readPath = new List<int>(); // scrolled up: where the element at the top of the view sits,
                                                                 // as child indices: it survives the chat being redrawn
        private float _readRatio;            // how far into it the view starts, as a fraction of its height (text rewraps)
        private bool _settled;               // first drawn at the bottom: from then on, reaching the top means the user scrolled up

        private VisualElement _signIn, _chat, _tabs, _composerPics;
        private EditorContextStrip _context;
        private ScrollView _body;
        private TextSpanSelection _spanSelection;
        private Label _state, _signInError;
        private TextField _input;
        private Button _send, _stop;
#if !UNITYESSENTIALS_CLAUDE_STORE
        private TextField _code;
        private VisualElement _codeRow;
        private VisualElement _ownerBox;
#endif
        // the connect page: each step's state, the key's field, the start button, the dashboard part (its owner only)
        private Label _stepInstall, _stepPlan, _stepKey;
        private Button _installButton, _signInButton, _start, _removeKey;
        private TextField _keyField;
        private double _nextConnectCheck;
        private Button _knowsButton;
        private UsagePanel.Ring _ring;       // the plan's weekly use; opens the plan, the model, the effort and the context

        [MenuItem("Unity Essentials/" + ClaudePreferences.NAME + "/Open %#k")]
        public static void Open()
        {
            // the user's own window wherever it is docked; the screenshot hook's window never stands in for it
            ClaudeChatWindow w = Resources.FindObjectsOfTypeAll<ClaudeChatWindow>().FirstOrDefault(x => !x._forShots) ?? CreateWindow<ClaudeChatWindow>();
            w.titleContent = new GUIContent("Claude", ClaudeMark.Icon(32));
            w.Show();
            w.Focus();
        }

#if UNITYESSENTIALS_CLAUDE_STORE
        private bool _forShots => false; // the screenshot hook's window (ClaudeChatWindow.Hooks.cs) is not in the store copy
#endif

        private void OnEnable()
        {
            // the mark is drawn in memory: Unity restarted brings the window back with its layout, not its icon
            if (titleContent.image == null)
            {
                titleContent = new GUIContent(_forShots ? titleContent.text : "Claude", ClaudeMark.Icon(32));
            }
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            // the Mac helper tools are built the first time they are needed (a few seconds, once per Mac)
            _ = MacCapture.Prepare();
            _ = ScreenReader.Prepare();
#if !UNITYESSENTIALS_CLAUDE_STORE
            _ = ClaudeModels.Refresh(); // the dashboard's current list of Claudes, once per editor session
#endif
        }

        /// <summary>Behind another tab or minimised: the conversation is not read again until it shows</summary>
        private void OnBecameInvisible()
        {
            _visible = false;
        }

        /// <summary>Shown again: read at once, not at the next refresh's time</summary>
        private void OnBecameVisible()
        {
            if (_visible)
            {
                return;
            }
            _visible = true;
            if (!_loading)
            {
                _nextRefresh = 0;
            }
        }

        /// <summary>How long before the next read after this many failed in a row: 10, 20, 40, 80 s, then 2 minutes</summary>
        private static double OfflineRetry(int failed)
        {
            return (Math.Min(OFFLINE_RETRY_MAX, OFFLINE_RETRY * Math.Pow(2, Math.Max(0, failed - 1))));
        }

        /// <summary>Back from the terminal or the browser of a step: its tick shows without a click</summary>
        private void OnFocus()
        {
            if (!DashboardClient.SignedIn && _signIn != null)
            {
                _ = CheckConnect();
            }
        }

        /// <summary>The window tab's menu (its "..."): Settings, as every Unity Essentials window, and About</summary>
        public void AddItemsToMenu(GenericMenu menu)
        {
            menu.AddItem(new GUIContent("Settings"), false, () => SettingsService.OpenProjectSettings(ClaudePreferences.PATH));
#if !UNITYESSENTIALS_CLAUDE_STORE
            if (!GuestChat.Active && DashboardClient.SignedIn)
            {
                menu.AddItem(new GUIContent("Open the dashboard"), false, () => Application.OpenURL(DashboardClient.BaseUrl));
            }
#endif
            if (DashboardClient.SignedIn)
            {
                menu.AddItem(new GUIContent("Sign out"), false, SignOutHere);
            }
            menu.AddItem(new GUIContent("About " + ClaudeAbout.PRODUCT + " " + ClaudeAbout.VERSION), false, ClaudeAbout.Show);
        }
        private void OnDisable()
        {
            EditorApplication.update -= Tick;
            if (!_forShots)
            {
                ClaudeToolbarButton.SetProcessing(false, "");
            }
            SaveDraftNow(); // a recompile or Unity closing: what was typed is on disk before the window goes
        }
        public void CreateGUI()
        {
            // Unity keeps an editor window's fields through a recompile: start again from the last questions, at the bottom
            _shown = FIRST_SHOWN;
            _draftKey = null; // the box is new and empty: it takes its conversation's draft back on the first draw
            _draftDirty = false;
            _stick = true;
            _loading = _polling = _sending = false; // a request cut by the recompile never ends: start clean
            _loadError = null;
            _failedReads = 0;
            _visible = true;
            _nextPoll = _nextRefresh = _nextOutbox = 0;
            _settled = false;
            _anchorFromEnd = -1;
            _project = ProjectKey.Current;
            VisualElement root = rootVisualElement;
            root.AddToClassList("claude-root");
            StyleSheet sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(Path.Combine(Path.GetDirectoryName(AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(this))) ?? "", "ClaudeChat.uss"));
            if (sheet != null)
            {
                root.styleSheets.Add(sheet);
            }
            root.style.fontSize = ClaudePreferences.FontSize;
            root.Add(_signIn = BuildSignIn());
            root.Add(_chat = BuildChat());
            FollowDraft(); // the typed text is back at once, not after the first answer of the dashboard
            BusyCompanion.Start(); // the small Claude button shown over Unity while it compiles or builds
            ShowPage();
            RenderWaiting();
            if (DashboardClient.SignedIn)
            {
                _ = Reload(scrollToEnd: true);
            }
        }

        /// <summary>The text size changed in the settings: open chats follow at once</summary>
        public static void RefreshStyleOfOpenWindows()
        {
            foreach (ClaudeChatWindow w in Resources.FindObjectsOfTypeAll<ClaudeChatWindow>())
            {
                w.rootVisualElement.style.fontSize = ClaudePreferences.FontSize;
                w._context?.Refresh(true);
            }
        }

        private void ShowPage()
        {
            bool signedIn = DashboardClient.SignedIn;
            _signIn.style.display = signedIn ? DisplayStyle.None : DisplayStyle.Flex;
            _chat.style.display = signedIn ? DisplayStyle.Flex : DisplayStyle.None;
        }
        // ---- The chat: conversation tabs, the turns, the box to ask ----

        private VisualElement BuildChat()
        {
            VisualElement chat = new VisualElement();
            chat.AddToClassList("chat");

            // two rows, as the dashboard's chat: the project and the Mac's state on top, the conversations' tabs alone under it
            VisualElement top = new VisualElement();
            top.AddToClassList("top-bar");
            _projectSlot = new VisualElement();
            _projectSlot.AddToClassList("proj-slot");
            top.Add(_projectSlot);
            VisualElement spacer = new VisualElement();
            spacer.AddToClassList("spacer");
            top.Add(spacer);
            _state = new Label();
            _state.AddToClassList("state");
            top.Add(_state);
            // what Claude reads and can do here: its files, skills and connections
            Button knows = null;
            knows = _knowsButton = new Button(() =>
            {
                if (ClaudeConnect.Last == null)
                {
                    _ = ClaudeConnect.Check();
                }
                ClaudeKnows.Open(rootVisualElement, knows, () => StartSetup(newConversation: true));
            }) { text = "✦", tooltip = "What Claude knows and can do here" };
            knows.AddToClassList("icon-button");
            top.Add(knows);
            _ring = new UsagePanel.Ring(() => UsagePanel.Open(rootVisualElement, _ring, LastContext(), () => { }));
            top.Add(_ring);
            Button menu = new Button(ShowMenu) { text = "⋯", tooltip = "More" };
            menu.AddToClassList("icon-button");
            top.Add(menu);
            chat.Add(top);

            VisualElement head = new VisualElement();
            head.AddToClassList("head");
            // the tabs share the row and shrink together, as Chrome's: no scrolling strip
            _tabs = new VisualElement();
            _tabs.AddToClassList("tabs");
            head.Add(_tabs);
            Button newConv = new Button(NewConversation) { text = "+", tooltip = "New conversation" };
            newConv.AddToClassList("icon-button");
            newConv.AddToClassList("tab-plus");
            head.Add(newConv);
            chat.Add(head);
            _pinBar = new VisualElement();
            _pinBar.AddToClassList("pin-bar");
            _pinBar.style.display = DisplayStyle.None; // until a conversation with pins is read: not an empty bar meanwhile
            chat.Add(_pinBar);

            // the vertical scrollbar always there: appearing once the chat is long, it narrowed the text after it was
            // measured, and wrapped lines spilled out of their bubbles
            _body = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden, verticalScrollerVisibility = ScrollerVisibility.AlwaysVisible };
            _body.AddToClassList("body");
            // a selection dragged over several paragraphs, as on the web (a label selects inside itself only)
            _spanSelection = new TextSpanSelection(rootVisualElement, _body.contentContainer);
            // only his own scrolling (wheel, trackpad, the scrollbar) decides where he reads: the scroll view also moves
            // its value itself while it lays out again, and taking that for him made a resize drift to another message
            _body.RegisterCallback<WheelEvent>(_ => OnUserScrolled(), TrickleDown.TrickleDown);
            // a picture or video of the chat offers Reply beside its own Copy, Download, Show and Open
            _body.RegisterCallback<ContextualMenuPopulateEvent>(MediaReplyItem);
            _body.verticalScroller.RegisterCallback<PointerUpEvent>(_ => OnUserScrolled(), TrickleDown.TrickleDown);
            _body.verticalScroller.RegisterCallback<PointerMoveEvent>(e => { if (e.pressedButtons != 0) OnUserScrolled(); }, TrickleDown.TrickleDown);
            // text wraps again when the window is resized: the bottom (or the place read) must not jump
            _body.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => KeepPlace());
            _body.contentViewport.RegisterCallback<GeometryChangedEvent>(_ => KeepPlace());
            // the body and the button back to the end over its bottom, in one box the button is placed in
            VisualElement bodyBox = new VisualElement();
            bodyBox.AddToClassList("body-box");
            bodyBox.Add(_body);
            _toEnd = new VisualElement { tooltip = "Go to the end" };
            _toEnd.AddToClassList("to-end");
            _toEndMark = new ClaudeMark(18);
            _toEnd.Add(_toEndMark);
            Label down = new Label("↓");
            down.AddToClassList("to-end-arrow");
            _toEnd.Add(down);
            _toEnd.RegisterCallback<ClickEvent>(_ => GoToEnd());
            bodyBox.Add(_toEnd);
            _waiting = new VisualElement();
            _waiting.AddToClassList("waiting");
            _waitingMark = new ClaudeMark(32);
            _waiting.Add(_waitingMark);
            _waitingText = new Label();
            _waitingText.AddToClassList("waiting-text");
            _waiting.Add(_waitingText);
            bodyBox.Add(_waiting);
            chat.Add(bodyBox);

            VisualElement composer = new VisualElement();
            composer.AddToClassList("composer");
            composer.Add(_replyBar = BuildReplyBar());
            _composerPics = new VisualElement();
            _composerPics.AddToClassList("pics");
            composer.Add(_composerPics);
            composer.Add(_context = new EditorContextStrip()); // where the person is in the editor, in one quiet line
            VisualElement field = new VisualElement();
            field.AddToClassList("field");
            Button attach = new Button(AttachFile) { text = "+", tooltip = "Add a picture, a video or any file (or drop them on the window)" };
            attach.AddToClassList("icon-button");
            field.Add(attach);
#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN
            Button draw = new Button(DrawOnScreen) { text = "✎", tooltip = DRAW_TIP };
            draw.AddToClassList("icon-button");
            field.Add(draw);
            _drawButton = draw;
#endif
            _input = new TextField { multiline = true };
            _input.AddToClassList("input");
            _input.textEdition.placeholder = "Ask Claude about this project";
            // a click puts the cursor where it lands, as in any chat box: Unity's fields select everything on focus
            _input.textSelection.selectAllOnFocus = false;
            _input.textSelection.selectAllOnMouseUp = false;
            // a long question scrolls inside the box (its height stops at 180 px), as in the dashboard
            _input.verticalScrollerVisibility = ScrollerVisibility.Auto;
            _input.RegisterCallback<KeyDownEvent>(OnInputKey, TrickleDown.TrickleDown);
            _input.RegisterCallback<ValidateCommandEvent>(e =>
            {
                if (e.commandName == "Undo" || e.commandName == "Redo")
                {
                    e.StopImmediatePropagation(); // the box's own undo, not the scene's, while it is focused
                }
            }, TrickleDown.TrickleDown);
            _input.RegisterCallback<ExecuteCommandEvent>(e =>
            {
                if (e.commandName == "Paste" && PastePicture())
                {
                    e.StopImmediatePropagation();
                }
                else if (e.commandName == "Undo" || e.commandName == "Redo")
                {
                    UndoTyping(e.commandName == "Redo");
                    e.StopImmediatePropagation();
                }
            }, TrickleDown.TrickleDown);
            // the box's outline while typing (USS has no :focus-within); leaving and coming back keeps the cursor and the
            // scroll where they were, unless the click that brings it back puts the cursor somewhere else
            _input.RegisterCallback<PointerDownEvent>(_ => _clickedAt = EditorApplication.timeSinceStartup, TrickleDown.TrickleDown);
            _input.RegisterCallback<FocusInEvent>(_ =>
            {
                field.AddToClassList("field-focus");
                RestoreCaret();
            });
            _input.RegisterCallback<FocusOutEvent>(_ =>
            {
                field.RemoveFromClassList("field-focus");
                KeepCaret();
            });
            _input.RegisterValueChangedCallback(e =>
            {
                RememberTyping(e.previousValue);
                DraftChanged();
                FitField();
            });
            field.Add(_input);
            // click to talk (2026-12-01; everyone on a Mac since 2026-12-02): the words land in the box where the caret was
            _talk = new ClaudeTalk(this, _input, () => new Vector2Int(_keptCursor, _keptSelect), caret =>
            {
                _keptCursor = caret;
                _keptSelect = caret;
                _input.Focus();
            });
            field.Insert(field.IndexOf(_input), _talk);
            _stop = new Button(() => _ = StopWorking()) { text = "■", tooltip = "Stop Claude" };
            _stop.AddToClassList("stop");
            field.Add(_stop);
            _send = new Button(() => _ = Send()) { text = "↑", tooltip = "Send (Enter); Shift+Enter for a new line" };
            _send.AddToClassList("send");
            field.Add(_send);
            composer.Add(field);
            HookFieldFit(field); // past 3 lines: the text full width, the buttons on a row under it

            chat.Add(composer);
            AcceptDrops(chat); // files dropped anywhere on the chat join the question
            return (chat);
        }
        private void ShowMenu()
        {
            GenericMenu menu = new GenericMenu();
#if !UNITYESSENTIALS_CLAUDE_STORE
            if (!GuestChat.Active)
            {
                menu.AddItem(new GUIContent("Open the dashboard"), false, () => Application.OpenURL(DashboardClient.BaseUrl));
            }
#endif
            // the open conversation elsewhere, as a tab's right click (Olivier's "Continue in VS Code" is its VS Code line)
            foreach (OpenTarget target in OpenTarget.For(_root, HistoryText()))
            {
                menu.AddItem(new GUIContent("Open in/" + target.label), false, target.Run);
            }
            menu.AddItem(new GUIContent("Reload"), false, () => _ = Reload(scrollToEnd: true));
            if (ProjectSetup.Offered)
            {
                menu.AddItem(new GUIContent(ProjectSetup.Label() + "..."), false, () => StartSetup(newConversation: true));
            }
            menu.AddDisabledItem(new GUIContent($"Project: {_project}"));
            menu.AddItem(new GUIContent("Settings"), false, () => SettingsService.OpenProjectSettings(ClaudePreferences.PATH));
            menu.AddItem(new GUIContent("Editor context above the box"), EditorContextStrip.Shown, () =>
            {
                EditorContextStrip.Shown = !EditorContextStrip.Shown;
            });
            menu.AddItem(new GUIContent("Claude button while Unity is busy"), BusyCompanion.On, () =>
            {
                BusyCompanion.On = !BusyCompanion.On;
                BusyCompanion.Start();
            });
            menu.AddItem(new GUIContent("About " + ClaudeAbout.PRODUCT + " " + ClaudeAbout.VERSION), false, ClaudeAbout.Show);
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Sign out"), false, SignOutHere);
            menu.ShowAsContext();
        }
        // ---- Small helpers ----

        /// <summary>A picture's address (a data URL or a kept picture), not a file sent nor one still going up</summary>
        private static bool IsPicture(string item)
        {
            return (item != null && !item.StartsWith(UPLOADING) && SentFile.Parse(item) == null);
        }

        /// <summary>The file name of a sent file or of one still going up; null for a picture</summary>
        private static string NameOf(string item)
        {
            if (item != null && item.StartsWith(UPLOADING))
            {
                return (item.Substring(item.IndexOf(':', UPLOADING.Length) + 1));
            }
            return (SentFile.Parse(item)?.name);
        }

        /// <summary>Where the folded steps end and the answer starts (shared/ask.ts stepsEnd): everything while Claude works</summary>
        private static int StepsEnd(List<AskBlock> blocks, bool running)
        {
            if (running)
            {
                return (blocks.Count);
            }
            int end = 0;
            for (int i = 0; i < blocks.Count; i++)
            {
                if (blocks[i].kind == "thinking" || blocks[i].kind == "tool")
                {
                    end = i + 1;
                }
            }
            return (end);
        }

        /// <summary>A turn cut at the messages sent while Claude worked (shared/ask.ts turnParts): the work before the first,
        /// then each message with the words Claude wrote right after reading it (`reply`, shown, not folded), then its work
        /// on; only the last part has an answer. No message sent: one part, the steps then the answer, as before</summary>
        private sealed class Part
        {
            public AskBlock asked;
            public List<AskBlock> reply = new List<AskBlock>();
            public List<AskBlock> steps = new List<AskBlock>();
            public List<AskBlock> answer = new List<AskBlock>();
        }

        private static List<Part> Cut(List<AskBlock> blocks, bool running)
        {
            List<(AskBlock asked, List<AskBlock> blocks)> raw = new List<(AskBlock, List<AskBlock>)> { (null, new List<AskBlock>()) };
            foreach (AskBlock b in blocks.Where(b => b != null))
            {
                if (b.kind == "asked")
                {
                    raw.Add((b, new List<AskBlock>()));
                }
                else
                {
                    raw[raw.Count - 1].blocks.Add(b);
                }
            }
            List<Part> parts = new List<Part>();
            for (int k = 0; k < raw.Count; k++)
            {
                List<AskBlock> all = raw[k].blocks;
                int r = 0;
                if (raw[k].asked != null)
                {
                    while (r < all.Count && all[r].kind != "tool")
                    {
                        r++;
                    }
                }
                List<AskBlock> rest = all.Skip(r).ToList();
                int end = k == raw.Count - 1 ? StepsEnd(rest, running) : rest.Count;
                parts.Add(new Part
                {
                    asked = raw[k].asked,
                    reply = all.Take(r).Where(b => b.kind != "thinking").ToList(),
                    steps = all.Take(r).Where(b => b.kind == "thinking").Concat(rest.Take(end)).ToList(),
                    answer = rest.Skip(end).ToList(),
                });
            }
            return (parts);
        }

        /// <summary>A question typed here and not yet on the server (its updatedAt is still 0)</summary>
        private static bool IsLocal(Ask a)
        {
            return (a.updatedAt == 0);
        }

        private static string RandomId(int n)
        {
            const string LETTERS = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
            byte[] bytes = new byte[n];
            using (System.Security.Cryptography.RandomNumberGenerator rng = System.Security.Cryptography.RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }
            return (new string(bytes.Select(b => LETTERS[b % LETTERS.Length]).ToArray()));
        }

        private static string Reason(Exception e)
        {
            return (e is AggregateException a && a.InnerException != null ? a.InnerException.Message : e.Message);
        }
    }
}
