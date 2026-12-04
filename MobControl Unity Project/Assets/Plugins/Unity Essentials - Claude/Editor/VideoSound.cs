using System;
using System.Diagnostics;
using System.Threading.Tasks;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// The sound of a video shown in the chat's viewer, on a Mac: Unity's VideoPlayer plays no sound outside Play mode, so
    /// a small macOS player (AVFoundation, built once by MacApp with swiftc, shared by every project) plays the file's
    /// soundtrack and follows the picture: play at a time, pause, jump, volume. No swiftc or another system: the video
    /// stays silent, as before.
    /// </summary>
    public sealed class VideoSound : IDisposable
    {
        private const string SOURCE = @"import AVFoundation
import Foundation

// plays a video's sound; commands on stdin, one per line: play <s>, pause, seek <s>, vol <0..1>; ends with stdin
let player = AVPlayer(url: URL(fileURLWithPath: CommandLine.arguments[1]))
player.automaticallyWaitsToMinimizeStalling = false
func time(_ s: String) -> CMTime { CMTime(seconds: Double(s) ?? 0, preferredTimescale: 600) }
DispatchQueue.global().async {
    while let line = readLine() {
        let parts = line.split(separator: "" "").map(String.init)
        guard let command = parts.first else { continue }
        let value = parts.count > 1 ? parts[1] : ""0""
        DispatchQueue.main.async {
            switch command {
            case ""play"": player.seek(to: time(value), toleranceBefore: .zero, toleranceAfter: .zero); player.play()
            case ""pause"": player.pause()
            case ""seek"": player.seek(to: time(value), toleranceBefore: .zero, toleranceAfter: .zero)
            case ""vol"": player.volume = Float(value) ?? 1
            default: break
            }
        }
    }
    exit(0)
}
RunLoop.main.run()
";

        private static Task<string> s_tool;

        private Process _process;
        private bool _gone;

        /// <summary>True where it can play (the Mac editor); its tool built in the background on first use</summary>
        public static bool Supported
        {
            get { return (Application.platform == RuntimePlatform.OSXEditor); }
        }

        /// <summary>The sound of <paramref name="path"/>, ready once its tool is built (a few seconds the very first time);
        /// what is asked before then waits for it</summary>
        public static async Task<VideoSound> Open(string path)
        {
            if (!Supported)
            {
                return (null);
            }
            s_tool ??= MacApp.PrepareTool("videosound", SOURCE, "The video sound player was not built (videos play silent)");
            string tool = await s_tool;
            if (tool == null)
            {
                return (null);
            }
            try
            {
                ProcessStartInfo start = new ProcessStartInfo(tool) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true };
                start.ArgumentList.Add(path);
                return (new VideoSound { _process = Process.Start(start) });
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning($"[Claude] The video's sound could not start: {e.Message}");
                return (null);
            }
        }

        public void Play(double seconds) { Send($"play {Seconds(seconds)}"); }
        public void Pause() { Send("pause"); }
        public void Seek(double seconds) { Send($"seek {Seconds(seconds)}"); }
        public void Volume(float volume) { Send($"vol {Mathf.Clamp01(volume).ToString(System.Globalization.CultureInfo.InvariantCulture)}"); }

        private static string Seconds(double seconds)
        {
            return (Math.Max(0, seconds).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
        }

        private void Send(string line)
        {
            if (_gone || _process == null || _process.HasExited)
            {
                return;
            }
            try
            {
                _process.StandardInput.WriteLine(line);
                _process.StandardInput.Flush();
            }
            catch (Exception)
            {
                _gone = true;
            }
        }

        /// <summary>Stops the sound: its player ends with its input</summary>
        public void Dispose()
        {
            if (_gone)
            {
                return;
            }
            _gone = true;
            try
            {
                _process?.StandardInput.Close();
                if (_process != null && !_process.WaitForExit(300))
                {
                    _process.Kill();
                }
            }
            catch (Exception)
            {
                // already gone
            }
            _process?.Dispose();
        }
    }
}
