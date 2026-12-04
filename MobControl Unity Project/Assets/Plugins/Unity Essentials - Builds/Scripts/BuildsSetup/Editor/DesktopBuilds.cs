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
    ///   on Discord): the folder can be the build itself (.app, folder of the .exe), a .zip, or hold them, 2 levels down
    ///   at most. A .zip can hold the .app / the folder of the .exe, or be it
    /// - the lines of the upload script that unzip a zipped build (and give a .app back its execute permission)
    /// - RunInTerminal: the upload script, in a terminal (.command on a Mac, .bat on Windows)
    /// - DownloadTool: downloads and unpacks the tool of a store (BuildPatchTool, SteamCMD)
    /// </summary>
    public static class DesktopBuilds
    {
        private static string ProductName => PlayerSettings.productName;
        public static string ProjectDirectory => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        public static bool IsMacEditor => Application.platform == RuntimePlatform.OSXEditor;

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

            /// shown in the tool: "Kugle 6.0.0 - Epic/Kugle.exe", "Kugle.zip › Kugle 6.0.0 - Epic.app"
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

        //Find is called on each draw of the tool: the folders are read again once a second at most
        private static readonly Dictionary<string, (double at, Build build)> s_found = new Dictionary<string, (double, Build)>();

        /// the build of the platform in the path (null: none). When several: the prod build named expectedName (the
        /// name Build gives, without .app), else the most recent prod one, else the most recent one
        public static Build Find(string path, bool mac, string expectedName, bool now = false)
        {
            string key = (mac ? "mac|" : "win|") + expectedName + "|" + path;
            if (!now && s_found.TryGetValue(key, out (double at, Build build) cached) && EditorApplication.timeSinceStartup - cached.at <= 1d)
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
            s_found[key] = (EditorApplication.timeSinceStartup, found);
            return found;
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

        /// the version in the name of a build: the last x.x.x in it ("Kugle 6.0.0 - Epic" → 6.0.0)
        private static string VersionInName(string name)
        {
            MatchCollection versions = Regex.Matches(name ?? string.Empty, @"\d+(?:\.\d+)+");
            return versions.Count > 0 ? versions[versions.Count - 1].Value : null;
        }

        /// a name without its .app / .zip (not GetFileNameWithoutExtension: "Kugle 6.0.0 - Epic" has no extension)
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
        /// the lines of the upload script before the tool of the store: unzip a zipped build (Mac: ditto keeps the
        /// permissions and the links of a .app and drops __MACOSX; Windows: tar of Windows 10+), then on a Mac, give the
        /// executable of a .app its execute permission back (lost when the build went through Windows)
        public static string PrepareLines(Build build, bool mac, string store)
        {
            string unzip = build.UnzipDirectory(store);
            string root = build.RootAfterUnzip(store);
            if (IsMacEditor)
            {
                return (unzip == null ? string.Empty
                        : "echo \"Unzip: " + build.Zip + "\"\n"
                        + "rm -rf \"" + unzip + "\" && mkdir -p \"" + unzip + "\"\n"
                        + "ditto -x -k \"" + build.Zip + "\" \"" + unzip + "\" || { echo \"UNZIP FAILED\"; read -p \"Press Enter to close\"; exit 1; }\n")
                    + (mac ? "chmod +x \"" + root + "/Contents/MacOS/\"* 2>/dev/null\n" : string.Empty);
            }
            return unzip == null ? string.Empty
                : "echo Unzip: " + build.Zip + "\r\n"
                + "if exist \"" + unzip + "\" rmdir /s /q \"" + unzip + "\"\r\n"
                + "mkdir \"" + unzip + "\"\r\n"
                + "tar -xf \"" + build.Zip + "\" -C \"" + unzip + "\" --exclude \"__MACOSX\"\r\n"
                + "if errorlevel 1 (echo UNZIP FAILED & pause & exit /b 1)\r\n";
        }

        /// the lines of the upload script after the tool of the store: remove the unzipped build
        public static string CleanLines(Build build, string store)
        {
            string unzip = build.UnzipDirectory(store);
            return unzip == null ? string.Empty
                : IsMacEditor ? "rm -rf \"" + unzip + "\"\n"
                : "rmdir /s /q \"" + unzip + "\"\r\n";
        }

        /// writes the script (body: its lines, without the first and the last ones) in Temp and runs it in a terminal: the
        /// upload is long and shows its progress, and the tool can ask things (a password, a code)
        public static void RunInTerminal(string name, string body)
        {
            string directory = Path.Combine(ProjectDirectory, "Temp");
            Directory.CreateDirectory(directory);
            if (IsMacEditor)
            {
                string script = Path.Combine(directory, name + ".command");
                File.WriteAllText(script, "#!/bin/bash\n" + body + "read -p \"Press Enter to close\"\n");
                Process.Start("chmod", "+x \"" + script + "\"")?.WaitForExit();
                Process.Start("open", "-a Terminal \"" + script + "\"");
            }
            else
            {
                string script = Path.Combine(directory, name + ".bat");
                File.WriteAllText(script, "@echo off\r\n" + body + "pause\r\n");
                Process.Start(new ProcessStartInfo("cmd.exe", "/c \"" + script + "\"") { UseShellExecute = true });
            }
        }
        #endregion

        #region tool download
        /// downloads the tool of a store (a .zip, or a .tar.gz on a Mac) and unpacks it into its folder, then checks it is
        /// there (isInstalled). executable: made executable on a Mac (the archive may not keep it)
        public static void DownloadTool(string name, string url, string directory, string executable, Func<bool> isInstalled)
        {
            if (!EditorUtility.DisplayDialog("Setup " + name,
                    name + " is not installed.\n\nDownload it (" + url + ") into:\n" + directory + " ?", "Download", "Cancel"))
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
                    Process.Start("tar", "-xzf \"" + archive + "\" -C \"" + directory + "\"")?.WaitForExit();
                }
                else if (IsMacEditor)
                {
                    //unzip keeps the execute permission of the tool
                    Process.Start("unzip", "-o -q \"" + archive + "\" -d \"" + directory + "\"")?.WaitForExit();
                }
                else
                {
                    ZipFile.ExtractToDirectory(archive, directory, true);
                }
                if (IsMacEditor && File.Exists(executable))
                {
                    Process.Start("chmod", "+x \"" + executable + "\"")?.WaitForExit();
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
