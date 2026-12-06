// Record a clip: the button by the drawing's, a small menu above it to choose what to film (the whole screen, Unity's window,
// an area dragged on the screen, or an editor window clicked), the seconds counted while it films, the clip joining the question as a dropped video.
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    public partial class ClaudeChatWindow
    {
        private const string RECORD_TIP = "Record a clip of the screen to show Claude: the whole screen, Unity's window or an area (1 minute at most; this button again to stop)";
        private const string DRAW_TIP = "Draw on the screen to show Claude where (Enter to send it, Esc or this button again to cancel)";
        private const string SCREEN_SETTINGS = "x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture";

        private Button _recordButton;
        private IVisualElementScheduledItem _recordTick;

        /// <summary>The record button put right after the drawing's, once the box exists (and again when the window is
        /// rebuilt); only where the screen can be recorded</summary>
        private void PlaceRecordButton()
        {
            VisualElement field = _drawButton?.parent;
            if (!ScreenRecorder.Supported || field == null || (_recordButton != null && _recordButton.parent == field))
            {
                return;
            }
            _recordButton = new Button(ToggleRecording);
            _recordButton.AddToClassList("icon-button");
            _recordButton.AddToClassList("record");
            field.Insert(field.IndexOf(_drawButton) + 1, _recordButton);
            _recordTick = null;
            ShowRecording(); // a window rebuilt while it films shows the seconds going on
        }

        /// <summary>Filming: stops at once. Else the menu of what to film, above the button</summary>
        private void ToggleRecording()
        {
            if (ScreenRecorder.Busy)
            {
                ScreenRecorder.Stop();
                ShowRecording();
                return;
            }
            OpenRecordMenu();
        }

        private void StartRecording(RecordArea area)
        {
            ScreenRecorder.Start(area, RecordingEnded);
            ShowRecording();
        }

        /// <summary>Four actions, in the project list's look, above the record button, each a red dot and "Record ...": a
        /// click on one starts it; Enter or Space starts the last one used (a little brighter, "last used"), Escape or a
        /// click beside it closes it</summary>
        private void OpenRecordMenu()
        {
            ScreenRecorder.Warm(); // the Mac's capture app started now, waiting: a choice shows its overlay at once
            VisualElement root = rootVisualElement;
            VisualElement backdrop = new VisualElement { focusable = true };
            backdrop.AddToClassList("proj-backdrop");
            VisualElement box = new VisualElement();
            box.AddToClassList("proj-list");
            box.AddToClassList("record-menu");
            Rect at = _recordButton.worldBound, origin = root.worldBound;
            box.style.left = Mathf.Max(6, at.x - origin.x - 8);
            box.style.bottom = origin.yMax - at.y + 6;
            RecordArea last = ScreenRecorder.LastArea;
            Action<RecordArea> pick = area =>
            {
                backdrop.RemoveFromHierarchy();
                StartRecording(area);
            };
            box.Add(RecordRow(RecordArea.FullScreen, "Record full screen", "Starts recording the whole screen Unity is on", last, pick));
            box.Add(RecordRow(RecordArea.UnityWindow, "Record Unity window", "Starts recording Unity's main window only", last, pick));
            box.Add(RecordRow(RecordArea.Selection, "Record a selection…", "Drag the area to record on the screen, recording starts as you let go (Esc to cancel)", last, pick));
            box.Add(RecordRow(RecordArea.EditorPane, "Record an editor window…", "Then click a window (Scene, Game, Inspector, Console…) or a hidden tab (it comes to the front): recording starts on it (Esc to cancel)", last, pick));
            backdrop.Add(box);
            backdrop.RegisterCallback<ClickEvent>(e =>
            {
                if (e.target == backdrop)
                {
                    backdrop.RemoveFromHierarchy();
                    ScreenRecorder.Cool();
                }
            });
            backdrop.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Escape)
                {
                    backdrop.RemoveFromHierarchy();
                    ScreenRecorder.Cool();
                    e.StopPropagation();
                }
                else if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Space)
                {
                    pick(last);
                    e.StopPropagation();
                }
            });
            root.Add(backdrop);
            backdrop.Focus();
        }

        private static VisualElement RecordRow(RecordArea area, string name, string tip, RecordArea last, Action<RecordArea> pick)
        {
            VisualElement row = new VisualElement { tooltip = tip };
            row.AddToClassList("proj-row");
            row.AddToClassList("record-row");
            row.EnableInClassList("record-last", area == last);
            row.Add(new RecordAreaIcon(area));
            Label label = new Label(name);
            label.AddToClassList("proj-name");
            row.Add(label);
            if (area == last)
            {
                Label hint = new Label("last used") { tooltip = "Enter or Space starts it" };
                hint.AddToClassList("record-hint");
                row.Add(hint);
            }
            row.RegisterCallback<ClickEvent>(e =>
            {
                e.StopPropagation();
                pick(area);
            });
            return (row);
        }

        /// <summary>A recording handed over by the last domain (Play mode, a recompile): the open window shows it again</summary>
        internal static void RecordingResumed()
        {
            foreach (ClaudeChatWindow w in Resources.FindObjectsOfTypeAll<ClaudeChatWindow>())
            {
                w.ShowRecording();
            }
        }

        /// <summary>Its clip, to the first open window (the one that started it is a new object after the reload)</summary>
        internal static void RecordingEndedAfterReload(string clip, string reason)
        {
            ClaudeChatWindow[] open = Resources.FindObjectsOfTypeAll<ClaudeChatWindow>();
            if (open.Length > 0)
            {
                open[0].RecordingEnded(clip, reason);
            }
        }

        private void RecordingEnded(string clip, string reason)
        {
            if (this == null)
            {
                return; // the window closed meanwhile: the clip stays in Library/UnityEssentials.Claude/recordings
            }
            ShowRecording();
            if (clip != null)
            {
                AddFile(clip); // the same way as a video dropped on the chat
                return;
            }
            if (string.IsNullOrEmpty(reason) || reason == "nothing was recorded" || reason == ScreenRecorder.CANCELLED)
            {
                return; // stopped before the first frame, or the area's choice given up
            }
            if (reason.StartsWith("denied"))
            {
                if (EditorUtility.DisplayDialog("Claude", "macOS did not let \"Unity Essentials Capture\" record the screen. Allow it in System Settings > Privacy & Security > Screen & System Audio Recording, then record again.", "Open Settings", "Cancel"))
                {
                    Application.OpenURL(SCREEN_SETTINGS);
                }
                return;
            }
            EditorUtility.DisplayDialog("Claude", "The clip was not recorded: " + reason, "OK");
        }

        /// <summary>✎ lit while it draws live on the recording; its tooltip says what a click does now</summary>
        private void ShowLiveDrawing()
        {
            if (_drawButton == null)
            {
                return;
            }
            bool live = ScreenRecorder.LiveDrawing;
            _drawButton.EnableInClassList("draw-live", live);
            _drawButton.tooltip = live ? "Drawing on the recording: this button, Done or Esc to stop drawing (the recording goes on)"
                : ScreenRecorder.Filming ? "Draw live on the recording (the strokes are filmed)" : DRAW_TIP;
        }

        /// <summary>Idle: a grey dot. Filming: a red pill with the time ("● 0:12"), 4 times a second, nothing ticking otherwise</summary>
        private void ShowRecording()
        {
            if (_recordButton == null)
            {
                return;
            }
            bool busy = ScreenRecorder.Busy;
            _recordButton.EnableInClassList("record-on", busy);
            ShowLiveDrawing();
            if (!busy)
            {
                _recordTick?.Pause();
                _recordButton.text = "●";
                _recordButton.tooltip = RECORD_TIP;
                return;
            }
            int seconds = Mathf.Min(ScreenRecorder.MAX_SECONDS, Mathf.FloorToInt((float)ScreenRecorder.Elapsed));
            if (ScreenRecorder.Choosing)
            {
                _recordButton.text = "● Select";
                _recordButton.tooltip = ScreenRecorder.LastArea == RecordArea.EditorPane ? "Click the editor window to record (Esc, or this button, to cancel)"
                    : "Drag the area to record on the screen (Esc, or this button, to cancel)";
            }
            else
            {
                _recordButton.text = ScreenRecorder.Stopping ? "● …" : $"● {seconds / 60}:{seconds % 60:00}";
                _recordButton.tooltip = ScreenRecorder.Stopping ? "Saving the clip" : "Stop and add the clip to your question";
            }
            if (_recordTick == null)
            {
                _recordTick = _recordButton.schedule.Execute(ShowRecording).Every(250);
            }
            else if (!_recordTick.isActive)
            {
                _recordTick.Resume();
            }
        }
    }

    /// <summary>
    /// The small red picture of each record choice: a screen on its stand (full screen), Unity's logo (the Unity
    /// window, Unity's own editor icon, a window outline if it is missing), a dashed frame with a crosshair (selection), a
    /// window with one pane filled (an editor window)
    /// </summary>
    internal class RecordAreaIcon : VisualElement
    {
        private static readonly Color Red = new Color32(255, 107, 107, 255);
        private readonly RecordArea _area;

        public RecordAreaIcon(RecordArea area, float size = 16f)
        {
            _area = area;
            style.width = size;
            style.height = size;
            style.flexShrink = 0;
            if (area == RecordArea.UnityWindow)
            {
                Texture logo = EditorGUIUtility.IconContent("UnityLogo")?.image;
                if (logo != null)
                {
                    style.backgroundImage = (Texture2D)logo;
                    style.unityBackgroundImageTintColor = Red;
                    return;
                }
            }
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext ctx)
        {
            Painter2D p = ctx.painter2D;
            float w = contentRect.width, h = contentRect.height;
            p.strokeColor = Red;
            p.lineWidth = 1.5f;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            if (_area == RecordArea.FullScreen)
            {
                // the screen, then its foot
                Rect(p, w * 0.08f, h * 0.14f, w * 0.92f, h * 0.68f);
                Line(p, w * 0.5f, h * 0.68f, w * 0.5f, h * 0.84f);
                Line(p, w * 0.3f, h * 0.86f, w * 0.7f, h * 0.86f);
            }
            else if (_area == RecordArea.Selection)
            {
                // a dashed frame: four dashes per side
                float x0 = w * 0.1f, y0 = h * 0.18f, x1 = w * 0.9f, y1 = h * 0.82f;
                for (int i = 0; i < 4; i++)
                {
                    float a = i / 4f, b = a + 0.14f;
                    Line(p, Mathf.Lerp(x0, x1, a), y0, Mathf.Lerp(x0, x1, b), y0);
                    Line(p, Mathf.Lerp(x0, x1, a), y1, Mathf.Lerp(x0, x1, b), y1);
                    Line(p, x0, Mathf.Lerp(y0, y1, a), x0, Mathf.Lerp(y0, y1, b));
                    Line(p, x1, Mathf.Lerp(y0, y1, a), x1, Mathf.Lerp(y0, y1, b));
                }
                Line(p, w * 0.5f, h * 0.38f, w * 0.5f, h * 0.62f);
                Line(p, w * 0.38f, h * 0.5f, w * 0.62f, h * 0.5f);
            }
            else if (_area == RecordArea.EditorPane)
            {
                // a window, its title bar, and one pane of it highlighted (filled)
                Rect(p, w * 0.06f, h * 0.14f, w * 0.94f, h * 0.86f);
                Line(p, w * 0.06f, h * 0.32f, w * 0.94f, h * 0.32f);
                p.fillColor = Red;
                p.BeginPath();
                p.MoveTo(new Vector2(w * 0.52f, h * 0.42f));
                p.LineTo(new Vector2(w * 0.84f, h * 0.42f));
                p.LineTo(new Vector2(w * 0.84f, h * 0.76f));
                p.LineTo(new Vector2(w * 0.52f, h * 0.76f));
                p.ClosePath();
                p.Fill();
                Line(p, w * 0.44f, h * 0.32f, w * 0.44f, h * 0.86f);
            }
            else
            {
                // no Unity logo: a window with its title bar
                Rect(p, w * 0.08f, h * 0.16f, w * 0.92f, h * 0.84f);
                Line(p, w * 0.08f, h * 0.36f, w * 0.92f, h * 0.36f);
            }
        }

        private static void Line(Painter2D p, float x0, float y0, float x1, float y1)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(x0, y0));
            p.LineTo(new Vector2(x1, y1));
            p.Stroke();
        }

        private static void Rect(Painter2D p, float x0, float y0, float x1, float y1)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(x0, y0));
            p.LineTo(new Vector2(x1, y0));
            p.LineTo(new Vector2(x1, y1));
            p.LineTo(new Vector2(x0, y1));
            p.ClosePath();
            p.Stroke();
        }
    }
}
