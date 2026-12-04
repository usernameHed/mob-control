using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Click to talk's words on Windows, as AppleSpeech on a Mac: Windows' own desktop speech recognition (System.Speech,
    /// in every Windows 10 and 11, offline, free, no account), through Windows PowerShell 5.1. Same calls as AppleSpeech
    /// (Supported, Prepare, Hear a WAV, Heard back), so ClaudeTalk records with Unity's Microphone and treats both alike:
    /// a pass every 2 s while talking, the whole recording once more at the stop. One PowerShell is kept running for the
    /// editor's session once the first words are asked (a line in, a line out), so a pass does not wait for it to start.
    /// The language: the one asked, else Windows' display language, else the first recognizer installed; none installed
    /// (Settings, Time and language, Speech): the microphone is not shown.
    /// </summary>
    internal static class WindowsSpeech
    {
        // a line in: "<the WAV's path, UTF-8 in base64>\t<language or empty>\t<seconds>"; a line out: {"text","lang","error"}
        // as UTF-8 in base64 (no console code page can spoil either). The file is read to its end: a sentence the recognizer
        // cannot make out stops Recognize() early, so it goes on until the audio's end
        private const string SERVE = @"$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Add-Type -AssemblyName System.Speech
$installed = [System.Speech.Recognition.SpeechRecognitionEngine]::InstalledRecognizers()
$engines = @{}
function Reply($text, $lang, $err) {
    $json = @{ text = [string]$text; lang = [string]$lang; error = [string]$err } | ConvertTo-Json -Compress
    [Console]::Out.WriteLine([Convert]::ToBase64String([System.Text.Encoding]::UTF8.GetBytes($json)))
    [Console]::Out.Flush()
}
function Find($name) {
    if (-not $name) { return $null }
    $two = $name.Split('-')[0]
    $info = $installed | Where-Object { $_.Culture.Name -eq $name } | Select-Object -First 1
    if (-not $info) { $info = $installed | Where-Object { $_.Culture.TwoLetterISOLanguageName -eq $two } | Select-Object -First 1 }
    return $info
}
function Engine($lang) {
    $info = Find $lang
    if (-not $info) { $info = Find ([System.Globalization.CultureInfo]::CurrentUICulture.Name) }
    if (-not $info) { $info = $installed | Select-Object -First 1 }
    if (-not $info) { return $null }
    if (-not $engines.ContainsKey($info.Id)) {
        $e = New-Object System.Speech.Recognition.SpeechRecognitionEngine($info)
        $e.LoadGrammar((New-Object System.Speech.Recognition.DictationGrammar))
        $engines[$info.Id] = $e
    }
    return $engines[$info.Id]
}
while ($true) {
    $line = [Console]::In.ReadLine()
    if ($line -eq $null) { break }
    $line = $line.TrimStart([char]0xFEFF)
    $e = $null
    try {
        $parts = $line.Split([char]9)
        $path = [System.Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($parts[0]))
        $lang = if ($parts.Count -gt 1) { $parts[1] } else { '' }
        $seconds = if ($parts.Count -gt 2) { [double]::Parse($parts[2], [System.Globalization.CultureInfo]::InvariantCulture) } else { 0 }
        $e = Engine $lang
        if ($e -eq $null) { Reply '' '' 'no-locale'; continue }
        $e.SetInputToWaveFile($path)
        $words = New-Object System.Collections.Generic.List[string]
        $last = -1.0
        while ($true) {
            try { $r = $e.Recognize() } catch { break }
            if ($r -ne $null) { $words.Add($r.Text) }
            $at = $e.RecognizerAudioPosition.TotalSeconds
            if ($r -eq $null -and ($at -ge $seconds - 0.3 -or $at -le $last)) { break }
            $last = $at
        }
        $e.SetInputToNull()
        Reply ($words -join ' ') $e.RecognizerInfo.Culture.Name ''
    } catch {
        if ($e -ne $null) { try { $e.SetInputToNull() } catch { } }
        Reply '' '' $_.Exception.Message
    }
}
";

        private const string CHECK = @"Add-Type -AssemblyName System.Speech
[Console]::Out.WriteLine([System.Speech.Recognition.SpeechRecognitionEngine]::InstalledRecognizers().Count)
";

        private const string AVAILABLE_KEY = "UnityEssentials.Claude.WindowsSpeech"; // 1 yes, 2 no, for the editor's session
        private static readonly string Folder = ClaudePaths.In("talk");
        private static readonly SemaphoreSlim s_one = new SemaphoreSlim(1, 1);
        private static Task<bool> s_check;
        private static Process s_serve;
        private static int s_count;

        /// <summary>True where it can work: the Windows editor</summary>
        public static bool Supported
        {
            get { return (WindowsShell.IsWindows); }
        }

        /// <summary>A speech recognizer is installed (known once Prepare's check is done; false until then)</summary>
        public static bool Available
        {
            get { return (Supported && SessionState.GetInt(AVAILABLE_KEY, 0) == 1); }
        }

        /// <summary>Whether Windows has a speech recognizer, asked once per editor session in the background (main thread)</summary>
        public static Task<bool> Prepare()
        {
            if (!Supported)
            {
                return (Task.FromResult(false));
            }
            int known = SessionState.GetInt(AVAILABLE_KEY, 0);
            if (known != 0)
            {
                return (Task.FromResult(known == 1));
            }
            return (s_check ??= Check());
        }

        private static async Task<bool> Check()
        {
            bool found = await Task.Run(() =>
            {
                try
                {
                    ProcessStartInfo info = WindowsShell.PowerShellHidden(CHECK);
                    info.RedirectStandardOutput = true;
                    using (Process p = Process.Start(info))
                    {
                        Task<string> output = p.StandardOutput.ReadToEndAsync();
                        if (!p.WaitForExit(20000))
                        {
                            p.Kill();
                            return (false);
                        }
                        return (output.Wait(1000) && int.TryParse(output.Result.Trim(), out int count) && count > 0);
                    }
                }
                catch (Exception)
                {
                    return (false); // no PowerShell, or no System.Speech
                }
            });
            SessionState.SetInt(AVAILABLE_KEY, found ? 1 : 2); // the await came back to Unity's main thread
            return (found);
        }

        /// <summary>The words of a WAV recording; `lang` once known ("fr-FR"), else Windows' display language.
        /// Errors: "no-tool", "no-locale", "unavailable", "timeout", or the recognizer's message</summary>
        public static async Task<Heard> Hear(byte[] wav, string lang)
        {
            if (!Supported)
            {
                return (new Heard { text = "", error = "no-tool" });
            }
            string file = Path.Combine(Folder, $"heard-win-{Interlocked.Increment(ref s_count)}.wav");
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllBytes(file, wav);
                int byteRate = wav.Length >= 44 ? BitConverter.ToInt32(wav, 28) : 0;
                double seconds = byteRate > 0 ? (wav.Length - 44) / (double)byteRate : 0;
                return (await Task.Run(() => Write(file, lang ?? "", seconds)));
            }
            catch (Exception e)
            {
                return (new Heard { text = "", error = e.Message });
            }
            finally
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception)
                {
                    // gone already
                }
            }
        }

        /// <summary>One file at a time, by the running PowerShell (started again if it ended)</summary>
        private static Heard Write(string file, string lang, double seconds)
        {
            s_one.Wait();
            try
            {
                string request = Convert.ToBase64String(Encoding.UTF8.GetBytes(Path.GetFullPath(file))) + "\t" + lang + "\t" + seconds.ToString("0.###", CultureInfo.InvariantCulture);
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    try
                    {
                        if (s_serve == null || s_serve.HasExited)
                        {
                            s_serve?.Dispose();
                            s_serve = null;
                            ProcessStartInfo start = WindowsShell.PowerShellHidden(SERVE);
                            start.RedirectStandardInput = true;
                            start.RedirectStandardOutput = true;
                            // without it Mono writes in the console's code page, and with Windows' "UTF-8 for worldwide
                            // language support" that is UTF-8 with a byte order mark: the first request came with it, unreadable
                            start.StandardInputEncoding = new UTF8Encoding(false);
                            start.StandardOutputEncoding = Encoding.ASCII;
                            s_serve = Process.Start(start);
                            EditorApplication.delayCall += Hook; // events are added on Unity's main thread
                        }
                        s_serve.StandardInput.WriteLine(request);
                        s_serve.StandardInput.Flush();
                        Task<string> reading = s_serve.StandardOutput.ReadLineAsync();
                        if (!reading.Wait(TimeSpan.FromSeconds(120)))
                        {
                            Stop();
                            return (new Heard { text = "", error = "timeout" });
                        }
                        if (reading.Result != null)
                        {
                            return (Parse(reading.Result));
                        }
                    }
                    catch (System.ComponentModel.Win32Exception)
                    {
                        return (new Heard { text = "", error = "no-tool" }); // no powershell.exe
                    }
                    catch (Exception)
                    {
                        // PowerShell ended: once more with a new one
                    }
                    Stop();
                }
                return (new Heard { text = "", error = "unavailable" });
            }
            finally
            {
                s_one.Release();
            }
        }

        private static void Hook()
        {
            AssemblyReloadEvents.beforeAssemblyReload -= Stop;
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorApplication.quitting -= Stop;
            EditorApplication.quitting += Stop;
        }

        private static Heard Parse(string line)
        {
            Heard heard;
            try
            {
                // only base64's letters kept: a byte order mark or a stray character from the console cannot spoil it
                string base64 = System.Text.RegularExpressions.Regex.Replace(line, "[^A-Za-z0-9+/=]", "");
                heard = JsonUtility.FromJson<Heard>(Encoding.UTF8.GetString(Convert.FromBase64String(base64))) ?? new Heard();
            }
            catch (Exception)
            {
                heard = new Heard { error = "unavailable" };
            }
            heard.text = (heard.text ?? "").Trim();
            heard.error = string.IsNullOrEmpty(heard.error) ? null : heard.error;
            return (heard);
        }

        /// <summary>The running PowerShell ends with its input</summary>
        private static void Stop()
        {
            Process p = s_serve;
            s_serve = null;
            if (p == null)
            {
                return;
            }
            try
            {
                if (!p.HasExited)
                {
                    p.StandardInput.Close();
                    if (!p.WaitForExit(500))
                    {
                        p.Kill();
                    }
                }
            }
            catch (Exception)
            {
                // already gone
            }
            p.Dispose();
        }
    }
}
