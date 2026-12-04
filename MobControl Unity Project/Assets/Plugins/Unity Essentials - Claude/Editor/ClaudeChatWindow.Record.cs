// Record a clip: the button by the drawing's, the seconds counted while it films, the clip joining the question as a dropped video.
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    public partial class ClaudeChatWindow
    {
        private const string RECORD_TIP = "Record a clip of the screen to show Claude (1 minute at most; this button again to stop)";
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

        private void ToggleRecording()
        {
            if (ScreenRecorder.Busy)
            {
                ScreenRecorder.Stop();
            }
            else
            {
                ScreenRecorder.Start(RecordingEnded);
            }
            ShowRecording();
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
            if (string.IsNullOrEmpty(reason) || reason == "nothing was recorded")
            {
                return; // stopped before the first frame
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

        /// <summary>Idle: a grey dot. Filming: a red pill with the time ("● 0:12"), 4 times a second, nothing ticking otherwise</summary>
        private void ShowRecording()
        {
            if (_recordButton == null)
            {
                return;
            }
            bool busy = ScreenRecorder.Busy;
            _recordButton.EnableInClassList("record-on", busy);
            if (!busy)
            {
                _recordTick?.Pause();
                _recordButton.text = "●";
                _recordButton.tooltip = RECORD_TIP;
                return;
            }
            int seconds = Mathf.Min(ScreenRecorder.MAX_SECONDS, Mathf.FloorToInt((float)ScreenRecorder.Elapsed));
            _recordButton.text = ScreenRecorder.Stopping ? "● …" : $"● {seconds / 60}:{seconds % 60:00}";
            _recordButton.tooltip = ScreenRecorder.Stopping ? "Saving the clip" : "Stop and add the clip to your question";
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
}
