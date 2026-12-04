using UnityEngine;

namespace MobControl.Playable
{
    /// <summary>Slides the water texture slowly, so the sea is not a still picture. One offset a frame, nothing else.</summary>
    public sealed class WaterFlow : MonoBehaviour
    {
        [SerializeField] private Renderer _water = null;
        [SerializeField] private Vector2 _speed = new Vector2(0.012f, 0.008f);

        private Material _material;
        private Vector2 _offset;

        private void Awake()
        {
            _material = _water.material;
        }

        private void Update()
        {
            _offset.x = (_offset.x + _speed.x * Time.deltaTime) % 1f;
            _offset.y = (_offset.y + _speed.y * Time.deltaTime) % 1f;
            _material.mainTextureOffset = _offset;
        }
    }
}
