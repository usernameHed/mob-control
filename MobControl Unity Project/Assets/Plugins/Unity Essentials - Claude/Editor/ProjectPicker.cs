using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Which project the chat shows, as the dashboard's ProjectPick: a chip with the project's logo, and
    /// a list of every project Claude works in. This Unity project's own is in green, the one shown has a tick.
    /// </summary>
    public static class ProjectPicker
    {
        /// <summary>The chip at the head of the tabs: logo, name, a small arrow</summary>
        public static VisualElement Chip(ProjectInfo shown, string fallbackName, bool isHere, Action open)
        {
            VisualElement chip = new VisualElement { tooltip = "Project" };
            chip.AddToClassList("proj-chip");
            chip.EnableInClassList("proj-here", isHere);
            if (shown != null)
            {
                chip.Add(Logo(shown, 16));
            }
            Label name = new Label(shown?.name ?? fallbackName);
            name.AddToClassList("proj-name");
            chip.Add(name);
            Label arrow = new Label("▾");
            arrow.AddToClassList("proj-arrow");
            chip.Add(arrow);
            chip.RegisterCallback<ClickEvent>(e => { open(); e.StopPropagation(); });
            return (chip);
        }

        /// <summary>The list over the window, under the chip; a click beside it or Escape closes it</summary>
        public static void Open(VisualElement root, VisualElement chip, List<ProjectInfo> projects, string shownKey, string hereKey, Action<string> pick)
        {
            VisualElement backdrop = new VisualElement { focusable = true };
            backdrop.AddToClassList("proj-backdrop");
            ScrollView box = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            box.AddToClassList("proj-list");
            Rect at = chip.worldBound;
            Rect origin = root.worldBound;
            box.style.left = Mathf.Max(6, at.x - origin.x);
            box.style.top = at.yMax - origin.y + 4;
            // this project first, then the others as the dashboard orders them
            foreach (ProjectInfo p in projects.OrderByDescending(p => p.key == hereKey))
            {
                VisualElement row = new VisualElement();
                row.AddToClassList("proj-row");
                row.EnableInClassList("proj-here", p.key == hereKey);
                row.EnableInClassList("proj-on", p.key == shownKey);
                row.tooltip = p.key == hereKey ? "This Unity project's own" : "";
                row.Add(Logo(p, 20));
                Label name = new Label(p.name);
                name.AddToClassList("proj-name");
                row.Add(name);
                if (p.key == shownKey)
                {
                    Label tick = new Label("✓");
                    tick.AddToClassList("proj-tick");
                    row.Add(tick);
                }
                string key = p.key;
                row.RegisterCallback<ClickEvent>(e => { backdrop.RemoveFromHierarchy(); pick(key); e.StopPropagation(); });
                box.Add(row);
            }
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

        /// <summary>The project's logo, else its initials on its colour, as the dashboard's ProjectLogo</summary>
        private static VisualElement Logo(ProjectInfo p, float size)
        {
            VisualElement logo = new VisualElement();
            logo.AddToClassList("proj-logo");
            logo.style.width = size;
            logo.style.height = size;
            if (ColorUtility.TryParseHtmlString(p.color, out Color color))
            {
                logo.style.backgroundColor = color;
            }
            Label initials = new Label(Initials(p.name));
            initials.AddToClassList("proj-initials");
            initials.style.fontSize = size * 0.42f;
            logo.Add(initials);
            if (!string.IsNullOrEmpty(p.logo))
            {
                Pictures.Load(p.logo, tex =>
                {
                    initials.RemoveFromHierarchy();
                    logo.style.backgroundColor = Color.clear;
                    logo.Add(new Image { image = tex, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore, style = { flexGrow = 1 } });
                }, () => { }, logo);
            }
            return (logo);
        }

        private static string Initials(string name)
        {
            string[] words = (name ?? "?").Split(new[] { ' ', '.', '-', '\'' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0)
            {
                return ("?");
            }
            string two = words.Length > 1 ? $"{words[0][0]}{words[1][0]}" : words[0].Substring(0, Math.Min(2, words[0].Length));
            return (two.ToUpperInvariant());
        }
    }
}
