using UnityEngine;
using UnityEngine.UI;

namespace MobControl.Gameplay
{
    /// <summary>
    /// Everything drawn over the game, on one screen-space canvas: the gate and tower labels projected from the lane,
    /// the tutorial hand, the champion meter beside the cannon, the win / fail banner and the end card. Texts change
    /// only when their value changes (the tower's hit points come from strings made once).
    /// </summary>
    public sealed class Hud : MonoBehaviour
    {
        [SerializeField] private Camera _camera = null;
        [SerializeField] private RectTransform _canvas = null;
        [SerializeField] private Text[] _gateLabels = new Text[0];
        [SerializeField] private RectTransform[] _gatePlates = new RectTransform[0];
        // the numbers baked as pictures with their navy outline (Luna drops UGUI's Outline): one Image per gate, and the
        // pictures it can show by label ("x2"); a value set in the Playground with no picture falls back to the Text
        [SerializeField] private Image[] _gatePictures = new Image[0];
        [SerializeField] private Sprite[] _labelSprites = new Sprite[0];
        [SerializeField] private string[] _labelNames = new string[0];
        [SerializeField] private RectTransform _towerPill = null;
        [SerializeField] private Text _towerLabel = null;
        [SerializeField] private RectTransform _hand = null;
        [SerializeField] private RectTransform _ring = null;
        [SerializeField] private Image _ringImage = null;
        [SerializeField] private Image _swish = null;
        [SerializeField] private CanvasGroup _tutorial = null;
        // the next level's call to play: the game's logo over the tutorial hand (the ad's last screen after a win)
        [SerializeField] private RectTransform _nextLogo = null;
        // the small logo top left: gone on the last screen, where the big one takes its place
        [SerializeField] private GameObject _brand = null;
        private float _nextTime = -1f;
        [SerializeField] private RectTransform _meter = null;
        [SerializeField] private RectTransform _meterFill = null;
        [SerializeField] private Image _meterFillImage = null;
        [SerializeField] private Image _meterBolt = null;
        [SerializeField] private CanvasGroup _release = null;
        // an optional first-charge bubble (the game's Dr. Normie); left empty: "RELEASE!" every time (Ugo, 2026-12-10)
        [SerializeField] private CanvasGroup _releaseBubble = null;
        [SerializeField] private Text _banner = null;
        [SerializeField] private CanvasGroup _bannerGroup = null;
        // titles baked as pictures with their outline (Luna drops UGUI's Outline), each on its own ribbon; a title set in
        // the Playground with no picture falls back to the Text on the first ribbon
        [SerializeField] private Image _bannerPicture = null;
        [SerializeField] private Image _bannerRibbon = null;
        [SerializeField] private string[] _titleNames = new string[0];
        [SerializeField] private Sprite[] _titleSprites = new Sprite[0];
        [SerializeField] private Sprite[] _titleRibbons = new Sprite[0];
        [SerializeField] private CanvasGroup _endCard = null;
        [SerializeField] private Text _endTitle = null;
        [SerializeField] private Image _endTitlePicture = null;
        [SerializeField] private RectTransform _endButton = null;
        [SerializeField] private GameObject _fpsRoot = null;
        [SerializeField] private Image _soundButton = null;
        // the speaker drawn on the button's plate: the one whose picture swaps (swapping the plate's own sprite drew a
        // second, dark speaker under the white one, Ugo 2026-12-10)
        [SerializeField] private Image _speaker = null;
        [SerializeField] private Sprite _soundOn = null;
        [SerializeField] private Sprite _soundOff = null;

        private readonly Vector3[] _corners = new Vector3[4];

        // the game's meter: blue #1e9bff, gold #ffc400, the bolt white on the empty capsule and dark on the fill
        private static readonly Color METER_COLOR = new Color(0.12f, 0.61f, 1f);
        private static readonly Color METER_READY = new Color(1f, 0.77f, 0f);
        private static readonly Color BOLT_EMPTY = new Color(1f, 1f, 1f, 0.95f);
        private static readonly Color BOLT_FULL = new Color(0.10f, 0.08f, 0.16f, 0.9f);

        private string[] _hpTexts;
        private int _shownHp = -1;
        // the sign height the tower's HP label is laid out for (GameSceneBuilder.BuildHud)
        private const float TOWER_SIGN_LAYOUT = 40f;
        private float _meterHeight;
        private float _tutorialAlpha = 1f;
        // the hand's own clock, fed by the game's dt: it pauses with the game (Time.time would not)
        private float _tutorialClock;
        private bool _tutorialShown = true;
        private float _bannerTime = -1f;
        private float _endTime = -1f;
        private bool _endShown;
        private Vector2 _canvasSize;
        private Canvas _canvasComponent;
        private bool _placed;
        private int _ticks;
        private bool _wasCharged;
        private int _charges;

        public bool EndCardShown { get { return (_endShown); } }

        public void Init(int maxHp, bool showFps)
        {
            // the editor hides the HUD outside Play mode (HudEditVisibility): always on when the game runs
            Canvas canvas = _canvas.GetComponent<Canvas>();
            if (canvas != null)
            {
                canvas.enabled = true;
            }
            _hpTexts = new string[maxHp + 1];
            for (int i = 0; i <= maxHp; i++)
            {
                // the game's way: 950, then 1.2K, 15.0K
                _hpTexts[i] = i < 1000 ? i.ToString() : (i / 1000f).ToString("0.0") + "K";
            }
            _meterHeight = _meterFill.sizeDelta.y;
            _canvasComponent = _canvas.GetComponent<Canvas>();
            _endCard.alpha = 0f;
            _endCard.gameObject.SetActive(false);
            _bannerGroup.alpha = 0f;
            _release.alpha = 0f;
            if (_releaseBubble != null)
            {
                _releaseBubble.alpha = 0f;
            }
            _fpsRoot.SetActive(showFps);
            SetTowerHp(maxHp);
            // out of sight until the first frame places them over the lane
            Vector2 away = new Vector2(-5000f, -5000f);
            for (int i = 0; i < _gatePlates.Length; i++)
            {
                _gatePlates[i].anchoredPosition = away;
            }
            _towerPill.anchoredPosition = away;
        }

        public void SetGateLabels(Gate[] gates)
        {
            for (int i = 0; i < gates.Length && i < _gateLabels.Length; i++)
            {
                _gateLabels[i].text = gates[i].Label;
                Sprite picture = null;
                for (int k = 0; k < _labelNames.Length && k < _labelSprites.Length; k++)
                {
                    if (_labelNames[k] == gates[i].Label)
                    {
                        picture = _labelSprites[k];
                    }
                }
                if (i < _gatePictures.Length && _gatePictures[i] != null)
                {
                    _gatePictures[i].sprite = picture;
                    _gatePictures[i].enabled = picture != null;
                    _gateLabels[i].enabled = picture == null;
                }
            }
        }

        /// <summary>Is this screen point on the speaker button? (an overlay canvas: world corners are screen pixels)</summary>
        public bool IsOnSoundButton(Vector3 screen)
        {
            if (_soundButton == null)
            {
                return (false);
            }
            _soundButton.rectTransform.GetWorldCorners(_corners);
            // a finger is fat: a margin round the drawn button
            const float margin = 24f;
            return (screen.x >= _corners[0].x - margin && screen.x <= _corners[2].x + margin && screen.y >= _corners[0].y - margin && screen.y <= _corners[2].y + margin);
        }

        public void SetMuted(bool muted)
        {
            if (_speaker == null && _soundButton != null && _soundButton.transform.childCount > 0)
            {
                // scenes built before the field existed: the speaker is the plate's only child
                _speaker = _soundButton.transform.GetChild(0).GetComponent<Image>();
            }
            if (_speaker != null)
            {
                _speaker.sprite = muted ? _soundOff : _soundOn;
            }
        }

        public void SetTowerHp(int hp)
        {
            if (hp < 0)
            {
                hp = 0;
            }
            if (hp != _shownHp && hp < _hpTexts.Length)
            {
                _towerLabel.text = _hpTexts[hp];
                _shownHp = hp;
            }
        }

        public void HideTutorial()
        {
            _tutorialShown = false;
        }

        /// <summary>Gone at once (the cannon is still driving in); ShowTutorial brings it back.</summary>
        public void SuspendTutorial()
        {
            _tutorialShown = false;
            _tutorialAlpha = 0f;
            _tutorial.alpha = 0f;
        }

        public void ShowTutorial()
        {
            _tutorialShown = true;
            _tutorialClock = 0f;
            _tutorial.gameObject.SetActive(true);
        }

        public void SetMeterVisible(bool visible)
        {
            _meter.gameObject.SetActive(visible);
            if (!visible)
            {
                HideReleaseBubble();
            }
        }

        private void HideReleaseBubble()
        {
            if (_releaseBubble != null)
            {
                _releaseBubble.alpha = 0f;
            }
        }

        /// <summary>The last screen after a win: the next level waits, the hand shows how to play it, the logo on top.</summary>
        public void ShowNextLevel()
        {
            _endShown = true;
            _bannerTime = -1f;
            _bannerGroup.alpha = 0f;
            _meter.gameObject.SetActive(false);
            _release.alpha = 0f;
            HideReleaseBubble();
            ShowTutorial();
            if (_brand != null)
            {
                _brand.SetActive(false);
            }
            if (_nextLogo != null)
            {
                _nextLogo.gameObject.SetActive(true);
                _nextTime = 0f;
            }
        }

        public void ShowBanner(string text, Color colour)
        {
            _banner.text = text;
            _banner.color = colour;
            int title = FindTitle(text);
            if (_bannerPicture != null)
            {
                _bannerPicture.enabled = title >= 0;
                _banner.enabled = title < 0;
                if (title >= 0)
                {
                    _bannerPicture.sprite = _titleSprites[title];
                }
                if (_bannerRibbon != null && _titleRibbons.Length > 0)
                {
                    _bannerRibbon.sprite = _titleRibbons[title >= 0 && title < _titleRibbons.Length ? title : 0];
                }
            }
            _bannerTime = 0f;
        }

        private int FindTitle(string text)
        {
            for (int i = 0; i < _titleNames.Length && i < _titleSprites.Length; i++)
            {
                if (_titleNames[i] == text)
                {
                    return (i);
                }
            }
            return (-1);
        }

        public void ShowEndCard(string title)
        {
            if (_endShown)
            {
                return;
            }
            _endShown = true;
            _endTitle.text = title;
            int picture = FindTitle(title);
            if (_endTitlePicture != null)
            {
                _endTitlePicture.enabled = picture >= 0;
                _endTitle.enabled = picture < 0;
                if (picture >= 0)
                {
                    _endTitlePicture.sprite = _titleSprites[picture];
                }
            }
            // the card says it alone: no banner or meter left behind it
            _bannerTime = -1f;
            _bannerGroup.alpha = 0f;
            _meter.gameObject.SetActive(false);
            _release.alpha = 0f;
            HideReleaseBubble();
            _endCard.gameObject.SetActive(true);
            _endTime = 0f;
        }

        /// <summary>Position of a world point in the canvas, for an element anchored at the canvas' centre.</summary>
        private Vector2 Project(Vector3 world)
        {
            Vector3 screen = _camera.WorldToScreenPoint(world);
            // overlay canvases take no camera; a camera-space one (editor tests) takes its own
            Camera canvasCamera = _canvasComponent.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvasComponent.worldCamera;
            Vector2 local;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvas, screen, canvasCamera, out local);
            return (local);
        }

        public void Tick(float dt, Gate[] gates, Tower tower, Vector3 cannonPosition, float meter, bool charged)
        {
            _canvasSize = _canvas.rect.size;
            if (!_placed)
            {
                // the canvas scaler sets its scale on its first update: until then (or 20 frames at most, when the
                // screen happens to match the reference size) a projected position would be off
                _ticks++;
                _placed = _canvasSize.x > 0f && _ticks >= 3 && (Mathf.Abs(_canvasComponent.scaleFactor - 1f) > 0.001f || _ticks > 20);
                if (!_placed)
                {
                    return;
                }
            }

            for (int i = 0; i < gates.Length && i < _gateLabels.Length; i++)
            {
                RectTransform label = _gatePlates[i];
                label.anchoredPosition = Project(gates[i].LabelPoint);
                float p = gates[i].Punch;
                float scale = 1f + 0.45f * p * p;
                // a gate popping out of the level (Game.Drive) takes its number with it
                bool shown = gates[i].gameObject.activeInHierarchy && !gates[i].HasNumber;
                if (label.gameObject.activeSelf != shown)
                {
                    label.gameObject.SetActive(shown);
                }
                scale *= gates[i].transform.localScale.x;
                label.localScale = new Vector3(scale, scale, 1f);
            }

            if (tower.gameObject.activeSelf && !tower.Collapsed)
            {
                // printed on the tower's own black sign (the 3D model draws the plate): centred on it, scaled to its
                // height on screen (its 40-unit font fills a 40-unit sign), so it squashes and bobs with the tower
                Vector2 centre = Project(tower.LabelPoint);
                float signHeight = 2f * Mathf.Abs(Project(tower.SignTop).y - centre.y);
                float signScale = signHeight / TOWER_SIGN_LAYOUT;
                _towerPill.anchoredPosition = centre;
                _towerPill.localScale = new Vector3(signScale, signScale, 1f);
            }
            else if (_towerPill.gameObject.activeSelf)
            {
                _towerPill.gameObject.SetActive(false);
            }

            // the meter rides beside the cannon
            Vector2 cannon = Project(cannonPosition);
            _meter.anchoredPosition = new Vector2(cannon.x - 150f, cannon.y + 10f);
            float fill = Mathf.Clamp01(meter);
            _meterFill.sizeDelta = new Vector2(_meterFill.sizeDelta.x, _meterHeight * fill);
            // a faint shimmer only: a strong white lerp turned the game's deep gold pale
            _meterFillImage.color = charged ? Color.Lerp(METER_READY, Color.white, 0.06f + 0.06f * Mathf.Sin(Time.time * 10f)) : METER_COLOR;
            if (_meterBolt != null)
            {
                // the bolt sits low in the capsule: dark once the fill has passed it, white on the empty dark inside
                _meterBolt.color = fill > 0.42f ? BOLT_FULL : BOLT_EMPTY;
            }
            float pulse = charged ? 1f + 0.06f * Mathf.Sin(Time.time * 10f) : 1f;
            _meter.localScale = new Vector3(pulse, pulse, 1f);
            if (charged && !_wasCharged)
            {
                _charges++;
            }
            _wasCharged = charged;
            bool firstCharge = _releaseBubble != null && _charges == 1;
            // the game keeps its charge after the last hit: no call to release once the round is decided
            bool playing = !_endShown && _bannerTime < 0f && _meter.gameObject.activeInHierarchy;
            charged = charged && playing;
            _release.alpha = Mathf.MoveTowards(_release.alpha, charged && !firstCharge ? 1f : 0f, dt * 6f);
            _release.transform.localScale = new Vector3(pulse, pulse, 1f);
            // the game writes it over the cannon, not beside the meter
            ((RectTransform)_release.transform).anchoredPosition = new Vector2(cannon.x, cannon.y + 235f);
            if (_releaseBubble != null)
            {
                _releaseBubble.alpha = Mathf.MoveTowards(_releaseBubble.alpha, charged && firstCharge ? 1f : 0f, dt * 6f);
                RectTransform bubble = (RectTransform)_releaseBubble.transform;
                // over the cannon, its tail pointing down at it, kept whole on screen
                float half = (_canvasSize.x - bubble.sizeDelta.x) * 0.5f - 12f;
                bubble.anchoredPosition = new Vector2(Mathf.Clamp(cannon.x + 14f, -half, half), cannon.y + 262f);
            }

            TickTutorial(dt, cannon);
            TickBanner(dt);
            TickEndCard(dt);
            TickNextLogo(dt);
        }

        private void TickTutorial(float dt, Vector2 cannon)
        {
            if (!_tutorialShown)
            {
                _tutorialAlpha = Mathf.MoveTowards(_tutorialAlpha, 0f, dt * 4f);
                _tutorial.alpha = _tutorialAlpha;
                if (_tutorialAlpha <= 0f && _tutorial.gameObject.activeSelf)
                {
                    _tutorial.gameObject.SetActive(false);
                }
                return;
            }
            _tutorialAlpha = Mathf.MoveTowards(_tutorialAlpha, 1f, dt * 4f);
            _tutorial.alpha = _tutorialAlpha;
            // the hand presses on the cannon and slides left and right: hold, and drag
            _tutorialClock += dt;
            float t = _tutorialClock;
            // beside the cannon, lower right, as in the game: the cannon itself stays in sight
            // the game's: the finger slides the whole rail, left and right, pressing at each end
            float phase = Mathf.Sin(t * 1.4f);
            float slide = phase * 270f;
            // it presses hardest over the cannon (the middle of the swing) and lifts off a little at each end, as the
            // game's finger does when it turns back
            float press = Mathf.Clamp01(1.3f - Mathf.Abs(phase) * 1.6f);
            float lift = Mathf.Clamp01(Mathf.Abs(phase) * 1.6f - 0.9f) * 46f;
            // the hand's pivot is its fingertip (GameSceneBuilder): it presses on the cannon's rail and turns round the tip
            Vector2 hand = new Vector2(slide + 20f, cannon.y + 10f + lift);
            _hand.anchoredPosition = hand;
            // no squash: moving and turning are enough (Ugo, 2026-12-10)
            _hand.localScale = Vector3.one;
            // it leans into its motion, as the game's hand swinging along the rail
            float velocity = Mathf.Cos(t * 1.4f) * 1.4f * 270f;
            _hand.localRotation = Quaternion.Euler(0f, 0f, Mathf.Clamp(-velocity / 378f, -1f, 1f) * 22f);
            // the ring is where the fingertip presses (the game's hand sprite: the finger's tip is top left)
            _ring.anchoredPosition = hand;
            float ringScale = 0.6f + 0.9f * press;
            _ring.localScale = new Vector3(ringScale, ringScale, 1f);
            _ringImage.color = new Color(1f, 1f, 1f, 1f - press);
            // the swish trails the fingertip, as long and as visible as the finger is fast
            if (_swish != null)
            {
                float speed = Mathf.Cos(t * 1.4f) * 1.4f * 270f;
                float fast = Mathf.Clamp01(Mathf.Abs(speed) / 378f);
                RectTransform swish = _swish.rectTransform;
                swish.anchoredPosition = hand;
                swish.localScale = new Vector3((speed >= 0f ? 1f : -1f) * (0.3f + 0.9f * fast), 1f, 1f);
                Color colour = _swish.color;
                colour.a = 0.9f * fast * fast;
                _swish.color = colour;
            }
        }

        private void TickBanner(float dt)
        {
            if (_bannerTime < 0f)
            {
                return;
            }
            _bannerTime += dt;
            // pops in, holds, fades
            float inT = Mathf.Clamp01(_bannerTime / 0.35f);
            float overshoot = 1f + 0.35f * Mathf.Sin(inT * Mathf.PI) * (1f - inT);
            float scale = inT * overshoot;
            _bannerGroup.transform.localScale = new Vector3(scale, scale, 1f);
            _bannerGroup.alpha = _bannerTime > 2.2f ? Mathf.Clamp01(1f - (_bannerTime - 2.2f) / 0.5f) : inT;
        }

        private void TickNextLogo(float dt)
        {
            if (_nextTime < 0f || _nextLogo == null)
            {
                return;
            }
            // pops in with an overshoot, then breathes
            _nextTime += dt;
            float k = Mathf.Clamp01(_nextTime / 0.35f);
            float pop = k < 1f ? k * (1f + 0.3f * Mathf.Sin(k * Mathf.PI)) : 1f + 0.04f * Mathf.Sin((_nextTime - 0.35f) * 4f);
            _nextLogo.localScale = new Vector3(pop, pop, 1f);
        }

        private void TickEndCard(float dt)
        {
            if (_endTime < 0f)
            {
                return;
            }
            _endTime += dt;
            _endCard.alpha = Mathf.Clamp01(_endTime / 0.4f);
            float pulse = 1f + 0.05f * Mathf.Sin(_endTime * 6f);
            _endButton.localScale = new Vector3(pulse, pulse, 1f);
        }
    }
}
