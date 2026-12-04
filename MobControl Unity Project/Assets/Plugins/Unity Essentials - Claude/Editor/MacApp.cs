using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// The window's small Mac helpers, built with swiftc from their Swift source in the user's Application Support, shared by
    /// every project and every Unity version. Two kinds: an app (the microphone, the screen capture, the speech recognition),
    /// opened with `open` so macOS treats it as an app of its own and asks a permission (microphone, screen recording, speech)
    /// once in its name, whichever Unity runs; and a plain tool (the video sound, the screen reader) run directly.
    /// Apps are signed without an identity but with a requirement on their identifier only, so a rebuild keeps the permission.
    /// A helper is trusted only when its saved source matches and its binary still has the SHA-256 saved when it was built;
    /// otherwise it is built again (aside, then swapped in, as two editors may build at once).
    /// </summary>
    internal static class MacApp
    {
        public static readonly string Folder = Path.Combine(Environment.GetEnvironmentVariable("HOME") ?? "", "Library", "Application Support", "Unity Essentials", "Claude");
        private static readonly string Tools = Path.Combine(Folder, "Tools");

        /// <summary>The app's path, ready at once when already built and unchanged, else built in the background; null when
        /// it could not be built (a warning starting with `failed` logged)</summary>
        public static Task<string> PrepareApp(string name, string id, string executable, string source, string plist, string failed)
        {
            if (AppFresh(name, executable, source, plist))
            {
                return (Task.FromResult(Path.Combine(AppFolder(name, source, plist), name + ".app")));
            }
            return (Task.Run(() =>
            {
                string app = Build(name, id, executable, source, plist, out string error);
                if (app == null)
                {
                    UnityEngine.Debug.LogWarning($"[Claude] {failed}: {error}");
                }
                return (app);
            }));
        }

        /// <summary>The plain tool's path, ready at once when already built and unchanged, else built in the background; null
        /// when it could not be built (a warning starting with `failed` logged)</summary>
        public static Task<string> PrepareTool(string name, string source, string failed)
        {
            if (ToolFresh(name, source))
            {
                return (Task.FromResult(Path.Combine(Tools, name)));
            }
            return (Task.Run(() =>
            {
                string tool = BuildTool(name, source, out string error);
                if (tool == null)
                {
                    UnityEngine.Debug.LogWarning($"[Claude] {failed}: {error}");
                }
                return (tool);
            }));
        }

        private static bool AppFresh(string name, string executable, string source, string plist)
        {
            string dir = AppFolder(name, source, plist);
            string app = Path.Combine(dir, name + ".app");
            return (Same(Path.Combine(dir, executable + ".swift"), source)
                && Same(Path.Combine(app, "Contents", "Info.plist"), plist)
                && Trusted(Path.Combine(app, "Contents", "MacOS", executable), Path.Combine(dir, name + ".app.sha256")));
        }

        /// <summary>Each version of an app in a folder of its own (its source's hash): two Unity projects with two versions
        /// of this plugin open at once no longer rebuild the same app in turn, each over the other's (the newer menu's
        /// choices then ignored by the older app). The permission follows the identifier, not the path</summary>
        private static string AppFolder(string name, string source, string plist)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(name + "\n" + source + "\n" + plist));
                return (Path.Combine(Folder, "v-" + BitConverter.ToString(bytes, 0, 5).Replace("-", "").ToLowerInvariant()));
            }
        }

        /// <summary>The other versions of an app, once this one is built (the newest copy left where older plugins look)</summary>
        private static void ForgetOtherVersions(string name, string keep)
        {
            foreach (string dir in Directory.GetDirectories(Folder, "v-*"))
            {
                if (dir != keep && Directory.Exists(Path.Combine(dir, name + ".app")))
                {
                    Forget(dir);
                }
            }
        }

        private static bool ToolFresh(string name, string source)
        {
            return (Same(Path.Combine(Tools, name + ".swift"), source)
                && Trusted(Path.Combine(Tools, name), Path.Combine(Tools, name + ".sha256")));
        }

        /// <summary>The app's path, built when missing, when its source or Info.plist changed, or when its binary is not the
        /// one built here (SHA-256); null when it could not be built (the reason in `error`)</summary>
        public static string Build(string name, string id, string executable, string source, string plist, out string error)
        {
            error = null;
            string dir = AppFolder(name, source, plist);
            string app = Path.Combine(dir, name + ".app");
            string aside = Path.Combine(Folder, "building-" + executable + "-" + Process.GetCurrentProcess().Id);
            try
            {
                if (AppFresh(name, executable, source, plist))
                {
                    return (app);
                }
                string asideApp = Path.Combine(aside, name + ".app");
                string asideTool = Path.Combine(asideApp, "Contents", "MacOS", executable);
                if (Directory.Exists(aside))
                {
                    Directory.Delete(aside, true);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(asideTool));
                File.WriteAllText(Path.Combine(aside, executable + ".swift"), source);
                File.WriteAllText(Path.Combine(asideApp, "Contents", "Info.plist"), plist);
                string errors = Run("/usr/bin/swiftc", 180000, "-O", "-o", asideTool, Path.Combine(aside, executable + ".swift"));
                if (!File.Exists(asideTool))
                {
                    error = errors;
                    Directory.Delete(aside, true);
                    return (null);
                }
                // the requirement on the identifier only: macOS keeps the permission given to the app across rebuilds
                Run("/usr/bin/codesign", 30000, "--force", "-s", "-", "-r=designated => identifier \"" + id + "\"", asideApp);
                string hash = Hash(asideTool);
                if (Directory.Exists(app))
                {
                    Directory.Delete(app, true);
                }
                Directory.CreateDirectory(dir);
                Directory.Move(asideApp, app);
                File.Copy(Path.Combine(aside, executable + ".swift"), Path.Combine(dir, executable + ".swift"), true);
                File.WriteAllText(Path.Combine(dir, name + ".app.sha256"), hash);
                Directory.Delete(aside, true);
                ForgetOtherVersions(name, dir);
                return (app);
            }
            catch (Exception e)
            {
                error = e.Message;
                Forget(aside);
                return (null);
            }
        }

        /// <summary>A plain command line tool's path (not an app: nothing asked in its name), built like an app's binary and
        /// trusted the same way; null when it could not be built (the reason in `error`)</summary>
        public static string BuildTool(string name, string source, out string error)
        {
            error = null;
            string tool = Path.Combine(Tools, name);
            string aside = Path.Combine(Tools, "building-" + name + "-" + Process.GetCurrentProcess().Id);
            try
            {
                if (ToolFresh(name, source))
                {
                    return (tool);
                }
                if (Directory.Exists(aside))
                {
                    Directory.Delete(aside, true);
                }
                Directory.CreateDirectory(aside);
                string asideSource = Path.Combine(aside, name + ".swift");
                string asideTool = Path.Combine(aside, name);
                File.WriteAllText(asideSource, source);
                string errors = Run("/usr/bin/swiftc", 180000, "-O", "-o", asideTool, asideSource);
                if (!File.Exists(asideTool))
                {
                    error = errors;
                    Directory.Delete(aside, true);
                    return (null);
                }
                string hash = Hash(asideTool);
                if (File.Exists(tool))
                {
                    File.Delete(tool); // a running copy keeps going: macOS frees it when it ends
                }
                File.Move(asideTool, tool);
                File.Copy(asideSource, Path.Combine(Tools, name + ".swift"), true);
                File.WriteAllText(Path.Combine(Tools, name + ".sha256"), hash);
                Directory.Delete(aside, true);
                return (tool);
            }
            catch (Exception e)
            {
                error = e.Message;
                Forget(aside);
                return (null);
            }
        }

        /// <summary>Opens the app with `open`, a new one (-n) in the background (-g): macOS sees it as an app of its own, so
        /// a permission is asked in its name. `untilEnd`: waits for the app to end (-W), at most `timeout` ms (then
        /// "timeout"); else only for `open` itself. Null when it went well, else why</summary>
        public static string Open(string app, bool untilEnd, int timeout, params string[] arguments)
        {
            ProcessStartInfo start = new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            if (untilEnd)
            {
                start.ArgumentList.Add("-W");
            }
            foreach (string arg in new[] { "-n", "-g", "-a", app, "--args" })
            {
                start.ArgumentList.Add(arg);
            }
            foreach (string arg in arguments)
            {
                start.ArgumentList.Add(arg);
            }
            try
            {
                using (Process p = Process.Start(start))
                {
                    Task<string> output = p.StandardOutput.ReadToEndAsync();
                    Task<string> errors = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(timeout))
                    {
                        p.Kill();
                        return ("timeout");
                    }
                    p.WaitForExit(); // the output read to its end
                    return (p.ExitCode == 0 ? null : (errors.Result + output.Result).Trim());
                }
            }
            catch (Exception e)
            {
                return (e.Message);
            }
        }

        /// <summary>Runs `exe` with each argument passed as is (no quoting); its errors then its output ("" when it took
        /// longer than `wait` ms and was stopped)</summary>
        public static string Run(string exe, int wait, params string[] arguments)
        {
            Run(exe, wait, out string output, out string errors, arguments);
            return (errors + output);
        }

        /// <summary>Runs `exe` with each argument passed as is (no quoting); false when it could not start or took longer than
        /// `wait` ms (then stopped)</summary>
        public static bool Run(string exe, int wait, out string output, out string errors, params string[] arguments)
        {
            output = "";
            errors = "";
            ProcessStartInfo start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            foreach (string arg in arguments)
            {
                start.ArgumentList.Add(arg);
            }
            try
            {
                using (Process p = Process.Start(start))
                {
                    Task<string> read = p.StandardOutput.ReadToEndAsync();
                    Task<string> failed = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(wait))
                    {
                        p.Kill();
                        return (false);
                    }
                    p.WaitForExit();
                    output = read.Result;
                    errors = failed.Result;
                    return (true);
                }
            }
            catch (Exception e)
            {
                errors = e.Message;
                return (false);
            }
        }

        private static bool Same(string file, string text)
        {
            try
            {
                return (File.Exists(file) && File.ReadAllText(file) == text);
            }
            catch (Exception)
            {
                return (false);
            }
        }

        /// <summary>True when the binary is the one built here: its SHA-256 is the one saved at build time</summary>
        private static bool Trusted(string binary, string hashFile)
        {
            try
            {
                return (File.Exists(binary) && File.Exists(hashFile) && File.ReadAllText(hashFile).Trim() == Hash(binary));
            }
            catch (Exception)
            {
                return (false);
            }
        }

        private static string Hash(string file)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(file))
            {
                return (BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant());
            }
        }

        private static void Forget(string folder)
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
            catch (Exception)
            {
                // left for the next build, which clears it first
            }
        }
    }
}
