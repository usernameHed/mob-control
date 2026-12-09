// The project setup in the chat: the setup card, the Apply bar and Unity's tools being added.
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
        // ---- Setting the project up for Claude (CLAUDE.md and _Claude/): proposed in the chat, written when Apply is pressed ----

        private VisualElement BuildSetupCard()
        {
            VisualElement card = new VisualElement();
            card.AddToClassList("setup-card");
            Button start = new Button(() => StartSetup(newConversation: false)) { text = ProjectSetup.Label() };
            start.AddToClassList("primary");
            card.Add(start);
            card.Add(MarkdownView.Text("Claude reads the project and proposes CLAUDE.md and the _Claude files here. Nothing is written until you press Apply, which also adds:", "setup-note", rich: false));
            card.Add(ProjectTools.View());
            return (card);
        }

        /// <summary>The proposal is in and no Apply was sent yet: the one button that writes. Only while the setup is what the
        /// chat is about: the proposal is the last answer, or the last answer is a revised one (it speaks of CLAUDE.md).
        /// A conversation that began with the setup and went on with other questions does not show it under each of them
        /// ("why is it there?"): an Apply there would write a proposal days old</summary>
        private bool ShowApply()
        {
            Ask last = _thread.LastOrDefault();
            if (last == null || !ProjectSetup.Offered || !ProjectSetup.IsProposal(_thread[0].prompt) || IsLocal(last)
                || _thread.Any(a => a.prompt == ProjectSetup.APPLY))
            {
                return (false);
            }
            return (last == _thread[0] || last.blocks.Any(b => b.kind == "text" && b.text != null && b.text.Contains("CLAUDE.md")));
        }

        private bool _applyBusy; // the Apply bar was drawn while Claude was answering (greyed)

        private VisualElement BuildApplyBar()
        {
            VisualElement bar = new VisualElement();
            bar.AddToClassList("setup-card");
            Button apply = new Button(() => SendSetup(apply: true)) { text = "Apply the setup" };
            apply.AddToClassList("primary");
            // while Claude answers in this conversation Apply waits (it would cut in): greyed, said so, not a dead button
            bool busy = _thread.LastOrDefault()?.IsWorking == true;
            _applyBusy = busy;
            apply.SetEnabled(!busy);
            bar.Add(apply);
            bar.Add(MarkdownView.Text(busy ? "Claude is answering: Apply comes back when the answer is done."
                : "Writes CLAUDE.md and the _Claude files as proposed above, and adds Unity's tools below. Ask for changes first if you want some.", "setup-note", rich: false));
            bar.Add(ProjectTools.View());
            return (bar);
        }

        /// <summary>Unity's tools being added, under the Apply answer only: the setup phase. Not under every later question of
        /// that conversation ("why do I have this panel always there?"), and not for an Apply made before
        /// the tools came (nothing would ever move from "on Apply")</summary>
        private bool ShowToolsProgress()
        {
            if (_thread.Count == 0 || !ProjectSetup.Offered || !ProjectSetup.IsProposal(_thread[0].prompt) || !ProjectTools.Applied)
            {
                return (false);
            }
            return (_thread[_thread.Count - 1].prompt == ProjectSetup.APPLY || ProjectTools.Items().Any(i => i.State == ProjectTools.State.WORKING));
        }

        private VisualElement BuildToolsProgress()
        {
            VisualElement bar = new VisualElement();
            bar.AddToClassList("setup-card");
            bar.Add(MarkdownView.Text("Unity's tools for Claude", "setup-note", rich: false));
            bar.Add(ProjectTools.View());
            AddToolsButton(bar);
            return (bar);
        }

        /// <summary>A button that adds the tools still missing, when some are ("if I click 'on Apply'
        /// nothing happens, it should be a button")</summary>
        private static void AddToolsButton(VisualElement bar)
        {
            if (!ProjectTools.Items().Any(i => i.Id != ProjectTools.WHISPER && (i.State == ProjectTools.State.MISSING || i.State == ProjectTools.State.FAILED)))
            {
                return;
            }
            Button add = new Button() { text = "Add Unity's tools" };
            add.clicked += () =>
            {
                ProjectTools.Apply();
                add.RemoveFromHierarchy();
            };
            add.AddToClassList("primary");
            bar.Add(add);
        }

        private void StartSetup(bool newConversation)
        {
            if (newConversation)
            {
                NewConversation();
            }
            SendSetup(apply: false);
        }

        private void SendSetup(bool apply)
        {
            Ask last = _thread.LastOrDefault();
            if (last != null && last.IsWorking)
            {
                return; // Claude is still answering in this conversation
            }
            if (!MayStartClaude(asked: true))
            {
                return;
            }
            SendRequest request = NewRequest(apply ? ProjectSetup.APPLY : ProjectSetup.Label(), new List<string>(), last?.id ?? "");
            request.editor = apply ? ProjectSetup.ApplyInstructions() : ProjectSetup.ProposeInstructions();
            _ = Post(request);
            if (apply)
            {
                ProjectTools.Apply(); // Unity's tools, in processes of their own, while Claude writes the files
            }
        }
    }
}
