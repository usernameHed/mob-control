using UnityEngine;
using UnityEngine.UI;

namespace MobControl.Playable
{
    /// <summary>
    /// Frame rate, worst frame and soldier count on screen, with no garbage: every string it can show is made once at
    /// start ("0 FPS" to "240 FPS", "worst 0 ms" to "worst 999 ms"), and a label is only given a new string when its value
    /// changes. Concatenating numbers into a string each refresh would make garbage for the browser's collector, whose
    /// pauses show up as the very stutters this counter is there to catch. Development only (a Playground switch).
    /// </summary>
    public sealed class FpsCounter : MonoBehaviour
    {
        private const float REFRESH = 0.5f;
        private const int MAX_FPS = 240;
        private const int MAX_MS = 999;

        [SerializeField] private Text _fpsLabel = null;
        [SerializeField] private Text _worstLabel = null;
        [SerializeField] private Text _infoLabel = null;

        // set by the game each frame; shown at the next refresh if it changed
        public int Soldiers;

        private static string[] s_fpsTexts;
        private static string[] s_worstTexts;

        private int _frames;
        private float _elapsed;
        private float _worst;
        private int _shownFps = -1;
        private int _shownWorst = -1;
        private int _shownSoldiers = -1;

        private void Awake()
        {
            if (s_fpsTexts == null)
            {
                s_fpsTexts = new string[MAX_FPS + 1];
                for (int i = 0; i <= MAX_FPS; i++)
                {
                    s_fpsTexts[i] = i + " FPS";
                }
                s_worstTexts = new string[MAX_MS + 1];
                for (int i = 0; i <= MAX_MS; i++)
                {
                    s_worstTexts[i] = "worst " + i + " ms";
                }
            }
        }

        private void Update()
        {
            float delta = Time.unscaledDeltaTime;
            _frames++;
            _elapsed += delta;
            _worst = Mathf.Max(_worst, delta);
            if (_elapsed < REFRESH)
            {
                return;
            }
            int fps = Mathf.Clamp(Mathf.RoundToInt(_frames / _elapsed), 0, MAX_FPS);
            int worstMs = Mathf.Clamp(Mathf.RoundToInt(_worst * 1000f), 0, MAX_MS);
            if (fps != _shownFps)
            {
                _fpsLabel.text = s_fpsTexts[fps];
                _shownFps = fps;
            }
            if (worstMs != _shownWorst)
            {
                _worstLabel.text = s_worstTexts[worstMs];
                _shownWorst = worstMs;
            }
            // twice a second at most, and only when it changed: a few small strings a second, not one a frame
            if (Soldiers != _shownSoldiers)
            {
                _shownSoldiers = Soldiers;
                string switches = DevSwitches.Summary();
                _infoLabel.text = Soldiers + " soldiers - " + Screen.width + " x " + Screen.height + (switches.Length > 0 ? " " + switches : "") + "\n" + BuildStamp.Text;
            }
            _frames = 0;
            _elapsed = 0f;
            _worst = 0f;
        }
    }
}
