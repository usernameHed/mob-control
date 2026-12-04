using System;
using System.Diagnostics;
using System.IO;
#if !UNITYESSENTIALS_CLAUDE_STORE
using System.Net.Http;
#endif
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Connecting Claude Code on this computer, the way a buyer of the window does it, as simply as possible for someone
    /// who never used a terminal: is it installed, is it signed in with a Claude plan, or is an API key given here. Every check is
    /// slow (it runs `claude` through a login shell): off the main thread, and its last answer kept for the page.
#if !UNITYESSENTIALS_CLAUDE_STORE
    /// The dashboard (a private server) is only offered to its owner: their Claude account, or the dashboard helper on their Mac.
#endif
    /// </summary>
    public static class ClaudeConnect
    {
        private const string API_KEY_PREF = "UnityEssentials.Claude.ApiKey";
#if !UNITYESSENTIALS_CLAUDE_STORE
        // the owner's Claude account, as the SHA-256 of its lowercase email: the address itself is not written in every
        // repository the plugin is copied to
        private const string OWNER_EMAIL_SHA256 = "ef7de9ecf9794ca112f76343dba71fe3670ddf604d433bbc30e308f33b0b614d";
        private const string HELPER_PING_URL = "http://127.0.0.1:47811/";
#endif

#if !UNITYESSENTIALS_CLAUDE_STORE
        private static bool IsOwnerEmail(string email)
        {
            if (string.IsNullOrEmpty(email))
            {
                return (false);
            }
            using System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create();
            byte[] hash = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(email.Trim().ToLowerInvariant()));
            return (string.Equals(BitConverter.ToString(hash).Replace("-", ""), OWNER_EMAIL_SHA256, StringComparison.OrdinalIgnoreCase));
        }
#endif

        public const string HELP_URL = "https://code.claude.com/docs/en/setup";
        public const string PLANS_URL = "https://claude.com/pricing";
        public const string API_KEYS_URL = "https://platform.claude.com/settings/keys";
        public const string BILLING_URL = "https://platform.claude.com/settings/billing";

        /// <summary>What was found the last time it was checked</summary>
        public sealed class Status
        {
            public bool Installed;
            public string Version = "";
            public bool SignedIn;       // signed in to a Claude plan (Pro, Max, Team...) in Claude Code
            public string Email = "";
            public string Plan = "";
#if !UNITYESSENTIALS_CLAUDE_STORE
            public bool Owner;          // the dashboard's owner on this computer
#endif
        }

        public static Status Last { get; private set; }

#if !UNITYESSENTIALS_CLAUDE_STORE
        /// <summary>This project shows the window as a buyer sees it, whoever uses it: a file Library/UnityEssentials.Claude/as-buyer
        /// (the store video's demo project). No dashboard, no owner, the session of the other projects left alone.</summary>
        public static bool AsBuyer
        {
            get { return (s_asBuyerFile != null && File.Exists(s_asBuyerFile)); }
        }

        private static string s_asBuyerFile; // found on the main thread when the scripts load: AsBuyer is read from any thread

        [InitializeOnLoadMethod]
        private static void FindAsBuyerFile()
        {
            s_asBuyerFile = ClaudePaths.In("as-buyer");
        }

        /// <summary>The dashboard shows (its menus, settings, sign-in) only to its owner: signed in to it on this computer, or
        /// found to be him by the last check. Everyone else sees Claude Code on this computer only.</summary>
        public static bool ShowDashboard
        {
            get { return (!AsBuyer && ((!GuestChat.Active && DashboardClient.SignedIn) || (Last != null && Last.Owner))); }
        }
#endif
        private static Task<Status> s_checking;

        private static string s_apiKey; // read once per script session: the window asks for it on every redraw

        /// <summary>
        /// An API key given here, never in the project: in the login Keychain on macOS, encrypted for this Windows user
        /// (DPAPI) on Windows, where another package reading the editor preferences cannot take it. On Linux it stays in
        /// the editor preferences (no store every desktop has). A key kept in the preferences by an older version is
        /// moved once, then deleted from them. Read on the main thread.
        /// </summary>
        public static string ApiKey
        {
            get
            {
                if (s_apiKey == null)
                {
                    s_apiKey = KeyStore.Load(API_KEY_PREF);
                }
                return (s_apiKey);
            }
            set
            {
                string key = (value ?? "").Trim();
                KeyStore.Save(API_KEY_PREF, key);
                s_apiKey = key;
            }
        }

        /// <summary>
        /// Where the API key is kept. macOS: `security`, the command written to its standard input (`security -i`), so the
        /// key is never on a command line another process can read (ps). Windows: CryptProtectData of crypt32.dll, called
        /// directly (the ProtectedData class is not in every Unity profile), the result in the editor preferences.
        /// </summary>
        private static class KeyStore
        {
            private const string SERVICE = "UnityEssentials.Claude";
            private const string ACCOUNT = "apikey";
            private const string IN_KEYCHAIN_PREF = "UnityEssentials.Claude.ApiKey.InKeychain";
            private const string PROTECTED_PREF = "UnityEssentials.Claude.ApiKey.Protected";

            private static bool Mac { get { return (Application.platform == RuntimePlatform.OSXEditor); } }

            public static string Load(string oldPref)
            {
                string old = EditorPrefs.GetString(oldPref, "");
                if (!Mac && !WindowsShell.IsWindows)
                {
                    return (old);
                }
                if (!string.IsNullOrEmpty(old))
                {
                    // kept in plain preferences by an older version: moved, then deleted there (left there if the move failed)
                    if (Store(old))
                    {
                        EditorPrefs.DeleteKey(oldPref);
                    }
                    return (old);
                }
                try
                {
                    if (Mac)
                    {
                        return (EditorPrefs.GetBool(IN_KEYCHAIN_PREF, false) ? Security(null, "find-generic-password", "-s", SERVICE, "-a", ACCOUNT, "-w")?.Trim() ?? "" : "");
                    }
                    string kept = EditorPrefs.GetString(PROTECTED_PREF, "");
                    return (kept.Length == 0 ? "" : Encoding.UTF8.GetString(Dpapi.Unprotect(Convert.FromBase64String(kept))));
                }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogWarning($"Claude: the API key could not be read ({e.Message}). Give it again on the connect page.");
                    return ("");
                }
            }

            public static void Save(string oldPref, string key)
            {
                EditorPrefs.DeleteKey(oldPref);
                if (!Mac && !WindowsShell.IsWindows)
                {
                    if (key.Length > 0)
                    {
                        EditorPrefs.SetString(oldPref, key);
                    }
                    return;
                }
                if (key.Length == 0)
                {
                    Forget();
                    return;
                }
                if (!Store(key))
                {
                    UnityEngine.Debug.LogWarning("Claude: the API key could not be kept on this computer: it is used until Unity closes.");
                }
            }

            private static bool Store(string key)
            {
                try
                {
                    if (Mac)
                    {
                        // a key is letters, digits, - and _: anything else is refused rather than quoted for `security`
                        if (!Regex.IsMatch(key, "^[A-Za-z0-9_-]+$"))
                        {
                            return (false);
                        }
                        bool done = Security($"add-generic-password -U -s {SERVICE} -a {ACCOUNT} -w \"{key}\"\n", "-i") != null;
                        EditorPrefs.SetBool(IN_KEYCHAIN_PREF, done);
                        return (done);
                    }
                    EditorPrefs.SetString(PROTECTED_PREF, Convert.ToBase64String(Dpapi.Protect(Encoding.UTF8.GetBytes(key))));
                    return (true);
                }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogWarning($"Claude: {e.Message}");
                    return (false);
                }
            }

            private static void Forget()
            {
                if (Mac)
                {
                    if (EditorPrefs.GetBool(IN_KEYCHAIN_PREF, false))
                    {
                        Security(null, "delete-generic-password", "-s", SERVICE, "-a", ACCOUNT);
                    }
                    EditorPrefs.DeleteKey(IN_KEYCHAIN_PREF);
                }
                else
                {
                    EditorPrefs.DeleteKey(PROTECTED_PREF);
                }
            }

            /// <summary>/usr/bin/security with these arguments (and this text on its input); its output, null when it failed</summary>
            private static string Security(string input, params string[] args)
            {
                ProcessStartInfo info = new ProcessStartInfo("/usr/bin/security")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                foreach (string arg in args)
                {
                    info.ArgumentList.Add(arg);
                }
                try
                {
                    using (Process p = Process.Start(info))
                    {
                        p.StandardInput.Write(input ?? "");
                        p.StandardInput.Close();
                        Task<string> output = p.StandardOutput.ReadToEndAsync();
                        p.StandardError.ReadToEndAsync();
                        if (!p.WaitForExit(5000))
                        {
                            p.Kill();
                            return (null);
                        }
                        return (p.ExitCode == 0 ? output.Result : null);
                    }
                }
                catch (Exception)
                {
                    return (null);
                }
            }
        }

        /// <summary>Windows' own encryption for the current user (DPAPI), through crypt32.dll</summary>
        private static class Dpapi
        {
            [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
            private struct Blob
            {
                public int Size;
                public IntPtr Data;
            }

            private const int UI_FORBIDDEN = 0x1;

            [System.Runtime.InteropServices.DllImport("crypt32.dll", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
            private static extern bool CryptProtectData(ref Blob input, string description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, ref Blob output);

            [System.Runtime.InteropServices.DllImport("crypt32.dll", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
            private static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, ref Blob output);

            [System.Runtime.InteropServices.DllImport("kernel32.dll")]
            private static extern IntPtr LocalFree(IntPtr memory);

            public static byte[] Protect(byte[] data)
            {
                return (Run(data, true));
            }

            public static byte[] Unprotect(byte[] data)
            {
                return (Run(data, false));
            }

            private static byte[] Run(byte[] data, bool protect)
            {
                System.Runtime.InteropServices.GCHandle pinned = System.Runtime.InteropServices.GCHandle.Alloc(data, System.Runtime.InteropServices.GCHandleType.Pinned);
                Blob input = new Blob { Size = data.Length, Data = pinned.AddrOfPinnedObject() };
                Blob output = new Blob();
                try
                {
                    bool ok = protect
                        ? CryptProtectData(ref input, "UnityEssentials.Claude", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UI_FORBIDDEN, ref output)
                        : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UI_FORBIDDEN, ref output);
                    if (!ok)
                    {
                        throw new Exception($"Windows could not {(protect ? "encrypt" : "decrypt")} the API key (error {System.Runtime.InteropServices.Marshal.GetLastWin32Error()})");
                    }
                    byte[] result = new byte[output.Size];
                    System.Runtime.InteropServices.Marshal.Copy(output.Data, result, 0, output.Size);
                    return (result);
                }
                finally
                {
                    pinned.Free();
                    if (output.Data != IntPtr.Zero)
                    {
                        LocalFree(output.Data);
                    }
                }
            }
        }

        public static bool LooksLikeApiKey(string key)
        {
            return (!string.IsNullOrEmpty(key) && key.Trim().StartsWith("sk-ant-") && key.Trim().Length > 30);
        }

        /// <summary>Ready to ask: Claude Code is there, and it has a Claude plan or an API key to answer with</summary>
        public static bool Ready(Status s)
        {
            return (s != null && s.Installed && (s.SignedIn || LooksLikeApiKey(ApiKey)));
        }

        /// <summary>Checks again (one check at a time: a second call gets the running one)</summary>
        public static Task<Status> Check()
        {
            if (s_checking != null && !s_checking.IsCompleted)
            {
                return (s_checking);
            }
#if !UNITYESSENTIALS_CLAUDE_STORE
            bool buyer = AsBuyer;
            s_checking = Task.Run(async () =>
#else
            s_checking = Task.Run(() =>
#endif
            {
                Status s = new Status();
                string version = Run(new[] { "--version" }, 15000);
                s.Installed = version != null && version.Contains("Claude Code");
                s.Version = s.Installed ? version.Trim() : "";
                if (s.Installed)
                {
                    string auth = Run(new[] { "auth", "status" }, 15000) ?? "";
                    // {"loggedIn": true, "authMethod": "claude.ai", "email": "...", "subscriptionType": "max", ...}
                    s.SignedIn = Regex.IsMatch(auth, "\"loggedIn\"\\s*:\\s*true") && Regex.IsMatch(auth, "\"authMethod\"\\s*:\\s*\"claude\\.ai\"");
                    s.Email = Field(auth, "email");
                    s.Plan = Field(auth, "subscriptionType");
                }
#if !UNITYESSENTIALS_CLAUDE_STORE
                s.Owner = !buyer && (IsOwnerEmail(s.Email) || await HelperAnswers());
#endif
                Last = s;
                return (s);
            });
            return (s_checking);
        }

        private static string Field(string json, string name)
        {
            Match m = Regex.Match(json, "\"" + name + "\"\\s*:\\s*\"([^\"]*)\"");
            return (m.Success ? m.Groups[1].Value : "");
        }

#if !UNITYESSENTIALS_CLAUDE_STORE
        /// <summary>The dashboard helper runs on the dashboard owner's Macs only</summary>
        private static async Task<bool> HelperAnswers()
        {
            try
            {
                using (HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) })
                {
                    await http.GetAsync(HELPER_PING_URL);
                    return (true); // any answer, even a refusal: something of the helper listens there
                }
            }
            catch (Exception)
            {
                return (false);
            }
        }
#endif

        /// <summary>`claude` with these arguments, its output; null when it could not run</summary>
        private static string Run(string[] args, int timeoutMs)
        {
            try
            {
                ProcessStartInfo info = GuestClaude.Command(args);
                info.RedirectStandardOutput = true;
                info.RedirectStandardError = true;
                info.StandardOutputEncoding = System.Text.Encoding.UTF8; // Windows would read it in the console's code page
                using (Process p = Process.Start(info))
                {
                    p.BeginErrorReadLine();
                    Task<string> output = p.StandardOutput.ReadToEndAsync();
                    if (!p.WaitForExit(timeoutMs))
                    {
                        p.Kill();
                        return (null);
                    }
                    return (p.ExitCode == 0 ? output.Result : null);
                }
            }
            catch (Exception)
            {
                return (null);
            }
        }

        // ---- Doing the steps for the person: a terminal opened with the command in it, nothing hidden ----

        public static bool IsWindows { get { return (WindowsShell.IsWindows); } }

        /// <summary>Anthropic's own installer, as its setup page gives it</summary>
        public static string InstallCommand
        {
            get { return (IsWindows ? "irm https://claude.ai/install.ps1 | iex" : "curl -fsSL https://claude.ai/install.sh | bash"); }
        }

        public const string SIGN_IN_COMMAND = "claude auth login";

        // Windows: the terminal's script after its PATH lines ($command: shown; $encoded: the same, for -EncodedCommand)
        private const string TERMINAL_PS1 = @"Write-Host ('> ' + $command) -ForegroundColor DarkGray
& ""$PSHOME\powershell.exe"" -NoProfile -ExecutionPolicy Bypass -EncodedCommand $encoded
if ($LASTEXITCODE) { Write-Host ('Stopped with code ' + $LASTEXITCODE + ': the lines above say why.') -ForegroundColor Yellow }
";

        /// <summary>A terminal window running this command, in front: the person sees what runs and answers its questions</summary>
        public static void RunInTerminal(string command)
        {
            try
            {
                if (IsWindows)
                {
                    // PowerShell, the command shown then run; given encoded (no quoting to get wrong), with the PATH a new
                    // terminal has (claude just installed is found by the sign-in that follows). The command runs in a
                    // PowerShell of its own inside the window: an installer piped into iex that ends with `exit 1` (Claude
                    // Code's does on any failure) closed the whole window before its error could be read
                    string script = WindowsShell.PsScript(TERMINAL_PS1, ("command", command), ("encoded", Convert.ToBase64String(Encoding.Unicode.GetBytes(command))));
                    Process.Start(new ProcessStartInfo(WindowsShell.PowerShell, "-NoProfile " + WindowsShell.PowerShellArgs(WindowsShell.PsPathLine() + script, keepOpen: true)) { UseShellExecute = true });
                }
                else if (Application.platform == RuntimePlatform.OSXEditor)
                {
                    // each argument given as it is (no command line to parse): a command holding quotes of both kinds reaches
                    // Terminal whole (parsed from one line, such a command did nothing)
                    ProcessStartInfo start = ClaudeText.OsascriptLines(new[] { "tell application \"Terminal\" to do script \"" + ClaudeText.AppleScript(command) + "\"", "tell application \"Terminal\" to activate" });
                    start.RedirectStandardError = true;
                    using (Process p = Process.Start(start))
                    {
                        string error = p.StandardError.ReadToEnd();
                        if (p.WaitForExit(10000) && p.ExitCode != 0)
                        {
                            throw new Exception(error.Trim());
                        }
                    }
                }
                else
                {
                    Process.Start(new ProcessStartInfo("x-terminal-emulator", "-e bash -c '" + command.Replace("'", "'\\''") + "; exec bash'") { UseShellExecute = true });
                }
            }
            catch (Exception e)
            {
                EditorGUIUtility.systemCopyBuffer = command;
                UnityEngine.Debug.LogWarning($"Claude: no terminal could be opened ({e.Message}). The command is copied: paste it in a terminal.\n{command}");
            }
        }

        /// <summary>Shows a file: pinged in the Project window when it is an asset of this project, else in the Finder (the
        /// Explorer on Windows): a path named in an answer is one click from the file</summary>
        public static void ShowFile(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path))
            {
                return;
            }
            string full = Path.GetFullPath(path).Replace('\\', '/');
            string project = ClaudePaths.Project.Replace('\\', '/') + "/";
            // Windows' paths ignore case ("c:/" from an answer, "C:/" from Unity)
            if (full.StartsWith(project, IsWindows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            {
                UnityEngine.Object asset = AssetDatabase.LoadMainAssetAtPath(full.Substring(project.Length));
                if (asset != null)
                {
                    EditorGUIUtility.PingObject(asset);
                    return;
                }
            }
            EditorUtility.RevealInFinder(full);
        }
    }
}
