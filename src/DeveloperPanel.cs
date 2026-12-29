using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace ReonNotch
{
    /// <summary>
    /// Explicitly opt-in local process presence and user-authored status, not AI telemetry.
    /// Status file is %LOCALAPPDATA%\ReonNotch\developer-status.json.
    /// Example:
    /// {"updatedAt":"2026-12-29T03:00:00Z","build":"passed","deploy":"not deployed",
    ///  "agent":"idle","quota":{"ChatGPT":"user-entered status","Codex":"unknown","Claude":"unknown"}}
    /// Only these fields are read; values are shown as user-entered, never executed.
    /// </summary>
    public static class DeveloperPanel
    {
        private static readonly Brush Mint = BrushOf("#8AE5B1");
        private static readonly Brush Foreground = BrushOf("#F2F7F4");
        private static readonly Brush Muted = BrushOf("#A4B4AF");
        private static readonly Brush Card = BrushOf("#212C29");
        private static readonly Brush Surface = BrushOf("#121A18");
        private static Brush BrushOf(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        private static string StatusFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ReonNotch", "developer-status.json");

        public static FrameworkElement Create()
        {
            var root = new StackPanel { Margin = new Thickness(14), Background = Surface };
            var title = Label(Localizer.T("DEVELOPER - LOCAL HUD", "PENGEMBANG - HUD LOKAL"), 16, Mint);
            title.FontWeight = FontWeights.SemiBold;
            root.Children.Add(title);
            root.Children.Add(Label(Localizer.T("Process presence only, not AI activity; browser/CLI may not be detected. No chats, tokens, private logs, or keystrokes are read.", "Status proses saja, bukan aktivitas AI; browser/CLI mungkin tidak terdeteksi. Tidak membaca chat, token, log pribadi, atau aktivitas ketikan."), 12, Muted));

            var opt = new CheckBox
            {
                Content = Localizer.T("Enable local monitoring for this session", "Aktifkan monitor lokal sesi ini"),
                Foreground = Foreground, Margin = new Thickness(0, 12, 0, 6),
                IsChecked = false
            };
            root.Children.Add(opt);
            var processText = Label(Localizer.T("Monitoring is off.", "Monitor tidak aktif."), 13, Muted);
            var quotaText = Label(Localizer.T("Account quota: unavailable. This HUD is not an official quota source.", "Kuota akun: tidak tersedia. HUD bukan sumber resmi kuota."), 12, Muted);
            var statusText = Label(Localizer.T("Status file has not been read.", "File status belum dibaca."), 12, Muted);
            var processCard = Box();
            processCard.Children.Add(Label(Localizer.T("AI APPLICATIONS", "APLIKASI AI"), 11, Mint));
            processCard.Children.Add(processText);
            processCard.Children.Add(quotaText);
            processCard.Children.Add(Label(Localizer.T("BUILD / DEPLOY / AGENT", "BUILD / DEPLOY / AGEN"), 11, Mint));
            processCard.Children.Add(statusText);
            root.Children.Add(Frame(processCard));

            var fileBox = Box();
            fileBox.Children.Add(Label(Localizer.T("LOCAL STATUS (OPTIONAL)", "STATUS LOKAL (OPSIONAL)"), 11, Mint));
            fileBox.Children.Add(Label(Localizer.T("Create/edit your own JSON file at:", "Buat/edit sendiri file JSON di:"), 12, Muted));
            var path = new TextBox
            {
                Text = StatusFile, IsReadOnly = true, Background = Surface, Foreground = Foreground,
                BorderBrush = Card, Padding = new Thickness(5), Margin = new Thickness(0, 5, 0, 5),
                TextWrapping = TextWrapping.Wrap
            };
            fileBox.Children.Add(path);
            fileBox.Children.Add(Label("{\"updatedAt\":\"2026-12-29T03:00:00Z\",\"build\":\"passed\",\"deploy\":\"not deployed\",\"agent\":\"idle\",\"quota\":{\"ChatGPT\":\"unknown\",\"Codex\":\"unknown\",\"Claude\":\"unknown\"}}", 11, Muted));
            fileBox.Children.Add(Label(Localizer.T("File-owner values only; not proof of build, deployment, agent activity, or official quotas. No network access.", "Hanya nilai dari pemilik file; bukan bukti build, deployment, aktivitas agen atau kuota resmi. Tidak ada jaringan."), 11, Muted));
            root.Children.Add(Frame(fileBox));

            string? selectedFolder = null;
            var projectText = Label(Localizer.T("No project folder selected.", "Belum memilih folder proyek."), 12, Muted);
            var launchText = Label("", 12, Mint);
            var launchBox = Box();
            launchBox.Children.Add(Label(Localizer.T("QUICK LAUNCH", "PELUNCUR CEPAT"), 11, Mint));
            launchBox.Children.Add(projectText);
            var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            var choose = ButtonOf(Localizer.T("Choose folder", "Pilih folder"));
            var code = ButtonOf("VS Code");
            var terminal = ButtonOf("Terminal");
            var folder = ButtonOf("File Explorer");
            folder.IsEnabled = false;
            choose.Click += (_, _) =>
            {
                using var picker = new Forms.FolderBrowserDialog
                {
                    Description = Localizer.T("Choose a project folder to open manually", "Pilih folder proyek untuk dibuka secara manual"),
                    UseDescriptionForTitle = true,
                    ShowNewFolderButton = false
                };
                if (selectedFolder != null) picker.InitialDirectory = selectedFolder;
                if (picker.ShowDialog() != Forms.DialogResult.OK) return;
                selectedFolder = Directory.Exists(picker.SelectedPath) ? picker.SelectedPath : null;
                projectText.Text = selectedFolder ?? Localizer.T("Invalid folder.", "Folder tidak valid.");
                folder.IsEnabled = selectedFolder != null;
                launchText.Text = "";
            };
            code.Click += (_, _) => launchText.Text = StartCode(selectedFolder);
            terminal.Click += (_, _) => launchText.Text = StartTerminal(selectedFolder);
            folder.Click += (_, _) =>
            {
                if (selectedFolder == null || !Directory.Exists(selectedFolder))
                    launchText.Text = Localizer.T("Choose an available folder.", "Pilih folder yang tersedia.");
                else
                    launchText.Text = Launch(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), new[] { selectedFolder });
            };
            foreach (var b in new[] { choose, code, terminal, folder }) row.Children.Add(b);
            launchBox.Children.Add(row); launchBox.Children.Add(launchText);
            root.Children.Add(Frame(launchBox));

            var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(5) };
            void Refresh()
            {
                if (opt.IsChecked != true) return;
                var names = DetectProcesses();
                processText.Text = names == null ? Localizer.T("Process status unavailable.", "Status proses tidak tersedia.") : string.Join("\n", new[] { "ChatGPT", "Codex", "Claude" }
                    .Select(name => name + " — " + (names.Contains(name) ? Localizer.T("process detected", "proses terdeteksi") : Localizer.T("not detected", "tidak terdeteksi"))));
                var status = ReadStatus();
                quotaText.Text = status.Quota;
                statusText.Text = status.Content;
            }
            timer.Tick += (_, _) => Refresh();
            opt.Checked += (_, _) => { Refresh(); if (root.IsLoaded) timer.Start(); };
            opt.Unchecked += (_, _) =>
            {
                timer.Stop();
                processText.Text = Localizer.T("Monitoring is off.", "Monitor tidak aktif.");
                quotaText.Text = Localizer.T("Account quota: unavailable.", "Kuota akun: tidak tersedia.");
                statusText.Text = Localizer.T("Status file has not been read.", "File status belum dibaca.");
            };
            root.Loaded += (_, _) => { if (opt.IsChecked == true) { Refresh(); timer.Start(); } };
            root.Unloaded += (_, _) => timer.Stop();

            return new ScrollViewer
            {
                Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                MaxHeight = 520, Background = Surface
            };
        }

        private static TextBlock Label(string value, double size, Brush color) => new()
        {
            Text = value, FontSize = size, Foreground = color,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 3)
        };
        private static StackPanel Box() => new() { Margin = new Thickness(10) };
        private static Border Frame(FrameworkElement child) => new()
        {
            Child = child, Background = Card, CornerRadius = new CornerRadius(10),
            Margin = new Thickness(0, 6, 0, 4)
        };
        private static Button ButtonOf(string label) => new()
        {
            Content = label, Padding = new Thickness(8, 5, 8, 5),
            Margin = new Thickness(0, 0, 5, 5), Background = Surface, Foreground = Mint,
            BorderBrush = Muted, BorderThickness = new Thickness(1), FontSize = 12
        };

        private static HashSet<string>? DetectProcesses()
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var p in Process.GetProcesses())
                {
                    using (p)
                    {
                        try
                        {
                            // Process names only. Never command lines, titles, credentials, or private state.
                            var n = p.ProcessName.ToLowerInvariant();
                            if (n is "chatgpt" or "chatgptdesktop") result.Add("ChatGPT");
                            if (n is "codex" or "codexdesktop" or "openai.codex") result.Add("Codex");
                            if (n is "claude" or "claudedesktop") result.Add("Claude");
                        }
                        catch (InvalidOperationException) { }
                        catch (System.ComponentModel.Win32Exception) { }
                    }
                }
            }
            catch (Exception) { return null; }
            return result;
        }

        private sealed record LocalStatus(string Content, string Quota);
        private static LocalStatus ReadStatus()
        {
            string unavailable = Localizer.T("Official quota: unavailable.", "Kuota resmi: tidak tersedia.");
            try
            {
                if (!File.Exists(StatusFile)) return new(Localizer.T("No local status file.", "Tidak ada file status lokal."), unavailable);
                using var stream = new FileStream(StatusFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (stream.Length > 32768) return new(Localizer.T("Status file is too large (max. 32 KB).", "File status terlalu besar (maks. 32 KB)."), unavailable);
                // Cap bytes even if the file changes after the size check.
                var bytes = new byte[32769];
                int used = 0;
                while (used < bytes.Length)
                {
                    var count = stream.Read(bytes, used, bytes.Length - used);
                    if (count == 0) break;
                    used += count;
                }
                if (used > 32768) return new(Localizer.T("Status file is too large (max. 32 KB).", "File status terlalu besar (maks. 32 KB)."), unavailable);
                using var doc = JsonDocument.Parse(new ReadOnlyMemory<byte>(bytes, 0, used),
                    new JsonDocumentOptions { MaxDepth = 8 });
                var r = doc.RootElement;
                if (r.ValueKind != JsonValueKind.Object) return new(Localizer.T("Status must be a JSON object.", "Format status harus berupa object JSON."), unavailable);
                var time = ReadString(r, "updatedAt");
                string freshness = Localizer.T("Update time unknown.", "Waktu pembaruan tidak diketahui.");
                if (DateTimeOffset.TryParse(time, out var updated))
                {
                    freshness = updated.ToLocalTime().ToString("g") + (DateTimeOffset.UtcNow - updated > TimeSpan.FromHours(1) || updated > DateTimeOffset.UtcNow.AddMinutes(5) ? Localizer.T(" (stale or invalid)", " (usang / tidak valid)") : Localizer.T(" (from file)", " (dari file)"));
                }
                var rows = new[] { "build", "deploy", "agent" }.Select(k => (k == "agent" ? Localizer.T("AGENT", "AGEN") : k.ToUpperInvariant()) + ": " + (ReadString(r, k) ?? "—"));
                string content = Localizer.T("User-authored status - ", "Status yang ditulis sendiri - ") + freshness + "\n" + string.Join("\n", rows);
                string quota = unavailable;
                if (r.TryGetProperty("quota", out var q) && q.ValueKind == JsonValueKind.Object)
                {
                    quota += Localizer.T("\nQuota status from file (unverified):\n", "\nStatus kuota dari file (tidak terverifikasi):\n") +
                        string.Join("\n", new[] { "ChatGPT", "Codex", "Claude" }.Select(k => k + ": " + (ReadString(q, k) ?? "—")));
                }
                return new(content, quota);
            }
            catch (JsonException) { return new(Localizer.T("Invalid status JSON.", "JSON status tidak valid."), unavailable); }
            catch (UnauthorizedAccessException) { return new(Localizer.T("Status file cannot be accessed.", "File status tidak dapat diakses."), unavailable); }
            catch (IOException) { return new(Localizer.T("Status file currently unavailable.", "File status sedang tidak tersedia."), unavailable); }
            catch (Exception) { return new(Localizer.T("Local status cannot be read.", "Status lokal tidak dapat dibaca."), unavailable); }
        }

        private static string? ReadString(JsonElement root, string key)
        {
            if (!root.TryGetProperty(key, out var v) || v.ValueKind != JsonValueKind.String) return null;
            var raw = v.GetString() ?? "";
            var clean = new string(raw.Where(c => !char.IsControl(c) && !char.IsSurrogate(c) && !IsDirectionalControl(c)).Take(180).ToArray()).Trim();
            return clean.Length == 0 ? null : clean;
        }
        private static bool IsDirectionalControl(char c) => c == '\u061c' || c == '\u200e' || c == '\u200f'
            || (c >= '\u202a' && c <= '\u202e') || (c >= '\u2066' && c <= '\u2069');

        private static string StartCode(string? folder)
        {
            var candidates = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Microsoft VS Code", "Code.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft VS Code", "Code.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft VS Code", "Code.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Microsoft VS Code Insiders", "Code - Insiders.exe")
            };
            var exe = candidates.FirstOrDefault(File.Exists);
            if (exe == null) return Localizer.T("VS Code not found in standard installation locations.", "VS Code tidak ditemukan di lokasi instalasi standar.");
            return Launch(exe, folder != null && Directory.Exists(folder) ? new[] { folder } : Array.Empty<string>());
        }
        private static string StartTerminal(string? folder)
        {
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var exe = Path.Combine(windows, "System32", "WindowsPowerShell", "v1.0", "powershell.exe");
            var wt = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "wt.exe");
            if (File.Exists(wt))
                return Launch(wt, folder != null && Directory.Exists(folder) ? new[] { "-d", folder } : Array.Empty<string>());
            if (!File.Exists(exe)) return Localizer.T("Windows Terminal not found.", "Terminal Windows tidak ditemukan.");
            return Launch(exe, Array.Empty<string>(), folder != null && Directory.Exists(folder) ? folder : null);
        }
        private static string Launch(string exe, string[] args, string? workingDirectory = null)
        {
            try
            {
                var psi = new ProcessStartInfo(exe) { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Normal };
                if (workingDirectory != null) psi.WorkingDirectory = workingDirectory;
                foreach (var arg in args) psi.ArgumentList.Add(arg);
                using var p = Process.Start(psi);
                return Localizer.T("Application launch requested.", "Perintah buka aplikasi dikirim.");
            }
            catch (Exception) { return Localizer.T("Could not open the application. Check its installation.", "Aplikasi tidak dapat dibuka. Periksa instalasinya."); }
        }
    }
}



