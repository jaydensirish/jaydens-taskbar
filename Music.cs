using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NAudio.CoreAudioApi;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace JaydensTaskbar
{
    /// <summary>Spotify's now-playing info (Windows media controls) and the speaker level for the beat glow.</summary>
    public sealed class Music : IDisposable
    {
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        GlobalSystemMediaTransportControlsSessionManager manager;
        GlobalSystemMediaTransportControlsSession session;
        string sessionId;
        MMDeviceEnumerator devices;
        MMDevice speaker;
        DateTime speakerAt = DateTime.MinValue, pausedAt = DateTime.MinValue, positionAt;
        TimeSpan position, duration;

        public string Title { get; private set; } = "";
        public string Artist { get; private set; } = "";
        public ImageSource Art { get; private set; }
        public bool IsPlaying { get; private set; }

        /// <summary>Show the song: playing, or paused less than two minutes ago.</summary>
        public bool Visible => session != null && Title.Length > 0 && (IsPlaying || DateTime.UtcNow - pausedAt < TimeSpan.FromMinutes(2));

        public double Progress
        {
            get
            {
                if (duration <= TimeSpan.Zero) return 0;
                var p = position + (IsPlaying ? DateTime.UtcNow - positionAt : TimeSpan.Zero);
                return Math.Clamp(p / duration, 0, 1);
            }
        }

        public event Action Changed;       // UI thread
        public event Action TrackChanged;  // a new song started, UI thread

        public async void Start()
        {
            try
            {
                manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                manager.SessionsChanged += (_, _) => ui.BeginInvoke(new Action(Pick));
                Pick();
            }
            catch (Exception e) { Log.Error("Media controls unavailable", e); }
        }

        void Pick()
        {
            var s = manager?.GetSessions().FirstOrDefault(x => x.SourceAppUserModelId?.Contains("spotify", StringComparison.OrdinalIgnoreCase) == true);
            if (s?.SourceAppUserModelId == sessionId) return;
            if (session != null)
            {
                session.MediaPropertiesChanged -= OnMedia;
                session.PlaybackInfoChanged -= OnPlayback;
                session.TimelinePropertiesChanged -= OnTimeline;
            }
            session = s;
            sessionId = s?.SourceAppUserModelId;
            if (session == null)
            {
                Title = Artist = "";
                IsPlaying = false;
                Changed?.Invoke();
                return;
            }
            session.MediaPropertiesChanged += OnMedia;
            session.PlaybackInfoChanged += OnPlayback;
            session.TimelinePropertiesChanged += OnTimeline;
            ReadMedia();
            ReadPlayback();
        }

        void OnMedia(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) => ui.BeginInvoke(new Action(ReadMedia));
        void OnPlayback(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e) => ui.BeginInvoke(new Action(ReadPlayback));
        void OnTimeline(GlobalSystemMediaTransportControlsSession s, TimelinePropertiesChangedEventArgs e) => ui.BeginInvoke(new Action(ReadTimeline));

        async void ReadMedia()
        {
            var s = session;
            if (s == null) return;
            try
            {
                var p = await s.TryGetMediaPropertiesAsync();
                if (s != session || p == null) return;
                bool newTrack = (p.Title ?? "") != Title;
                Title = p.Title ?? "";
                Artist = p.Artist ?? "";
                Art = p.Thumbnail != null ? await LoadArt(p.Thumbnail) : null;
                Changed?.Invoke();
                if (newTrack && Title.Length > 0) TrackChanged?.Invoke();
            }
            catch (Exception e) { Log.Error("Reading song info failed", e); }
        }

        static async Task<ImageSource> LoadArt(IRandomAccessStreamReference r)
        {
            using var ws = await r.OpenReadAsync();
            using var stream = ws.AsStreamForRead();
            var mem = new MemoryStream();
            await stream.CopyToAsync(mem);
            mem.Position = 0;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 96;
            bmp.StreamSource = mem;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }

        void ReadPlayback()
        {
            try
            {
                bool playing = session?.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                if (IsPlaying && !playing) pausedAt = DateTime.UtcNow;
                IsPlaying = playing;
                ReadTimeline();
            }
            catch (Exception e) { Log.Error("Reading playback failed", e); }
        }

        void ReadTimeline()
        {
            try
            {
                var t = session?.GetTimelineProperties();
                if (t != null)
                {
                    duration = t.EndTime - t.StartTime;
                    position = t.Position;
                    positionAt = t.LastUpdatedTime.UtcDateTime;
                }
                Changed?.Invoke();
            }
            catch (Exception e) { Log.Error("Reading timeline failed", e); }
        }

        public void PlayPause() => Send(s => s.TryTogglePlayPauseAsync().AsTask());
        public void Next() => Send(s => s.TrySkipNextAsync().AsTask());
        public void Previous() => Send(s => s.TrySkipPreviousAsync().AsTask());
        public void Seek(double fraction) => Send(s => s.TryChangePlaybackPositionAsync((long)(duration.Ticks * fraction)).AsTask());

        async void Send(Func<GlobalSystemMediaTransportControlsSession, Task<bool>> command)
        {
            try { if (session != null) await command(session); }
            catch (Exception e) { Log.Error("Media command failed", e); }
        }

        /// <summary>Speaker level 0..1 of the default output (whatever is playing).</summary>
        public float Peak()
        {
            Speaker();
            try { return speaker?.AudioMeterInformation.MasterPeakValue ?? 0; }
            catch (Exception) { speaker = null; return 0; }
        }

        public (float level, bool muted) Volume()
        {
            Speaker();
            try { return speaker == null ? (0, true) : (speaker.AudioEndpointVolume.MasterVolumeLevelScalar, speaker.AudioEndpointVolume.Mute); }
            catch (Exception) { speaker = null; return (0, true); }
        }

        // re-read the default device every few seconds so switching to AirPods is picked up
        void Speaker()
        {
            if (DateTime.UtcNow - speakerAt < TimeSpan.FromSeconds(4)) return;
            speakerAt = DateTime.UtcNow;
            try
            {
                devices ??= new MMDeviceEnumerator();
                var next = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                speaker?.Dispose();
                speaker = next;
            }
            catch (Exception) { speaker = null; }
        }

        public void Dispose()
        {
            speaker?.Dispose();
            devices?.Dispose();
        }
    }
}
