// Reading: the conversation list, the open conversation and the question Claude is working on, polled by Tick.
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
        // ---- Reading: the list, the open conversation, and the question Claude is working on ----

        private string _drawn; // what the chat shows, so a refresh that changed nothing redraws nothing (and keeps a selection)

        // which project and conversation are on screen: a reply asked for another one (a switch while it was on its way)
        // is dropped, and the one on screen is read at once after it (the old project's reply landed in
        // the new one)
        private int _view;

        private void ViewChanged()
        {
            _view++;
            _nextRefresh = 0;
        }

        private async Task Reload(bool scrollToEnd = false)
        {
            if (_loading)
            {
                return;
            }
            _loading = true;
            int load = ++_loadId;
            _loadingSince = EditorApplication.timeSinceStartup;
            int view = _view;
            bool stale = false;
            try
            {
                if (_projects == null || EditorApplication.timeSinceStartup >= _nextProjects)
                {
                    _projects = await DashboardClient.GetProjects();
                    ChatCache.SaveProjects(_projects);
                    _nextProjects = EditorApplication.timeSinceStartup + 60;
                }
                string project = _project;
                AsksList list = await DashboardClient.GetConversations(project);
                ChatCache.SaveList(project, list);
                if (view != _view)
                {
                    stale = true;
                    return;
                }
                _list = list;
                _offline = false;
                if (string.IsNullOrEmpty(_root) && !_startingNew && _thread.Count == 0)
                {
                    _root = _list.latest;
                }
                stale = !await LoadThread(view);
                _loadError = null;
                _failedReads = 0;
            }
            catch (SignedOutException)
            {
                ShowPage();
            }
            catch (OfflineException)
            {
                // the dashboard's "Offline, last copy": what was read last time, still readable
                _offline = true;
#if !UNITYESSENTIALS_CLAUDE_STORE
                _loadError = "No connection to the dashboard";
#else
                _loadError = "Claude Code did not answer";
#endif
                _list ??= ChatCache.LoadList(_project);
                _projects ??= ChatCache.LoadProjects();
                if (string.IsNullOrEmpty(_root) && !_startingNew)
                {
                    _root = _list?.latest;
                }
                ThreadReply copy = !string.IsNullOrEmpty(_root) ? ChatCache.LoadThread(_root) : null;
                if (copy != null)
                {
                    SetThread(copy);
                }
            }
            catch (Exception e)
            {
                _loadError = Reason(e);
                Debug.LogWarning($"Claude chat: {_loadError}");
            }
            finally
            {
                if (load != _loadId)
                {
                    // given up by Tick as lost: the read started since owns the window, this late answer changes nothing
                }
                else if (stale)
                {
                    _loading = false;
                    _nextRefresh = 0; // read again for what is on screen now; nothing drawn from the old reply
                }
                else
                {
                    _loading = false;
                    // less often when the window is not in front: it still follows Claude, at a lower cost; failing,
                    // longer and longer (10 s to 2 min)
                    if (_loadError != null)
                    {
                        _failedReads++;
                    }
                    double wait = _loadError != null ? OfflineRetry(_failedReads) : focusedWindow == this ? REFRESH_FOCUSED : REFRESH_IDLE;
                    _nextRefresh = EditorApplication.timeSinceStartup + wait;
                    RenderAll(scrollToEnd);
                }
            }
        }

        /// <summary>The open conversation read; false when another came on screen meanwhile (nothing is changed then)</summary>
        private async Task<bool> LoadThread(int view)
        {
            if (string.IsNullOrEmpty(_root))
            {
                return (true); // a new conversation: only what was typed here, nothing to read yet
            }
            string root = _root;
            ThreadReply reply = await DashboardClient.GetThread(root);
            if (!string.IsNullOrEmpty(reply.root) && reply.root != root)
            {
                root = reply.root;
                reply = await DashboardClient.GetThread(root);
            }
            ChatCache.SaveThread(root, reply);
            if (view != _view)
            {
                return (false);
            }
            _root = root;
            SetThread(reply);
            return (true);
        }

        /// <summary>What was read last time for that conversation, drawn at once while the dashboard is asked (the
        /// switch feels instant, as the dashboard's)</summary>
        private void ShowCopy(string root)
        {
            ThreadReply copy = string.IsNullOrEmpty(root) ? null : ChatCache.LoadThread(root);
            if (copy != null)
            {
                SetThread(copy);
            }
        }

        // the questions sent from this window that no read has shown yet, with their conversation: one left for another
        // tab and opened again comes back with them (its copy and a slow read did not show them yet)
        private readonly Dictionary<string, (string root, Ask ask)> _sentHere = new Dictionary<string, (string, Ask)>();

        private void SetThread(ThreadReply reply)
        {
            // a question sent here that this reply does not know yet stays at the end, until a read shows it: a read
            // started before the send (slow on a bad network), a late one given up, or the offline copy drew it out for a
            // few seconds, as if never sent
            List<Ask> sentHere = _thread.Where(a => a.updatedAt <= 1 || _sentHere.ContainsKey(a.id))
                .Concat(_sentHere.Values.Where(s => s.root == _root).Select(s => s.ask)).Distinct().ToList();
            _thread.Clear();
            if (reply.ask != null && !string.IsNullOrEmpty(reply.ask.id))
            {
                _thread.Add(reply.ask);
            }
            _thread.AddRange(reply.after ?? new List<Ask>());
            _thread.ForEach(WithAdding);
            foreach (string id in _sentHere.Keys.Where(id => _thread.Any(a => a.id == id)).ToList())
            {
                _sentHere.Remove(id);
            }
            foreach (Ask mine in sentHere)
            {
                if (!_thread.Any(a => a.id == mine.id))
                {
                    _thread.Add(mine);
                }
            }
            _pins = reply.pins ?? new List<PinInfo>();
            // what the server keeps, unless changed here a moment ago (the save may still be on its way)
            if (_keptSaving == 0 && EditorApplication.timeSinceStartup - _nextChangedAt > 8)
            {
                _next = reply.next != null && !reply.next.IsEmpty ? reply.next : null;
            }
            if (reply.machines != null && reply.machines.Count > 0 && _list != null)
            {
                _list.machines = reply.machines;
                _list.awake = reply.awake;
            }
        }

        private double _nextTick;

        // the editor calls this about 240 times a second: it looks four times a second, the rest returns at once, with
        // nothing read from disk and nothing allocated (2026-11-28 audit: 15 ms a second, from a file read each time)
        private void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now < _nextTick)
            {
                return;
            }
            _nextTick = now + 0.25;
            if (!DashboardClient.SignedIn && _signIn != null && now < _connectUntil && now >= _nextConnectCheck)
            {
                _nextConnectCheck = now + 4;
                _ = CheckConnect();
            }
            if (!DashboardClient.SignedIn || _chat == null)
            {
                return;
            }
            // offline: no question polled each second, the refresh's slower retry finds the network back
            if (!_polling && !_offline && now >= _nextPoll && _thread.Any(a => a.IsWorking && !IsLocal(a)))
            {
                _ = PollWorkingAsk();
            }
            if (_loading && now - _loadingSince > 2 * DashboardClient.REQUEST_TIMEOUT + 5)
            {
                // a read that never ended (its request lost with the network) held every later one back: given up, its
                // answer dropped if it ever comes (a new view), and the next read starts now
                _loading = false;
                _loadId++;
#if !UNITYESSENTIALS_CLAUDE_STORE
                _loadError = "No answer from the dashboard";
#else
                _loadError = "No answer from Claude Code";
#endif
                ViewChanged();
                RenderWaiting();
            }
            // not on screen (another tab in front of it, minimised): the whole conversation is not read for nobody;
            // the question being answered is still polled, so its notice and the toolbar's state still come
            if (!_loading && _visible && now >= _nextRefresh)
            {
                _ = Reload();
            }
            if (!_sending && now >= _nextOutbox && ChatCache.HasWaiting)
            {
                _ = FlushOutbox();
            }
            if (_next != null && now >= _nextTakeAt && _thread.Count > 0 && !_thread.Any(a => a.IsWorking))
            {
                _ = SendKept();
            }
        }

        private async Task PollWorkingAsk()
        {
            _polling = true;
            _nextPoll = EditorApplication.timeSinceStartup + POLL_WORKING;
            try
            {
                foreach (Ask ask in _thread.Where(a => a.IsWorking && !IsLocal(a)).ToList())
                {
                    Ask fresh = await DashboardClient.Poll(ask.id, ask.updatedAt);
                    if (fresh == null)
                    {
                        continue;
                    }
                    WithAdding(fresh);
                    int i = _thread.FindIndex(a => a.id == fresh.id);
                    if (i >= 0)
                    {
                        _thread[i] = fresh;
                    }
                    RenderTurn(fresh);
                    if (!fresh.IsWorking)
                    {
                        _ = Reload(); // done: its follow-ups and the tabs' order may have changed
                    }
                }
                _offline = false;
            }
            catch (OfflineException)
            {
                _offline = true;
            }
            catch (SignedOutException)
            {
                ShowPage();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Claude chat: {Reason(e)}");
            }
            finally
            {
                _polling = false;
                RenderState();
            }
        }
    }
}
