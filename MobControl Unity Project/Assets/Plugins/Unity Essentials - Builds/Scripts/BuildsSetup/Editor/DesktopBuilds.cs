using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;
using Debug = UnityEngine.Debug;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// What the senders of the Windows / macOS builds (EpicUpload, SteamUpload) share:
    /// - Find: the build of a platform in a folder, found the same way whoever made it (Build here, or a build received
    ///   from a teammate): the folder can be the build itself (.app, folder of the .exe), a .zip, or hold them, 2 levels
    ///   down at most. A .zip can hold the .app / the folder of the .exe, or be it
    /// - the lines of the upload script that unzip a zipped build (and give a .app back its execute permission)
    /// - ScriptValues: every name and path put in a script is quoted so it can never run as a command (bash: single
    ///   quotes; .bat: an environment variable of the terminal, read in double quotes)
    /// - RunInTerminal: the upload script, in a terminal (.command on a Mac, .bat on Windows; no terminal on Linux)
    /// - success markers: the script writes one when the store's tool exits with 0, and the step turns green then only
    /// - DownloadTool: downloads and unpacks the tool of a store (BuildPatchTool, SteamCMD), from https only
    /// </summary>
    public static class DesktopBuilds
    {
        private static string ProductName => PlayerSettings.productName;
        public static string ProjectDirectory => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        public static bool IsMacEditor => Application.platform == RuntimePlatform.OSXEditor;
        public static bool IsWindowsEditor => Application.platform == RuntimePlatform.WindowsEditor;
        /// the upload scripts open in a terminal on macOS and Windows only (hidden on Linux)
        public static bool HasTerminal => IsMacEditor || IsWindowsEditor;

        #region find
        /// a build found for a platform: a folder on the disk (the .app, or the folder of the .exe), or the same inside a
        /// .zip (unzipped by the upload script, just before the tool of the store)
        public class Build
        {
            //the folder of the build (null for a build in a zip: known once unzipped, RootAfterUnzip)
            public string Root;
            //the zip holding the build (null: not zipped), and the path of the build inside it ("": the root of the zip)
            public string Zip;
            public string InZip = string.Empty;
            //the name of the build: the .app or the folder of the .exe, else the name of the zip
            public string Name;
            //the file started by the launcher, relative to the build: Contents/MacOS/<executable>, or <product>.exe
            public string AppLaunch;
            //the version of the build: from its Info.plist (macOS), else from its names, else the one of the project
            public string Version;
            public bool VersionFromProject;
            //a dev build ("dev" in its name, as Build names them): should not be sent
            public bool IsDev;
            //its last build time (Info.plist or .exe), to know if it was sent after it was built
            public DateTime BuiltAt;

            /// what is sent, on the disk: the folder, or the zip
            public string Source => Zip ?? Root;
            /// key of the build, to remember it was sent
            public string Key => Source + "|" + InZip;

            /// shown in the tool: "MyGame 1.2.0 - Epic/MyGame.exe", "MyGame.zip › MyGame 1.2.0 - Epic.app"
            public string Display(bool mac)
            {
                if (Zip == null)
                {
                    return mac ? Name : Name + "/" + AppLaunch;
                }
                string inZip = InZip.Length == 0 ? AppLaunch : mac ? InZip : InZip + "/" + AppLaunch;
                return Path.GetFileName(Zip) + " › " + inZip;
            }

            /// where a zipped build is unzipped by the upload script (Temp of the project, removed after the upload)
            public string UnzipDirectory(string store) => Zip == null ? null : Path.Combine(ProjectDirectory, "Temp", store + "Upload", WithoutBuildExtension(Path.GetFileName(Zip)));

            /// the folder of the build once unzipped (the folder itself when not zipped)
            public string RootAfterUnzip(string store) => Zip == null ? Root
                : InZip.Length == 0 ? UnzipDirectory(store) : Path.Combine(UnzipDirectory(store), InZip.Replace('/', Path.DirectorySeparatorChar));
        }

        //Find is called on each draw of the tool: the folders are read again only when the folder changed (its write
        //time: a build added or removed), and every 10 s at most for the changes deeper in it
        private static readonly Dictionary<string, (double at, DateTime written, Build build)> s_found = new Dictionary<string, (double, DateTime, Build)>();

        /// the build of the platform in the path (null: none). When several: the prod build named expectedName (the
        /// name Build gives, without .app), else the most recent prod one, else the most recent one
        public static Build Find(string path, bool mac, string expectedName, bool now = false)
        {
            string key = (mac ? "mac|" : "win|") + expectedName + "|" + path;
            double time = EditorApplication.timeSinceStartup;
            if (!now && s_found.TryGetValue(key, out (double at, DateTime written, Build build) cached) && time - cached.at <= 1d)
            {
                return cached.build;
            }
            DateTime written = WriteTime(path);
            if (!now && s_found.TryGetValue(key, out cached) && cached.written == written && time - cached.at <= 10d)
            {
                return cached.build;
            }
            Build found = null;
            try
            {
                found = Choose(BuildsIn(path, mac), expectedName);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Cannot read " + path + ": " + exception.Message);
            }
            s_found[key] = (time, written, found);
            return found;
        }

        private static DateTime WriteTime(string path)
        {
            try
            {
                return Directory.Exists(path) ? Directory.GetLastWriteTimeUtc(path) : File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            }
            catch (Exception)
            {
                return DateTime.MinValue;
            }
        }

        /// every build of the platform in the path (a folder, a .app, or a .zip)
        public static List<Build> BuildsIn(string path, bool mac)
        {
            List<Build> builds = new List<Build>();
            if (File.Exists(path))
            {
                if (IsZip(path))
                {
                    builds.AddRange(BuildsInZip(path, mac));
                }
                return builds;
            }
            if (!Directory.Exists(path))
            {
                return builds;
            }
            string[] folders = path.TrimEnd('/', '\\').EndsWith(".app") ? new[] { path.TrimEnd('/', '\\') } : FoldersIn(path);
            foreach (string folder in folders)
            {
                //macOS: the folder is a .app, or holds .app (FoldersIn does not go into them)
                IEnumerable<string> candidates = mac && !folder.EndsWith(".app") ? Directory.GetDirectories(folder, "*.app") : new[] { folder };
                foreach (string candidate in candidates)
                {
                    Build build = mac ? MacBuildAt(candidate) : WindowsBuildAt(candidate);
                    if (build != null)
                    {
                        builds.Add(build);
                    }
                }
                if (!folder.EndsWith(".app"))
                {
                    foreach (string zip in Directory.GetFiles(folder).Where(IsZip))
                    {
                        builds.AddRange(BuildsInZip(zip, mac));
                    }
                }
            }
            return builds;
        }

        private static bool IsZip(string path) => path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

        /// a dev build by its name: "<product> <version> - Dev" (or the old "<product> dev <version>")
        private static bool IsDevName(string name) => Regex.IsMatch(name, @"(^|[\s\-_])dev([\s\-_.]|$)", RegexOptions.IgnoreCase);

        /// the version in the name of a build: the last x.x.x in it ("MyGame 1.2.0 - Epic" → 1.2.0)
        private static string VersionInName(string name)
        {
            MatchCollection versions = Regex.Matches(name ?? string.Empty, @"\d+(?:\.\d+)+");
            return versions.Count > 0 ? versions[versions.Count - 1].Value : null;
        }

        /// a name without its .app / .zip (not GetFileNameWithoutExtension: "MyGame 1.2.0 - Epic" has no extension)
        public static string WithoutBuildExtension(string name) => Regex.Replace(name ?? string.Empty, @"(\.app|\.zip)+$", string.Empty, RegexOptions.IgnoreCase);

        private static Build Choose(List<Build> builds, string expectedName)
        {
            string expected = WithoutBuildExtension(expectedName);
            return builds.FirstOrDefault(b => WithoutBuildExtension(b.Name) == expected && b.Zip == null)
                ?? builds.FirstOrDefault(b => WithoutBuildExtension(b.Name) == expected)
                ?? builds.Where(b => !b.IsDev).OrderByDescending(b => b.BuiltAt).FirstOrDefault()
                ?? builds.OrderByDescending(b => b.BuiltAt).FirstOrDefault();
        }

        /// the folder and its sub folders, 2 levels down (not inside a .app)
        private static string[] FoldersIn(string folder)
        {
            string[] children = Directory.GetDirectories(folder).Where(d => !d.EndsWith(".app")).ToArray();
            return new[] { folder }.Concat(children).Concat(children.SelectMany(Directory.GetDirectories)).ToArray();
        }

        /// the version and the dev flag of a build, the same for a folder and a zip. names: from the build to the zip
        /// (the first that tells the version wins); plistVersion: macOS only
        private static void Describe(Build build, string plistVersion, params string[] names)
        {
            string version = plistVersion ?? names.Select(VersionInName).FirstOrDefault(v => v != null);
            build.VersionFromProject = version == null;
            build.Version = version ?? PlayerSettings.bundleVersion;
            build.IsDev = names.Any(n => !string.IsNullOrEmpty(n) && IsDevName(n));
        }

        private static Build MacBuildAt(string folder)
        {
            string plistPath = Path.Combine(folder, "Contents", "Info.plist");
            if (!folder.EndsWith(".app") || !File.Exists(plistPath))
            {
                return null;
            }
            string plist = File.ReadAllText(plistPath);
            Build build = new Build
            {
                Root = folder,
                Name = Path.GetFileName(folder),
                AppLaunch = "Contents/MacOS/" + (PlistValue(plist, "CFBundleExecutable") ?? ProductName),
                BuiltAt = File.GetLastWriteTime(plistPath),
            };
            Describe(build, PlistValue(plist, "CFBundleShortVersionString"), build.Name);
            return build;
        }

        private static string PlistValue(string plist, string key)
        {
            Match match = Regex.Match(plist, "<key>" + key + @"</key>\s*<string>([^<]*)</string>");
            return match.Success && match.Groups[1].Value.Length > 0 ? match.Groups[1].Value : null;
        }

        /// a Unity Windows build: a <name>.exe next to its <name>_Data folder. Its version comes from the name of its
        /// folder (Build names it "<product> <version> - Epic"), else the version of the project
        private static Build WindowsBuildAt(string folder)
        {
            string exe = Directory.GetFiles(folder, "*.exe").FirstOrDefault(e => Directory.Exists(Path.Combine(folder, Path.GetFileNameWithoutExtension(e) + "_Data")));
            if (exe == null)
            {
                return null;
            }
            Build build = new Build
            {
                Root = folder,
                Name = Path.GetFileName(folder),
                AppLaunch = Path.GetFileName(exe),
                BuiltAt = File.GetLastWriteTime(exe),
            };
            Describe(build, null, build.Name);
            return build;
        }

        //the builds of each zip, read again only when the zip changes (only its list of files is read: fast)
        private static readonly Dictionary<string, (DateTime time, List<Build> builds)> s_zips = new Dictionary<string, (DateTime, List<Build>)>();

        /// the builds of the platform inside a zip: a .app (with its Contents/Info.plist), or a <name>.exe next to its
        /// <name>_Data folder, at any depth. The zip can be the build itself (the .exe at its root)
        private static List<Build> BuildsInZip(string zip, bool mac)
        {
            string key = (mac ? "mac|" : "win|") + zip;
            DateTime time = File.GetLastWriteTime(zip);
            if (s_zips.TryGetValue(key, out (DateTime time, List<Build> builds) cached) && cached.time == time)
            {
                return cached.builds;
            }
            List<Build> builds = new List<Build>();
            string zipName = WithoutBuildExtension(Path.GetFileName(zip));
            try
            {
                using (ZipArchive archive = ZipFile.OpenRead(zip))
                {
                    List<ZipArchiveEntry> entries = archive.Entries.Where(e => !e.FullName.Replace('\\', '/').StartsWith("__MACOSX/")).ToList();
                    if (mac)
                    {
                        foreach (ZipArchiveEntry entry in entries)
                        {
                            Match match = Regex.Match(entry.FullName.Replace('\\', '/'), @"^((?:.*/)?([^/]+\.app))/Contents/Info\.plist$");
                            if (!match.Success)
                            {
                                continue;
                            }
                            string plist;
                            using (StreamReader reader = new StreamReader(entry.Open()))
                            {
                                plist = reader.ReadToEnd();
                            }
                            Build build = new Build
                            {
                                Zip = zip,
                                InZip = match.Groups[1].Value,
                                Name = match.Groups[2].Value,
                                AppLaunch = "Contents/MacOS/" + (PlistValue(plist, "CFBundleExecutable") ?? ProductName),
                                BuiltAt = entry.LastWriteTime.DateTime,
                            };
                            Describe(build, PlistValue(plist, "CFBundleShortVersionString"), build.Name, zipName);
                            builds.Add(build);
                        }
                    }
                    else
                    {
                        HashSet<string> names = new HashSet<string>(entries.Select(e => e.FullName.Replace('\\', '/')));
                        foreach (ZipArchiveEntry entry in entries)
                        {
                            Match match = Regex.Match(entry.FullName.Replace('\\', '/'), @"^(?:(.*)/)?([^/]+)\.exe$", RegexOptions.IgnoreCase);
                            if (!match.Success)
                            {
                                continue;
                            }
                            string folder = match.Groups[1].Value;
                            string data = (folder.Length > 0 ? folder + "/" : string.Empty) + match.Groups[2].Value + "_Data/";
                            if (!names.Any(n => n.StartsWith(data)))
                            {
                                continue;
                            }
                            string folderName = folder.Length > 0 ? folder.Substring(folder.LastIndexOf('/') + 1) : null;
                            Build build = new Build
                            {
                                Zip = zip,
                                InZip = folder,
                                Name = folderName ?? zipName,
                                AppLaunch = match.Groups[2].Value + ".exe",
                                BuiltAt = entry.LastWriteTime.DateTime,
                            };
                            Describe(build, null, folderName, zipName);
                            builds.Add(build);
                        }
                    }
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Cannot read the zip " + zip + ": " + exception.Message);
            }
            s_zips[key] = (time, builds);
            return builds;
        }
        #endregion

        #region upload script
        /// <summary>
        /// The names and paths put in an upload script, quoted so that none can run as a command whatever it holds (a
        /// zip received from someone else can be named anything): bash gets them in single quotes; a .bat reads them from
        /// environment variables of its terminal ("%UE_V0%"), where &amp; | &lt; &gt; ^ % ! stay plain text. A value a .bat
        /// can't hold (a double quote, a line break) makes Error set: the script is then not run.
        /// </summary>
        public class ScriptValues
        {
            /// the script is a .bat (Windows), else bash
            public readonly bool IsBatch = IsWindowsEditor;
            /// the environment variables the .bat reads
            public readonly Dictionary<string, string> Environment = new Dictionary<string, string>();
            /// why the script can't be made (null: fine)
            public string Error;

            /// the value as one quoted word of the script
            public string Q(string value)
            {
                return IsBatch ? "\"" + Raw(value) + "\"" : Sh(value);
            }

            /// the value without the quotes of a .bat (to put inside a quoted "set" or an argument "-Name=..."); bash: quoted
            public string Raw(string value)
            {
                value = value ?? string.Empty;
                if (!IsBatch)
                {
                    return Sh(value);
                }
                if (value.IndexOfAny(new[] { '"', '\r', '\n' }) >= 0)
                {
                    Error = "This name can't go in a Windows script (it has a double quote or a line break): " + value;
                    return string.Empty;
                }
                string name = "UE_V" + Environment.Count;
                Environment[name] = value;
                return "%" + name + "%";
            }

            /// a line that prints the text
            public string Echo(string text)
            {
                return IsBatch ? "echo " + Q(text) + "\r\n" : "echo " + Sh(text) + "\n";
            }
        }

        /// a value in bash single quotes: nothing in it is read by bash ($, `, ", \ stay as they are)
        public static string Sh(string value)
        {
            return "'" + (value ?? string.Empty).Replace("'", "'\\''") + "'";
        }

        /// a key of the .env, as the scripts read it with grep / findstr: letters, digits, _ . - only
        public static bool IsSafeEnvKey(string key)
        {
            return !string.IsNullOrEmpty(key) && Regex.IsMatch(key, @"^[A-Za-z_][A-Za-z0-9_.\-]*$");
        }

        /// the lines of the upload script before the tool of the store: unzip a zipped build (Mac: ditto keeps the
        /// permissions and the links of a .app and drops __MACOSX; Windows: tar of Windows 10+), then on a Mac, give the
        /// executable of a .app its execute permission back (lost when the build went through Windows)
        public static string PrepareLines(Build build, bool mac, string store, ScriptValues values)
        {
            string unzip = build.UnzipDirectory(store);
            string root = build.RootAfterUnzip(store);
            if (!values.IsBatch)
            {
                return (unzip == null ? string.Empty
                        : values.Echo("Unzip: " + build.Zip)
                        + "rm -rf " + values.Q(unzip) + " && mkdir -p " + values.Q(unzip) + "\n"
                        + "ditto -x -k " + values.Q(build.Zip) + " " + values.Q(unzip) + " || { echo \"UNZIP FAILED\"; read -p \"Press Enter to close\"; exit 1; }\n")
                    + (mac ? "chmod +x " + values.Q(Path.Combine(root, "Contents", "MacOS")) + "/* 2>/dev/null\n" : string.Empty);
            }
            return unzip == null ? string.Empty
                : values.Echo("Unzip: " + build.Zip)
                + "if exist " + values.Q(unzip) + " rmdir /s /q " + values.Q(unzip) + "\r\n"
                + "mkdir " + values.Q(unzip) + "\r\n"
                + "tar -xf " + values.Q(build.Zip) + " -C " + values.Q(unzip) + " --exclude \"__MACOSX\"\r\n"
                + "if errorlevel 1 (echo UNZIP FAILED & pause & exit /b 1)\r\n";
        }

        /// the lines of the upload script after the tool of the store: remove the unzipped build
        public static string CleanLines(Build build, string store, ScriptValues values)
        {
            string unzip = build.UnzipDirectory(store);
            return unzip == null ? string.Empty
                : values.IsBatch ? "rmdir /s /q " + values.Q(unzip) + "\r\n"
                : "rm -rf " + values.Q(unzip) + "\n";
        }

        /// <summary>
        /// Writes the script (body: its lines, without the first and the last ones) in Temp and runs it in a terminal: the
        /// upload is long and shows its progress, and the tool can ask things (a password, a code). Mac: a .command opened
        /// in Terminal; Windows: a .bat in a new console, with the values of the script as its environment variables.
        /// False (and nothing run) when a value can't go in the script, or on Linux.
        /// </summary>
        public static bool RunInTerminal(string name, string body, ScriptValues values)
        {
            if (values.Error != null)
            {
                EditorUtility.DisplayDialog(name, values.Error, "Ok");
                return false;
            }
            if (!HasTerminal)
            {
                EditorUtility.DisplayDialog(name, "This step opens a terminal: it runs from a macOS or Windows editor.", "Ok");
                return false;
            }
            string directory = Path.Combine(ProjectDirectory, "Temp");
            Directory.CreateDirectory(directory);
            try
            {
                if (!values.IsBatch)
                {
                    string script = Path.Combine(directory, name + ".command");
                    File.WriteAllText(script, "#!/bin/bash\n" + body + "read -p \"Press Enter to close\"\n");
                    Process.Start("chmod", "+x " + LaunchInProd.Quote(script))?.WaitForExit();
                    Process.Start("open", "-a Terminal " + LaunchInProd.Quote(script));
                }
                else
                {
                    string script = Path.Combine(directory, name + ".bat");
                    File.WriteAllText(script, "@echo off\r\nsetlocal DisableDelayedExpansion\r\n" + body + "pause\r\n");
                    //a console program started without a window of its own by Unity (which has no console) gets a new
                    //console window; cmd /C removes the outer quotes, the inner ones keep the path whole
                    ProcessStartInfo start = new ProcessStartInfo(System.Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe", "/D /C \"\"" + script + "\"\"")
                    {
                        UseShellExecute = false,
                        CreateNoWindow = false,
                        WorkingDirectory = directory,
                    };
                    foreach (KeyValuePair<string, string> pair in values.Environment)
                    {
                        start.EnvironmentVariables[pair.Key] = pair.Value;
                    }
                    Process.Start(start);
                }
                return true;
            }
            catch (Exception exception)
            {
                EditorUtility.DisplayDialog(name, "The terminal could not open: " + exception.Message, "Ok");
                return false;
            }
        }
        #endregion

        #region success markers
        /// <summary>
        /// The file an upload script writes when the store's tool exits with 0 (in the Library of the project: it stays
        /// when the editor is closed during the upload). The step is marked done when the tool sees it (IsDoneSince).
        /// </summary>
        public static string SuccessMarker(string store, string key)
        {
            using (System.Security.Cryptography.MD5 md5 = System.Security.Cryptography.MD5.Create())
            {
                byte[] hash = md5.ComputeHash(System.Text.Encoding.UTF8.GetBytes(key ?? string.Empty));
                string name = store + "-" + BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant() + ".ok";
                return Path.Combine(ProjectDirectory, "Library", "UnityEssentials.Builds", "UploadDone", name);
            }
        }

        /// the lines of the script after the tool of the store: the marker written when it exited with 0
        public static string SuccessLines(string marker, ScriptValues values)
        {
            return values.IsBatch
                ? "if not errorlevel 1 (type nul > " + values.Q(marker) + ")\r\n"
                : "[ $code -eq 0 ] && touch " + values.Q(marker) + "\n";
        }

        /// the line that runs the tool in bash and keeps its exit code in $code (Windows: errorlevel, read just after)
        public static string RunAndKeepCode(string command, ScriptValues values)
        {
            return values.IsBatch ? command + "\r\n" : command + "\ncode=$?\n";
        }

        /// <summary>
        /// The step (prefsKey: EditorPrefs, a time) was done after builtAt: its time is after it, or the script left its
        /// success marker since (then moved into EditorPrefs). Read on each draw, kept 2 s.
        /// </summary>
        public static bool IsDoneSince(string prefsKey, string marker, DateTime builtAt)
        {
            double time = EditorApplication.timeSinceStartup;
            if (s_done.TryGetValue(prefsKey, out (double at, bool done) cached) && time - cached.at < 2d)
            {
                return cached.done;
            }
            if (File.Exists(marker))
            {
                try
                {
                    EditorPrefs.SetString(prefsKey, File.GetLastWriteTime(marker).Ticks.ToString());
                    File.Delete(marker);
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("Upload marker " + marker + ": " + exception.Message);
                }
            }
            string ticks = EditorPrefs.GetString(prefsKey, string.Empty);
            bool done = long.TryParse(ticks, out long value) && new DateTime(value) >= builtAt;
            s_done[prefsKey] = (time, done);
            return done;
        }

        private static readonly Dictionary<string, (double at, bool done)> s_done = new Dictionary<string, (double, bool)>();

        /// before an upload: no marker left from an earlier one
        public static void ResetMarker(string marker)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(marker));
                if (File.Exists(marker))
                {
                    File.Delete(marker);
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Upload marker " + marker + ": " + exception.Message);
            }
        }
        #endregion

        #region tool download
        /// <summary>
        /// Downloads the tool of a store (a .zip, or a .tar.gz on a Mac) and unpacks it into its folder, then checks it is
        /// there (isInstalled). executable: made executable on a Mac (the archive may not keep it). The url is one of the
        /// official links written in the code (never read from an asset), https only, and its host is shown before.
        /// </summary>
        public static void DownloadTool(string name, string url, string directory, string executable, Func<bool> isInstalled)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri uri) || uri.Scheme != Uri.UriSchemeHttps)
            {
                EditorUtility.DisplayDialog("Setup " + name, "Not downloaded: the link of " + name + " is not an https link (" + url + ").", "Ok");
                return;
            }
            if (!EditorUtility.DisplayDialog("Setup " + name,
                    name + " is not installed.\n\nDownload it from " + uri.Host + "\n(" + url + ")\ninto:\n" + directory + " ?", "Download", "Cancel"))
            {
                return;
            }
            bool tarGz = url.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase);
            string archive = Path.Combine(ProjectDirectory, "Temp", name.Replace(" ", string.Empty) + (tarGz ? ".tar.gz" : ".zip"));
            Directory.CreateDirectory(Path.GetDirectoryName(archive));
            UnityWebRequest request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET)
            {
                downloadHandler = new DownloadHandlerFile(archive) { removeFileOnAbort = true }
            };
            UnityWebRequestAsyncOperation operation = request.SendWebRequest();
            void Update()
            {
                if (!operation.isDone)
                {
                    if (EditorUtility.DisplayCancelableProgressBar(name, "Downloading…", request.downloadProgress))
                    {
                        request.Abort();
                    }
                    return;
                }
                EditorApplication.update -= Update;
                EditorUtility.ClearProgressBar();
                bool ok = request.result == UnityWebRequest.Result.Success;
                string error = request.error;
                request.Dispose();
                if (!ok)
                {
                    EditorUtility.DisplayDialog("Setup " + name, "The download of " + name + " failed: " + error, "Ok");
                    return;
                }
                if (Unpack(archive, directory, tarGz, executable) && isInstalled())
                {
                    File.Delete(archive);
                    Debug.Log(name + " installed: " + executable);
                    //Setup turns green without waiting for the mouse
                    UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
                }
                else
                {
                    EditorUtility.DisplayDialog("Setup " + name, name + " was downloaded but not found after unpacking, at:\n" + executable, "Ok");
                }
            }
            EditorApplication.update += Update;
        }

        private static bool Unpack(string archive, string directory, bool tarGz, string executable)
        {
            try
            {
                Directory.CreateDirectory(directory);
                if (tarGz)
                {
                    Process.Start("tar", "-xzf " + LaunchInProd.Quote(archive) + " -C " + LaunchInProd.Quote(directory))?.WaitForExit();
                }
                else if (IsMacEditor)
                {
                    //unzip keeps the execute permission of the tool
                    Process.Start("unzip", "-o -q " + LaunchInProd.Quote(archive) + " -d " + LaunchInProd.Quote(directory))?.WaitForExit();
                }
                else
                {
                    ZipFile.ExtractToDirectory(archive, directory, true);
                }
                if (IsMacEditor && File.Exists(executable))
                {
                    Process.Start("chmod", "+x " + LaunchInProd.Quote(executable))?.WaitForExit();
                }
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogError("Unpacking " + archive + " failed: " + exception.Message);
                return false;
            }
        }
        #endregion
    }
}
