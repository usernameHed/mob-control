using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// The dashboard's ContextRing (on top, as in the dashboard): a small ring filled with the plan's
    /// weekly use; a click opens the plan's limits, which Claude answers, how hard it thinks, and how full the
    /// conversation's context is. The choice is kept per Unity user (EditorPrefs) for the next questions.
    /// </summary>
    public static class UsagePanel
    {
        private const string MODEL_PREF = "UnityEssentials.Claude.Model", EFFORT_PREF = "UnityEssentials.Claude.Effort";
        private static readonly Color Orange = new Color32(0xd9, 0x77, 0x57, 0xff);

        public static string Model
        {
            get
            {
                // an id kept before the list changed (Opus 5.5 once Opus 5.6 is out) is read as the current one of its family
                return (ClaudeModels.Current(EditorPrefs.GetString(MODEL_PREF, ClaudeModels.DefaultModel)));
            }
            set
            {
                EditorPrefs.SetString(MODEL_PREF, value);
            }
        }

        public static string Effort
        {
            get
            {
                string e = EditorPrefs.GetString(EFFORT_PREF, ClaudeModels.DefaultEffort);
                return (Array.IndexOf(ClaudeModels.Efforts, e) >= 0 ? e : ClaudeModels.DefaultEffort);
            }
            set
            {
                EditorPrefs.SetString(EFFORT_PREF, value);
            }
        }

        private static readonly Dictionary<string, string> WindowNames = new Dictionary<string, string>
        {
            { "seven_day", "Weekly · all models" }, { "seven_day_opus", "Weekly · Opus" }, { "seven_day_sonnet", "Weekly · Sonnet" }, { "five_hour", "Current session (5 h)" },
        };

        private static PlanWindow Weekly { get { return (DashboardClient.Limits?.FirstOrDefault(w => w.key == "seven_day") ?? DashboardClient.Limits?.FirstOrDefault()); } }

        /// <summary>The ring: grey, its part used in Claude's orange (red past 80 %)</summary>
        public class Ring : VisualElement
        {
            public Ring(Action open)
            {
                AddToClassList("usage-ring");
                style.width = 18;
                style.height = 18;
                generateVisualContent -= Draw;
                generateVisualContent += Draw;
                RegisterCallback<ClickEvent>(e => { open(); e.StopPropagation(); });
            }

            public void Refresh()
            {
                PlanWindow w = Weekly;
                tooltip = w != null ? $"Plan, weekly: {Mathf.RoundToInt(w.utilization * 100)} % used, resets {ResetWhen(w.resetsAt)}" : GuestChat.Active ? "Claude's model and effort" : "Plan usage and Claude's choices";
                MarkDirtyRepaint();
            }

            private void Draw(MeshGenerationContext ctx)
            {
                Painter2D p = ctx.painter2D;
                Vector2 c = new Vector2(9, 9);
                p.lineWidth = 2.2f;
                p.strokeColor = new Color(1, 1, 1, 0.18f);
                p.BeginPath();
                p.Arc(c, 7, 0, 360);
                p.Stroke();
                float part = Mathf.Clamp01(Weekly?.utilization ?? 0);
                if (part <= 0)
                {
                    return;
                }
                p.strokeColor = part > 0.8f ? new Color(0.9f, 0.3f, 0.3f) : Orange;
                p.lineCap = LineCap.Round;
                p.BeginPath();
                p.Arc(c, 7, -90, -90 + 360 * part);
                p.Stroke();
            }
        }

        /// <summary>The panel under the ring; a click beside it or Escape closes it</summary>
        public static void Open(VisualElement root, VisualElement ring, AskContext context, Action changed)
        {
            VisualElement backdrop = new VisualElement { focusable = true };
            backdrop.AddToClassList("proj-backdrop");
            VisualElement box = new VisualElement();
            box.AddToClassList("usage-panel");
            // under the ring, its right edge on the ring's (as the ✦ panel); placed again once laid out when the ring has no
            // size yet (opened right after the window was built), never left at the window's top left corner
            void Place()
            {
                Rect origin = root.worldBound, at = ring.worldBound;
                if (float.IsNaN(at.width) || at.width <= 0 || float.IsNaN(origin.width))
                {
                    root.schedule.Execute(Place).StartingIn(50);
                    return;
                }
                box.style.right = Mathf.Max(6, origin.xMax - at.xMax);
                box.style.top = at.yMax - origin.y + 6;
            }
            Place();

            void Build()
            {
                box.Clear();
                List<PlanWindow> limits = DashboardClient.Limits;
                VisualElement head = new VisualElement();
                head.AddToClassList("usage-head");
                // no figures (the local login: Claude Code gives none): the panel is the model and the effort, the plan's
                // usage one click away on claude.ai, not an empty "limits" block
                bool figures = limits != null && limits.Count > 0;
                head.Add(new Label(figures ? "Plan usage limits" : "Model and effort") { name = "title" });
                Label all = new Label(figures ? "See all →" : "Plan usage →") { tooltip = "Your plan's usage on claude.ai" };
                all.AddToClassList("usage-link");
                all.RegisterCallback<ClickEvent>(_ => Application.OpenURL("https://claude.ai/settings/usage"));
                head.Add(all);
                box.Add(head);
                if (!figures)
                {
                    if (!GuestChat.Active)
                    {
                        box.Add(Note("Plan usage: after the Mac's next answer"));
                    }
                }
                else
                {
                    foreach (PlanWindow w in limits.OrderBy(w => w.key == "seven_day" ? 0 : w.key.StartsWith("seven_day") ? 1 : 2))
                    {
                        VisualElement row = new VisualElement();
                        row.AddToClassList("usage-row");
                        row.Add(new Label(WindowNames.TryGetValue(w.key, out string n) ? n : w.key.Replace('_', ' ')));
                        Label right = new Label($"Resets {ResetWhen(w.resetsAt)} · {Mathf.RoundToInt(w.utilization * 100)} %");
                        right.AddToClassList("usage-dim");
                        row.Add(right);
                        box.Add(row);
                        box.Add(Gauge(w.utilization));
                    }
                }

                string model = Model, effort = Effort;
                box.Add(Chips(ClaudeModels.Ids, ClaudeModels.Names.Select(x => x.Split(' ')[0]).ToArray(), model, id => { Model = id; Build(); changed(); }, ClaudeModels.About));
                box.Add(Note(ClaudeModels.About[Array.IndexOf(ClaudeModels.Ids, model)]));
                box.Add(Chips(ClaudeModels.Efforts, ClaudeModels.Efforts.Select(e => char.ToUpper(e[0]) + e.Substring(1)).ToArray(), effort, e => { Effort = e; Build(); changed(); }, null));
                string line = $"{ClaudeModels.NameOf(model)}, {effort}";
                if (context != null && context.limit > 0)
                {
                    float window = context.used > context.limit ? Mathf.Max(1_000_000, context.used) : context.limit; // past the limit: the 1M window
                    line += $" · context {Tokens(context.used)} of {Tokens((long)window)} ({Mathf.RoundToInt(100f * context.used / window)} %)";
                    box.Add(Note(line));
                    box.Add(Gauge(context.used / window));
                }
                else
                {
                    box.Add(Note(line + " · context: after the next answer"));
                }
            }

            Build();
            backdrop.Add(box);
            backdrop.RegisterCallback<ClickEvent>(e =>
            {
                if (e.target == backdrop)
                {
                    backdrop.RemoveFromHierarchy();
                }
            });
            backdrop.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Escape)
                {
                    backdrop.RemoveFromHierarchy();
                    e.StopPropagation();
                }
            });
            root.Add(backdrop);
            backdrop.Focus();
        }

        private static VisualElement Chips(string[] values, string[] labels, string chosen, Action<string> pick, string[] tips)
        {
            VisualElement row = new VisualElement();
            row.AddToClassList("usage-chips");
            for (int i = 0; i < values.Length; i++)
            {
                string v = values[i];
                Button chip = new Button(() => pick(v)) { text = labels[i], tooltip = tips?[i] ?? "" };
                chip.AddToClassList("usage-chip");
                chip.EnableInClassList("usage-chip-on", v == chosen);
                row.Add(chip);
            }
            return (row);
        }

        private static VisualElement Gauge(float part)
        {
            VisualElement gauge = new VisualElement();
            gauge.AddToClassList("usage-gauge");
            VisualElement fill = new VisualElement();
            fill.AddToClassList("usage-fill");
            fill.style.width = Length.Percent(Mathf.Clamp01(part) * 100);
            gauge.Add(fill);
            return (gauge);
        }

        private static Label Note(string text)
        {
            Label label = new Label(text);
            label.AddToClassList("usage-note");
            return (label);
        }

        private static string Tokens(long n)
        {
            return (n >= 1_000_000 ? $"{n / 1e6:0.#}M" : n >= 1000 ? $"{Mathf.RoundToInt(n / 1000f)}k" : $"{n}");
        }

        /// <summary>When a window starts again: the time today, else the day and time</summary>
        private static string ResetWhen(long seconds)
        {
            DateTime at = DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime;
            return (at.Date == DateTime.Now.Date ? at.ToString("HH:mm") : at.ToString("ddd HH:mm"));
        }
    }
}
