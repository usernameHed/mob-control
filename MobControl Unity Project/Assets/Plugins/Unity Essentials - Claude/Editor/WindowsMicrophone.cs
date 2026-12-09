using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>What click to talk records with: the Mac's microphone app or Windows' own audio input</summary>
    internal interface IMicrophone
    {
        /// <summary>"" while starting, "asking" (Mac), "recording", "done", "denied", "no-input &lt;why&gt;"</summary>
        string Status { get; }
        int Samples { get; }
        int Rate { get; }
        float Level(int samples);
        byte[] Wav(int samples);
        void Stop();
        Task Stopped();
    }

    /// <summary>
    /// Click to talk's recording on Windows (2026-12-09), through winmm's waveIn, in the editor itself: Unity's Microphone
    /// finds no device at all in a project with Unity audio turned off (FMOD or Wwise games: Project Settings, Audio,
    /// Disable Unity Audio), so it is not used. Records Windows' default input as 16 kHz mono 16-bit, in memory, read as it
    /// grows like MacMicrophone's file. A worker thread hands the filled buffers back every 20 ms; it stops on Stop, a script
    /// reload, or the time limit. Windows' microphone privacy switch off gives silence, which ClaudeTalk already explains.
    /// </summary>
    internal sealed class WindowsMicrophone : IMicrophone
    {
        private const int RATE = 16000;
        private const int BUFFERS = 8;
        private const int BUFFER_BYTES = RATE / 10 * 2; // 100 ms each
        private const int HEADER = 44;
        private const uint WAVE_MAPPER = 0xFFFFFFFF;
        private const uint WHDR_DONE = 0x1;

        [StructLayout(LayoutKind.Sequential)]
        private struct WaveFormat
        {
            public ushort wFormatTag, nChannels;
            public uint nSamplesPerSec, nAvgBytesPerSec;
            public ushort nBlockAlign, wBitsPerSample, cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WaveHeader
        {
            public IntPtr lpData;
            public uint dwBufferLength, dwBytesRecorded;
            public IntPtr dwUser;
            public uint dwFlags, dwLoops;
            public IntPtr lpNext, reserved;
        }

        [DllImport("winmm.dll")] private static extern uint waveInGetNumDevs();
        [DllImport("winmm.dll")] private static extern int waveInOpen(out IntPtr handle, uint device, ref WaveFormat format, IntPtr callback, IntPtr instance, uint flags);
        [DllImport("winmm.dll")] private static extern int waveInPrepareHeader(IntPtr handle, IntPtr header, uint size);
        [DllImport("winmm.dll")] private static extern int waveInUnprepareHeader(IntPtr handle, IntPtr header, uint size);
        [DllImport("winmm.dll")] private static extern int waveInAddBuffer(IntPtr handle, IntPtr header, uint size);
        [DllImport("winmm.dll")] private static extern int waveInStart(IntPtr handle);
        [DllImport("winmm.dll")] private static extern int waveInReset(IntPtr handle);
        [DllImport("winmm.dll")] private static extern int waveInClose(IntPtr handle);

        private static WindowsMicrophone s_current;

        private readonly object _gate = new object();
        private readonly MemoryStream _pcm = new MemoryStream();
        private readonly int _maxBytes;
        private volatile string _status = "";
        private volatile bool _stop;

        /// <summary>True where it works: the Windows editor</summary>
        public static bool Supported
        {
            get { return (Application.platform == RuntimePlatform.WindowsEditor); }
        }

        /// <summary>A recording started, or null with the reason ("no-input &lt;why&gt;") in `error`</summary>
        public static Task<(IMicrophone, string)> Start(int maxSeconds)
        {
            s_current?.Stop();
            try
            {
                if (waveInGetNumDevs() == 0)
                {
                    return (Task.FromResult<(IMicrophone, string)>((null, "no-input: none found on this computer")));
                }
            }
            catch (Exception e)
            {
                return (Task.FromResult<(IMicrophone, string)>((null, "no-input: " + e.Message)));
            }
            WindowsMicrophone recording = new WindowsMicrophone(maxSeconds);
            s_current = recording;
            AssemblyReloadEvents.beforeAssemblyReload -= StopCurrent;
            AssemblyReloadEvents.beforeAssemblyReload += StopCurrent;
            new Thread(recording.Run) { IsBackground = true, Name = "Claude microphone" }.Start();
            return (recording.Started());
        }

        private WindowsMicrophone(int maxSeconds)
        {
            _maxBytes = maxSeconds * RATE * 2;
        }

        /// <summary>Itself once recording, or null and why once the input refused to open</summary>
        private async Task<(IMicrophone, string)> Started()
        {
            for (int i = 0; i < 100 && _status == ""; i++)
            {
                await Task.Delay(20);
            }
            string status = _status;
            return (status == "recording" ? (this, null) : (null, status == "" ? "no-input: it did not start" : status));
        }

        private void Run()
        {
            WaveFormat format = new WaveFormat { wFormatTag = 1, nChannels = 1, nSamplesPerSec = RATE, nAvgBytesPerSec = RATE * 2, nBlockAlign = 2, wBitsPerSample = 16 };
            uint size = (uint)Marshal.SizeOf(typeof(WaveHeader));
            IntPtr[] headers = new IntPtr[BUFFERS];
            IntPtr handle = IntPtr.Zero;
            try
            {
                int opened = waveInOpen(out handle, WAVE_MAPPER, ref format, IntPtr.Zero, IntPtr.Zero, 0);
                if (opened != 0)
                {
                    handle = IntPtr.Zero;
                    _status = "no-input: it could not be opened (error " + opened + ")";
                    return;
                }
                for (int i = 0; i < BUFFERS; i++)
                {
                    headers[i] = Marshal.AllocHGlobal((int)size);
                    WaveHeader h = new WaveHeader { lpData = Marshal.AllocHGlobal(BUFFER_BYTES), dwBufferLength = BUFFER_BYTES };
                    Marshal.StructureToPtr(h, headers[i], false);
                    waveInPrepareHeader(handle, headers[i], size);
                    waveInAddBuffer(handle, headers[i], size);
                }
                if (waveInStart(handle) != 0)
                {
                    _status = "no-input: it did not start";
                    return;
                }
                _status = "recording";
                byte[] copy = new byte[BUFFER_BYTES];
                int next = 0;
                while (!_stop && _pcm.Length < _maxBytes)
                {
                    // the buffers fill in order: each one done is kept, then given back to be filled again
                    WaveHeader h = Marshal.PtrToStructure<WaveHeader>(headers[next]);
                    if ((h.dwFlags & WHDR_DONE) == 0)
                    {
                        Thread.Sleep(20);
                        continue;
                    }
                    Keep(h, copy);
                    h.dwFlags &= ~WHDR_DONE;
                    h.dwBytesRecorded = 0;
                    Marshal.StructureToPtr(h, headers[next], false);
                    waveInAddBuffer(handle, headers[next], size);
                    next = (next + 1) % BUFFERS;
                }
                waveInReset(handle); // the buffers still filling come back done, with what they hold
                for (int i = 0; i < BUFFERS; i++)
                {
                    WaveHeader h = Marshal.PtrToStructure<WaveHeader>(headers[(next + i) % BUFFERS]);
                    if ((h.dwFlags & WHDR_DONE) != 0)
                    {
                        Keep(h, copy);
                    }
                }
                _status = "done";
            }
            catch (Exception e)
            {
                _status = "no-input: " + e.Message;
            }
            finally
            {
                if (handle != IntPtr.Zero)
                {
                    waveInReset(handle);
                    foreach (IntPtr header in headers)
                    {
                        if (header != IntPtr.Zero)
                        {
                            waveInUnprepareHeader(handle, header, size);
                        }
                    }
                    waveInClose(handle);
                }
                foreach (IntPtr header in headers)
                {
                    if (header != IntPtr.Zero)
                    {
                        Marshal.FreeHGlobal(Marshal.PtrToStructure<WaveHeader>(header).lpData);
                        Marshal.FreeHGlobal(header);
                    }
                }
                if (_status == "recording" || _status == "")
                {
                    _status = "done";
                }
            }
        }

        private void Keep(WaveHeader h, byte[] copy)
        {
            int n = (int)Math.Min(h.dwBytesRecorded, (uint)copy.Length) & ~1;
            if (n <= 0)
            {
                return;
            }
            Marshal.Copy(h.lpData, copy, 0, n);
            lock (_gate)
            {
                _pcm.Write(copy, 0, n);
            }
        }

        public string Status
        {
            get { return (_status); }
        }

        /// <summary>The samples recorded so far (16 kHz)</summary>
        public int Samples
        {
            get
            {
                lock (_gate)
                {
                    return ((int)(_pcm.Length / 2));
                }
            }
        }

        public int Rate
        {
            get { return (RATE); }
        }

        /// <summary>The sound of the last 30 ms, 0 to 1 (as MacMicrophone's)</summary>
        public float Level(int samples)
        {
            double sum = 0;
            int n;
            lock (_gate)
            {
                byte[] all = _pcm.GetBuffer();
                int end = (int)Math.Min(_pcm.Length, samples * 2L) & ~1;
                n = Math.Min(1024, end);
                for (int i = end - n; i < end; i += 2)
                {
                    double s = (short)(all[i] | (all[i + 1] << 8)) / 32768.0;
                    sum += s * s;
                }
            }
            return (n == 0 ? 0 : Mathf.Clamp01(((float)Math.Sqrt(sum / (n / 2)) - 0.006f) * 8f));
        }

        /// <summary>The recording's first `samples` as a WAV of their own, or null when they are only zeros (nothing heard)</summary>
        public byte[] Wav(int samples)
        {
            byte[] wav;
            int read;
            lock (_gate)
            {
                read = (int)Math.Min(_pcm.Length, samples * 2L) & ~1;
                wav = new byte[HEADER + read];
                Buffer.BlockCopy(_pcm.GetBuffer(), 0, wav, HEADER, read);
            }
            bool silent = true;
            for (int i = HEADER; i < wav.Length && silent; i++)
            {
                silent = wav[i] == 0;
            }
            if (silent)
            {
                return (null);
            }
            using (MemoryStream header = new MemoryStream(wav, 0, HEADER))
            using (BinaryWriter w = new BinaryWriter(header))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF"));
                w.Write(36 + read);
                w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16);
                w.Write((short)1);
                w.Write((short)1);
                w.Write(RATE);
                w.Write(RATE * 2);
                w.Write((short)2);
                w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data"));
                w.Write(read);
            }
            return (wav);
        }

        public void Stop()
        {
            _stop = true;
            if (s_current == this)
            {
                s_current = null;
            }
        }

        /// <summary>Stopped, and its last samples kept (a fraction of a second)</summary>
        public async Task Stopped()
        {
            Stop();
            for (int i = 0; i < 25 && (_status == "recording" || _status == ""); i++)
            {
                await Task.Delay(40);
            }
        }

        private static void StopCurrent()
        {
            s_current?.Stop();
        }
    }
}
