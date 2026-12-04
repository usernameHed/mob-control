// Asking: a question shown at once, sent, kept in the outbox while offline; a message kept while Claude answers; stop; new conversation.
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
        // ---- Asking: shown at once, sent, kept in the outbox while offline ----

        private async Task Send()
        {
            // a file still going up: the question waits for it, as typed (it shows "Uploading..." in the box meanwhile)
            while (_pics.Any(p => p.StartsWith(UPLOADING)))
            {
                await Task.Delay(200);
            }
            string prompt = _input.value.Trim();
            if (prompt.Length == 0 && _pics.Count == 0)
            {
                return;
            }
            Ask last = _thread.LastOrDefault();
            if (!string.IsNullOrEmpty(_root) && last != null && last.IsWorking && !IsLocal(last))
            {
                Keep(prompt);
                return;
            }
            if (!MayStartClaude(asked: true))
            {
                return; // not trusted: the question stays in the box
            }
            SendRequest request = NewRequest(prompt, _pics, last?.id ?? "");
            _input.value = "";
            _pics.Clear();
            RenderComposerPics();
            await Post(request);
        }

        /// <summary>The local login starts Claude Code headless, which skips its own "trust this folder?": the window asks
        /// once instead when the project runs commands on Claude's start (WorkspaceTrust). The dashboard needs nothing</summary>
        private static bool MayStartClaude(bool asked)
        {
            return (!GuestChat.Active || WorkspaceTrust.Check(asked));
        }

        private SendRequest NewRequest(string prompt, List<string> pics, string parent)
        {
            return (new SendRequest
            {
                id = "ask_" + RandomId(16),
                prompt = prompt,
                project = _project,
                parent = parent,
                images = new List<string>(pics),
                model = UsagePanel.Model,
                effort = UsagePanel.Effort,
                title = "",
                // this editor's state, for this project's own chat only: another project's has nothing to do with it
                editor = _project == ProjectKey.Current ? EditorContext.Snapshot() : "",
            });
        }

        /// <summary>Shown at once, then sent; kept in the outbox until the server has it</summary>
        private async Task Post(SendRequest request)
        {
            string prompt = request.prompt;
            Ask local = new Ask { id = request.id, prompt = prompt, status = "queued", images = request.images, model = request.model, parent = request.parent, project = _project, createdAt = ClaudeText.NowMs(), updatedAt = 0 };
            _thread.Add(local);
            RenderThread(scrollToEnd: true);
            // the question in view at once (it showed a second late, with the server's answer): the end
            // is reached again once this redraw is laid out, and the window repaints now rather than at the editor's next
            // tick, which the request below may delay
            _body.schedule.Execute(GoToEnd);
            Repaint();
            ChatCache.Queue(request); // kept until the server has it: a crash or a lost answer sends it again, once
            await Deliver(request);
        }

        private async Task Deliver(SendRequest request)
        {
            _sending = true;
            try
            {
                SendReply reply;
                try
                {
                    reply = await DashboardClient.Ask(request);
                }
                catch (OfflineException)
                {
                    _offline = true;
                    _nextOutbox = EditorApplication.timeSinceStartup + OUTBOX_RETRY;
                    RenderAll(scrollToEnd: false);
                    return;
                }
                catch (SignedOutException)
                {
                    ShowPage();
                    return;
                }
                catch (Exception e)
                {
                    // only the request itself counts as refused: anything failing after the server took the question (a
                    // redraw, a reload) used to land here too, pull the question out of the thread and put its text back in
                    // the box while it was in fact sent
                    ChatCache.Sent(request.id); // refused by the server (too big, bad picture): sending it again would fail the same way
                    Debug.LogWarning($"Claude chat: the question was refused: {Reason(e)}");
                    _thread.RemoveAll(a => a.id == request.id);
                    _input.value = request.prompt;
                    RenderThread(scrollToEnd: false);
                    return;
                }
                ChatCache.Sent(request.id);
                _offline = false;
                if (string.IsNullOrEmpty(_root))
                {
                    _root = reply.id;
                    _startingNew = false;
                }
                Ask mine = _thread.FirstOrDefault(a => a.id == request.id);
                if (mine != null)
                {
                    mine.updatedAt = 1; // on the server now: polled until Claude finishes
                }
                await Reload(scrollToEnd: true);
            }
            finally
            {
                _sending = false;
            }
        }

        private async Task FlushOutbox()
        {
            _nextOutbox = EditorApplication.timeSinceStartup + OUTBOX_RETRY;
            foreach (SendRequest request in ChatCache.Waiting())
            {
                await Deliver(request);
            }
        }

        // ---- A message written while Claude answers: kept, joined, sent when it is done (dashboard src/lib/ask.ts queue) ----

        private void Keep(string prompt)
        {
            _next = KeptMessages.Join(_next, prompt, _pics);
            _input.value = "";
            _pics.Clear();
            RenderComposerPics();
            _ = SaveKept();
            RenderThread(scrollToEnd: true);
        }

        private async Task SaveKept()
        {
            _nextChangedAt = EditorApplication.timeSinceStartup;
            string root = _root;
            try
            {
                await DashboardClient.KeepNext(root, _next ?? new KeptNext());
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Claude chat: the message kept for later was not saved: {Reason(e)}");
            }
        }

        private void DropKept()
        {
            _next = null;
            _ = SaveKept(); // written empty: the server drops it
            RenderThread(scrollToEnd: false);
        }

        /// <summary>Claude is done: the kept message goes. The server sends it itself when the Mac's run ends; one it still
        /// holds (an answer from the cloud, or a run stopped) is taken and sent from here, once, as the dashboard does</summary>
        private async Task SendKept()
        {
            _nextTakeAt = EditorApplication.timeSinceStartup + 3;
            string root = _root;
            Ask last = _thread.LastOrDefault();
            if (string.IsNullOrEmpty(root) || last == null || IsLocal(last) || !MayStartClaude(asked: false))
            {
                return;
            }
            try
            {
                TakeNextReply taken = await DashboardClient.TakeNext(root);
                if (taken.busy || root != _root)
                {
                    return;
                }
                _next = null;
                if (taken.next != null && !taken.next.IsEmpty)
                {
                    await Post(NewRequest(taken.next.text, taken.next.pics, last.id));
                }
                else
                {
                    await Reload(scrollToEnd: true); // already sent, by the server or another device
                }
            }
            catch (OfflineException)
            {
                _offline = true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Claude chat: {Reason(e)}");
            }
        }

        /// <summary>"Send now?" (as in Claude's app): Claude stops, the kept message goes at once</summary>
        private async Task SendKeptNow()
        {
            _sendNowArmed = false;
            await StopWorking();
            _nextTakeAt = 0;
        }

        private async Task StopWorking()
        {
            Ask working = _thread.LastOrDefault(a => a.IsWorking && !IsLocal(a));
            if (working == null)
            {
                return;
            }
            try
            {
                await DashboardClient.Cancel(working.id);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Claude chat: {Reason(e)}");
            }
            await Reload();
        }

        private void NewConversation()
        {
            if (!string.IsNullOrEmpty(_root))
            {
                _rootBeforeNew = _root;
            }
            _root = null;
            _startingNew = true;
            ViewChanged();
            _thread.Clear();
            _next = null; // a kept message belongs to its own conversation
            RenderAll(scrollToEnd: true);
            _input.Focus();
        }
    }
}
