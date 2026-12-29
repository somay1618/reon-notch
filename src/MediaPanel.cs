using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace ReonNotch
{
    /// <summary>Native Windows media session and render-endpoint mixer. No playback source is created.</summary>
    public static class MediaPanel
    {
        public static FrameworkElement Create() => new View();

        private static Brush Color(string value) => new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString(value)!);
        private static readonly Brush Text = Color("#F0F1F4"), Muted = Color("#A0A4AD"), Card = Color("#262930"), ButtonBg = Color("#353944"), Accent = Color("#91C8BD");

        private sealed class View : StackPanel
        {
            private readonly TextBlock title = Label(Localizer.T("No active media", "Tidak ada media aktif"), 17, true);
            private readonly TextBlock artist = Label(Localizer.T("Play music or video in another app", "Putar musik atau video dari aplikasi lain"), 12);
            private readonly TextBlock app = Label(Localizer.T("Windows media session", "Sesi media Windows"), 10);
            private readonly TextBlock time = Label("— / —", 11);
            private readonly TextBlock status = Label("", 11);
            private readonly TextBlock mixerStatus = Label("", 11);
            private readonly TextBlock percent = Label("—", 11);
            private readonly Image cover = new() { Stretch = Stretch.UniformToFill };
            private readonly TextBlock coverFallback = Label("♪", 29, true);
            private readonly ProgressBar progress = new() { Height = 5, Minimum = 0, Maximum = 1, Foreground = Accent, Background = ButtonBg, IsHitTestVisible = false };
            private readonly ProgressBar peak = new() { Height = 4, Minimum = 0, Maximum = 1, Foreground = Accent, Background = ButtonBg, IsHitTestVisible = false };
            private readonly Slider master = new() { Minimum = 0, Maximum = 1, TickFrequency = .05, SmallChange = .02, LargeChange = .1 };
            private readonly Button previous = MakeButton("⏮"), play = MakeButton("▶"), next = MakeButton("⏭"), mute = MakeButton(Localizer.T("Mute", "Bisukan"));
            private readonly StackPanel sessionsPanel = new() { Orientation = Orientation.Vertical };
            private readonly Dictionary<string, (Slider slider, TextBlock value)> sliders = new();
            private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(750) };
            private GlobalSystemMediaTransportControlsSessionManager? manager;
            private GlobalSystemMediaTransportControlsSession? session;
            private bool busy, sync, loaded, masterAvailable, muted;
            private string artKey = "", sessionKey = "";
            private int tick, generation;
            private DateTimeOffset retryAt;

            public View()
            {
                Orientation = Orientation.Vertical;
                Margin = new Thickness(8);
                Children.Add(new TextBlock { Text = Localizer.T("NOW PLAYING", "SEDANG DIPUTAR"), Foreground = Accent, FontSize = 10, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 7) });
                var header = new Grid();
                header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
                header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var tile = new Grid();
                var bg = new Border { CornerRadius = new CornerRadius(9), Background = Card, Width = 60, Height = 60, ClipToBounds = true };
                bg.Child = tile;
                coverFallback.HorizontalAlignment = HorizontalAlignment.Center; coverFallback.VerticalAlignment = VerticalAlignment.Center;
                tile.Children.Add(coverFallback); tile.Children.Add(cover); cover.Visibility = Visibility.Collapsed;
                header.Children.Add(bg);
                var info = new StackPanel { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                title.TextTrimming = TextTrimming.CharacterEllipsis; artist.TextWrapping = TextWrapping.Wrap; app.TextTrimming = TextTrimming.CharacterEllipsis;
                info.Children.Add(title); info.Children.Add(artist); info.Children.Add(app); Grid.SetColumn(info, 1); header.Children.Add(info);
                Children.Add(header);
                progress.Margin = new Thickness(0, 9, 0, 3); Children.Add(progress); time.HorizontalAlignment = HorizontalAlignment.Right; Children.Add(time);
                var controls = new UniformGridEx(3);
                previous.ToolTip = Localizer.T("Previous track", "Lagu sebelumnya"); play.ToolTip = Localizer.T("Play / Pause", "Putar / Jeda"); next.ToolTip = Localizer.T("Next track", "Lagu berikutnya");
                controls.Children.Add(previous); controls.Children.Add(play); controls.Children.Add(next);
                controls.Margin = new Thickness(0, 5, 0, 0); Children.Add(controls);
                previous.Click += async (_, _) => await Command(s => s.TrySkipPreviousAsync().AsTask());
                play.Click += async (_, _) => await Command(s => s.TryTogglePlayPauseAsync().AsTask());
                next.Click += async (_, _) => await Command(s => s.TrySkipNextAsync().AsTask());
                status.Margin = new Thickness(0, 4, 0, 6); status.TextWrapping = TextWrapping.Wrap; Children.Add(status);
                Children.Add(new Border { Height = 1, Background = ButtonBg, Margin = new Thickness(0, 4, 0, 9) });
                Children.Add(new TextBlock { Text = Localizer.T("VOLUME MIXER", "MIXER VOLUME"), Foreground = Accent, FontSize = 10, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
                var row = new Grid(); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(Label(Localizer.T("Main output", "Output utama"), 12, true)); percent.HorizontalAlignment = HorizontalAlignment.Right; Grid.SetColumn(percent, 1); row.Children.Add(percent); Children.Add(row);
                var masterRow = new Grid(); masterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); masterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                master.Foreground = Accent; master.Margin = new Thickness(0, 0, 6, 0); master.ToolTip = Localizer.T("Adjust Windows output device volume", "Atur volume perangkat keluaran Windows");
                masterRow.Children.Add(master); Grid.SetColumn(mute, 1); masterRow.Children.Add(mute); Children.Add(masterRow);
                master.ValueChanged += (_, _) => { if (!sync && masterAvailable) { try { Audio.SetMaster((float)master.Value); percent.Text = Pct(master.Value); } catch { mixerStatus.Text = Localizer.T("Unable to change device volume.", "Volume perangkat tidak dapat diubah."); } } };
                mute.Click += (_, _) => { if (masterAvailable) { try { Audio.SetMute(!muted); muted = !muted; mute.Content = muted ? Localizer.T("Unmute", "Aktifkan suara") : Localizer.T("Mute", "Bisukan"); } catch { mixerStatus.Text = Localizer.T("Mute is unavailable.", "Mute tidak tersedia."); } } };
                peak.Margin = new Thickness(0, 4, 0, 2); peak.ToolTip = Localizer.T("Actual Windows audio level", "Level audio aktual dari Windows"); Children.Add(peak);
                mixerStatus.TextWrapping = TextWrapping.Wrap; Children.Add(mixerStatus);
                var scroll = new ScrollViewer { Content = sessionsPanel, MaxHeight = 160, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(0, 6, 0, 0) };
                Children.Add(scroll);
                timer.Tick += async (_, _) => await Refresh();
                Loaded += (_, _) => { loaded = true; UpdateTimer(); };
                Unloaded += (_, _) => { loaded = false; UpdateTimer(); manager = null; session = null; };
                IsVisibleChanged += (_, _) => UpdateTimer();
                SetButtons(false);
            }
            private static string Pct(double n) => Math.Round(n * 100) + "%";
            private void UpdateTimer()
            {
                if (loaded && IsVisible) { if (!timer.IsEnabled) { timer.Start(); _ = Refresh(); } }
                else { timer.Stop(); generation++; }
            }
            private void SetButtons(bool enabled) { previous.IsEnabled = play.IsEnabled = next.IsEnabled = enabled; }
            private async Task Command(Func<GlobalSystemMediaTransportControlsSession, Task<bool>> action)
            {
                var s = session; if (s == null || !IsVisible) return;
                try { bool ok = await action(s); if (!ok) status.Text = Localizer.T("This control is not supported by the app.", "Kontrol ini tidak didukung aplikasi."); else status.Text = ""; }
                catch { status.Text = Localizer.T("Media controls are unavailable.", "Kontrol media tidak tersedia."); }
                tick = 0; await Refresh();
            }
            private async Task Refresh()
            {
                if (busy || !loaded || !IsVisible) return;
                busy = true; int gen = generation;
                try
                {
                    await RefreshMedia(gen);
                    if (loaded && IsVisible && gen == generation)
                    {
                        if (tick % 3 == 0) RefreshMixer(); else RefreshPeak();
                        tick++;
                    }
                }
                catch { if (loaded && IsVisible) status.Text = Localizer.T("Media service is temporarily unavailable.", "Media service sementara tidak tersedia."); }
                finally { busy = false; }
            }
            private async Task RefreshMedia(int gen)
            {
                if (manager == null)
                {
                    if (DateTimeOffset.Now < retryAt) return;
                    try { manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); retryAt = DateTimeOffset.MinValue; }
                    catch { retryAt = DateTimeOffset.Now.AddSeconds(8); status.Text = Localizer.T("Windows media session is unavailable.", "Windows media session tidak tersedia."); SetButtons(false); return; }
                }
                if (!loaded || !IsVisible || gen != generation) return;
                var s = manager.GetCurrentSession() ?? manager.GetSessions().FirstOrDefault();
                session = s;
                if (s == null)
                {
                    title.Text = Localizer.T("No active media", "Tidak ada media aktif"); artist.Text = Localizer.T("Play music or video in another app", "Putar musik atau video dari aplikasi lain"); app.Text = Localizer.T("Windows media session", "Sesi media Windows");
                    status.Text = ""; time.Text = "— / —"; progress.Value = 0; cover.Source = null; cover.Visibility = Visibility.Collapsed; coverFallback.Visibility = Visibility.Visible; artKey = sessionKey = ""; SetButtons(false); return;
                }
                bool changed = sessionKey != s.SourceAppUserModelId;
                sessionKey = s.SourceAppUserModelId; SetButtons(true);
                var playback = s.GetPlaybackInfo();
                bool playing = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                play.Content = playing ? "Ⅱ" : "▶";
                var timeline = s.GetTimelineProperties();
                if (timeline != null)
                {
                    double duration = Math.Max(0, (timeline.EndTime - timeline.StartTime).TotalSeconds);
                    double pos = (timeline.Position - timeline.StartTime).TotalSeconds;
                    if (playing) pos += Math.Max(0, (DateTimeOffset.Now - timeline.LastUpdatedTime).TotalSeconds);
                    pos = Math.Clamp(pos, 0, Math.Max(0, duration));
                    progress.Value = duration > 0 ? pos / duration : 0;
                    time.Text = duration > 0 ? FormatTime(pos) + " / " + FormatTime(duration) : Localizer.T("Live / duration unavailable", "Live / durasi tidak tersedia");
                }
                if (changed || tick % 3 == 0 || artKey.Length == 0)
                {
                    try
                    {
                        var p = await s.TryGetMediaPropertiesAsync();
                        if (!loaded || !IsVisible || gen != generation || session != s) return;
                        title.Text = string.IsNullOrWhiteSpace(p.Title) ? Localizer.T("Active media", "Media aktif") : p.Title;
                        artist.Text = string.IsNullOrWhiteSpace(p.Artist) ? (string.IsNullOrWhiteSpace(p.AlbumTitle) ? "—" : p.AlbumTitle) : p.Artist;
                        app.Text = FriendlyApp(s.SourceAppUserModelId);
                        string key = s.SourceAppUserModelId + "|" + p.Title + "|" + p.Artist + "|" + p.AlbumTitle;
                        if (key != artKey)
                        {
                            artKey = key; cover.Source = null; cover.Visibility = Visibility.Collapsed; coverFallback.Visibility = Visibility.Visible;
                            if (p.Thumbnail != null)
                            {
                                try
                                {
                                    using IRandomAccessStreamWithContentType stream = await p.Thumbnail.OpenReadAsync();
                                    if (stream.Size > 0 && stream.Size <= 6_000_000)
                                    {
                                        using var reader = new DataReader(stream);
                                        uint n = await reader.LoadAsync((uint)stream.Size);
                                        byte[] bytes = new byte[n]; reader.ReadBytes(bytes);
                                        using var mem = new MemoryStream(bytes);
                                        var bmp = new BitmapImage(); bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.DecodePixelWidth = 128; bmp.StreamSource = mem; bmp.EndInit(); bmp.Freeze();
                                        if (loaded && IsVisible && gen == generation && key == artKey) { cover.Source = bmp; cover.Visibility = Visibility.Visible; coverFallback.Visibility = Visibility.Collapsed; }
                                    }
                                }
                                catch { /* Thumbnail may be absent or malformed; keep explicit fallback icon. */ }
                            }
                        }
                        status.Text = playing ? Localizer.T("Playing", "Sedang diputar") : Localizer.T("Paused / stopped", "Dijeda / berhenti");
                    }
                    catch { status.Text = Localizer.T("Media metadata is unavailable.", "Metadata media tidak tersedia."); }
                }
            }
            private static string FriendlyApp(string id)
            {
                if (id.Contains("spotify", StringComparison.OrdinalIgnoreCase)) return "Spotify";
                if (id.Contains("chrome", StringComparison.OrdinalIgnoreCase)) return "Google Chrome";
                if (id.Contains("msedge", StringComparison.OrdinalIgnoreCase) || id.Contains("microsoftedge", StringComparison.OrdinalIgnoreCase)) return "Microsoft Edge";
                if (id.Contains("firefox", StringComparison.OrdinalIgnoreCase)) return "Firefox";
                int n = id.LastIndexOf('!'); if (n >= 0 && n < id.Length - 1) return id.Substring(n + 1);
                return id.Length > 50 ? id.Substring(0, 50) : id;
            }
            private static string FormatTime(double value) { var t = TimeSpan.FromSeconds(Math.Max(0, value)); return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}"; }
            private void RefreshPeak()
            {
                try { double? p = Audio.Peak(); peak.Visibility = p.HasValue ? Visibility.Visible : Visibility.Collapsed; if (p.HasValue) peak.Value = Math.Clamp(p.Value, 0, 1); }
                catch { peak.Visibility = Visibility.Collapsed; }
            }
            private void RefreshMixer()
            {
                sync = true;
                try
                {
                    var data = Audio.Snapshot();
                    masterAvailable = data.Master.HasValue;
                    master.IsEnabled = mute.IsEnabled = masterAvailable;
                    if (data.Master.HasValue) { master.Value = data.Master.Value; percent.Text = Pct(master.Value); }
                    else percent.Text = "—";
                    muted = data.Muted; mute.Content = muted ? Localizer.T("Unmute", "Aktifkan suara") : Localizer.T("Mute", "Bisukan");
                    peak.Visibility = data.Peak.HasValue ? Visibility.Visible : Visibility.Collapsed;
                    if (data.Peak.HasValue) peak.Value = Math.Clamp(data.Peak.Value, 0, 1);
                    mixerStatus.Text = masterAvailable ? (data.Peak.HasValue ? Localizer.T("Actual Windows audio level", "Level aktual Windows") : Localizer.T("Audio level unavailable", "Level audio tidak tersedia")) : Localizer.T("Audio device unavailable", "Perangkat audio tidak tersedia");
                    var ids = data.Sessions.Select(s => s.Id).ToHashSet();
                    if (ids.Count != sliders.Count || ids.Any(id => !sliders.ContainsKey(id)))
                    {
                        sessionsPanel.Children.Clear(); sliders.Clear();
                        if (data.Sessions.Count == 0) sessionsPanel.Children.Add(Label(Localizer.T("No active app audio sessions", "Tidak ada sesi aplikasi aktif"), 11));
                        foreach (var item in data.Sessions)
                        {
                            string id = item.Id;
                            var local = new Grid { Margin = new Thickness(0, 3, 2, 0) };
                            local.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                            local.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                            var name = Label(item.Name, 11); name.TextTrimming = TextTrimming.CharacterEllipsis; local.Children.Add(name);
                            var val = Label(Pct(item.Volume), 11); Grid.SetColumn(val, 1); local.Children.Add(val);
                            var slider = new Slider { Minimum = 0, Maximum = 1, Value = item.Volume, SmallChange = .02, LargeChange = .1, Foreground = Accent, ToolTip = Localizer.T("Adjust volume for ", "Atur volume ") + item.Name, Margin = new Thickness(0, 0, 3, 4) };
                            slider.ValueChanged += (_, _) => { if (sync) return; try { Audio.SetSession(id, (float)slider.Value); val.Text = Pct(slider.Value); } catch { mixerStatus.Text = Localizer.T("Unable to change audio session volume.", "Sesi audio tidak dapat diubah."); } };
                            sessionsPanel.Children.Add(local); sessionsPanel.Children.Add(slider); sliders[id] = (slider, val);
                        }
                    }
                    foreach (var s in data.Sessions) if (sliders.TryGetValue(s.Id, out var x)) { x.slider.Value = Math.Clamp(s.Volume, 0, 1); x.value.Text = Pct(s.Volume); }
                }
                catch { masterAvailable = false; master.IsEnabled = mute.IsEnabled = false; percent.Text = "—"; peak.Visibility = Visibility.Collapsed; mixerStatus.Text = Localizer.T("Windows Core Audio is inaccessible.", "Windows Core Audio tidak dapat diakses."); sessionsPanel.Children.Clear(); sliders.Clear(); }
                finally { sync = false; }
            }
        }

        private static TextBlock Label(string text, double size, bool bold = false) => new() { Text = text, FontSize = size, Foreground = bold ? Text : Muted, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
        private static Button MakeButton(string text) => new() { Content = text, Padding = new Thickness(9, 4, 9, 4), Background = ButtonBg, Foreground = Text, BorderBrush = Card, BorderThickness = new Thickness(1), Margin = new Thickness(2), MinHeight = 29, Cursor = System.Windows.Input.Cursors.Hand };
        private sealed class UniformGridEx : System.Windows.Controls.Primitives.UniformGrid { public UniformGridEx(int columns) { Columns = columns; Rows = 1; } }

        // Core Audio COM interfaces are defined here to avoid a package or executable dependency.
        private static class Audio
        {
            public sealed record Session(string Id, string Name, float Volume);
            public sealed record Mixer(float? Master, bool Muted, float? Peak, List<Session> Sessions);
            private const uint CLSCTX_ALL = 23;
            private static readonly Guid EndpointGuid = new("5CDF2C82-841E-4546-9722-0CF74078229A"), MeterGuid = new("C02216F6-8C67-4B5B-9D00-D008E73E0064"), ManagerGuid = new("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
            private static Guid context = Guid.Empty;
            private static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
            private static void Release(object? o) { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); }
            private static void WithDevice(Action<IMMDevice> action)
            {
                object? instance = null; IMMDevice? device = null;
                try { instance = new MMDeviceEnumerator(); var enumerator = (IMMDeviceEnumerator)instance; Check(enumerator.GetDefaultAudioEndpoint(0, 1, out device)); action(device); }
                finally { Release(device); Release(instance); }
            }
            private static object Activate(IMMDevice d, Guid id) { Check(d.Activate(ref id, CLSCTX_ALL, IntPtr.Zero, out object o)); return o; }
            public static float? Peak()
            {
                float? result = null; WithDevice(d => { object? o = null; try { o = Activate(d, MeterGuid); Check(((IAudioMeterInformation)o).GetPeakValue(out float p)); result = p; } finally { Release(o); } }); return result;
            }
            public static Mixer Snapshot()
            {
                float? vol = null, peak = null; bool mute = false; var list = new List<Session>();
                WithDevice(d =>
                {
                    object? o = null;
                    try { o = Activate(d, EndpointGuid); var v = (IAudioEndpointVolume)o; Check(v.GetMasterVolumeLevelScalar(out float t)); vol = t; Check(v.GetMute(out mute)); } catch { vol = null; } finally { Release(o); }
                    o = null; try { o = Activate(d, MeterGuid); Check(((IAudioMeterInformation)o).GetPeakValue(out float p)); peak = p; } catch { peak = null; } finally { Release(o); }
                    ForSessions(d, (c, s, v) =>
                    {
                        if (c.GetState(out int state) < 0 || state == 2) return;
                        if (s.GetSessionInstanceIdentifier(out string id) < 0 || string.IsNullOrWhiteSpace(id) || list.Any(x => x.Id == id)) return;
                        string label = ""; s.GetDisplayName(out label);
                        if (string.IsNullOrWhiteSpace(label) || label.StartsWith("@", StringComparison.Ordinal))
                        {
                            s.GetProcessId(out uint pid); if (pid == 0) label = Localizer.T("System Sounds", "Suara Sistem");
                            else { try { using var proc = Process.GetProcessById((int)pid); string n = proc.ProcessName; label = n.Equals("chrome", StringComparison.OrdinalIgnoreCase) ? "Google Chrome" : n.Equals("msedge", StringComparison.OrdinalIgnoreCase) ? "Microsoft Edge" : n; } catch { label = Localizer.T("Audio application", "Aplikasi audio"); } }
                        }
                        Check(v.GetMasterVolume(out float amount)); list.Add(new Session(id, label, Math.Clamp(amount, 0, 1)));
                    });
                });
                return new Mixer(vol, mute, peak, list);
            }
            public static void SetMaster(float value) => WithDevice(d => { object? o = null; try { o = Activate(d, EndpointGuid); Check(((IAudioEndpointVolume)o).SetMasterVolumeLevelScalar(Math.Clamp(value, 0, 1), ref context)); } finally { Release(o); } });
            public static void SetMute(bool value) => WithDevice(d => { object? o = null; try { o = Activate(d, EndpointGuid); Check(((IAudioEndpointVolume)o).SetMute(value, ref context)); } finally { Release(o); } });
            public static void SetSession(string id, float value)
            {
                bool found = false;
                WithDevice(d => ForSessions(d, (c, s, v) => { if (s.GetSessionInstanceIdentifier(out string k) >= 0 && k == id) { Check(v.SetMasterVolume(Math.Clamp(value, 0, 1), ref context)); found = true; } }));
                if (!found) throw new InvalidOperationException("Audio session ended");
            }
            private static void ForSessions(IMMDevice d, Action<IAudioSessionControl, IAudioSessionControl2, ISimpleAudioVolume> action)
            {
                object? o = null; IAudioSessionEnumerator? en = null;
                try
                {
                    o = Activate(d, ManagerGuid); var manager = (IAudioSessionManager2)o; Check(manager.GetSessionEnumerator(out en)); Check(en.GetCount(out int count));
                    for (int i = 0; i < Math.Min(count, 40); i++)
                    {
                        IAudioSessionControl? c = null;
                        try { Check(en.GetSession(i, out c)); if (c is IAudioSessionControl2 s && c is ISimpleAudioVolume v) action(c, s, v); }
                        catch { /* Sessions may disappear during enumeration. */ }
                        finally { Release(c); }
                    }
                }
                catch { /* Endpoint may not expose a session manager. */ }
                finally { Release(en); Release(o); }
            }

            [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class MMDeviceEnumerator { }
            [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IMMDeviceEnumerator
            {
                [PreserveSig] int EnumAudioEndpoints(int flow, uint mask, out IntPtr collection);
                [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
                [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
                [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr cb);
                [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr cb);
            }
            [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IMMDevice
            {
                [PreserveSig] int Activate(ref Guid iid, uint clsctx, IntPtr activation, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
                [PreserveSig] int OpenPropertyStore(uint access, out IntPtr store);
                [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
                [PreserveSig] int GetState(out uint state);
            }
            [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IAudioEndpointVolume
            {
                [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
                [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
                [PreserveSig] int GetChannelCount(out uint channels);
                [PreserveSig] int SetMasterVolumeLevel(float level, ref Guid ctx);
                [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
                [PreserveSig] int GetMasterVolumeLevel(out float level);
                [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
                [PreserveSig] int SetChannelVolumeLevel(uint ch, float level, ref Guid ctx);
                [PreserveSig] int SetChannelVolumeLevelScalar(uint ch, float level, ref Guid ctx);
                [PreserveSig] int GetChannelVolumeLevel(uint ch, out float level);
                [PreserveSig] int GetChannelVolumeLevelScalar(uint ch, out float level);
                [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
                [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
            }
            [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IAudioMeterInformation
            {
                [PreserveSig] int GetPeakValue(out float peak);
                [PreserveSig] int GetMeteringChannelCount(out uint count);
                [PreserveSig] int GetChannelsPeakValues(uint count, IntPtr values);
                [PreserveSig] int QueryHardwareSupport(out uint support);
            }
            [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IAudioSessionManager2
            {
                [PreserveSig] int GetAudioSessionControl(ref Guid id, uint flags, out IAudioSessionControl session);
                [PreserveSig] int GetSimpleAudioVolume(ref Guid id, uint flags, out ISimpleAudioVolume volume);
                [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator enumerator);
                [PreserveSig] int RegisterSessionNotification(IntPtr n);
                [PreserveSig] int UnregisterSessionNotification(IntPtr n);
                [PreserveSig] int RegisterDuckNotification([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr n);
                [PreserveSig] int UnregisterDuckNotification(IntPtr n);
            }
            [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IAudioSessionEnumerator
            {
                [PreserveSig] int GetCount(out int count);
                [PreserveSig] int GetSession(int index, out IAudioSessionControl control);
            }
            [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IAudioSessionControl
            {
                [PreserveSig] int GetState(out int state);
                [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
                [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid ctx);
                [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
                [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid ctx);
                [PreserveSig] int GetGroupingParam(out Guid id);
                [PreserveSig] int SetGroupingParam(ref Guid id, ref Guid ctx);
                [PreserveSig] int RegisterAudioSessionNotification(IntPtr n);
                [PreserveSig] int UnregisterAudioSessionNotification(IntPtr n);
            }
            [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IAudioSessionControl2
            {
                [PreserveSig] int GetState(out int state);
                [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
                [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid ctx);
                [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
                [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid ctx);
                [PreserveSig] int GetGroupingParam(out Guid id);
                [PreserveSig] int SetGroupingParam(ref Guid id, ref Guid ctx);
                [PreserveSig] int RegisterAudioSessionNotification(IntPtr n);
                [PreserveSig] int UnregisterAudioSessionNotification(IntPtr n);
                [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
                [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
                [PreserveSig] int GetProcessId(out uint id);
                [PreserveSig] int IsSystemSoundsSession();
                [PreserveSig] int SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
            }
            [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface ISimpleAudioVolume
            {
                [PreserveSig] int SetMasterVolume(float value, ref Guid ctx);
                [PreserveSig] int GetMasterVolume(out float value);
                [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
                [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
            }
        }
    }
}
