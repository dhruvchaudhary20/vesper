using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vesper.Models;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Vesper.Services
{
    public sealed class MediaService : IDisposable
    {
        private readonly object _lock = new object();
        private readonly HttpClient _http;
        private readonly Dictionary<string, List<LyricLine>> _lyricsMemoryCache = new Dictionary<string, List<LyricLine>>();
        private readonly List<string> _lyricsCacheOrder = new List<string>();
        private readonly HashSet<string> _lyricsInFlight = new HashSet<string>();

        private GlobalSystemMediaTransportControlsSessionManager _manager;
        private Timer _pollTimer;
        private MediaSnapshot _current = new MediaSnapshot();
        private string _lastArtTrackKey = "";
        private ImageSource _cachedArt;
        private Color _cachedDominantColor;
        private bool _cachedHasDominant;
        private bool _fetchLyrics = true;
        private volatile bool _disposed;
        private int _polling;

        public event Action<MediaSnapshot> SnapshotUpdated;

        public bool FetchLyricsEnabled
        {
            get { return _fetchLyrics; }
            set { _fetchLyrics = value; }
        }

        public MediaSnapshot Current
        {
            get { lock (_lock) { return _current; } }
        }

        public MediaService()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            }
            catch { }
            _http = new HttpClient();
            _http.Timeout = TimeSpan.FromSeconds(8);
            try
            {
                _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Vesper-Windows/1.0");
            }
            catch { }
        }

        private static Task<T> AwaitOp<T>(IAsyncOperation<T> op)
        {
            TaskCompletionSource<T> tcs = new TaskCompletionSource<T>();
            op.Completed = delegate(IAsyncOperation<T> asyncInfo, AsyncStatus status)
            {
                try
                {
                    if (status == AsyncStatus.Completed)
                        tcs.TrySetResult(asyncInfo.GetResults());
                    else if (status == AsyncStatus.Canceled)
                        tcs.TrySetCanceled();
                    else
                        tcs.TrySetException(asyncInfo.ErrorCode ?? new Exception("WinRT operation failed"));
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            };
            return tcs.Task;
        }

        public void Start()
        {
            Task.Run(new Action(InitAndPollAsync));
        }

        private async void InitAndPollAsync()
        {
            try
            {
                _manager = await AwaitOp(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            }
            catch
            {
                _manager = null;
            }

            if (_disposed) return;
            _pollTimer = new Timer(PollCallback, null, 0, 900);
        }

        private void PollCallback(object state)
        {
            if (_disposed) return;
            if (Interlocked.Exchange(ref _polling, 1) == 1) return;
            Task.Run(new Action(PollOnceAsync));
        }

        private async void PollOnceAsync()
        {
            try
            {
                if (_manager == null)
                {
                    try
                    {
                        _manager = await AwaitOp(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
                    }
                    catch { }
                    if (_manager == null)
                    {
                        Publish(new MediaSnapshot { HasSession = false });
                        return;
                    }
                }

                GlobalSystemMediaTransportControlsSession session = _manager.GetCurrentSession();
                if (session == null)
                {
                    Publish(new MediaSnapshot { HasSession = false });
                    return;
                }

                GlobalSystemMediaTransportControlsSessionMediaProperties props = null;
                try
                {
                    props = await AwaitOp(session.TryGetMediaPropertiesAsync());
                }
                catch { }

                GlobalSystemMediaTransportControlsSessionPlaybackInfo playback = null;
                try { playback = session.GetPlaybackInfo(); } catch { }

                GlobalSystemMediaTransportControlsSessionTimelineProperties timeline = null;
                try { timeline = session.GetTimelineProperties(); } catch { }

                string title = (props != null && props.Title != null) ? props.Title.Trim() : "";
                string artist = (props != null && props.Artist != null) ? props.Artist.Trim() : "";
                string album = (props != null && props.AlbumTitle != null) ? props.AlbumTitle.Trim() : "";
                string source = CleanAppName(session.SourceAppUserModelId);
                string trackKey = (title + "|" + artist).ToLowerInvariant();

                bool isPlaying = playback != null && playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

                TimeSpan pos = TimeSpan.Zero;
                TimeSpan dur = TimeSpan.Zero;
                DateTime posUpdated = DateTime.UtcNow;
                if (timeline != null)
                {
                    pos = timeline.Position;
                    dur = timeline.EndTime - timeline.StartTime;
                    if (dur < TimeSpan.Zero) dur = TimeSpan.Zero;
                    DateTimeOffset lut = timeline.LastUpdatedTime;
                    if (lut.Year > 2000)
                        posUpdated = lut.UtcDateTime;
                }

                ImageSource art = _cachedArt;
                Color dom = _cachedDominantColor;
                bool hasDom = _cachedHasDominant;

                if (trackKey != _lastArtTrackKey)
                {
                    _lastArtTrackKey = trackKey;
                    art = null;
                    hasDom = false;
                    if (props != null && props.Thumbnail != null)
                    {
                        try
                        {
                            byte[] imgBytes = await ReadStreamBytesAsync(props.Thumbnail);
                            if (imgBytes != null && imgBytes.Length > 0)
                            {
                                art = DecodeImage(imgBytes, out dom, out hasDom);
                            }
                        }
                        catch { }
                    }
                    _cachedArt = art;
                    _cachedDominantColor = dom;
                    _cachedHasDominant = hasDom;
                }

                List<LyricLine> synced = null;
                bool lyricsLoading = false;
                string lyricsStatus = "";
                if (_fetchLyrics && !string.IsNullOrEmpty(title))
                {
                    lock (_lock)
                    {
                        List<LyricLine> cached;
                        if (_lyricsMemoryCache.TryGetValue(trackKey, out cached))
                        {
                            synced = cached;
                            lyricsStatus = (cached != null && cached.Count > 0) ? "" : "No synced lyrics found";
                        }
                        else if (_lyricsInFlight.Contains(trackKey))
                        {
                            lyricsLoading = true;
                            lyricsStatus = "Fetching synced lyrics...";
                        }
                        else
                        {
                            _lyricsInFlight.Add(trackKey);
                            lyricsLoading = true;
                            lyricsStatus = "Fetching synced lyrics...";
                            string tCopy = title;
                            string aCopy = artist;
                            string kCopy = trackKey;
                            double dSec = dur.TotalSeconds;
                            Task _bgLyrics = Task.Run(new Action(delegate { FetchLyricsAsync(kCopy, tCopy, aCopy, dSec); }));
                        }
                    }
                }

                MediaSnapshot snap = new MediaSnapshot
                {
                    HasSession = !string.IsNullOrEmpty(title) || !string.IsNullOrEmpty(artist) || isPlaying,
                    IsPlaying = isPlaying,
                    Title = string.IsNullOrEmpty(title) ? "Untitled" : title,
                    Artist = artist,
                    Album = album,
                    SourceApp = source,
                    Position = pos,
                    Duration = dur,
                    PositionUpdatedUtc = posUpdated,
                    Thumbnail = art,
                    DominantColor = dom,
                    HasDominantColor = hasDom,
                    TrackKey = trackKey,
                    SyncedLyrics = synced,
                    LyricsLoading = lyricsLoading,
                    LyricsStatus = lyricsStatus
                };

                Publish(snap);
            }
            catch
            {
                // Ignore transient SMTC errors
            }
            finally
            {
                Interlocked.Exchange(ref _polling, 0);
            }
        }

        private async Task<byte[]> ReadStreamBytesAsync(IRandomAccessStreamReference streamRef)
        {
            IRandomAccessStreamWithContentType stream = await AwaitOp(streamRef.OpenReadAsync());
            try
            {
                uint size = (uint)Math.Min(stream.Size, 8 * 1024 * 1024);
                if (size == 0) return null;
                DataReader reader = new DataReader(stream.GetInputStreamAt(0));
                try
                {
                    await AwaitOp<uint>(reader.LoadAsync(size));
                    byte[] bytes = new byte[size];
                    reader.ReadBytes(bytes);
                    return bytes;
                }
                finally
                {
                    reader.Dispose();
                }
            }
            finally
            {
                stream.Dispose();
            }
        }

        private static BitmapImage DecodeImage(byte[] bytes, out Color dominant, out bool hasDom)
        {
            dominant = Color.FromRgb(196, 155, 99);
            hasDom = false;

            BitmapImage bi = new BitmapImage();
            using (MemoryStream ms = new MemoryStream(bytes))
            {
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.DecodePixelWidth = 360;
                bi.StreamSource = ms;
                bi.EndInit();
            }
            bi.Freeze();

            try
            {
                // Sample a small resized version for calm, muted accent extraction
                TransformedBitmap tiny = new TransformedBitmap(bi, new ScaleTransform(16.0 / Math.Max(1, bi.PixelWidth), 16.0 / Math.Max(1, bi.PixelHeight)));
                FormatConvertedBitmap bgra = new FormatConvertedBitmap(tiny, PixelFormats.Bgra32, null, 0);
                int w = bgra.PixelWidth;
                int h = bgra.PixelHeight;
                byte[] px = new byte[w * h * 4];
                bgra.CopyPixels(px, w * 4, 0);

                double sr = 0, sg = 0, sb = 0, weightSum = 0;
                for (int i = 0; i < px.Length; i += 4)
                {
                    double b = px[i];
                    double g = px[i + 1];
                    double r = px[i + 2];
                    double max = Math.Max(r, Math.Max(g, b));
                    double min = Math.Min(r, Math.Min(g, b));
                    double sat = max > 0 ? (max - min) / max : 0;
                    double luma = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
                    double weight = (sat + 0.15) * (luma > 0.12 && luma < 0.88 ? 1.0 : 0.25);
                    sr += r * weight;
                    sg += g * weight;
                    sb += b * weight;
                    weightSum += weight;
                }

                if (weightSum > 0)
                {
                    double dr = sr / weightSum;
                    double dg = sg / weightSum;
                    double db = sb / weightSum;
                    // Desaturate gently & keep readable without glare
                    double mid = (dr + dg + db) / 3.0;
                    dr = dr * 0.65 + mid * 0.35;
                    dg = dg * 0.65 + mid * 0.35;
                    db = db * 0.65 + mid * 0.35;
                    double scale = 1.0;
                    double mx = Math.Max(dr, Math.Max(dg, db));
                    if (mx > 185) scale = 185.0 / mx;
                    if (mx > 10 && mx < 120) scale = 120.0 / mx;
                    dominant = Color.FromRgb(
                        (byte)Math.Max(0, Math.Min(255, dr * scale)),
                        (byte)Math.Max(0, Math.Min(255, dg * scale)),
                        (byte)Math.Max(0, Math.Min(255, db * scale)));
                    hasDom = true;
                }
            }
            catch { }

            return bi;
        }

        private async void FetchLyricsAsync(string trackKey, string title, string artist, double durationSec)
        {
            List<LyricLine> parsed = null;
            try
            {
                string cleanTitle = CleanTrackTitle(title);
                string url = "https://lrclib.net/api/get?track_name=" + Uri.EscapeDataString(cleanTitle)
                           + "&artist_name=" + Uri.EscapeDataString(artist ?? "");
                if (durationSec > 10 && durationSec < 1800)
                    url += "&duration=" + ((int)Math.Round(durationSec));

                HttpResponseMessage resp = await _http.GetAsync(url);
                if (resp.IsSuccessStatusCode)
                {
                    string json = await resp.Content.ReadAsStringAsync();
                    parsed = ExtractSyncedLyricsFromObject(json);
                }

                if (parsed == null || parsed.Count == 0)
                {
                    string q = (cleanTitle + " " + (artist ?? "")).Trim();
                    string searchUrl = "https://lrclib.net/api/search?q=" + Uri.EscapeDataString(q);
                    HttpResponseMessage sresp = await _http.GetAsync(searchUrl);
                    if (sresp.IsSuccessStatusCode)
                    {
                        string sjson = await sresp.Content.ReadAsStringAsync();
                        parsed = ExtractSyncedLyricsFromArray(sjson);
                    }
                }
            }
            catch { }

            lock (_lock)
            {
                _lyricsInFlight.Remove(trackKey);
                if (_lyricsCacheOrder.Count >= 30)
                {
                    string oldest = _lyricsCacheOrder[0];
                    _lyricsCacheOrder.RemoveAt(0);
                    _lyricsMemoryCache.Remove(oldest);
                }
                _lyricsMemoryCache[trackKey] = parsed ?? new List<LyricLine>();
                _lyricsCacheOrder.Remove(trackKey);
                _lyricsCacheOrder.Add(trackKey);
            }
        }

        private static string CleanTrackTitle(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = Regex.Replace(raw, @"\s*[\(\[]\s*(official|lyric|audio|video|hd|4k|mv|remaster(?:ed)?|visualizer)[^\)\]]*[\)\]]", "", RegexOptions.IgnoreCase);
            return s.Trim();
        }

        private static List<LyricLine> ExtractSyncedLyricsFromObject(string json)
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> obj = ser.Deserialize<Dictionary<string, object>>(json);
                if (obj != null && obj.ContainsKey("syncedLyrics") && obj["syncedLyrics"] is string)
                    return ParseLrc((string)obj["syncedLyrics"]);
            }
            catch { }
            return null;
        }

        private static List<LyricLine> ExtractSyncedLyricsFromArray(string json)
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                IList arr = ser.Deserialize<object>(json) as IList;
                if (arr != null)
                {
                    for (int i = 0; i < arr.Count; i++)
                    {
                        Dictionary<string, object> obj = arr[i] as Dictionary<string, object>;
                        if (obj != null && obj.ContainsKey("syncedLyrics") && obj["syncedLyrics"] is string)
                        {
                            List<LyricLine> lines = ParseLrc((string)obj["syncedLyrics"]);
                            if (lines != null && lines.Count > 0) return lines;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static List<LyricLine> ParseLrc(string lrc)
        {
            List<LyricLine> list = new List<LyricLine>();
            if (string.IsNullOrEmpty(lrc)) return list;

            Regex rx = new Regex(@"^\[(\d{1,2}):(\d{2})(?:[\.:](\d{1,3}))?\]\s*(.*)$");
            string[] lines = lrc.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                Match m = rx.Match(lines[i].Trim());
                if (!m.Success) continue;
                int min = int.Parse(m.Groups[1].Value);
                int sec = int.Parse(m.Groups[2].Value);
                int ms = 0;
                if (m.Groups[3].Success)
                {
                    string f = m.Groups[3].Value;
                    if (f.Length == 1) ms = int.Parse(f) * 100;
                    else if (f.Length == 2) ms = int.Parse(f) * 10;
                    else ms = int.Parse(f.Substring(0, 3));
                }
                string text = m.Groups[4].Value.Trim();
                if (text.Length == 0) text = "· · ·";
                list.Add(new LyricLine
                {
                    Time = new TimeSpan(0, 0, min, sec, ms),
                    Text = text
                });
            }
            list.Sort(delegate(LyricLine a, LyricLine b) { return a.Time.CompareTo(b.Time); });
            return list;
        }

        private static string CleanAppName(string aumid)
        {
            if (string.IsNullOrEmpty(aumid)) return "";
            string s = aumid;
            int bang = s.IndexOf('!');
            if (bang > 0) s = s.Substring(0, bang);
            int dot = s.LastIndexOf('.');
            if (dot >= 0 && dot < s.Length - 1) s = s.Substring(dot + 1);
            if (s.EndsWith("exe", StringComparison.OrdinalIgnoreCase) && s.Length > 4)
                s = s.Substring(0, s.Length - 3).TrimEnd('.');
            if (s.Equals("SpotifyAB", StringComparison.OrdinalIgnoreCase)) return "Spotify";
            if (s.Length > 22) s = s.Substring(0, 22);
            return s;
        }

        private void Publish(MediaSnapshot snap)
        {
            lock (_lock) { _current = snap; }
            Action<MediaSnapshot> handler = SnapshotUpdated;
            if (handler != null) handler(snap);
        }

        public void TogglePlayPause()
        {
            Task.Run(async delegate
            {
                try
                {
                    if (_manager == null) return;
                    GlobalSystemMediaTransportControlsSession s = _manager.GetCurrentSession();
                    if (s != null) await AwaitOp(s.TryTogglePlayPauseAsync());
                }
                catch { }
            });
        }

        public void SkipNext()
        {
            Task.Run(async delegate
            {
                try
                {
                    if (_manager == null) return;
                    GlobalSystemMediaTransportControlsSession s = _manager.GetCurrentSession();
                    if (s != null) await AwaitOp(s.TrySkipNextAsync());
                }
                catch { }
            });
        }

        public void SkipPrevious()
        {
            Task.Run(async delegate
            {
                try
                {
                    if (_manager == null) return;
                    GlobalSystemMediaTransportControlsSession s = _manager.GetCurrentSession();
                    if (s != null) await AwaitOp(s.TrySkipPreviousAsync());
                }
                catch { }
            });
        }

        public void Dispose()
        {
            _disposed = true;
            if (_pollTimer != null) _pollTimer.Dispose();
            try { _http.Dispose(); } catch { }
        }
    }
}
