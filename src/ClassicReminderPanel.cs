using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace ReonNotch {
 public static class ClassicReminderPanel{
  sealed class Reminder { [JsonPropertyName("what")] public string What{get;set;}="";[JsonPropertyName("at")] public long At{get;set;} [JsonPropertyName("said")] public bool Said{get;set;} [JsonPropertyName("seen")] public bool Seen{get;set;} public Reminder Copy()=>new(){What=What,At=At,Said=Said,Seen=Seen};}
  static DateTime Epoch=new(1970,1,1,0,0,0,DateTimeKind.Unspecified);
  static string T(string e,string i)=>Localizer.T(e,i);
  static bool ClassicRunning(){try{var ps=Process.GetProcessesByName("pixelperch");try{return ps.Length>0;}finally{foreach(var p in ps)p.Dispose();}}catch{return true;}}
  static string Hash(byte[]? bytes)=>bytes==null?"missing":Convert.ToHexString(SHA256.HashData(bytes));
  static byte[]? Read(string path)=>File.Exists(path)?File.ReadAllBytes(path):null;
  static long Minutes(DateTime d)=>checked((long)(DateTime.SpecifyKind(d,DateTimeKind.Unspecified)-Epoch).TotalMinutes);
  static DateTime Date(long minutes)=>Epoch.AddMinutes(minutes);
  public static string SelfTest(){var date=new DateTime(2031,3,7,12,30,0);if(Date(Minutes(date))!=date)throw new Exception("Classic date conversion");var r=new Reminder{What="Example",At=Minutes(date),Said=true,Seen=true};var copy=JsonSerializer.Deserialize<Reminder>(JsonSerializer.Serialize(r))!;if(copy.What!="Example"||copy.At!=r.At||!copy.Said||!copy.Seen)throw new Exception("Classic data schema");return "Classic reminder schema and local time conversion OK";}
  public static FrameworkElement Create(string exe){
   var p=new StackPanel{Margin=new Thickness(8)};string path=Path.Combine(Path.GetDirectoryName(exe)??"","data","reminders.json");
   var title=new TextBlock{Text=T("Edit original PixelPerch reminders","Edit pengingat PixelPerch asli"),FontSize=18,FontWeight=FontWeights.SemiBold};p.Children.Add(title);
   p.Children.Add(new TextBlock{Text=T("Close PixelPerch from its tray menu before loading or saving. This editor never stops it or modifies the file while it is running.","Tutup PixelPerch lewat menu tray sebelum memuat atau menyimpan. Editor tidak akan mematikan aplikasi atau mengubah file saat sedang berjalan."),TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,5,0,8)});
   var notice=new TextBlock{Text="",TextWrapping=TextWrapping.Wrap,FontSize=11};notice.SetResourceReference(TextBlock.ForegroundProperty,"NotchAccent");p.Children.Add(notice);
   var list=new ListBox{MinHeight=105,Height=132,Background=(Brush)Application.Current.Resources["PanelBackground"],Foreground=(Brush)Application.Current.Resources["NotchText"],BorderThickness=new Thickness(0),Margin=new Thickness(0,5,0,5)};p.Children.Add(list);
   var note=new TextBox{MaxLength=300,Margin=new Thickness(0,3,0,3)};
   var date=new DatePicker{SelectedDate=DateTime.Today,Margin=new Thickness(0,3,3,3)};
   var time=new TextBox{Text="09:00",Width=65,Margin=new Thickness(3)};
   var row=new WrapPanel();row.Children.Add(date);row.Children.Add(time);p.Children.Add(row);p.Children.Add(note);
   var controls=new WrapPanel();p.Children.Add(controls);
   var entries=new List<Reminder>();Reminder? revoked=null;int revokedIndex=-1;string? hash=null;bool dirty=false;
   void Say(string msg){notice.Text=msg;}
   void Refresh(){int i=list.SelectedIndex;list.Items.Clear();foreach(var r in entries){string when;try{when=Date(r.At).ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture);}catch{when="?";}var t=new TextBlock{Text=when+"  "+(r.Said?"✓ ":"")+r.What,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(2)};list.Items.Add(t);}if(i>=0&&i<entries.Count)list.SelectedIndex=i;}
   Button Add(string text,Action a){var b=new Button{Content=text,MinHeight=28,Padding=new Thickness(8,4,8,4)};b.Click+=(_,_)=>a();controls.Children.Add(b);return b;}
   list.SelectionChanged+=(_,_)=>{if(list.SelectedIndex<0||list.SelectedIndex>=entries.Count)return;var r=entries[list.SelectedIndex];note.Text=r.What;try{var dt=Date(r.At);date.SelectedDate=dt.Date;time.Text=dt.ToString("HH:mm",CultureInfo.InvariantCulture);}catch{}};
   Add(T("Load / refresh","Muat / refresh"),()=>{if(ClassicRunning()){Say(T("PixelPerch is still open. Exit it from the tray, then retry.","PixelPerch masih terbuka. Keluar lewat tray, lalu coba lagi."));return;}if(dirty&&MessageBox.Show(T("Discard unsaved edits?","Buang perubahan yang belum disimpan?"),"Reon",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
    try{if(!File.Exists(exe)){Say(T("Original app was not found.","Aplikasi asli tidak ditemukan."));return;}var bytes=Read(path);var parsed=bytes==null?new List<Reminder>():JsonSerializer.Deserialize<List<Reminder>>(bytes)??throw new InvalidDataException("Invalid reminder list");if(parsed.Count>200||parsed.Any(x=>x.What==null))throw new InvalidDataException("Unexpected format");entries=parsed;hash=Hash(bytes);dirty=false;revoked=null;Refresh();Say(T("Loaded. Select a reminder to edit or revoke.","Dimuat. Pilih pengingat untuk edit atau cabut."));}catch(Exception ex){Say(T("Load refused: ","Gagal muat: ")+ex.Message);}});
   Add(T("Apply edit","Terapkan edit"),()=>{int i=list.SelectedIndex;if(hash==null||i<0||i>=entries.Count||date.SelectedDate is not DateTime d||!TimeSpan.TryParseExact(time.Text.Trim(),@"hh\:mm",CultureInfo.InvariantCulture,out var tm)||tm.TotalHours>=24||string.IsNullOrWhiteSpace(note.Text)){Say(T("Select a reminder, then enter date, 24h time and text.","Pilih pengingat, lalu isi tanggal, jam 24 jam dan teks."));return;}var r=entries[i];long at=Minutes(d.Date+tm);if(at!=r.At){if(d.Date+tm<=DateTime.Now){Say(T("Choose a future date.","Pilih waktu mendatang."));return;}r.Said=false;r.Seen=false;}r.At=at;r.What=note.Text.Trim();dirty=true;entries=entries.OrderBy(x=>x.At).ToList();Refresh();Say(T("Edited locally; click Save to commit.","Edit lokal; klik Simpan untuk menerapkan."));});
   Add(T("Revoke","Cabut"),()=>{int i=list.SelectedIndex;if(hash==null||i<0||i>=entries.Count)return;revoked=entries[i].Copy();revokedIndex=i;entries.RemoveAt(i);dirty=true;Refresh();Say(T("Removed in editor. Undo is available.","Dihapus di editor. Bisa dipulihkan."));});
   Add(T("Undo revoke","Pulihkan"),()=>{if(revoked==null)return;entries.Insert(Math.Clamp(revokedIndex,0,entries.Count),revoked);revoked=null;dirty=true;Refresh();Say(T("Restored; click Save to commit.","Dipulihkan; klik Simpan untuk menerapkan."));});
   Add(T("Save changes","Simpan perubahan"),()=>{if(!dirty||hash==null){Say(T("No pending edits.","Tidak ada perubahan."));return;}if(ClassicRunning()){Say(T("Exit PixelPerch first; no files changed.","Keluar PixelPerch dulu; file tidak berubah."));return;}
    try{var old=Read(path);if(Hash(old)!=hash){Say(T("The file changed. Refresh before saving; nothing overwritten.","File berubah. Refresh sebelum simpan; tidak ditimpa."));return;}if(!Directory.Exists(Path.GetDirectoryName(path)))throw new DirectoryNotFoundException();var next=JsonSerializer.SerializeToUtf8Bytes(entries.OrderBy(x=>x.At).ToList());string tmp=path+".reon-tmp";if(File.Exists(tmp))throw new IOException("Temporary file already exists");File.WriteAllBytes(tmp,next);try{if(ClassicRunning()||Hash(Read(path))!=hash)throw new IOException("PixelPerch started or data changed");if(old!=null){string backup=path+".reon-backup-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff",CultureInfo.InvariantCulture);File.Copy(path,backup,false);}File.Move(tmp,path,true);hash=Hash(next);dirty=false;Say(T("Saved. You can reopen PixelPerch.","Disimpan. PixelPerch bisa dibuka lagi."));}finally{if(File.Exists(tmp))File.Delete(tmp);}}
    catch(Exception ex){Say(T("Save refused: ","Gagal simpan: ")+ex.Message);}});
   Add(T("Open PixelPerch","Buka PixelPerch"),()=>{if(dirty){Say(T("Save or undo edits first.","Simpan atau batalkan perubahan dulu."));return;}try{if(!ClassicRunning()&&File.Exists(exe))Process.Start(new ProcessStartInfo(exe){UseShellExecute=true});}catch(Exception ex){Say(ex.Message);}});
   Say(T("No reminder data is loaded until you click Load.","Data pengingat tidak dibaca sebelum klik Muat."));return p;
  }
 }
}

