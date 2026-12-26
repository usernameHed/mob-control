using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// A GIF in the chat, played and looped, as a browser shows it. Unity reads no GIF at all, so this decodes it: one frame at a time, as it is due, into one texture. A frame
    /// depends on the one before (only the changed part is stored), so frames come in order and a loop starts again from
    /// the first; nothing but the file's bytes and the current picture is kept, where every frame decoded ahead would be
    /// hundreds of MB for a 13 s clip. The texture is at most <see cref="MOST_SIDE"/> pixels on its longest side (a chat
    /// shows it smaller anyway), and frames are decoded only while the GIF is in sight in the chat.
    /// </summary>
    public sealed class GifAnimation
    {
        // past this, the picture stays still on its first frame: decoding it every frame would cost the editor its smoothness
        private const int MOST_PIXELS = 1920 * 1080;
        // the texture's longest side: frames are decoded at their size, then sampled down to this before each upload
        private const int MOST_SIDE = 512;
        // browsers show a delay under 2 hundredths as a tenth of a second (old GIFs say 0 for "as fast as you can"): the same
        private const int SLOWEST_FAST_DELAY = 10;
        // far behind (the editor was busy): the clock jumps rather than racing through the missed frames
        private const double MOST_BEHIND = 0.5;

        private readonly byte[] _bytes;
        private readonly int _width, _height;
        private readonly Color32[] _globalPalette;
        private readonly int _firstBlock;
        private readonly Color32[] _canvas;
        private readonly int _outWidth, _outHeight;
        private readonly Color32[] _out; // the canvas sampled down; null when the GIF is small enough as it is
        private Color32[] _saved;
        private int _at;
        private int _frames;

        // the last frame's graphic control: how it leaves the canvas for the next one
        private int _disposal;
        private RectInt _lastRect;

        private readonly short[] _prefix = new short[4096];
        private readonly byte[] _suffix = new byte[4096];
        private readonly byte[] _stack = new byte[4097];
        private byte[] _indices = new byte[0];

        private Texture2D _texture;
        private double _due;
        private float _lastDelay;
        private IVisualElementScheduledItem _tick;

        public Texture2D Texture { get { return (_texture); } }

        /// <summary>True for a GIF's bytes ("GIF87a" or "GIF89a")</summary>
        public static bool IsGif(byte[] bytes)
        {
            return (bytes != null && bytes.Length > 13 && bytes[0] == 'G' && bytes[1] == 'I' && bytes[2] == 'F');
        }

        /// <summary>The GIF's first frame, as a still texture (null when it cannot be read)</summary>
        public static Texture2D FirstFrame(byte[] bytes, string name, bool readable = false)
        {
            try
            {
                GifAnimation gif = new GifAnimation(bytes);
                if (gif.NextFrame() < 0)
                {
                    return (null);
                }
                Texture2D still = gif.NewTexture(name);
                still.SetPixels32(gif.Pixels());
                still.Apply(false, !readable);
                return (still);
            }
            catch (Exception)
            {
                return (null);
            }
        }

        /// <summary>
        /// Plays the GIF on an image, looped, in place of the still shown on it, for as long as the image shows it. Off the
        /// screen (a tab hidden, the chat drawn again) it stops and frees its texture, the still back in its place; back on
        /// the screen it plays again from the start. Once the image shows another picture, it is done
        /// </summary>
        public static void Play(Image image, byte[] bytes)
        {
            Texture still = image.image;
            if (!IsGif(bytes) || still == null)
            {
                return;
            }
            GifAnimation gif = Start(image, bytes);
            image.RegisterCallback<DetachFromPanelEvent>(Hidden);
            image.RegisterCallback<AttachToPanelEvent>(Shown);

            void Hidden(DetachFromPanelEvent e)
            {
                if (gif != null && image.image == gif._texture)
                {
                    image.image = still;
                }
                gif?.Stop();
                gif = null;
            }

            void Shown(AttachToPanelEvent e)
            {
                // the still freed meanwhile (the picture cache's budget) is loaded again by its owner, which plays it again
                if (gif == null && still != null && image.image == still)
                {
                    gif = Start(image, bytes);
                }
                else if (image.image != still && (gif == null || image.image != gif._texture))
                {
                    image.UnregisterCallback<DetachFromPanelEvent>(Hidden);
                    image.UnregisterCallback<AttachToPanelEvent>(Shown);
                }
            }
        }

        // one run of the animation on the image, from its first frame; null when the GIF is too big or cannot be read
        private static GifAnimation Start(Image image, byte[] bytes)
        {
            GifAnimation gif;
            try
            {
                gif = new GifAnimation(bytes);
                if (gif._width * gif._height > MOST_PIXELS || gif.NextFrame() < 0)
                {
                    return (null);
                }
            }
            catch (Exception)
            {
                return (null);
            }
            gif._texture = gif.NewTexture("Claude GIF");
            gif.Upload();
            gif._due = EditorApplication.timeSinceStartup + gif._lastDelay;
            image.image = gif._texture;
            ScrollView scroll = image.GetFirstAncestorOfType<ScrollView>();
            gif._tick = image.schedule.Execute(() =>
            {
                if (image.image != gif._texture)
                {
                    gif.Stop(); // the image shows something else now
                    return;
                }
                if (!InSight(image, scroll ?? image.GetFirstAncestorOfType<ScrollView>()))
                {
                    gif._due = EditorApplication.timeSinceStartup; // scrolled away: no decoding; back in sight it goes on from here
                    return;
                }
                bool changed;
                try
                {
                    changed = gif.Advance(EditorApplication.timeSinceStartup);
                }
                catch (Exception)
                {
                    changed = false; // a file broken past its first frame: it stays on the last good one
                    gif._due = double.MaxValue;
                }
                if (changed)
                {
                    image.MarkDirtyRepaint();
                }
            }).Every(10);
            return (gif);
        }

        /// <summary>Shown and inside its scroll view's visible part (a chat keeps every turn attached, scrolled out of sight)</summary>
        private static bool InSight(Image image, ScrollView scroll)
        {
            if (image.panel == null || !image.visible || image.resolvedStyle.display == DisplayStyle.None)
            {
                return (false);
            }
            Rect box = image.worldBound;
            if (box.width <= 0 || box.height <= 0)
            {
                return (false);
            }
            return (scroll == null || scroll.contentViewport.worldBound.Overlaps(box));
        }

        private void Stop()
        {
            _tick?.Pause();
            _tick = null;
            if (_texture != null)
            {
                UnityEngine.Object.DestroyImmediate(_texture);
            }
            _texture = null;
        }

        private GifAnimation(byte[] bytes)
        {
            _bytes = bytes;
            _width = bytes[6] | (bytes[7] << 8);
            _height = bytes[8] | (bytes[9] << 8);
            int flags = bytes[10];
            _at = 13;
            if ((flags & 0x80) != 0)
            {
                _globalPalette = ReadPalette(2 << (flags & 7));
            }
            _firstBlock = _at;
            _canvas = new Color32[_width * _height];
            int longest = Mathf.Max(_width, _height);
            if (longest > MOST_SIDE)
            {
                float k = MOST_SIDE / (float)longest;
                _outWidth = Mathf.Max(1, Mathf.RoundToInt(_width * k));
                _outHeight = Mathf.Max(1, Mathf.RoundToInt(_height * k));
                _out = new Color32[_outWidth * _outHeight];
            }
            else
            {
                _outWidth = _width;
                _outHeight = _height;
            }
        }

        private Texture2D NewTexture(string name)
        {
            return (new Texture2D(_outWidth, _outHeight, TextureFormat.RGBA32, false) { name = name, hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear });
        }

        /// <summary>The current picture at the texture's size: the canvas itself, or sampled down to it (nearest pixel)</summary>
        private Color32[] Pixels()
        {
            if (_out == null)
            {
                return (_canvas);
            }
            for (int y = 0; y < _outHeight; y++)
            {
                int from = (y * _height / _outHeight) * _width;
                int to = y * _outWidth;
                for (int x = 0; x < _outWidth; x++)
                {
                    _out[to + x] = _canvas[from + x * _width / _outWidth];
                }
            }
            return (_out);
        }

        private void Upload()
        {
            _texture.SetPixels32(Pixels());
            _texture.Apply(false, false);
        }

        // the frames due by now drawn, the last one uploaded; true when the picture changed
        private bool Advance(double now)
        {
            if (now < _due)
            {
                return (false);
            }
            if (now - _due > MOST_BEHIND)
            {
                _due = now;
            }
            bool drawn = false;
            while (now >= _due)
            {
                float delay = NextFrame();
                if (delay < 0f)
                {
                    _due = double.MaxValue; // a broken file: it stays on the last good frame
                    break;
                }
                _due += delay;
                drawn = true;
            }
            if (drawn)
            {
                Upload();
            }
            return (drawn);
        }

        /// <summary>The next frame drawn onto the canvas, back to the first after the last; its delay in seconds, or -1</summary>
        private float NextFrame()
        {
            int delay = 0, transparent = -1, disposal = 0;
            bool wrapped = false;
            while (_at < _bytes.Length)
            {
                int block = _bytes[_at++];
                if (block == 0x21)
                {
                    int label = _bytes[_at++];
                    if (label == 0xF9 && _bytes[_at] >= 4)
                    {
                        int packed = _bytes[_at + 1];
                        disposal = (packed >> 2) & 7;
                        delay = _bytes[_at + 2] | (_bytes[_at + 3] << 8);
                        transparent = (packed & 1) != 0 ? _bytes[_at + 4] : -1;
                    }
                    SkipSubBlocks();
                }
                else if (block == 0x2C)
                {
                    DrawImage(transparent, disposal);
                    _frames++;
                    _lastDelay = (delay < 2 ? SLOWEST_FAST_DELAY : delay) / 100f;
                    return (_lastDelay);
                }
                else if (block == 0x3B && _frames > 0 && !wrapped)
                {
                    // the end: from the first frame again, on a clear canvas
                    _at = _firstBlock;
                    wrapped = true;
                    _disposal = 0;
                    Array.Clear(_canvas, 0, _canvas.Length);
                }
                else
                {
                    return (-1f);
                }
            }
            return (-1f);
        }

        private void DrawImage(int transparent, int disposal)
        {
            int left = _bytes[_at] | (_bytes[_at + 1] << 8);
            int top = _bytes[_at + 2] | (_bytes[_at + 3] << 8);
            int w = _bytes[_at + 4] | (_bytes[_at + 5] << 8);
            int h = _bytes[_at + 6] | (_bytes[_at + 7] << 8);
            int flags = _bytes[_at + 8];
            _at += 9;
            Color32[] palette = (flags & 0x80) != 0 ? ReadPalette(2 << (flags & 7)) : _globalPalette;
            bool interlaced = (flags & 0x40) != 0;

            // what the frame before asked to be done with its area, now that it has been shown
            if (_disposal == 2)
            {
                Fill(_lastRect, new Color32(0, 0, 0, 0));
            }
            else if (_disposal == 3 && _saved != null)
            {
                Array.Copy(_saved, _canvas, _canvas.Length);
            }
            if (disposal == 3)
            {
                _saved = _saved ?? new Color32[_canvas.Length];
                Array.Copy(_canvas, _saved, _canvas.Length);
            }
            _disposal = disposal;
            _lastRect = new RectInt(left, top, w, h);

            int count = w * h;
            if (_indices.Length < count)
            {
                _indices = new byte[count];
            }
            Decode(count);
            if (palette == null)
            {
                return;
            }
            int row = 0, pass = 0, step = interlaced ? 8 : 1;
            for (int i = 0; i < h; i++)
            {
                int y = top + row;
                if (y < _height)
                {
                    // the canvas is stored bottom row first, as a texture is
                    int line = (_height - 1 - y) * _width;
                    int from = i * w;
                    for (int x = 0; x < w; x++)
                    {
                        int index = _indices[from + x];
                        int px = left + x;
                        if (index != transparent && px < _width && index < palette.Length)
                        {
                            _canvas[line + px] = palette[index];
                        }
                    }
                }
                row += step;
                // an interlaced image sends rows 0, 8, 16..., then 4, 12..., then 2, 6..., then the odd ones
                while (interlaced && row >= h && pass < 3)
                {
                    pass++;
                    row = pass == 1 ? 4 : pass == 2 ? 2 : 1;
                    step = pass == 1 ? 8 : pass == 2 ? 4 : 2;
                }
            }
        }

        private void Fill(RectInt rect, Color32 color)
        {
            for (int y = rect.yMin; y < Mathf.Min(rect.yMax, _height); y++)
            {
                int line = (_height - 1 - y) * _width;
                for (int x = rect.xMin; x < Mathf.Min(rect.xMax, _width); x++)
                {
                    _canvas[line + x] = color;
                }
            }
        }

        // the LZW codes of the image's sub-blocks, read bit by bit straight from the file, turned into palette indices
        private void Decode(int count)
        {
            int minSize = _bytes[_at++];
            int clear = 1 << minSize, end = clear + 1;
            int size = minSize + 1, mask = (1 << size) - 1, next = clear + 2;
            int old = -1, first = 0, top = 0, written = 0;
            int bits = 0, datum = 0;
            int left = 0; // bytes left in the current sub-block
            while (written < count)
            {
                while (bits < size)
                {
                    if (left == 0)
                    {
                        left = _at < _bytes.Length ? _bytes[_at++] : 0;
                        if (left == 0)
                        {
                            Array.Clear(_indices, written, count - written); // cut short: the rest stays index 0
                            return;
                        }
                    }
                    datum |= _bytes[_at++] << bits;
                    bits += 8;
                    left--;
                }
                int code = datum & mask;
                datum >>= size;
                bits -= size;
                if (code == clear)
                {
                    size = minSize + 1;
                    mask = (1 << size) - 1;
                    next = clear + 2;
                    old = -1;
                    continue;
                }
                if (code == end)
                {
                    break;
                }
                if (old == -1)
                {
                    _indices[written++] = (byte)code;
                    old = first = code;
                    continue;
                }
                int current = code;
                if (code >= next)
                {
                    _stack[top++] = (byte)first;
                    code = old;
                }
                while (code > clear)
                {
                    _stack[top++] = _suffix[code];
                    code = _prefix[code];
                }
                first = code < clear ? code : _suffix[code];
                _stack[top++] = (byte)first;
                if (next < 4096)
                {
                    _prefix[next] = (short)old;
                    _suffix[next] = (byte)first;
                    next++;
                    if ((next & mask) == 0 && next < 4096)
                    {
                        size++;
                        mask = (1 << size) - 1;
                    }
                }
                old = current;
                while (top > 0 && written < count)
                {
                    _indices[written++] = _stack[--top];
                }
                top = 0;
            }
            // the rest of the image's data (the end code may come before the last sub-block ends)
            _at += left;
            SkipSubBlocks();
        }

        private void SkipSubBlocks()
        {
            while (_at < _bytes.Length)
            {
                int length = _bytes[_at++];
                if (length == 0)
                {
                    return;
                }
                _at += length;
            }
        }

        private Color32[] ReadPalette(int colours)
        {
            Color32[] palette = new Color32[colours];
            for (int i = 0; i < colours; i++)
            {
                palette[i] = new Color32(_bytes[_at], _bytes[_at + 1], _bytes[_at + 2], 255);
                _at += 3;
            }
            return (palette);
        }
    }
}
