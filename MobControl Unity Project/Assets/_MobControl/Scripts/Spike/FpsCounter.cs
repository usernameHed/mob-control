using MobControl.Playable;
using UnityEngine;
using UnityEngine.UI;

namespace MobControl.Spike
{
    /// <summary>
    /// Frame rate and soldier count on screen, refreshed twice a second (a new string every frame would make garbage
    /// for the browser to collect). Test only.
    /// </summary>
    public sealed class FpsCounter : MonoBehaviour
    {
        private const float REFRESH = 0.5f;

        [SerializeField] private Text _label = null;
        [SerializeField] private CrowdSpike _crowd = null;

        private int _frames;
        private float _elapsed;
        private float _worst;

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
            int fps = Mathf.RoundToInt(_frames / _elapsed);
            int worstMs = Mathf.RoundToInt(_worst * 1000f);
            _label.text = fps + " FPS (worst " + worstMs + " ms)\n" + _crowd.Total + " soldiers\n" + BuildStamp.Text;
            _frames = 0;
            _elapsed = 0f;
            _worst = 0f;
        }
    }
}
