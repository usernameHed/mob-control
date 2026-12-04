using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.Video;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// A still picture for a video or a GIF added to a question, so its chip shows what it is rather than only its name.
    /// Unity reads neither a video's frame without playing it nor a GIF, so macOS' Quick Look makes it (qlmanage, the
    /// Finder's own thumbnails). Kept in the Library by the file's address: a chip drawn again later, in the box or in the
    /// sent question, finds it, and in memory once read (a small cache). Elsewhere (Windows, Linux) the editor makes it: a GIF's first frame, a video's frame read by a
    /// hidden VideoPlayer half a second in; a video it cannot open keeps the chip as it was.
    /// </summary>
    internal static class MediaThumbs
    {
        private const int SIZE = 320;
        private static readonly string Folder = ClaudePaths.In("thumbs");

        public static bool Wanted(string mime)
        {
            return (mime.StartsWith("video/") || mime == "image/gif");
        }

        /// <summary>The picture made for this address, or null</summary>
        public static string PathFor(string src)
        {
            string path = Path.Combine(Folder, Hash128.Compute(src) + ".png");
            return (File.Exists(path) ? path : null);
        }

        /// <summary>Makes the picture of a local file for the address it was sent as; false when none could be made</summary>
        public static async Task<bool> Make(string localFile, string src)
        {
            string target = Path.Combine(Folder, Hash128.Compute(src) + ".png");
            if (Application.platform != RuntimePlatform.OSXEditor)
            {
                return (await MakeInEditor(localFile, target));
            }
            string scratch = Path.Combine(Folder, "tmp-" + Guid.NewGuid().ToString("N"));
            bool made = await Task.Run(() =>
            {
                try
                {
                    Directory.CreateDirectory(scratch);
                    ProcessStartInfo info = new ProcessStartInfo("/usr/bin/qlmanage") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                    info.ArgumentList.Add("-t");
                    info.ArgumentList.Add("-s");
                    info.ArgumentList.Add(SIZE.ToString());
                    info.ArgumentList.Add("-o");
                    info.ArgumentList.Add(scratch);
                    info.ArgumentList.Add(localFile);
                    using (Process p = Process.Start(info))
                    {
                        p.BeginOutputReadLine();
                        p.BeginErrorReadLine();
                        if (!p.WaitForExit(15000))
                        {
                            p.Kill();
                        }
                    }
                    string made = Directory.GetFiles(scratch, "*.png").FirstOrDefault();
                    if (made == null)
                    {
                        return (false);
                    }
                    File.Copy(made, target, true);
                    return (true);
                }
                catch (Exception)
                {
                    return (false);
                }
                finally
                {
                    try
                    {
                        Directory.Delete(scratch, true);
                    }
                    catch (Exception)
                    {
                        // a leftover scratch folder in the Library is harmless
                    }
                }
            });
            if (made)
            {
                Forget(target); // back on the main thread: a still kept in memory for this address is read again
            }
            return (made);
        }

        /// <summary>Without Quick Look: made by the editor itself, on the main thread (where this is awaited from)</summary>
        internal static async Task<bool> MakeInEditor(string localFile, string target)
        {
            Texture2D frame = null;
            try
            {
                if (localFile.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
                {
                    frame = GifAnimation.FirstFrame(File.ReadAllBytes(localFile), "Claude thumb");
                    return (frame != null && Save(frame, frame.width, frame.height, target));
                }
                VideoPlayer player = null;
                TaskCompletionSource<bool> done = new TaskCompletionSource<bool>();
                GameObject host = new GameObject("Claude video still") { hideFlags = HideFlags.HideAndDontSave };
                double start = EditorApplication.timeSinceStartup;
                EditorApplication.CallbackFunction step = null;
                void End(bool made)
                {
                    EditorApplication.update -= step;
                    if (player != null)
                    {
                        player.Stop();
                    }
                    UnityEngine.Object.DestroyImmediate(host);
                    done.TrySetResult(made);
                }
                step = () =>
                {
                    double waited = EditorApplication.timeSinceStartup - start;
                    if (host == null || waited > 12)
                    {
                        End(false);
                        return;
                    }
                    if (!player.isPrepared || player.texture == null)
                    {
                        return;
                    }
                    // a little way in (the very first frame is often black), or what is there after 3 s
                    if (player.time < Math.Min(0.5, player.length * 0.3) && waited < 3)
                    {
                        return;
                    }
                    End(Save(player.texture, (int)player.width, (int)player.height, target));
                };
                player = host.AddComponent<VideoPlayer>();
                player.playOnAwake = false;
                player.source = VideoSource.Url;
                player.url = localFile;
                player.renderMode = VideoRenderMode.APIOnly;
                player.audioOutputMode = VideoAudioOutputMode.None;
                player.isLooping = false;
                player.prepareCompleted += p => p.Play();
                player.errorReceived += (p, message) => EditorApplication.delayCall += () => End(false);
                EditorApplication.update += step;
                player.Prepare();
                return (await done.Task);
            }
            catch (Exception)
            {
                return (false);
            }
            finally
            {
                if (frame != null)
                {
                    UnityEngine.Object.DestroyImmediate(frame);
                }
            }
        }

        /// <summary>The texture at most SIZE pixels on its longest edge, as a PNG</summary>
        private static bool Save(Texture source, int width, int height, string target)
        {
            if (width <= 0 || height <= 0)
            {
                return (false);
            }
            float k = Mathf.Min(1f, SIZE / (float)Mathf.Max(width, height));
            int w = Mathf.Max(1, Mathf.RoundToInt(width * k)), h = Mathf.Max(1, Mathf.RoundToInt(height * k));
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previous = RenderTexture.active;
            Texture2D small = new Texture2D(w, h, TextureFormat.RGB24, false);
            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                small.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                small.Apply();
                Directory.CreateDirectory(Path.GetDirectoryName(target) ?? "");
                File.WriteAllBytes(target, small.EncodeToPNG());
                Forget(target);
                return (true);
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.DestroyImmediate(small);
            }
        }

        // the stills read from disk, kept in memory: a chat drawn again (a refresh, a tab switch) takes them from here. The
        // least recently used beyond KEEP are freed, never one still on screen
        private const int KEEP = 48;
        private sealed class Kept
        {
            public Texture2D Texture;
            public int Users;
            public long Used;
        }
        private static readonly System.Collections.Generic.Dictionary<string, Kept> s_kept = new System.Collections.Generic.Dictionary<string, Kept>();
        private static long s_clock;

        static MediaThumbs()
        {
            AssemblyReloadEvents.beforeAssemblyReload += FreeAll; // the textures outlive the scripts otherwise
        }

        private static Texture2D Take(string path)
        {
            if (!s_kept.TryGetValue(path, out Kept kept) || kept.Texture == null)
            {
                Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                try
                {
                    if (!tex.LoadImage(File.ReadAllBytes(path)))
                    {
                        UnityEngine.Object.DestroyImmediate(tex);
                        return (null);
                    }
                }
                catch (Exception)
                {
                    UnityEngine.Object.DestroyImmediate(tex);
                    return (null); // deleted meanwhile (the Library cleaned)
                }
                s_kept[path] = kept = new Kept { Texture = tex };
            }
            kept.Users++;
            kept.Used = ++s_clock;
            Trim();
            return (kept.Texture);
        }

        private static void Release(string path)
        {
            if (s_kept.TryGetValue(path, out Kept kept))
            {
                kept.Users = Math.Max(0, kept.Users - 1);
                kept.Used = ++s_clock;
            }
            Trim();
        }

        /// <summary>A still made again: the copy in memory is dropped (unless on screen), the next element reads the new one</summary>
        private static void Forget(string path)
        {
            if (s_kept.TryGetValue(path, out Kept kept) && kept.Users == 0)
            {
                if (kept.Texture != null)
                {
                    UnityEngine.Object.DestroyImmediate(kept.Texture);
                }
                s_kept.Remove(path);
            }
        }

        private static void Trim()
        {
            while (s_kept.Count > KEEP)
            {
                string oldest = null;
                long at = long.MaxValue;
                foreach (System.Collections.Generic.KeyValuePair<string, Kept> pair in s_kept)
                {
                    if (pair.Value.Users == 0 && pair.Value.Used < at)
                    {
                        oldest = pair.Key;
                        at = pair.Value.Used;
                    }
                }
                if (oldest == null)
                {
                    return; // all on screen
                }
                if (s_kept[oldest].Texture != null)
                {
                    UnityEngine.Object.DestroyImmediate(s_kept[oldest].Texture);
                }
                s_kept.Remove(oldest);
            }
        }

        private static void FreeAll()
        {
            foreach (Kept kept in s_kept.Values)
            {
                if (kept.Texture != null)
                {
                    UnityEngine.Object.DestroyImmediate(kept.Texture);
                }
            }
            s_kept.Clear();
        }

        /// <summary>The picture as an element: its texture taken from the memory cache (read from disk the first time) while
        /// the element is on screen, given back when it leaves</summary>
        public static Image Element(string path, float height)
        {
            Image image = new Image { scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
            image.AddToClassList("file-thumb");
            image.style.height = height;
            image.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                if (image.image == null && Take(path) is Texture2D tex)
                {
                    image.image = tex;
                    image.style.width = height * tex.width / Mathf.Max(1, tex.height);
                }
            });
            image.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                if (image.image != null)
                {
                    image.image = null;
                    Release(path);
                }
            });
            return (image);
        }
    }
}
