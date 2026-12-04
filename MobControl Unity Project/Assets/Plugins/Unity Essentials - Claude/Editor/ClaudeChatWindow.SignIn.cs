// The connect page: install Claude Code, choose how Claude is paid (a plan or an API key), start; signing out.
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
        // ---- Sign in: Claude Code on this computer (its Claude plan, or an API key given here), in three steps a beginner
        // follows by clicking. The dashboard (a one-time code from the helper on this Mac, else one typed
        // from the dashboard's settings) only for its owner ----

        private VisualElement BuildSignIn()
        {
            ScrollView scroll = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            scroll.AddToClassList("signin-scroll");
            VisualElement page = new VisualElement();
            page.AddToClassList("signin");
            scroll.Add(page);
            ClaudeMark mark = new ClaudeMark(40);
            mark.AddToClassList("signin-mark");
            page.Add(mark);
            page.Add(MarkdownView.Text("Connect Claude", "signin-title", rich: false));
            page.Add(MarkdownView.Text("Claude answers here with Claude Code, on this computer, with your own account. Three steps, once.", "signin-text", rich: false));

            VisualElement install = Step(page, "1", "Install Claude Code", out _stepInstall);
            _installButton = new Button(() => { ClaudeConnect.RunInTerminal(ClaudeConnect.InstallCommand); CheckSoon(); }) { text = "Install it for me" };
            _installButton.tooltip = "Opens a terminal running Anthropic's installer: " + ClaudeConnect.InstallCommand;
            install.Add(Row(_installButton, Link("How to install", ClaudeConnect.HELP_URL)));
            if (WindowsShell.IsWindows && WindowsShell.GitMissing())
            {
                // Claude Code on Windows runs its commands in Git's bash
                install.Add(MarkdownView.Text("On Windows, Claude Code also needs Git for Windows:", "step-sub", rich: false));
                install.Add(Row(Link("Install Git for Windows", WindowsShell.GIT_URL)));
            }

            VisualElement pay = Step(page, "2", "Choose how Claude is paid", out _stepPlan);
            pay.Add(MarkdownView.Text("With a Claude plan (Pro or Max):", "step-sub", rich: false));
            _signInButton = new Button(() => { ClaudeConnect.RunInTerminal(ClaudeConnect.SIGN_IN_COMMAND); CheckSoon(); }) { text = "Sign in to Claude" };
            _signInButton.tooltip = "Opens a terminal running: " + ClaudeConnect.SIGN_IN_COMMAND + " (your browser asks you to allow it)";
            pay.Add(Row(_signInButton, Link("No plan yet? See the plans", ClaudeConnect.PLANS_URL)));
            pay.Add(MarkdownView.Text("Or with an API key (you pay for what you use):", "step-sub", rich: false));
            VisualElement keyRow = new VisualElement();
            keyRow.AddToClassList("step-row");
            _keyField = new TextField { isPasswordField = true };
            _keyField.textEdition.placeholder = "sk-ant-...";
            _keyField.AddToClassList("key-field");
            keyRow.Add(_keyField);
            keyRow.Add(new Button(SaveKey) { text = "Save" });
            _removeKey = new Button(() => { ClaudeConnect.ApiKey = ""; RenderConnect(); }) { text = "Remove", tooltip = "Forget the key on this computer" };
            keyRow.Add(_removeKey);
            pay.Add(keyRow);
            pay.Add(Row(Link("Create a key", ClaudeConnect.API_KEYS_URL), Link("Add credit", ClaudeConnect.BILLING_URL)));
            _stepKey = MarkdownView.Text("", "step-state", rich: false);
            pay.Add(_stepKey);

            VisualElement go = Step(page, "3", "Start", out Label _);
            _start = new Button(StartLocal) { text = "Start chatting" };
            _start.AddToClassList("primary");
            go.Add(Row(_start, new Button(() => _ = CheckConnect()) { text = "Check again" }));

            _signInError = MarkdownView.Text("", "signin-error", rich: false);
            page.Add(_signInError);

#if !UNITYESSENTIALS_CLAUDE_STORE
            // the dashboard's owner only: his own server, the same chat as on his phone
            _ownerBox = new VisualElement();
            _ownerBox.AddToClassList("owner-box");
            _ownerBox.Add(MarkdownView.Text("Or connect to your dashboard", "step-title", rich: false));
            Button connect = new Button(() => _ = SignInWithThisMac()) { text = "Connect with this Mac" };
            _ownerBox.Add(connect);
            _codeRow = new VisualElement();
            _codeRow.AddToClassList("signin-code");
            Button browser = new Button(() => Application.OpenURL(DashboardClient.BaseUrl + "/#/settings/app-code")) { text = "Get a code in the browser" };
            _codeRow.Add(browser);
            _code = new TextField { label = "" };
            _code.textEdition.placeholder = "ABCD-EFGH";
            _code.AddToClassList("code-field");
            _codeRow.Add(_code);
            _codeRow.Add(new Button(() => _ = SignInWithCode(_code.value)) { text = "Connect" });
            _codeRow.style.display = DisplayStyle.None;
            _ownerBox.Add(_codeRow);
            _ownerBox.style.display = DisplayStyle.None;
            page.Add(_ownerBox);
#endif

            RenderConnect();
            _ = CheckConnect();
            return (scroll);
        }

        private static VisualElement Step(VisualElement page, string number, string title, out Label state)
        {
            VisualElement step = new VisualElement();
            step.AddToClassList("step");
            VisualElement head = new VisualElement();
            head.AddToClassList("step-head");
            Label n = new Label(number);
            n.AddToClassList("step-number");
            head.Add(n);
            head.Add(MarkdownView.Text(title, "step-title", rich: false));
            state = new Label();
            state.AddToClassList("step-state");
            head.Add(state);
            step.Add(head);
            page.Add(step);
            return (step);
        }

        private static VisualElement Row(params VisualElement[] items)
        {
            VisualElement row = new VisualElement();
            row.AddToClassList("step-row");
            foreach (VisualElement item in items)
            {
                row.Add(item);
            }
            return (row);
        }

        private static Label Link(string text, string url)
        {
            Label link = new Label(text + " ↗") { tooltip = url };
            link.AddToClassList("step-link");
            link.RegisterCallback<ClickEvent>(_ => Application.OpenURL(url));
            return (link);
        }

        /// <summary>Each step's tick from the last check; the start button only when Claude can answer</summary>
        private void RenderConnect()
        {
            if (_stepInstall == null)
            {
                return;
            }
            ClaudeConnect.Status s = ClaudeConnect.Last;
            bool checkedOnce = s != null;
            _stepInstall.text = !checkedOnce ? "Checking..." : s.Installed ? "✓ " + s.Version.Replace(" (Claude Code)", "") : "Not found yet";
            _stepInstall.EnableInClassList("step-done", checkedOnce && s.Installed);
            _installButton.style.display = checkedOnce && s.Installed ? DisplayStyle.None : DisplayStyle.Flex;
            bool key = ClaudeConnect.LooksLikeApiKey(ClaudeConnect.ApiKey);
            bool plan = checkedOnce && s.SignedIn;
            _stepPlan.text = plan ? "✓ " + s.Email + (string.IsNullOrEmpty(s.Plan) ? "" : $" ({s.Plan})") : key ? "✓ API key" : "";
            _stepPlan.EnableInClassList("step-done", plan || key);
            _signInButton.text = plan ? "Sign in with another account" : "Sign in to Claude";
            _signInButton.SetEnabled(checkedOnce && s.Installed);
            _stepKey.text = key ? "Key saved on this computer (not in the project)." + (plan ? " Claude Code uses the key, not the plan, while it is here." : "") : "";
            _removeKey.style.display = key ? DisplayStyle.Flex : DisplayStyle.None;
            // before the first check (just after a script reload) Start can be pressed: it waits for the check, then starts
            _start.text = _startWaiting ? "Checking…" : "Start chatting";
            _start.SetEnabled(checkedOnce ? ClaudeConnect.Ready(s) : !_startWaiting);
#if !UNITYESSENTIALS_CLAUDE_STORE
            _ownerBox.style.display = checkedOnce && s.Owner ? DisplayStyle.Flex : DisplayStyle.None;
#endif
        }

        private async Task CheckConnect()
        {
            await ClaudeConnect.Check();
            RenderConnect();
        }

        /// <summary>A terminal was opened for a step: checked every few seconds for two minutes, so the tick comes by itself</summary>
        private void CheckSoon()
        {
            _nextConnectCheck = EditorApplication.timeSinceStartup + 4;
            _connectUntil = EditorApplication.timeSinceStartup + 120;
        }

        private double _connectUntil;

        private void SaveKey()
        {
            string key = (_keyField.value ?? "").Trim();
            if (!ClaudeConnect.LooksLikeApiKey(key))
            {
                _signInError.text = "That is not an API key: it starts with sk-ant-. Create one with the link under the box.";
                return;
            }
            ClaudeConnect.ApiKey = key;
            _keyField.SetValueWithoutNotify("");
            _signInError.text = "";
            RenderConnect();
        }

        private bool _startWaiting; // Start pressed before the connection check had an answer: "Checking…" until it has

        private void StartLocal()
        {
            if (ClaudeConnect.Last == null)
            {
                if (!_startWaiting)
                {
                    _ = StartAfterCheck();
                }
                return;
            }
            if (!ClaudeConnect.Ready(ClaudeConnect.Last))
            {
                return;
            }
            GuestChat.Enter();
            OnSignedIn();
        }

        /// <summary>Start pressed while the check runs (after a script reload): a busy button, then the start once it is known</summary>
        private async Task StartAfterCheck()
        {
            _startWaiting = true;
            RenderConnect();
            try
            {
                await ClaudeConnect.Check();
            }
            finally
            {
                _startWaiting = false;
                RenderConnect();
            }
            if (ClaudeConnect.Ready(ClaudeConnect.Last))
            {
                StartLocal();
            }
            else if (_signInError != null)
            {
                _signInError.text = "Claude Code is not ready yet: finish the steps above, then Start chatting.";
            }
        }

#if !UNITYESSENTIALS_CLAUDE_STORE
        private async Task SignInWithThisMac()
        {
            _signInError.text = "Connecting...";
            try
            {
                await DashboardClient.SignIn(await DashboardClient.CodeFromThisMac());
                OnSignedIn();
            }
            catch (Exception e)
            {
                // no helper (another computer, or it is stopped): Google and the passkey in the browser, then the code here
                _signInError.text = $"{Reason(e)}. Sign in to the dashboard in the browser, then paste the code it shows.";
                _codeRow.style.display = DisplayStyle.Flex;
            }
        }

        private async Task SignInWithCode(string code)
        {
            _signInError.text = "Connecting...";
            try
            {
                await DashboardClient.SignIn(code);
                OnSignedIn();
            }
            catch (SignedOutException)
            {
                _signInError.text = "That code was refused: codes last 5 minutes and work once. Get a new one.";
            }
            catch (Exception e)
            {
                _signInError.text = Reason(e);
            }
        }
#endif

        private void SignOutHere()
        {
            DashboardClient.SignOut();
            ForgetConversations();
            ShowPage();
        }

        /// <summary>The account changed (a guest in, a guest out, the dashboard's owner back): what was open belonged to the
        /// other one and is not looked up in this one</summary>
        private void ForgetConversations()
        {
            _root = null;
            _startingNew = false;
            _thread.Clear();
            _list = null;
            _projects = null;
            _next = null;
            _pins = new List<PinInfo>();
            _closedHere.Clear();
            _draftKey = null;
            ViewChanged();
        }

        private void OnSignedIn()
        {
            ForgetConversations();
            _signInError.text = "";
            ShowPage();
            _ = Reload(scrollToEnd: true);
        }
    }
}
