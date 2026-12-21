using System;
using System.Runtime.InteropServices;
using System.Threading;
using C = Vesper.Services.CoreAudioInterop;

namespace Vesper.Services
{
    public sealed class AudioVisualizerService : IDisposable
    {
        private const int FftSize = 1024;
        private readonly object _lock = new object();
        private readonly float[] _ring = new float[FftSize];
        private int _ringPos;
        private readonly float[] _window = new float[FftSize];
        private readonly float[] _real = new float[FftSize];
        private readonly float[] _imag = new float[FftSize];
        private readonly float[] _rawSpectrum = new float[FftSize / 2];

        private float[] _smoothedBands = new float[64];
        private float[] _peakBands = new float[64];
        private float _level;
        private float _runningPeak = 0.04f;
        private int _sampleRate = 48000;
        private volatile bool _running;
        private Thread _thread;
        private string _activeDeviceId = "";
        private double _idlePhase;
        private static readonly Guid KSDATAFORMAT_SUBTYPE_IEEE_FLOAT = new Guid("00000003-0000-0010-8000-00aa00389b71");

        public AudioVisualizerService()
        {
            for (int i = 0; i < FftSize; i++)
                _window[i] = 0.5f * (1f - (float)Math.Cos(2.0 * Math.PI * i / (FftSize - 1)));
        }

        public void Start()
        {
            if (_running) return;
            _running = true;
            _thread = new Thread(CaptureLoop);
            _thread.IsBackground = true;
            _thread.Name = "VesperAudioVis";
            _thread.Start();
        }

        public void Stop()
        {
            _running = false;
            Thread t = _thread;
            if (t != null && t.IsAlive)
            {
                try { t.Join(350); } catch { }
            }
            _thread = null;
        }

        public float CurrentLevel { get { return _level; } }

        public void SampleLevelAndBass(out float overallLevel, out float bassLevel)
        {
            int sr;
            int rp;
            float sumSq = 0f;
            float bassSq = 0f;
            int bassCount = 0;
            lock (_lock)
            {
                sr = _sampleRate;
                rp = _ringPos;
                for (int i = 0; i < 256; i++)
                {
                    float s = _ring[(rp - 256 + i + FftSize) % FftSize];
                    sumSq += s * s;
                }
            }
            // Also include light 1-pole low-pass bass energy estimate from recent ring tail
            float lp = 0f;
            float alpha = Math.Min(0.45f, 180.0f / Math.Max(8000, sr) * 6.28f);
            lock (_lock)
            {
                for (int i = 0; i < 256; i++)
                {
                    float s = _ring[(rp - 256 + i + FftSize) % FftSize];
                    lp += alpha * (s - lp);
                    bassSq += lp * lp;
                    bassCount++;
                }
            }
            overallLevel = (float)Math.Min(1.0, Math.Sqrt(sumSq / 256.0) * 6.0);
            bassLevel = bassCount > 0 ? (float)Math.Min(1.0, Math.Sqrt(bassSq / bassCount) * 11.0) : 0f;
            if (overallLevel < _level * 0.85f) overallLevel = _level * 0.85f;
        }

        public void SampleBands(float[] dest, float[] peaksDest, double sensitivity, double smoothing, bool autoGain, bool idleBreathe, out float overallLevel)
        {
            int count = dest.Length;
            if (count < 4) count = 4;

            float[] snapshot = new float[FftSize];
            int rp;
            int sr;
            lock (_lock)
            {
                rp = _ringPos;
                sr = _sampleRate;
                for (int i = 0; i < FftSize; i++)
                    snapshot[i] = _ring[(rp + i) % FftSize] * _window[i];
            }

            for (int i = 0; i < FftSize; i++)
            {
                _real[i] = snapshot[i];
                _imag[i] = 0f;
            }
            ComputeFft(_real, _imag, FftSize);

            int half = FftSize / 2;
            float frameMax = 0f;
            float sumSq = 0f;
            for (int i = 0; i < half; i++)
            {
                float mag = (float)Math.Sqrt(_real[i] * _real[i] + _imag[i] * _imag[i]) / (FftSize * 0.14f);
                _rawSpectrum[i] = mag;
                if (mag > frameMax) frameMax = mag;
                if (i >= 1 && i < 140) sumSq += mag * mag;
            }

            if (frameMax > _runningPeak)
                _runningPeak = _runningPeak * 0.50f + frameMax * 0.50f;
            else
                _runningPeak = Math.Max(0.014f, _runningPeak * 0.985f);

            if (_smoothedBands.Length != count)
            {
                _smoothedBands = new float[count];
                _peakBands = new float[count];
            }

            double minFreq = 32.0;
            double maxFreq = Math.Min(16000.0, sr * 0.46);
            double logMin = Math.Log(minFreq);
            double logMax = Math.Log(maxFreq);
            float smooth = (float)Math.Max(0.10, Math.Min(0.95, smoothing));
            float sens = (float)Math.Max(0.4, Math.Min(6.0, sensitivity));
            float normDenom = autoGain ? Math.Max(0.045f, _runningPeak * 0.62f) : 0.35f;

            _idlePhase += 0.035;
            bool isSilent = (frameMax < 0.0025f);

            float avgBand = 0f;
            for (int b = 0; b < count; b++)
            {
                float val;
                if (isSilent && idleBreathe)
                {
                    val = 0.045f + 0.032f * (float)(Math.Sin(_idlePhase + b * 0.32) * 0.5 + 0.5);
                }
                else
                {
                    double f0 = Math.Exp(logMin + (logMax - logMin) * b / count);
                    double f1 = Math.Exp(logMin + (logMax - logMin) * (b + 1) / count);
                    int idx0 = Math.Max(1, Math.Min(half - 1, (int)(f0 * FftSize / sr)));
                    int idx1 = Math.Max(idx0 + 1, Math.Min(half, (int)Math.Ceiling(f1 * FftSize / sr)));

                    float peak = 0f;
                    float avg = 0f;
                    for (int k = idx0; k < idx1; k++)
                    {
                        float v = _rawSpectrum[k];
                        if (v > peak) peak = v;
                        avg += v;
                    }
                    avg /= (idx1 - idx0);
                    val = peak * 0.72f + avg * 0.28f;

                    // Treble & presence boost so quiet melodies dance cleanly too
                    float tilt = 1.0f + (float)b / count * 1.65f;
                    val = (val * tilt * sens) / normDenom;
                    // Perceptual power curve lifts quiet detail dramatically while clamping peaks softly
                    val = (float)Math.Pow(Math.Max(0.0, val), 0.66);
                    val = val / (1.0f + val * 0.32f);
                    if (val > 1f) val = 1f;
                }

                float prev = _smoothedBands[b];
                float next = val > prev
                    ? prev + (val - prev) * (1f - smooth * 0.38f)
                    : prev * smooth + val * (1f - smooth);

                _smoothedBands[b] = next;
                if (next >= _peakBands[b])
                    _peakBands[b] = next;
                else
                    _peakBands[b] = Math.Max(next, _peakBands[b] - 0.016f);

                dest[b] = next;
                if (peaksDest != null && b < peaksDest.Length)
                    peaksDest[b] = _peakBands[b];
                avgBand += next;
            }

            float rmsLevel = (float)Math.Min(1.0, Math.Sqrt(sumSq / 139f) * sens * 2.2 / Math.Max(0.15f, normDenom * 2.0f));
            _level = rmsLevel > _level ? (_level * 0.30f + rmsLevel * 0.70f) : (_level * 0.85f + rmsLevel * 0.15f);
            overallLevel = Math.Max(_level, avgBand / count * 0.9f);
        }

        private void CaptureLoop()
        {
            while (_running)
            {
                C.IMMDeviceEnumerator enumerator = null;
                C.IMMDevice device = null;
                C.IAudioClient audioClient = null;
                C.IAudioCaptureClient captureClient = null;
                IntPtr mixFormatPtr = IntPtr.Zero;

                try
                {
                    enumerator = (C.IMMDeviceEnumerator)new C.MMDeviceEnumeratorCom();
                    int hr = enumerator.GetDefaultAudioEndpoint(C.eRender, C.eConsole, out device);
                    if (hr != 0 || device == null)
                    {
                        Thread.Sleep(900);
                        continue;
                    }

                    string currentId = "";
                    try { device.GetId(out currentId); } catch { }
                    _activeDeviceId = currentId ?? "";

                    object clientObj;
                    hr = device.Activate(C.IID_IAudioClient, C.CLSCTX_ALL, IntPtr.Zero, out clientObj);
                    if (hr != 0 || clientObj == null)
                    {
                        Thread.Sleep(900);
                        continue;
                    }
                    audioClient = (C.IAudioClient)clientObj;

                    hr = audioClient.GetMixFormat(out mixFormatPtr);
                    if (hr != 0 || mixFormatPtr == IntPtr.Zero)
                    {
                        Thread.Sleep(900);
                        continue;
                    }

                    C.WAVEFORMATEX wf = (C.WAVEFORMATEX)Marshal.PtrToStructure(mixFormatPtr, typeof(C.WAVEFORMATEX));
                    int channels = wf.nChannels > 0 ? wf.nChannels : 2;
                    int bits = wf.wBitsPerSample > 0 ? wf.wBitsPerSample : 32;
                    int blockAlign = wf.nBlockAlign > 0 ? wf.nBlockAlign : (channels * bits / 8);
                    bool isFloat = (wf.wFormatTag == 3);
                    if (wf.wFormatTag == 0xFFFE && wf.cbSize >= 22)
                    {
                        byte[] ext = new byte[16];
                        Marshal.Copy(new IntPtr(mixFormatPtr.ToInt64() + 24), ext, 0, 16);
                        Guid sub = new Guid(ext);
                        isFloat = (sub == KSDATAFORMAT_SUBTYPE_IEEE_FLOAT);
                    }

                    lock (_lock)
                    {
                        _sampleRate = wf.nSamplesPerSec > 8000 ? wf.nSamplesPerSec : 48000;
                    }

                    // 60 ms buffer
                    hr = audioClient.Initialize(C.AUDCLNT_SHAREMODE_SHARED, C.AUDCLNT_STREAMFLAGS_LOOPBACK, 600000, 0, mixFormatPtr, IntPtr.Zero);
                    if (hr != 0)
                    {
                        Thread.Sleep(900);
                        continue;
                    }

                    object capObj;
                    hr = audioClient.GetService(C.IID_IAudioCaptureClient, out capObj);
                    if (hr != 0 || capObj == null)
                    {
                        Thread.Sleep(900);
                        continue;
                    }
                    captureClient = (C.IAudioCaptureClient)capObj;

                    hr = audioClient.Start();
                    if (hr != 0)
                    {
                        Thread.Sleep(900);
                        continue;
                    }

                    byte[] scratch = new byte[65536];
                    int deviceCheckCounter = 0;

                    while (_running)
                    {
                        uint packetSize;
                        hr = captureClient.GetNextPacketSize(out packetSize);
                        if (hr != 0) break;

                        if (packetSize == 0)
                        {
                            Thread.Sleep(8);
                            deviceCheckCounter++;
                            if (deviceCheckCounter > 160)
                            {
                                deviceCheckCounter = 0;
                                if (DefaultDeviceChanged(enumerator, _activeDeviceId))
                                    break;
                            }
                            continue;
                        }

                        while (packetSize > 0 && _running)
                        {
                            IntPtr dataPtr;
                            uint framesRead;
                            int flags;
                            ulong devPos;
                            ulong qpcPos;

                            hr = captureClient.GetBuffer(out dataPtr, out framesRead, out flags, out devPos, out qpcPos);
                            if (hr != 0) break;

                            try
                            {
                                if (framesRead > 0)
                                {
                                    bool silent = (flags & C.AUDCLNT_BUFFERFLAGS_SILENT) != 0;
                                    int byteCount = (int)framesRead * blockAlign;
                                    if (!silent && byteCount > 0)
                                    {
                                        if (scratch.Length < byteCount)
                                            scratch = new byte[byteCount];
                                        Marshal.Copy(dataPtr, scratch, 0, byteCount);
                                        PushFrames(scratch, (int)framesRead, channels, bits, blockAlign, isFloat);
                                    }
                                    else
                                    {
                                        PushSilence((int)framesRead);
                                    }
                                }
                            }
                            finally
                            {
                                captureClient.ReleaseBuffer(framesRead);
                            }

                            hr = captureClient.GetNextPacketSize(out packetSize);
                            if (hr != 0) break;
                        }
                    }

                    try { audioClient.Stop(); } catch { }
                }
                catch
                {
                    Thread.Sleep(800);
                }
                finally
                {
                    if (mixFormatPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(mixFormatPtr);
                    if (captureClient != null) Marshal.ReleaseComObject(captureClient);
                    if (audioClient != null) Marshal.ReleaseComObject(audioClient);
                    if (device != null) Marshal.ReleaseComObject(device);
                    if (enumerator != null) Marshal.ReleaseComObject(enumerator);
                }
            }
        }

        private bool DefaultDeviceChanged(C.IMMDeviceEnumerator enumerator, string knownId)
        {
            C.IMMDevice d = null;
            try
            {
                if (enumerator.GetDefaultAudioEndpoint(C.eRender, C.eConsole, out d) == 0 && d != null)
                {
                    string id = "";
                    d.GetId(out id);
                    return !string.Equals(id ?? "", knownId ?? "", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { }
            finally
            {
                if (d != null) Marshal.ReleaseComObject(d);
            }
            return false;
        }

        private void PushFrames(byte[] buf, int frames, int channels, int bits, int blockAlign, bool isFloat)
        {
            lock (_lock)
            {
                int chRead = Math.Min(channels, 2);
                int bytesPerSample = bits / 8;
                for (int i = 0; i < frames; i++)
                {
                    int offset = i * blockAlign;
                    float sample = 0f;
                    if (isFloat && bytesPerSample == 4)
                    {
                        for (int c = 0; c < chRead; c++)
                            sample += BitConverter.ToSingle(buf, offset + c * 4);
                        sample /= chRead;
                    }
                    else if (bytesPerSample == 2)
                    {
                        for (int c = 0; c < chRead; c++)
                            sample += BitConverter.ToInt16(buf, offset + c * 2) / 32768f;
                        sample /= chRead;
                    }
                    else if (bytesPerSample == 3)
                    {
                        for (int c = 0; c < chRead; c++)
                        {
                            int o = offset + c * 3;
                            int v = (buf[o] << 8) | (buf[o + 1] << 16) | (buf[o + 2] << 24);
                            sample += v / 2147483648f;
                        }
                        sample /= chRead;
                    }
                    else if (bytesPerSample == 4)
                    {
                        for (int c = 0; c < chRead; c++)
                            sample += BitConverter.ToInt32(buf, offset + c * 4) / 2147483648f;
                        sample /= chRead;
                    }

                    _ring[_ringPos] = sample;
                    _ringPos = (_ringPos + 1) % FftSize;
                }
            }
        }

        private void PushSilence(int frames)
        {
            int n = Math.Min(frames, FftSize);
            lock (_lock)
            {
                for (int i = 0; i < n; i++)
                {
                    _ring[_ringPos] = 0f;
                    _ringPos = (_ringPos + 1) % FftSize;
                }
            }
        }

        private static void ComputeFft(float[] real, float[] imag, int n)
        {
            int j = 0;
            for (int i = 0; i < n; i++)
            {
                if (i < j)
                {
                    float tr = real[i]; real[i] = real[j]; real[j] = tr;
                    float ti = imag[i]; imag[i] = imag[j]; imag[j] = ti;
                }
                int m = n >> 1;
                while (m >= 1 && j >= m)
                {
                    j -= m;
                    m >>= 1;
                }
                j += m;
            }

            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2.0 * Math.PI / len;
                float wlenR = (float)Math.Cos(ang);
                float wlenI = (float)Math.Sin(ang);
                int half = len >> 1;

                for (int i = 0; i < n; i += len)
                {
                    float wr = 1f;
                    float wi = 0f;
                    for (int k = 0; k < half; k++)
                    {
                        int u = i + k;
                        int v = u + half;
                        float tr = real[v] * wr - imag[v] * wi;
                        float ti = real[v] * wi + imag[v] * wr;
                        real[v] = real[u] - tr;
                        imag[v] = imag[u] - ti;
                        real[u] += tr;
                        imag[u] += ti;
                        float nwr = wr * wlenR - wi * wlenI;
                        wi = wr * wlenI + wi * wlenR;
                        wr = nwr;
                    }
                }
            }
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
