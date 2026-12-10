using UnityEngine;

namespace MobControl.Gameplay
{
    /// <summary>
    /// The game's sounds: a music loop and one-shots on a second source. Shots and pops are throttled, so a crowd
    /// cancelling a hundred soldiers in a second plays a crackle, not a hundred overlapping clips.
    /// </summary>
    public sealed class GameAudio : MonoBehaviour
    {
        [SerializeField] private AudioSource _music = null;
        [SerializeField] private AudioSource _sfx = null;
        [SerializeField] private AudioClip _shot = null;
        [SerializeField] private AudioClip[] _pops = new AudioClip[0];
        [SerializeField] private AudioClip _gate = null;
        [SerializeField] private AudioClip _multiply = null;
        [SerializeField] private AudioClip _smash = null;

        public bool Muted;

        private float _nextShot;
        private float _nextPop;
        private float _nextGate;
        private int _popIndex;

        /// <summary>The HUD's speaker: everything off or back on (the sources too: some browsers ignore the listener).</summary>
        public void SetMuted(bool muted)
        {
            Muted = muted;
            AudioListener.volume = muted ? 0f : 1f;
            _music.mute = muted;
            _sfx.mute = muted;
        }

        public void Shot()
        {
            if (Time.time < _nextShot || _shot == null)
            {
                return;
            }
            _nextShot = Time.time + 0.09f;
            _sfx.pitch = 0.95f + Random.value * 0.1f;
            _sfx.PlayOneShot(_shot, 0.35f);
        }

        public void Pop()
        {
            if (Time.time < _nextPop || _pops.Length == 0)
            {
                return;
            }
            _nextPop = Time.time + 0.07f;
            _popIndex = (_popIndex + 1) % _pops.Length;
            _sfx.pitch = 0.9f + Random.value * 0.2f;
            _sfx.PlayOneShot(_pops[_popIndex], 0.5f);
        }

        public void Gate()
        {
            if (Time.time < _nextGate || _gate == null)
            {
                return;
            }
            _nextGate = Time.time + 0.12f;
            _sfx.pitch = 1f;
            _sfx.PlayOneShot(_gate, 0.45f);
        }

        public void Champion()
        {
            if (_multiply != null)
            {
                _sfx.pitch = 1f;
                _sfx.PlayOneShot(_multiply, 0.9f);
            }
        }

        public void Smash()
        {
            if (_smash != null)
            {
                _sfx.pitch = 1f;
                _sfx.PlayOneShot(_smash, 0.8f);
            }
        }

        public void Win()
        {
            if (_multiply != null)
            {
                _sfx.pitch = 1.2f;
                _sfx.PlayOneShot(_multiply, 1f);
            }
        }

        public void SetPaused(bool paused)
        {
            if (paused)
            {
                _music.Pause();
            }
            else
            {
                _music.UnPause();
            }
        }
    }
}
