using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ReonNotch;

public static class ProductivityPanel
{
    private static Brush Bg => (Brush)Application.Current.Resources["NotchBackground"];
    private static Brush CardBg => (Brush)Application.Current.Resources["PanelBackground"];
    private static Brush Ink => (Brush)Application.Current.Resources["NotchText"];
    private static Brush Muted => (Brush)Application.Current.Resources["NotchMuted"];
    private static Brush Accent => (Brush)Application.Current.Resources["NotchAccent"];
    private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ReonNotch", "productivity.json");
    private sealed class TodoRecord { public string Text { get; set; } = ""; public bool Done { get; set; } }
    private sealed class ReminderRecord { public string Text { get; set; } = ""; public DateTime Due { get; set; } public bool Notified { get; set; } }
    private sealed class Store
    {
        public string Notes { get; set; } = "";
        public string? PreviousNotes { get; set; }
        public TodoRecord? RevokedTodo { get; set; }
        public ReminderRecord? RevokedReminder { get; set; }
        public List<TodoRecord> Todos { get; set; } = new();
        public List<ReminderRecord> Reminders { get; set; } = new();
        public List<string> Shelf { get; set; } = new();
        public int FocusMinutes { get; set; } = 25;
        public DateTime? FocusUntil { get; set; }
        public int FocusRemaining { get; set; } = 1500;
        public long StopwatchElapsed { get; set; }
        public DateTime? StopwatchStart { get; set; }
    }
    private static Store? StoredData;
    private static Store Data => StoredData ??= Load();
    private static bool RevokeReminder(Store store, ReminderRecord reminder)
    {
        if (!store.Reminders.Remove(reminder)) return false;
        store.RevokedReminder = reminder; return true;
    }
    private static ReminderRecord? RestoreReminder(Store store)
    {
        var r = store.RevokedReminder; if (r == null || store.Reminders.Count >= 50) return null;
        if (!store.Reminders.Contains(r)) store.Reminders.Add(r);
        store.RevokedReminder = null; return r;
    }
    private static void EditReminder(ReminderRecord reminder, string text, DateTime due)
    {
        if (reminder.Due != due) reminder.Notified = false;
        reminder.Due = due; reminder.Text = text;
    }
    private static bool RevokeTodo(Store store, TodoRecord todo)
    {
        if (!store.Todos.Remove(todo)) return false;
        store.RevokedTodo = todo; return true;
    }
    private static TodoRecord? RestoreTodo(Store store)
    {
        var t = store.RevokedTodo; if (t == null || store.Todos.Count >= 100) return null;
        if (!store.Todos.Contains(t)) store.Todos.Add(t);
        store.RevokedTodo = null; return t;
    }
    private static bool ChangeNote(Store store, string text)
    {
        if (store.Notes == text) return false;
        store.PreviousNotes = store.Notes; store.Notes = text; return true;
    }
    private static string? RestoreNote(Store store)
    {
        if (store.PreviousNotes == null) return null;
        string old = store.PreviousNotes; store.PreviousNotes = store.Notes; store.Notes = old; return old;
    }
    // Pure in-memory test. Does not access Data, FilePath, clipboard, timers, or notification services.
    public static string SelfTest()
    {
        static void Check(bool ok, string label) { if (!ok) throw new InvalidOperationException("Productivity self-test failed: " + label); }
        var s = new Store();
        var initial = new DateTime(2030, 1, 5, 12, 15, 0);
        var r = new ReminderRecord { Text = "Example", Due = initial, Notified = true }; s.Reminders.Add(r);
        Check(RevokeReminder(s, r) && s.Reminders.Count == 0 && s.RevokedReminder == r, "revoke");
        var restored = RestoreReminder(s);
        Check(restored == r && restored!.Text == "Example" && restored.Due == initial && restored.Notified, "restore exact record");
        Check(RestoreReminder(s) == null && s.Reminders.Count == 1, "restore once");
        EditReminder(r, "Revised", initial);
        Check(r.Notified && r.Text == "Revised", "text-only edit keeps notification state");
        EditReminder(r, "Revised", initial.AddHours(1));
        Check(!r.Notified && r.Due == initial.AddHours(1), "reschedule rearms");
        var todo = new TodoRecord { Text = "Example task", Done = true }; s.Todos.Add(todo);
        Check(RevokeTodo(s,todo) && RestoreTodo(s) == todo && s.Todos[0].Done && RestoreTodo(s) == null, "task restore once");
        Check(ChangeNote(s,"old") && ChangeNote(s,"new") && RestoreNote(s) == "old" && s.Notes == "old", "note version revert");
        return "Productivity revoke/edit/undo self-test PASS";
    }
    private static DispatcherTimer? ReminderTimer;
    private static Action<string>? ReminderNotify;
    private static event Action<string>? ReminderChanged;
    public static void StartReminderService(Action<string> notify)
    {
        StopReminderService();
        ReminderNotify = notify;
        ReminderTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        ReminderTimer.Tick += OnReminderTick;
        ReminderTimer.Start();
    }
    public static void StopReminderService()
    {
        if (ReminderTimer != null)
        {
            ReminderTimer.Stop();
            ReminderTimer.Tick -= OnReminderTick;
            ReminderTimer = null;
        }
        ReminderNotify = null;
    }
    private static void OnReminderTick(object? sender, EventArgs args)
    {
        var completed = new List<string>();
        if (Data.FocusUntil is DateTime end && end <= DateTime.UtcNow)
        {
            Data.FocusUntil = null;
            Data.FocusRemaining = 0;
            completed.Add(Localizer.T("Focus complete! Take a break.","Fokus selesai! Saatnya istirahat."));
        }
        var due = Data.Reminders.Where(x => !x.Notified && x.Due <= DateTime.Now).ToArray();
        if (due.Length > 0)
        {
            foreach (var item in due) item.Notified = true;
            completed.Add(Localizer.T("Reminder: ","Pengingat: ") + string.Join(" · ", due.Select(x => x.Text)));
        }
        if (completed.Count == 0) return;
        string message = string.Join(" | ", completed);
        if (!Save()) message += Localizer.T(" (Could not save locally.)"," (Gagal menyimpan secara lokal.)");
        ReminderChanged?.Invoke(message);
        // One service owns all due processing; UI only renders and never marks a reminder as done.
        ReminderNotify?.Invoke(message);
    }
    private static Store Load()
    {
        try
        {
            var v = JsonSerializer.Deserialize<Store>(File.ReadAllText(FilePath)) ?? new Store();
            v.Notes ??= ""; v.Todos ??= new(); v.Reminders ??= new(); v.Shelf ??= new();
            v.FocusMinutes = Math.Clamp(v.FocusMinutes, 1, 180);
            v.FocusRemaining = Math.Clamp(v.FocusRemaining, 0, 10800);
            v.StopwatchElapsed = Math.Clamp(v.StopwatchElapsed, 0, TimeSpan.FromDays(365).Ticks);
            return v;
        }
        catch { return new Store(); }
    }
    private static bool Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(Data));
            File.Move(temp, FilePath, true);
            return true;
        }
        catch { return false; }
    }
    private static TextBlock Text(string text, double size = 12, Brush? color = null)
        => new() { Text = text, FontSize = size, Foreground = color ?? Ink, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 3) };
    private static TextBox Input(string value = "", bool multiline = false)
        => new() { Text = value, Background = Bg, Foreground = Ink, CaretBrush = Ink, BorderBrush = Muted, BorderThickness = new Thickness(1), Padding = new Thickness(6), Margin = new Thickness(0, 4, 0, 4), AcceptsReturn = multiline, TextWrapping = TextWrapping.Wrap, MinHeight = multiline ? 90 : 28, VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled };
    private static Button Btn(string caption, Action handler)
    {
        var b = new Button { Content = caption, Background = CardBg, Foreground = Ink, BorderBrush = Muted, BorderThickness = new Thickness(.7), Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(2), MinHeight = 25, Cursor = System.Windows.Input.Cursors.Hand };
        b.Click += (_, _) => handler(); return b;
    }
    private static WrapPanel Row(params UIElement[] elements)
    {
        var r = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) }; foreach (var e in elements) r.Children.Add(e); return r;
    }
    private static StackPanel Card(Panel host, string title)
    {
        var p = new StackPanel();
        p.Children.Add(new TextBlock { Text = title, Foreground = Accent, FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 1, 0, 4) });
        host.Children.Add(new Border { Background = CardBg, CornerRadius = new CornerRadius(9), Padding = new Thickness(7), Margin = new Thickness(0, 2, 0, 4), Child = p });
        return p;
    }
    private static TabItem Tab(TabControl tabs, string header, out StackPanel host)
    {
        host = new StackPanel { Margin = new Thickness(2) };
        var t = new TabItem { Header = header, Background = CardBg, Foreground = Ink, Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = host } };
        tabs.Items.Add(t); return t;
    }
    private static bool Launch(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); return true; }
        catch { return false; }
    }
    internal static FrameworkElement CreatePreview(){var previous=StoredData;StoredData=new Store();try{return Create();}finally{StoredData=previous;}}
    public static FrameworkElement Create()
    {
        var root = new DockPanel { Background = Bg, LastChildFill = true };
        var message = Text("", 11, Accent); DockPanel.SetDock(message, Dock.Bottom); root.Children.Add(message);
        void Say(string s, bool persist = false) { message.Text = s + (persist && !Save() ? Localizer.T(" (Could not save locally.)"," (Gagal menyimpan secara lokal.)") : ""); }
        var tabs = new TabControl { Background = Bg, Foreground = Ink, BorderThickness = new Thickness(0), Padding = new Thickness(0) };
        root.Children.Add(tabs);
        Tab(tabs, Localizer.T("Calendar","Kalender"), out var calendar); Tab(tabs, Localizer.T("Focus","Fokus"), out var focus); Tab(tabs, Localizer.T("Notes","Catatan"), out var notes); Tab(tabs, Localizer.T("Shelf","Berkas"), out var shelf); Tab(tabs, Localizer.T("Tools","Alat"), out var tools);
        var timerGrid = new Grid();timerGrid.ColumnDefinitions.Add(new ColumnDefinition());timerGrid.ColumnDefinitions.Add(new ColumnDefinition());var timerLeft=new StackPanel{Margin=new Thickness(0,0,3,0)};var timerRight=new StackPanel{Margin=new Thickness(3,0,0,0)};timerGrid.Children.Add(timerLeft);Grid.SetColumn(timerRight,1);timerGrid.Children.Add(timerRight);focus.Children.Add(timerGrid);var pom = Card(timerLeft, "Pomodoro");
        var clock = Text("25:00", 28); clock.FontWeight = FontWeights.Bold; pom.Children.Add(clock);
        var minutes = Input(Data.FocusMinutes.ToString(CultureInfo.InvariantCulture)); minutes.Width = 75;
        pom.Children.Add(Row(Text("Minutes (1–180)"), minutes));
        int Remaining() => Data.FocusUntil is DateTime end ? Math.Max(0, (int)Math.Ceiling((end - DateTime.UtcNow).TotalSeconds)) : Data.FocusRemaining;
        void ResetFocus()
        {
            if (!int.TryParse(minutes.Text, out var n) || n < 1 || n > 180) { Say("Enter 1–180 minutes."); return; }
            Data.FocusMinutes = n; Data.FocusRemaining = n * 60; Data.FocusUntil = null; Say(Localizer.T("Focus timer reset.","Timer fokus direset."), true);
        }
        pom.Children.Add(Row(Btn(Localizer.T("Start / resume","Mulai / lanjut"), () =>
        {
            if (Data.FocusUntil != null) return;
            if (Data.FocusRemaining <= 0) Data.FocusRemaining = Data.FocusMinutes * 60;
            if (minutes.Text != Data.FocusMinutes.ToString(CultureInfo.InvariantCulture))
            {
                if (!int.TryParse(minutes.Text, out int n) || n < 1 || n > 180) { Say("Enter 1–180 minutes."); return; }
                Data.FocusMinutes = n; Data.FocusRemaining = n * 60;
            }
            Data.FocusUntil = DateTime.UtcNow.AddSeconds(Data.FocusRemaining); Say(Localizer.T("Focus timer started.","Timer fokus dimulai."), true);
        }), Btn(Localizer.T("Pause","Jeda"), () => { Data.FocusRemaining = Remaining(); Data.FocusUntil = null; Say(Localizer.T("Focus paused.","Fokus dijeda."), true); }), Btn(Localizer.T("Reset","Reset"), ResetFocus)));
        var watch = Card(timerRight, Localizer.T("Stopwatch","Stopwatch"));
        var stopwatch = Text("00:00:00", 25); watch.Children.Add(stopwatch);
        TimeSpan Elapsed() => TimeSpan.FromTicks(Data.StopwatchElapsed) + (Data.StopwatchStart is DateTime start ? DateTime.UtcNow - start : TimeSpan.Zero);
        watch.Children.Add(Row(Btn(Localizer.T("Start","Mulai"), () => { if (Data.StopwatchStart == null) { Data.StopwatchStart = DateTime.UtcNow; Say(Localizer.T("Stopwatch started.","Stopwatch dimulai."), true); } }),
            Btn(Localizer.T("Pause","Jeda"), () => { Data.StopwatchElapsed = Math.Max(0, Elapsed().Ticks); Data.StopwatchStart = null; Say(Localizer.T("Stopwatch paused.","Stopwatch dijeda."), true); }),
            Btn(Localizer.T("Reset","Reset"), () => { Data.StopwatchElapsed = 0; Data.StopwatchStart = null; Say(Localizer.T("Stopwatch reset.","Stopwatch direset."), true); })));
        var calGrid=new Grid();calGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});calGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});var rem=new StackPanel{Margin=new Thickness(6,0,4,0)};var right=new StackPanel{Margin=new Thickness(4,0,4,0)};calGrid.Children.Add(rem);Grid.SetColumn(right,1);calGrid.Children.Add(right);calendar.Children.Add(calGrid);
        var date = new DatePicker { SelectedDate = DateTime.Today, Margin = new Thickness(0, 3, 0, 3) };
        var monthCal = new MiniCalendar { Height=190 };
        var showAll = new CheckBox { Content = Text(Localizer.T("Show all reminder dates","Tampilkan semua tanggal pengingat")), IsChecked = false, Margin = new Thickness(0, 4, 0, 4) };
        var time = Input(DateTime.Now.AddMinutes(10).ToString("HH:mm",CultureInfo.InvariantCulture)); var remText = Input();
        right.Children.Add(monthCal);var currentDay=Text(DateTime.Today.ToString("ddd, dd MMM"),20,Accent);rem.Children.Add(currentDay); rem.Children.Add(Row(Text(Localizer.T("Time (24h)","Waktu (24 jam)")), time));
        rem.Children.Add(remText);remText.ToolTip=Localizer.T("Reminder text","Isi pengingat");
        var remList = new StackPanel();
        ReminderRecord? editingReminder = null;
        var reminderMode = Text(Localizer.T("New reminder","Pengingat baru"), 11, Accent); rem.Children.Insert(rem.Children.IndexOf(remText),reminderMode);
        Button? saveReminder = null;
        void CancelReminderEdit()
        {
            editingReminder = null; reminderMode.Text = Localizer.T("New reminder","Pengingat baru"); if (saveReminder != null) saveReminder.Content = Localizer.T("Add reminder","Tambah pengingat");
            remText.Clear(); time.Text = DateTime.Now.AddMinutes(10).ToString("HH:mm",CultureInfo.InvariantCulture);
        }
        void RefreshReminders()
        {
            remList.Children.Clear();
            var selected = date.SelectedDate?.Date ?? DateTime.Today;
            var reminders = Data.Reminders.Where(r => showAll.IsChecked == true || r.Due.Date == selected).OrderBy(x => x.Due).ToArray();
            if (reminders.Length == 0) remList.Children.Add(Text(Localizer.T("No reminders for this selection.","Tidak ada pengingat pada tanggal ini."), 11, Muted));
            foreach (var r in reminders)
            {
                remList.Children.Add(Text($"{(r.Notified ? Localizer.T("[Done] ","[Selesai] ") : "")}{r.Due:g} - {r.Text}", 11, r.Notified ? Muted : Ink));
                remList.Children.Add(Row(Btn(Localizer.T("Edit reminder","Edit pengingat"), () =>
                {
                    editingReminder = r; date.SelectedDate = r.Due.Date; time.Text = r.Due.ToString("HH:mm",CultureInfo.InvariantCulture); remText.Text = r.Text;
                    reminderMode.Text = Localizer.T("Editing existing reminder","Sedang mengedit pengingat"); if (saveReminder != null) saveReminder.Content = Localizer.T("Save changes","Simpan perubahan"); remText.Focus();
                }), Btn(Localizer.T("Revoke","Cabut"), () =>
                {
                    if (!RevokeReminder(Data,r)) return;
                    if (editingReminder == r) CancelReminderEdit();
                    Say(Localizer.T("Reminder revoked. Undo is available.","Pengingat dicabut. Bisa dipulihkan."), true); RefreshReminders();
                })));
            }
        }
        saveReminder = Btn(Localizer.T("Add reminder","Tambah pengingat"), () =>
        {
            if (date.SelectedDate is not DateTime d || !TimeSpan.TryParseExact(time.Text.Trim(), @"hh\:mm", CultureInfo.InvariantCulture, out TimeSpan at) || at.TotalHours >= 24 || string.IsNullOrWhiteSpace(remText.Text)) { Say(Localizer.T("Choose a date, 24h time and reminder text.","Pilih tanggal, waktu 24 jam, dan isi pengingat.")); return; }
            DateTime due = d.Date + at;
            if (due <= DateTime.Now && (editingReminder == null || !editingReminder.Notified || editingReminder.Due != due)) { Say(Localizer.T("Choose a future time.","Pilih waktu yang belum lewat.")); return; }
            string text = remText.Text.Trim()[..Math.Min(300, remText.Text.Trim().Length)];
            if (editingReminder != null && Data.Reminders.Contains(editingReminder))
            {
                // Text-only edits retain notification state; explicitly scheduling a different future time rearms it.
                EditReminder(editingReminder,text,due);

                Say(Localizer.T("Reminder updated.","Pengingat diperbarui."), true);
            }
            else
            {
                if (Data.Reminders.Count >= 50) { Say(Localizer.T("Remove an old reminder first.","Hapus pengingat lama terlebih dahulu.")); return; }
                Data.Reminders.Add(new ReminderRecord { Due = due, Text = text }); Say(Localizer.T("Reminder added.","Pengingat ditambahkan."), true);
            }
            CancelReminderEdit(); RefreshReminders();
        });
        rem.Children.Add(Row(saveReminder, Btn(Localizer.T("Cancel edit","Batal edit"), CancelReminderEdit), Btn(Localizer.T("Undo revoke","Pulihkan"), () =>
        {
            var r = Data.RevokedReminder;
            if (r == null) { Say(Localizer.T("No revoked reminder to restore.","Tidak ada pengingat yang bisa dipulihkan.")); return; }
            if (Data.Reminders.Count >= 50) { Say(Localizer.T("Remove an old reminder first.","Hapus pengingat lama terlebih dahulu.")); return; }
            RestoreReminder(Data);
            date.SelectedDate = r.Due.Date; Say(Localizer.T("Reminder restored.","Pengingat dipulihkan."), true); RefreshReminders();
        })));
        right.Children.Add(showAll); rem.Children.Insert(1,remList);
        monthCal.SelectedDatesChanged += (_, _) => { if (monthCal.SelectedDate is DateTime selected && date.SelectedDate != selected) date.SelectedDate = selected; RefreshReminders(); };
        date.SelectedDateChanged += (_, _) => { currentDay.Text=(date.SelectedDate??DateTime.Today).ToString("ddd, dd MMM"); if (date.SelectedDate is DateTime selected && monthCal.SelectedDate != selected) { monthCal.SelectedDate = selected; monthCal.DisplayDate = selected; } RefreshReminders(); };
        showAll.Checked += (_, _) => RefreshReminders(); showAll.Unchecked += (_, _) => RefreshReminders(); RefreshReminders();

        var memo = Card(notes, Localizer.T("Quick notes - stored on this PC","Catatan singkat - tersimpan di PC ini"));
        var noteInput = Input(Data.Notes, true); noteInput.MaxLength = 30000; memo.Children.Add(noteInput);
        var debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        bool changingNote = false;
        void CommitNote()
        {
            debounce.Stop();
            if (!ChangeNote(Data,noteInput.Text)) return;
            Save();
        }
        memo.Children.Add(Row(Btn(Localizer.T("Save note","Simpan catatan"), () => { CommitNote(); Say(Localizer.T("Note saved.","Catatan disimpan.")); }), Btn(Localizer.T("Revert last saved edit","Pulihkan versi sebelumnya"), () =>
        {
            debounce.Stop();
            if (noteInput.Text != Data.Notes) { changingNote = true; noteInput.Text = Data.Notes; changingNote = false; Say(Localizer.T("Unsaved edit discarded.","Perubahan yang belum disimpan dibatalkan.")); return; }
            if (Data.PreviousNotes == null) { Say(Localizer.T("No previous version to restore.","Tidak ada versi sebelumnya.")); return; }
            string old = RestoreNote(Data)!;
            changingNote = true; noteInput.Text = old; changingNote = false; Say(Localizer.T("Previous note restored.","Catatan sebelumnya dipulihkan."), true);
        })));
        noteInput.TextChanged += (_, _) => { if (!changingNote) { debounce.Stop(); debounce.Start(); } };
        debounce.Tick += (_, _) => CommitNote();
        var todoCard = Card(notes, Localizer.T("To-do","Daftar tugas"));
        var todoInput = Input(); todoInput.MaxLength = 400; todoCard.Children.Add(todoInput);
        var todoList = new StackPanel(); TodoRecord? editingTodo = null; Button? saveTodo = null;
        void CancelTodoEdit() { editingTodo = null; todoInput.Clear(); if (saveTodo != null) saveTodo.Content = Localizer.T("Add task","Tambah tugas"); }
        void RefreshTodos()
        {
            todoList.Children.Clear();
            foreach (var t in Data.Todos.ToArray())
            {
                var cb = new CheckBox { Content = Text(t.Text), IsChecked = t.Done, Foreground = Ink, Margin = new Thickness(0, 3, 0, 0) };
                cb.Checked += (_, _) => { t.Done = true; Save(); }; cb.Unchecked += (_, _) => { t.Done = false; Save(); };
                todoList.Children.Add(cb);
                todoList.Children.Add(Row(Btn(Localizer.T("Edit","Edit"), () => { editingTodo = t; todoInput.Text = t.Text; if (saveTodo != null) saveTodo.Content = Localizer.T("Save task","Simpan tugas"); todoInput.Focus(); }),
                    Btn(Localizer.T("Revoke","Cabut"), () => { if (!RevokeTodo(Data,t)) return; if (editingTodo == t) CancelTodoEdit(); Say(Localizer.T("Task revoked. Undo is available.","Tugas dicabut. Bisa dipulihkan."), true); RefreshTodos(); })));
            }
        }
        saveTodo = Btn(Localizer.T("Add task","Tambah tugas"), () =>
        {
            if (string.IsNullOrWhiteSpace(todoInput.Text)) return;
            if (editingTodo != null && Data.Todos.Contains(editingTodo)) { editingTodo.Text = todoInput.Text.Trim(); Say(Localizer.T("Task updated.","Tugas diperbarui."), true); }
            else if (Data.Todos.Count < 100) { Data.Todos.Add(new TodoRecord { Text = todoInput.Text.Trim() }); Say(Localizer.T("Task added.","Tugas ditambahkan."), true); }
            else { Say(Localizer.T("Task list is full.","Daftar tugas penuh.")); return; }
            CancelTodoEdit(); RefreshTodos();
        });
        todoCard.Children.Add(Row(saveTodo, Btn(Localizer.T("Cancel edit","Batal edit"), CancelTodoEdit), Btn(Localizer.T("Undo revoke","Pulihkan"), () =>
        {
            var item = Data.RevokedTodo; if (item == null) { Say(Localizer.T("No revoked task to restore.","Tidak ada tugas yang bisa dipulihkan.")); return; }
            if (Data.Todos.Count >= 100) { Say(Localizer.T("Remove an old task first.","Hapus tugas lama terlebih dahulu.")); return; }
            RestoreTodo(Data); Say(Localizer.T("Task restored.","Tugas dipulihkan."), true); RefreshTodos();
        })));
        todoCard.Children.Add(todoList); RefreshTodos();
        var shelfCard = Card(shelf, Localizer.T("File shelf","Rak berkas"));
        shelfCard.Children.Add(Text(Localizer.T("Drop a file or folder. Only its path is saved; files are never copied or read.","Seret berkas atau folder. Hanya lokasinya disimpan; isinya tidak disalin atau dibaca."), 11, Muted));
        var shelfList = new StackPanel();
        void RefreshShelf()
        {
            shelfList.Children.Clear();
            foreach (string path in Data.Shelf.ToArray())
            {
                shelfList.Children.Add(Text(Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar)) is { Length: > 0 } name ? name : path));
                shelfList.Children.Add(Text(path, 10, Muted));
                shelfList.Children.Add(Row(Btn(Localizer.T("Open","Buka"), () => Say(Launch(path) ? Localizer.T("Opened file path.","Lokasi berkas dibuka.") : Localizer.T("File path unavailable.","Lokasi berkas tidak tersedia."))), Btn(Localizer.T("Remove","Hapus"), () => { Data.Shelf.Remove(path); Say(Localizer.T("Path removed.","Lokasi dihapus."), true); RefreshShelf(); })));
            }
        }
        var drop = new Border { AllowDrop = true, Background = Bg, BorderBrush = Accent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(12), Child = Text(Localizer.T("Drop files here","Seret berkas ke sini"), 12, Accent) };
        drop.DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None; e.Handled = true; };
        drop.Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
            int added = 0;
            foreach (string path in paths.Take(100))
            {
                if (Data.Shelf.Count >= 100) break;
                if (!Path.IsPathFullyQualified(path) || Data.Shelf.Contains(path, StringComparer.OrdinalIgnoreCase)) continue;
                Data.Shelf.Add(path); added++;
            }
            e.Handled = true; Say(Localizer.T($"{added} path(s) added.",$"{added} lokasi ditambahkan."), true); RefreshShelf();
        };
        shelfCard.Children.Add(drop); shelfCard.Children.Add(shelfList); RefreshShelf();

        var clip = Card(tools, Localizer.T("Clipboard history","Riwayat clipboard"));
        clip.Children.Add(Text(Localizer.T("Off by default. Opt in for text history in this session only. Clear or disable to remove entries.","Nonaktif secara default. Aktifkan untuk menyimpan riwayat teks selama sesi ini saja. Bersihkan atau nonaktifkan untuk menghapus riwayat."), 11, Muted));
        var opt = new CheckBox { Content = Text(Localizer.T("Enable clipboard history","Aktifkan riwayat clipboard")), IsChecked = false, Margin = new Thickness(0, 3, 0, 3) };
        clip.Children.Add(opt);
        var clips = new List<string>(); string? lastClip = null;
        var clipList = new StackPanel();
        void RefreshClip()
        {
            clipList.Children.Clear();
            foreach (string value in clips)
            {
                string preview = value.Length > 150 ? value[..150] + "…" : value;
                clipList.Children.Add(Row(Text(preview, 11), Btn(Localizer.T("Copy","Salin"), () => { try { Clipboard.SetText(value); lastClip = value; Say(Localizer.T("Copied.","Disalin.")); } catch { Say(Localizer.T("Clipboard is busy.","Clipboard sedang sibuk.")); } })));
            }
        }
        clip.Children.Add(Btn(Localizer.T("Clear history","Hapus riwayat"), () => { clips.Clear(); lastClip = null; if (opt.IsChecked == true) { try { if (Clipboard.ContainsText()) lastClip = Clipboard.GetText(); } catch { } } RefreshClip(); Say(Localizer.T("Clipboard history cleared.","Riwayat clipboard dibersihkan.")); }));
        clip.Children.Add(clipList);
        opt.Unchecked += (_, _) => { clips.Clear(); lastClip = null; RefreshClip(); Say(Localizer.T("Clipboard history disabled.","Riwayat clipboard dinonaktifkan.")); };
        var snip = Card(tools, Localizer.T("Screenshot & OCR","Tangkapan layar dan OCR"));
        snip.Children.Add(Row(Btn(Localizer.T("Screen snip","Ambil tangkapan layar"), () => Say(Launch("ms-screenclip:") ? Localizer.T("Snipping overlay opened.","Panel tangkapan layar dibuka.") : Localizer.T("Screen snip unavailable.","Tangkapan layar tidak tersedia."))), Btn(Localizer.T("Snipping Tool / OCR","Snipping Tool / OCR"), () => Say(Launch("SnippingTool.exe") ? Localizer.T("Open a screenshot, then choose Text Actions if available.","Buka tangkapan layar, lalu pilih Text Actions jika tersedia.") : Localizer.T("Snipping Tool unavailable. Try Win+Shift+S.","Snipping Tool tidak tersedia. Coba Win+Shift+S.")))));
        snip.Children.Add(Text("OCR uses Windows Snipping Tool’s Text Actions on supported Windows versions. Reon does not capture the screen or upload screenshots.", 10, Muted));
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        int polls = 0;
        void Update()
        {
            int seconds = Remaining(); clock.Text = $"{seconds / 60:00}:{seconds % 60:00}";

            var elapsed = Elapsed(); stopwatch.Text = $"{Math.Max(0, (int)elapsed.TotalHours):00}:{Math.Max(0, elapsed.Minutes):00}:{Math.Max(0, elapsed.Seconds):00}";
            if (++polls % 3 != 0) return;
            if (opt.IsChecked != true) return;
            try
            {
                if (!Clipboard.ContainsText()) { lastClip = null; return; }
                var value = Clipboard.GetText();
                if (string.IsNullOrEmpty(value) || value == lastClip) return;
                lastClip = value; if (value.Length > 16000) return;
                clips.Remove(value); clips.Insert(0, value); if (clips.Count > 10) clips.RemoveAt(clips.Count - 1); RefreshClip();
            }
            catch { }
        }
        timer.Tick += (_, _) => Update();
        void ShowReminder(string text) { Say(text); RefreshReminders(); Update(); }
        root.Loaded += (_, _) => { ReminderChanged -= ShowReminder; ReminderChanged += ShowReminder; timer.Start(); RefreshReminders(); Update(); };
        root.Unloaded += (_, _) => { ReminderChanged -= ShowReminder; timer.Stop(); CommitNote(); opt.IsChecked = false; };
        return root;
    }
}











