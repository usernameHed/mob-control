using UnityEngine;

namespace MobControl.Playable
{
    /// <summary>
    /// The two settings that cost the most on a phone's graphics chip, as Playground fields so they can be tuned per
    /// device class without a rebuild: how many screen pixels we draw per CSS pixel, and the sun's realtime shadow.
    /// </summary>
    [LunaPlaygroundSection("Render quality", 10)]
    public sealed class RenderQuality : MonoBehaviour
    {
        // A recent iPhone has 3 device pixels per CSS pixel; Luna caps at 2 by default. Every step down divides the
        // pixels to fill: 2 -> 1.5 is 44% fewer, and on a 6-inch screen the difference is hard to see.
        [LunaPlaygroundField("Max pixel ratio (1 to 3)", 1, "Render quality")]
        [SerializeField] private float _maxPixelRatio = 1.5f;
        // The sun's shadow map is drawn every frame, then sampled by every pixel of the ground.
        [LunaPlaygroundField("Sun shadows", 2, "Render quality")]
        [SerializeField] private bool _sunShadows = true;

        [SerializeField] private Light _sun = null;

        private void Awake()
        {
            // development: the page's address can override both (DevSwitches): ?pr=1&shadows=0&soft=0
            bool shadows = DevSwitches.Get("shadows", _sunShadows ? 1f : 0f) > 0.5f;
            if (_sun != null && !shadows)
            {
                _sun.shadows = LightShadows.None;
            }
            else if (_sun != null && DevSwitches.Get("soft", 1f) < 0.5f)
            {
                _sun.shadows = LightShadows.Hard;
            }
#if UNITY_LUNA
            float ratio = Mathf.Clamp(DevSwitches.Get("pr", _maxPixelRatio), 1f, 3f);
            // Luna draws with PlayCanvas: its graphics device caps the canvas resolution (default 2).
            Bridge.Script.Write("try { pc.Application.getApplication().graphicsDevice.maxPixelRatio = ratio; } catch (e) { console.warn(e); }");
#endif
        }
    }
}
