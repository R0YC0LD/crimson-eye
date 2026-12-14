using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;
using MediaSession = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using MediaSessions = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using PlaybackStatus = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace CrimsonEye {
// Bir kez doldurulur, sonra değişmez; çizim iş parçacığı kilitsiz okur.
public sealed class MediaTrack {
    public string Title, Artist;
    public long Revision;
    public bool Playing;
    public double Position, Duration, Rate = 1;
    public long Stamp = Stopwatch.GetTimestamp();
    public float[] Color;

    // Süre bilinmiyorsa -1.
    public float Progress {
        get {
            if (Duration <= 0) return -1;
            double passed = Playing ? (Stopwatch.GetTimestamp() - Stamp) / (double)Stopwatch.Frequency * Rate : 0;
            return (float)Math.Max(0, Math.Min(1, (Position + passed) / Duration));
        }
    }
}

// Çalan parçayı Windows medya oturumundan okur; Spotify hesabına giriş gerekmez.
// Değişiklikler olayla gelir, seyrek yoklama kaçan olaylara karşı emniyettir.
public sealed class SpotifyMedia : IDisposable {
    const int PollMilliseconds = 10000, SettleMilliseconds = 1200, RetryMilliseconds = 5000, SettleReads = 3;

    readonly AutoResetEvent changed = new AutoResetEvent(false);
    readonly Thread worker;
    readonly TypedEventHandler<MediaSession, MediaPropertiesChangedEventArgs> propertiesChanged;
    readonly TypedEventHandler<MediaSession, PlaybackInfoChangedEventArgs> playbackChanged;
    readonly TypedEventHandler<MediaSession, TimelinePropertiesChangedEventArgs> timelineChanged;
    readonly TypedEventHandler<MediaSessions, SessionsChangedEventArgs> sessionsChanged;
    volatile bool stopping, active, anyPlayer, coverStale;
    volatile MediaTrack current;
    volatile string status = "Spotify bekleniyor";
    MediaSessions manager;
    MediaSession selected;
    long revision;
    int settle;
    DateTimeOffset reported;

    public string Status { get { return status; } }
    public MediaTrack Track { get { return current; } }

    public SpotifyMedia() {
        propertiesChanged = (s, e) => { coverStale = true; Wake(); };
        playbackChanged = (s, e) => Wake();
        timelineChanged = (s, e) => Wake();
        sessionsChanged = (s, e) => Wake();
        worker = new Thread(Run, 512 * 1024) { IsBackground = true, Name = "Spotify bilgisi" };
        worker.SetApartmentState(ApartmentState.MTA);
        worker.Start();
    }

    public void SetActive(bool value, bool otherPlayers) {
        if (active == value && anyPlayer == otherPlayers) return;
        active = value;
        anyPlayer = otherPlayers;
        Wake();
    }

    void Wake() { try { if (!stopping) changed.Set(); } catch (ObjectDisposedException) { } }

    T Finish<T>(IAsyncOperation<T> operation) {
        var info = (IAsyncInfo)operation;
        for (int waited = 0; info.Status == AsyncStatus.Started; waited += 10) {
            if (stopping || waited > 5000) { info.Cancel(); throw new TimeoutException("Medya oturumu yanıt vermedi"); }
            Thread.Sleep(10);
        }
        if (info.Status != AsyncStatus.Completed) throw info.ErrorCode ?? new OperationCanceledException();
        try { return operation.GetResults(); } finally { info.Close(); }
    }

    void Select(MediaSession session) {
        if (session != null && selected != null && session.SourceAppUserModelId == selected.SourceAppUserModelId && ReferenceEquals(session, selected)) return;
        if (selected != null) try {
            selected.MediaPropertiesChanged -= propertiesChanged;
            selected.PlaybackInfoChanged -= playbackChanged;
            selected.TimelinePropertiesChanged -= timelineChanged;
        } catch (Exception) { }
        selected = session;
        if (session == null) return;
        session.MediaPropertiesChanged += propertiesChanged;
        session.PlaybackInfoChanged += playbackChanged;
        session.TimelinePropertiesChanged += timelineChanged;
    }

    // Öncelik: çalan Spotify, çalan başka oynatıcı, duraklatılmış Spotify.
    MediaSession FindSession() {
        MediaSession playing = null, paused = null;
        foreach (MediaSession session in manager.GetSessions()) {
            bool spotify = session.SourceAppUserModelId.IndexOf("spotify", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!spotify && !anyPlayer) continue;
            if (session.GetPlaybackInfo().PlaybackStatus == PlaybackStatus.Playing) { if (spotify) return session; if (playing == null) playing = session; }
            else if (spotify || paused == null) paused = session;
        }
        return playing ?? paused;
    }

    void Refresh() {
        if (manager == null) {
            manager = Finish(MediaSessions.RequestAsync());
            manager.SessionsChanged += sessionsChanged;
        }
        Select(FindSession());
        if (selected == null) { current = null; status = "Spotify'da bir parça açın"; return; }
        var properties = Finish(selected.TryGetMediaPropertiesAsync());
        string title = Clean(properties.Title), artist = Clean(properties.Artist);
        if (title.Length == 0) { current = null; status = "Parça bilgisi bekleniyor"; return; }

        MediaTrack old = current;
        bool same = old != null && old.Title == title && old.Artist == artist;
        if (!same) { coverStale = true; settle = SettleReads; }
        var track = new MediaTrack { Title = title, Artist = artist, Revision = same ? old.Revision : ++revision, Color = old == null ? null : old.Color };
        var playback = selected.GetPlaybackInfo();
        track.Playing = playback.PlaybackStatus == PlaybackStatus.Playing;
        track.Rate = playback.PlaybackRate ?? 1;
        ReadTimeline(track, same ? old : null);
        if (coverStale) { coverStale = false; track.Color = CoverColor(properties.Thumbnail) ?? (same ? track.Color : null); }
        current = track;
        status = track.Playing ? "Çalıyor" : "Duraklatıldı";
    }

    void ReadTimeline(MediaTrack track, MediaTrack old) {
        var timeline = selected.GetTimelineProperties();
        track.Duration = (timeline.EndTime - timeline.StartTime).TotalSeconds;
        bool fresh = timeline.LastUpdatedTime != reported;
        reported = timeline.LastUpdatedTime;
        // Yeni konum bildirilmediyse kendi sayacımız sürer; duraklama süresi böylece sayılmaz.
        if (!fresh && old != null && old.Duration == track.Duration) { track.Position = Math.Max(0, old.Progress) * track.Duration; return; }
        track.Position = (timeline.Position - timeline.StartTime).TotalSeconds;
        double age = (DateTimeOffset.UtcNow - reported).TotalSeconds;
        if (track.Playing && age > 0 && age < track.Duration) track.Position += age * track.Rate;
    }

    float[] CoverColor(IRandomAccessStreamReference cover) {
        if (cover == null) return null;
        try {
            using (var stream = Finish(cover.OpenReadAsync())) {
                if (stream.Size == 0 || stream.Size > 8 << 20) return null;
                using (var reader = new DataReader(stream.GetInputStreamAt(0))) {
                    var bytes = new byte[Finish(reader.LoadAsync((uint)stream.Size))];
                    reader.ReadBytes(bytes);
                    using (var memory = new MemoryStream(bytes))
                    using (var image = new Bitmap(memory)) return Dominant(image);
                }
            }
        } catch (Exception e) { Program.Log("Kapak rengi okunamadı: " + e.Message); return null; }
    }

    // Kapağın en baskın canlı tonu; gri kapaklarda soluk gümüş.
    public static float[] Dominant(Image image) {
        const int side = 32, bins = 24;
        var weight = new float[bins];
        var sum = new float[bins, 3];
        using (var small = new Bitmap(side, side)) {
            using (Graphics g = Graphics.FromImage(small)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(image, 0, 0, side, side); }
            for (int y = 0; y < side; y++)
                for (int x = 0; x < side; x++) {
                    Color c = small.GetPixel(x, y);
                    float high = Math.Max(c.R, Math.Max(c.G, c.B)) / 255f, low = Math.Min(c.R, Math.Min(c.G, c.B)) / 255f;
                    float vivid = high < .12f ? 0 : (high - low) / high * (high - low);
                    int bin = (int)(c.GetHue() / 360 * bins) % bins;
                    weight[bin] += vivid;
                    sum[bin, 0] += c.R * vivid; sum[bin, 1] += c.G * vivid; sum[bin, 2] += c.B * vivid;
                }
        }
        int best = 0;
        for (int i = 1; i < bins; i++) if (weight[i] > weight[best]) best = i;
        if (weight[best] < side * side * .004f) return new[]{.72f, .70f, .72f};
        float r = sum[best, 0], green = sum[best, 1], b = sum[best, 2], top = Math.Max(r, Math.Max(green, b)), bottom = Math.Min(r, Math.Min(green, b));
        // Ton korunur, doygunluk gözde okunacak kadar yükseltilir.
        float spread = Math.Max(.62f, (top - bottom) / top) / Math.Max(.001f, (top - bottom) / top);
        return new[]{1 - (1 - r / top) * spread, 1 - (1 - green / top) * spread, 1 - (1 - b / top) * spread};
    }

    static string Clean(string value) { return (value ?? "").Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim(); }

    void Disconnect() {
        Select(null);
        if (manager != null) try { manager.SessionsChanged -= sessionsChanged; } catch (Exception) { }
        manager = null;
    }

    void Run() {
        while (!stopping) {
            if (!active) { changed.WaitOne(); continue; }
            int wait = PollMilliseconds;
            try {
                Refresh();
                // Spotify yeni parçada kapağı ve süreyi adından biraz sonra bildirir.
                if (settle > 0) { settle--; coverStale = true; wait = SettleMilliseconds; }
            } catch (Exception e) {
                if (stopping) break;
                status = "Medya bağlantısı yeniden deneniyor";
                Program.Log("Spotify: " + e.GetType().Name + " " + e.Message);
                Disconnect();
                wait = RetryMilliseconds;
            }
            changed.WaitOne(wait);
        }
        Disconnect();
    }

    public void Dispose() {
        if (stopping) return;
        stopping = true;
        changed.Set();
        if (worker.Join(3000)) changed.Dispose();
    }
}
}
