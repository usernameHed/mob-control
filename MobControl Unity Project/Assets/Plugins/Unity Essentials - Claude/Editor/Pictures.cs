using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Pictures in a chat: a question's attachments and an answer's ![..](..), from the dashboard (/api/files/...), the
    /// web, or a data URL not sent yet. Each is downloaded once however many turns ask for it at the same time, shrunk to
    /// fit <see cref="MAX_SIDE"/> pixels (a 2000 x 4160 screenshot is 33 MB of graphics memory, and a chat holds hundreds:
    /// 10 GB, enough to make the editor lag), and freed again, the least recently used first, past
    /// <see cref="BUDGET_MB"/> when nothing on screen shows it. A downloaded picture's file is also kept in
    /// Library/UnityEssentials.Claude/pictures, read from there first: past chats show their pictures after a script reload
    /// or a restart without downloading them again, and offline (CacheCleaner keeps that folder's size in check).
    /// </summary>
    public static class Pictures
    {
        private const int MAX_SIDE = 1024;
        private const long BUDGET_MB = 192;
        private const string NAME = "Claude picture";

        private class Entry
        {
            public Texture2D Texture;
            public int Users;
            public double LastUsed;
            public long Bytes;
            public byte[] Gif; // a GIF's file, played from it by GifAnimation (the texture is its first frame)
        }

        private class Waiter
        {
            public Action<Texture2D> Done;
            public Action Failed;
        }

        private static readonly Dictionary<string, Entry> Loaded = new Dictionary<string, Entry>();
        private static readonly Dictionary<string, List<Waiter>> Loading = new Dictionary<string, List<Waiter>>();

        // pictures of an earlier script session stay in memory when the scripts reload (hidden objects are not unloaded):
        // the ones this class made are found by their name and freed
        [InitializeOnLoadMethod]
        private static void FreeLeftovers()
        {
            foreach (Texture2D texture in Resources.FindObjectsOfTypeAll<Texture2D>())
            {
                if (texture != null && texture.name == NAME && !Loaded.ContainsKey(NAME))
                {
                    UnityEngine.Object.DestroyImmediate(texture);
                }
            }
        }

        /// <param name="fit">an answer's picture: as wide as the chat allows (up to maxWidth), shrinking with the window,
        /// its height following; a question's thumbnail stays at its fixed size</param>
        /// <param name="height">a fixed height, the width following the picture (at most maxWidth): a wide screenshot
        /// waiting in the box stays tall enough to tell which it is</param>
        /// <summary>A PNG or JPEG file as a texture (RGBA32, no mipmaps), destroyed by the caller; null with a warning when
        /// it cannot be read</summary>
        public static Texture2D LoadFile(string path)
        {
            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (texture.LoadImage(File.ReadAllBytes(path)))
                {
                    return (texture);
                }
                Debug.LogWarning($"Claude chat: {path} is not a picture Unity can read");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Claude chat: {path} could not be read ({e.Message})");
            }
            UnityEngine.Object.DestroyImmediate(texture);
            return (null);
        }

        public static VisualElement Element(string src, float maxWidth, bool fit = false, float height = 0)
        {
            Image image = new Image { scaleMode = ScaleMode.ScaleToFit };
            image.AddToClassList("pic");
            image.AddToClassList(MediaView.MediaClass);
            image.userData = src;
            image.style.maxWidth = maxWidth;
            image.tooltip = "Click to see it big; right-click to copy, download, show or open it";
            image.RegisterCallback<ClickEvent>(e => { if (e.button == 0) MediaView.Open(image); });
            MediaMenu.Attach(image);
            if (fit)
            {
                image.style.width = Length.Percent(100);
                image.RegisterCallback<GeometryChangedEvent>(e =>
                {
                    if (image.image == null)
                    {
                        return;
                    }
                    float h = e.newRect.width * image.image.height / Mathf.Max(1, image.image.width);
                    if (Mathf.Abs(image.resolvedStyle.height - h) > 0.5f)
                    {
                        image.style.height = h;
                    }
                });
            }
            // offline, or gone: the place stays, marked
            if (height > 0)
            {
                image.style.height = height;
            }
            Action<Texture2D> show = tex => Show(image, tex, maxWidth, fit, height);
            Action missing = () => image.AddToClassList("pic-missing");
            Load(src, show, missing, image);
            // taken off screen and put back (a tab hidden, a window docked): its texture may have been freed meanwhile
            image.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                if (image.image == null && !image.ClassListContains("pic-missing"))
                {
                    Load(src, show, missing, image);
                }
            });
            return (image);
        }

        /// <summary>The picture's texture, at once when already loaded. <paramref name="owner"/> is the element that shows it:
        /// while it is on screen the texture is kept, once it leaves it can be freed</summary>
        public static async void Load(string src, Action<Texture2D> done, Action failed, VisualElement owner = null)
        {
            if (Loaded.TryGetValue(src, out Entry known) && known.Texture != null)
            {
                Use(known, owner);
                done(known.Texture);
                return;
            }
            // one download for everyone asking at the same time
            if (Loading.TryGetValue(src, out List<Waiter> waiting))
            {
                waiting.Add(new Waiter { Done = tex => { Use(Loaded[src], owner); done(tex); }, Failed = failed });
                return;
            }
            Loading[src] = waiting = new List<Waiter> { new Waiter { Done = tex => { Use(Loaded[src], owner); done(tex); }, Failed = failed } };
            Texture2D texture = null;
            byte[] gif = null;
            try
            {
                byte[] bytes = await Bytes(src);
                Texture2D full = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                if (full.LoadImage(bytes))
                {
                    texture = Shrink(full);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(full);
                    // Unity reads no GIF: its first frame, and its file kept to play it
                    if (GifAnimation.IsGif(bytes))
                    {
                        texture = GifAnimation.FirstFrame(bytes, NAME);
                        gif = texture != null ? bytes : null;
                    }
                }
            }
            catch (Exception)
            {
                texture = null;
            }
            Loading.Remove(src);
            if (texture == null)
            {
                foreach (Waiter w in waiting)
                {
                    w.Failed();
                }
                return;
            }
            Loaded[src] = new Entry { Texture = texture, LastUsed = EditorApplication.timeSinceStartup, Bytes = texture.width * (long)texture.height * 4 + (gif?.Length ?? 0), Gif = gif };
            foreach (Waiter w in waiting)
            {
                w.Done(texture);
            }
            Trim();
        }

        /// <summary>The picture at its own size (the one shown is shrunk), a GIF's first frame; destroyed by the caller. Null when
        /// it cannot be read</summary>
        public static async Task<Texture2D> Whole(string src)
        {
            byte[] bytes = await Bytes(src);
            Texture2D full = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            if (full.LoadImage(bytes))
            {
                return (full);
            }
            UnityEngine.Object.DestroyImmediate(full);
            return (GifAnimation.IsGif(bytes) ? GifAnimation.FirstFrame(bytes, "Claude whole picture", readable: true) : null);
        }

        private static async Task<byte[]> Bytes(string src)
        {
            return (src.StartsWith("data:") ? Convert.FromBase64String(src.Substring(src.IndexOf(',') + 1)) : await Fetch(src));
        }

        private static readonly string s_keptFolder = ClaudePaths.In("pictures");

        /// <summary>The picture's file: the copy kept on disk when there is one, else downloaded and kept</summary>
        private static async Task<byte[]> Fetch(string src)
        {
            // a file of this computer (sent in the local login, named in an answer) is read where it is, never copied
            string kept = DashboardClient.LocalPath(src) == null ? Path.Combine(s_keptFolder, Hash128.Compute(src).ToString()) : null;
            if (kept != null)
            {
                byte[] stored = await Task.Run(() => ReadKept(kept));
                if (stored != null)
                {
                    return (stored);
                }
            }
            byte[] bytes = await DashboardClient.GetBytes(src);
            if (kept != null && bytes != null && bytes.Length > 0)
            {
                _ = Task.Run(() => Keep(kept, bytes));
            }
            return (bytes);
        }

        private static byte[] ReadKept(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return (null);
                }
                byte[] bytes = File.ReadAllBytes(path);
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow); // seen now: the cleaner removes the longest unseen first
                return (bytes.Length > 0 ? bytes : null);
            }
            catch (Exception)
            {
                return (null); // downloaded again
            }
        }

        // a temporary name first: a picture cut by a crash is never read back half
        private static void Keep(string path, byte[] bytes)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllBytes(temp, bytes);
                if (File.Exists(path))
                {
                    File.Delete(temp); // kept by another load meanwhile
                }
                else
                {
                    File.Move(temp, path);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Claude chat: a picture was not kept on disk ({e.Message}); it is downloaded again next time");
            }
        }

        // the picture is used from now on, until its element leaves the screen
        private static void Use(Entry entry, VisualElement owner)
        {
            entry.LastUsed = EditorApplication.timeSinceStartup;
            if (owner == null)
            {
                return;
            }
            entry.Users++;
            owner.RegisterCallback<DetachFromPanelEvent>(_ => entry.Users = Math.Max(0, entry.Users - 1));
        }

        /// <summary>Shrunk so its longer side is at most <see cref="MAX_SIDE"/>, and its copy in main memory dropped</summary>
        private static Texture2D Shrink(Texture2D full)
        {
            int longest = Mathf.Max(full.width, full.height);
            int w = full.width, h = full.height;
            if (longest > MAX_SIDE)
            {
                float scale = MAX_SIDE / (float)longest;
                w = Mathf.Max(1, Mathf.RoundToInt(full.width * scale));
                h = Mathf.Max(1, Mathf.RoundToInt(full.height * scale));
            }
            RenderTexture target = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            RenderTexture before = RenderTexture.active;
            Graphics.Blit(full, target);
            RenderTexture.active = target;
            Texture2D small = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = NAME, hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear };
            small.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            small.Apply(false, true); // no copy kept in main memory
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.DestroyImmediate(full);
            return (small);
        }

        /// <summary>Over the budget, the least recently used pictures nothing shows are freed</summary>
        private static void Trim()
        {
            long total = 0;
            foreach (Entry e in Loaded.Values)
            {
                total += e.Bytes;
            }
            if (total <= BUDGET_MB * 1_000_000)
            {
                return;
            }
            List<KeyValuePair<string, Entry>> oldest = new List<KeyValuePair<string, Entry>>(Loaded);
            oldest.Sort((a, b) => a.Value.LastUsed.CompareTo(b.Value.LastUsed));
            foreach (KeyValuePair<string, Entry> pair in oldest)
            {
                if (total <= BUDGET_MB * 1_000_000 * 3 / 4)
                {
                    break;
                }
                if (pair.Value.Users > 0)
                {
                    continue;
                }
                total -= pair.Value.Bytes;
                UnityEngine.Object.DestroyImmediate(pair.Value.Texture);
                Loaded.Remove(pair.Key);
            }
        }

        /// <summary>
        /// A GIF shown on this image plays there, looped, while it shows it (any other picture stays as it is). Called once
        /// its first frame is on the image, which keeps its size from that frame
        /// </summary>
        public static void Animate(Image image, string src)
        {
            if (Loaded.TryGetValue(src, out Entry entry) && entry.Gif != null && image.image == entry.Texture)
            {
                GifAnimation.Play(image, entry.Gif);
            }
        }

        private static void Show(Image image, Texture2D tex, float maxWidth, bool fit, float height = 0)
        {
            image.image = tex;
            float w = Mathf.Min(maxWidth, tex.width);
            if (height > 0)
            {
                image.style.height = height;
                image.style.width = Mathf.Min(maxWidth, height * tex.width / Mathf.Max(1, tex.height));
                image.scaleMode = ScaleMode.ScaleAndCrop;
            }
            else if (fit)
            {
                image.style.maxWidth = w; // never wider than the picture itself, nor than the chat
                float shown = image.resolvedStyle.width > 0 ? Mathf.Min(image.resolvedStyle.width, w) : w;
                image.style.height = shown * tex.height / Mathf.Max(1, tex.width);
            }
            else
            {
                image.style.width = w;
                image.style.height = w * tex.height / Mathf.Max(1, tex.width);
            }
            image.AddToClassList("pic-ready");
            Animate(image, image.userData as string ?? "");
        }
    }
}
