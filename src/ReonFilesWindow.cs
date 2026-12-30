using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.VisualBasic.FileIO;
using Path = System.IO.Path;
namespace ReonNotch {
 internal sealed record FileItem(string Name,string FullPath,bool IsFolder,long Bytes,DateTime Modified,string Type,bool IsLink=false){
  public string SizeLabel=>IsFolder&&Bytes<0?"—":FileEngine.Size(Bytes);
  public string ModifiedLabel=>Modified==DateTime.MinValue?"—":Modified.ToString("dd MMM yyyy HH:mm");
  public string Icon=>IsFolder?"\uE8B7":Type=="IMAGE"?"\uEB9F":Type=="VIDEO"?"\uE714":Type=="AUDIO"?"\uE8D6":"\uE8A5";
 }
 internal sealed record DiskItem(string Name,string Path,long Capacity,long Free,string Kind){public long Used=>Math.Max(0,Capacity-Free);}
 internal sealed record FolderShortcut(string Name,string Path,string Glyph);
 internal sealed record ScanItem(string Name,string FullPath,bool IsFolder,long Bytes,long Files,long Folders,int Skipped){
  public string SizeLabel=>FileEngine.Size(Bytes);
  public double SharePercent {get;init;}
  public string ShareLabel=>$"{SharePercent:0.#}%";
  public string Icon=>IsFolder?"\uE8B7":"\uE8A5";
  public string CountLabel=>IsFolder?$"{Files:N0} files · {Folders:N0} folders":"File";
 }
 internal sealed record ScanResult(IReadOnlyList<ScanItem> Groups,IReadOnlyList<ScanItem> Largest,long Bytes,long Files,int Skipped,TimeSpan Elapsed);
 internal static class FileEngine {
  public static string Size(long b){if(b<0)return "—";double n=b;string[] unit={"B","KB","MB","GB","TB","PB"};int i=0;while(n>=1024&&i<unit.Length-1){n/=1024;i++;}return i==0?$"{n:0} B":$"{n:0.##} {unit[i]}";}
  static EnumerationOptions Options()=>new(){IgnoreInaccessible=false,RecurseSubdirectories=false,AttributesToSkip=0,ReturnSpecialDirectories=false};
  static string Kind(string ext)=>ext.ToLowerInvariant() switch{".jpg" or ".jpeg" or ".png" or ".bmp" or ".gif" or ".webp" or ".ico"=>"IMAGE",".mp4" or ".mkv" or ".mov" or ".avi" or ".webm"=>"VIDEO",".mp3" or ".wav" or ".flac" or ".ogg" or ".m4a"=>"AUDIO",".zip" or ".rar" or ".7z" or ".tar"=>"ARCHIVE",".pdf"=>"PDF",".exe" or ".msi"=>"APP",_=>string.IsNullOrEmpty(ext)?"FILE":ext.TrimStart('.').ToUpperInvariant()};
  public static FileItem[] List(string folder,CancellationToken token){
   var list=new List<FileItem>();
   foreach(var f in new DirectoryInfo(folder).EnumerateFileSystemInfos("*",Options())){
    token.ThrowIfCancellationRequested();
    try{var a=f.Attributes;bool dir=(a&FileAttributes.Directory)!=0;bool link=(a&FileAttributes.ReparsePoint)!=0;
     list.Add(new FileItem(f.Name,f.FullName,dir,dir?-1:((FileInfo)f).Length,f.LastWriteTime,dir?"Folder":Kind(f.Extension),link));
    } catch(IOException){} catch(UnauthorizedAccessException){} catch(SecurityException){}
   }
   return list.OrderByDescending(x=>x.IsFolder).ThenBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
  }
  public static DiskItem[] Disks(){
   var d=new List<DiskItem>();foreach(var v in DriveInfo.GetDrives())try{if(v.IsReady){string name=string.IsNullOrWhiteSpace(v.VolumeLabel)?v.Name.TrimEnd('\\'):v.VolumeLabel+" ("+v.Name.TrimEnd('\\')+")";d.Add(new DiskItem(name,v.RootDirectory.FullName,v.TotalSize,v.AvailableFreeSpace,v.DriveType.ToString()));}}catch{}
   return d.ToArray();
  }
  [DllImport("shell32.dll")]static extern int SHGetKnownFolderPath(ref Guid id,uint flags,IntPtr token,out IntPtr path);
  static string Known(string guid,string fallback){
   IntPtr p=IntPtr.Zero;try{var id=Guid.Parse(guid);if(SHGetKnownFolderPath(ref id,0,IntPtr.Zero,out p)==0&&p!=IntPtr.Zero)return Marshal.PtrToStringUni(p)??fallback;}catch{}finally{if(p!=IntPtr.Zero)Marshal.FreeCoTaskMem(p);}return fallback;
  }
  public static FolderShortcut[] Shortcuts(){
   string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
   return new[]{
    new FolderShortcut("Desktop",Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"\uE8FC"),
    new FolderShortcut("Downloads",Known("374DE290-123F-4565-9164-39C4925E467B",Path.Combine(home,"Downloads")),"\uE896"),
    new FolderShortcut("Documents",Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"\uE8A5"),
    new FolderShortcut("Pictures",Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),"\uEB9F"),
    new FolderShortcut("Videos",Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),"\uE714"),
    new FolderShortcut("Music",Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),"\uE8D6")
   }.Where(x=>!string.IsNullOrWhiteSpace(x.Path)).ToArray();
  }
  // Logical sizes; skips junctions, symlinks and inaccessible content. No write operations.
  sealed class Acc { public long Bytes,Files,Folders;public int Skipped; }
  static void AddTop(PriorityQueue<ScanItem,long> heap,ScanItem f){if(heap.Count<30)heap.Enqueue(f,f.Bytes);else if(heap.TryPeek(out _,out var min)&&f.Bytes>min){heap.Dequeue();heap.Enqueue(f,f.Bytes);}}
  static void FileOne(FileInfo f,Acc a,PriorityQueue<ScanItem,long> biggest){
   try{if((f.Attributes&FileAttributes.ReparsePoint)!=0){a.Skipped++;return;}long len=f.Length;a.Bytes+=len;a.Files++;AddTop(biggest,new ScanItem(f.Name,f.FullName,false,len,1,0,0));}catch(IOException){a.Skipped++;}catch(UnauthorizedAccessException){a.Skipped++;}catch(SecurityException){a.Skipped++;}
  }
  static void FolderWalk(string root,Acc a,PriorityQueue<ScanItem,long> biggest,CancellationToken token,Action<string>? notify){
   var stack=new Stack<string>();stack.Push(root);long last=0;
   while(stack.Count>0){
    token.ThrowIfCancellationRequested();var dir=stack.Pop();
    if(Environment.TickCount64-last>=180){last=Environment.TickCount64;notify?.Invoke($"Scanning… {a.Files:N0} files · {Size(a.Bytes)}");}
    try{
     var di=new DirectoryInfo(dir);
     if((di.Attributes&FileAttributes.ReparsePoint)!=0){a.Skipped++;continue;}
     a.Folders++;
     foreach(var f in di.EnumerateFileSystemInfos("*",Options())){
      token.ThrowIfCancellationRequested();try{var attr=f.Attributes;if((attr&FileAttributes.ReparsePoint)!=0){a.Skipped++;continue;}if((attr&FileAttributes.Directory)!=0)stack.Push(f.FullName);else FileOne((FileInfo)f,a,biggest);}catch(IOException){a.Skipped++;}catch(UnauthorizedAccessException){a.Skipped++;}catch(SecurityException){a.Skipped++;}
     }
    }catch(IOException){a.Skipped++;}catch(UnauthorizedAccessException){a.Skipped++;}catch(SecurityException){a.Skipped++;}
   }
  }
  public static ScanResult Scan(string root,CancellationToken token,Action<string>? notify=null){
   var sw=Stopwatch.StartNew();var groups=new List<ScanItem>();var biggest=new PriorityQueue<ScanItem,long>();
   var total=new Acc();
   var di=new DirectoryInfo(root);
   if((di.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("This location is a junction or link; select its real path.");
   try{
    foreach(var f in di.EnumerateFileSystemInfos("*",Options())){
     token.ThrowIfCancellationRequested();var a=new Acc();bool isDir=false;
     try{var attr=f.Attributes;isDir=(attr&FileAttributes.Directory)!=0;if((attr&FileAttributes.ReparsePoint)!=0)a.Skipped++;else if(isDir)FolderWalk(f.FullName,a,biggest,token,notify);else FileOne((FileInfo)f,a,biggest);}catch(IOException){a.Skipped++;}catch(UnauthorizedAccessException){a.Skipped++;}
     groups.Add(new ScanItem(f.Name,f.FullName,isDir,a.Bytes,a.Files,a.Folders,a.Skipped));total.Bytes+=a.Bytes;total.Files+=a.Files;total.Folders+=a.Folders;total.Skipped+=a.Skipped;
    }
   } catch(UnauthorizedAccessException){total.Skipped++;}catch(SecurityException){total.Skipped++;}catch(IOException){total.Skipped++;}
   return new ScanResult(groups.OrderByDescending(x=>x.Bytes).ToArray(),biggest.UnorderedItems.Select(x=>x.Element).OrderByDescending(x=>x.Bytes).ToArray(),total.Bytes,total.Files,total.Skipped,sw.Elapsed);
  }
  public static ScanResult ScanFolders(FolderShortcut[] shortcuts,CancellationToken token,Action<string>? notify){
   var sw=Stopwatch.StartNew();var groups=new List<ScanItem>();var biggest=new PriorityQueue<ScanItem,long>();var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   int skipped=0;long total=0,files=0;
   foreach(var x in shortcuts){
    token.ThrowIfCancellationRequested();if(!seen.Add(Path.GetFullPath(x.Path)))continue;
    var a=new Acc();try{FolderWalk(x.Path,a,biggest,token,s=>notify?.Invoke(x.Name+" · "+s));}catch(IOException){a.Skipped++;}
    groups.Add(new ScanItem(x.Name,x.Path,true,a.Bytes,a.Files,a.Folders,a.Skipped));total+=a.Bytes;files+=a.Files;skipped+=a.Skipped;
   }
   return new ScanResult(groups.OrderByDescending(x=>x.Bytes).ToArray(),biggest.UnorderedItems.Select(x=>x.Element).OrderByDescending(x=>x.Bytes).ToArray(),total,files,skipped,sw.Elapsed);
  }
  static bool IsWithin(string path,string parent){var p=Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;return Path.GetFullPath(path).StartsWith(p,StringComparison.OrdinalIgnoreCase);}
  public static string SafeName(string name){name=name.Trim();if(name.Length==0||name=="."||name==".."||name.EndsWith('.')||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||Path.GetFileName(name)!=name)throw new IOException("Invalid file/folder name.");return name;}
  public static void Transfer(string from,string targetFolder,bool move,CancellationToken token){
   token.ThrowIfCancellationRequested();var attrs=File.GetAttributes(from);if((attrs&FileAttributes.ReparsePoint)!=0)throw new IOException("Junctions and symbolic links are not copied.");
   bool dir=(attrs&FileAttributes.Directory)!=0;string dest=Path.Combine(targetFolder,Path.GetFileName(from.TrimEnd('\\','/')));
   if(File.Exists(dest)||Directory.Exists(dest))throw new IOException("Destination already exists; no overwrite.");
   if(dir&&(IsWithin(targetFolder,from)||string.Equals(Path.GetFullPath(targetFolder),Path.GetFullPath(from),StringComparison.OrdinalIgnoreCase)))throw new IOException("Cannot place a folder inside itself.");
   if(move){if(dir)Directory.Move(from,dest);else File.Move(from,dest);return;}
   if(!dir){File.Copy(from,dest,false);return;}
   // Iterative directory copy; never follows reparse points and never overwrites.
   var stack=new Stack<(string source,string dest)>();stack.Push((from,dest));while(stack.Count>0){token.ThrowIfCancellationRequested();var p=stack.Pop();Directory.CreateDirectory(p.dest);foreach(var f in new DirectoryInfo(p.source).EnumerateFileSystemInfos("*",Options())){token.ThrowIfCancellationRequested();var a=f.Attributes;if((a&FileAttributes.ReparsePoint)!=0)throw new IOException("Copy stopped on a junction/link. Completed files remain at destination.");string to=Path.Combine(p.dest,f.Name);if((a&FileAttributes.Directory)!=0)stack.Push((f.FullName,to));else File.Copy(f.FullName,to,false);}}
  }
  public static string SelfTest(){
   string dir=Path.Combine(Path.GetTempPath(),"ReonFilesTest-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
   try{
    string a=Path.Combine(dir,"Documents");Directory.CreateDirectory(a);File.WriteAllBytes(Path.Combine(a,"a.bin"),new byte[1024]);Directory.CreateDirectory(Path.Combine(a,"child"));File.WriteAllBytes(Path.Combine(a,"child","b.bin"),new byte[2048]);File.WriteAllBytes(Path.Combine(dir,"root.txt"),new byte[10]);
    var l=List(dir,CancellationToken.None);if(l.Length!=2||!l[0].IsFolder)throw new Exception("List sort failed.");
    var s=Scan(dir,CancellationToken.None);if(s.Bytes!=3082||s.Files!=3||s.Largest[0].Bytes!=2048||s.Groups[0].Name!="Documents")throw new Exception("Scan math failed.");
    string dest=Path.Combine(dir,"dest");Directory.CreateDirectory(dest);Transfer(Path.Combine(dir,"root.txt"),dest,false,CancellationToken.None);if(new FileInfo(Path.Combine(dest,"root.txt")).Length!=10)throw new Exception("Copy failed.");
    bool refused=false;try{Transfer(Path.Combine(dir,"root.txt"),dest,false,CancellationToken.None);}catch(IOException){refused=true;}if(!refused)throw new Exception("Overwrite was not blocked.");
    using var ct=new CancellationTokenSource();ct.Cancel();bool cancelled=false;try{List(dir,ct.Token);}catch(OperationCanceledException){cancelled=true;}if(!cancelled)throw new Exception("Cancel failed.");
    return "Reon Files: exact recursive size, largest file, folder-first sorting, safe copy, overwrite protection, cancellation PASS";
   }finally{Directory.Delete(dir,true);}
  }
 }
 internal sealed class FileTab {
  public string Path,Search="";public FileItem[] Snapshot=Array.Empty<FileItem>();public readonly List<string> History=new();public int Index=-1;public Button? Button;
  public FileTab(string path){Path=path;}
 }
 public sealed class ReonFilesWindow:Window {
  readonly Preferences prefs;readonly Grid top=new(); readonly StackPanel tabs=new(){Orientation=Orientation.Horizontal};readonly Grid content=new(); readonly StackPanel side=new();
  readonly TextBox address=new(){MinHeight=33}; readonly TextBox search=new(){Width=215,MinHeight=33}; readonly TextBlock searchHint=new(){IsHitTestVisible=false,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,0),FontSize=12};readonly TextBlock status=new(),location=new(),count=new(),modeText=new();
  readonly DataGrid files=new(),groups=new(),largest=new(); readonly TextBlock scanState=new(),scanSummary=new(),scanTitle=new();readonly StackPanel driveCards=new(){Orientation=Orientation.Horizontal};
  readonly List<FileTab> pages=new();FileTab? current;CancellationTokenSource? navigation,filter,scan,operation;bool suppressSearch,closed,storage,scanning;string scanPath="";bool scanPersonal;string[] transfer=Array.Empty<string>();bool cut; int listingVersion,scanVersion;
  readonly FolderShortcut[] shortcuts=FileEngine.Shortcuts();DiskItem[] disks=Array.Empty<DiskItem>();
  readonly Brush ink=Brush("#101719"),pane=Brush("#182529"),card=Brush("#213239"),text=Brush("#F3F7F5"),muted=Brush("#ADC0BE"),mint=Brush("#9FE6BF"),line=Brush("#34484A");
  static SolidColorBrush Brush(string hex)=>new((Color)ColorConverter.ConvertFromString(hex));
  string T(string en,string id)=>Localizer.T(en,id);
  Button Btn(string title,Action click,bool accent=false){var b=new Button{Content=new TextBlock{Text=title,Foreground=accent?ink:text,TextWrapping=TextWrapping.NoWrap},Margin=new Thickness(3),MinHeight=32,Padding=new Thickness(12,5,12,5),FontSize=12,ToolTip=title,Background=accent?mint:card,Foreground=accent?ink:text,BorderBrush=line};System.Windows.Automation.AutomationProperties.SetName(b,title);b.Click+=(_,_)=>click();return b;}
  TextBlock Text(string s,double size=13,bool bold=false,Brush? fg=null)=>new(){Text=s,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Foreground=fg??text,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
  Border Wrap(UIElement e,Brush? bg=null,Thickness? pad=null)=>new(){Child=e,Background=bg??pane,CornerRadius=new CornerRadius(12),Padding=pad??new Thickness(12),BorderThickness=new Thickness(1),BorderBrush=line,Margin=new Thickness(0,0,0,8)};
  public ReonFilesWindow(Preferences p,string? initial=null){
   prefs=p;Title="Reon Files · Explorer & Storage";Width=1180;Height=740;MinWidth=840;MinHeight=580;WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=ink;Foreground=text;
   var root=new Grid{Margin=new Thickness(14)};root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});root.RowDefinitions.Add(new(){Height=GridLength.Auto});
   var head=new DockPanel{Margin=new Thickness(0,0,0,8),LastChildFill=true};
   var right=new StackPanel{Orientation=Orientation.Horizontal};right.Children.Add(Btn(T("Explorer","Explorer"),()=>ShowBrowser()));right.Children.Add(Btn(T("Storage","Storage"),()=>ShowStorage(),true));right.Children.Add(Btn(T("New tab","Tab baru"),()=>AddTab(current?.Path??Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))));right.Children.Add(Btn(Localizer.IsIndonesian?"EN":"ID",()=>{prefs.Language=Localizer.IsIndonesian?"English":"Bahasa Indonesia";prefs.Save();Localizer.Set(prefs.Language);MessageBox.Show(T("Restart Reon Files to refresh all labels.","Buka ulang Reon Files untuk memperbarui semua label."));}));DockPanel.SetDock(right,Dock.Right);head.Children.Add(right);
   var brand=new StackPanel();brand.Children.Add(Text("REON  /  FILES",25,true,mint));brand.Children.Add(Text(T("A calm workspace for your files","Workspace ringkas untuk file lu")+"  ·  by @id_reon16",12,false,muted));head.Children.Add(brand);root.Children.Add(head);
   var tabStrip=new ScrollViewer{Content=tabs,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new Thickness(0,0,0,6)};Grid.SetRow(tabStrip,1);root.Children.Add(tabStrip);
   var body=new Grid();body.ColumnDefinitions.Add(new(){Width=new GridLength(218)});body.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
   var sidebar=new ScrollViewer{Content=side,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new Thickness(0,0,12,0)};body.Children.Add(sidebar);Grid.SetColumn(content,1);body.Children.Add(content);Grid.SetRow(body,2);root.Children.Add(body);
   status.Foreground=muted;status.FontSize=12;status.TextWrapping=TextWrapping.Wrap;status.Margin=new Thickness(2,7,0,0);Grid.SetRow(status,3);root.Children.Add(status);Content=root;
   BuildFilesGrid();BuildStorageGrids();BuildSidebar();ShowBrowser();Loaded+=(_,_)=>{if(pages.Count==0)AddTab(string.IsNullOrWhiteSpace(initial)?Environment.GetFolderPath(Environment.SpecialFolder.UserProfile):initial);};
   Loaded+=async(_,_)=>{try{int dark=1;DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(this).Handle,20,ref dark,sizeof(int));}catch{}try{disks=await Task.Run(FileEngine.Disks);if(!closed)BuildSidebar();}catch{}};
   PreviewKeyDown+=Keys;Closed+=(_,_)=>{closed=true;navigation?.Cancel();filter?.Cancel();scan?.Cancel();operation?.Cancel();};
  }
  [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
  void BuildSidebar(){
   side.Children.Clear();var quick=new StackPanel();quick.Children.Add(Text(T("QUICK ACCESS","AKSES CEPAT"),12,true,mint));
   foreach(var x in shortcuts){var b=Btn(x.Name,()=>Navigate(x.Path));var stack=new StackPanel{Orientation=Orientation.Horizontal};stack.Children.Add(new TextBlock{Text=x.Glyph,FontFamily=new FontFamily("Segoe MDL2 Assets"),Foreground=mint,FontSize=15,Margin=new Thickness(0,0,10,0)});stack.Children.Add(Text(x.Name,12,false,text));b.Content=stack;b.HorizontalContentAlignment=HorizontalAlignment.Left;quick.Children.Add(b);}
   side.Children.Add(Wrap(quick));var ds=new StackPanel();ds.Children.Add(Text(T("DRIVES","DRIVE"),12,true,mint));if(disks.Length==0)ds.Children.Add(Text(T("Loading drives…","Memuat drive…"),12,false,muted));
   foreach(var d in disks){
    var st=new StackPanel();var open=Btn(d.Name,()=>Navigate(d.Path));st.Children.Add(open);var progress=new ProgressBar{Height=5,Minimum=0,Maximum=100,Value=d.Capacity>0?100.0*d.Used/d.Capacity:0,Foreground=mint,Background=line,Margin=new Thickness(5,3,5,3)};st.Children.Add(progress);st.Children.Add(Text($"{FileEngine.Size(d.Free)} {T("free of","kosong dari")} {FileEngine.Size(d.Capacity)}",11,false,muted));st.Children.Add(Btn(T("Analyze drive","Analisis drive"),()=>{ShowStorage();StartScan(d.Path,false);}));ds.Children.Add(st);
   }
   side.Children.Add(Wrap(ds));var extra=new StackPanel();extra.Children.Add(Btn(T("Personal folder sizes","Ukuran folder pribadi"),()=>{ShowStorage();StartScan("",true);},true));extra.Children.Add(Btn(T("Refresh drives","Refresh drive"),async()=>{disks=await Task.Run(FileEngine.Disks);if(!closed)BuildSidebar();if(storage)ShowStorage();}));extra.Children.Add(Text(T("Scans are read-only. No automatic cleanup.","Scan hanya membaca. Tidak menghapus otomatis."),11,false,muted));side.Children.Add(Wrap(extra));
  }
  void GridStyle(DataGrid data){
   data.AutoGenerateColumns=false;data.CanUserAddRows=false;data.CanUserDeleteRows=false;data.IsReadOnly=true;data.SelectionMode=DataGridSelectionMode.Extended;data.SelectionUnit=DataGridSelectionUnit.FullRow;data.GridLinesVisibility=DataGridGridLinesVisibility.None;data.HeadersVisibility=DataGridHeadersVisibility.Column;data.RowHeight=33;data.Background=pane;data.Foreground=text;data.BorderBrush=line;data.BorderThickness=new Thickness(1);data.RowBackground=pane;data.AlternatingRowBackground=Brush("#1C2A2E");data.Resources[SystemColors.InactiveSelectionHighlightBrushKey]=Brush("#2D6150");data.Resources[SystemColors.InactiveSelectionHighlightTextBrushKey]=Brushes.White;data.Resources[SystemColors.HighlightBrushKey]=Brush("#2D6150");data.Resources[SystemColors.HighlightTextBrushKey]=Brushes.White;data.EnableRowVirtualization=true;data.EnableColumnVirtualization=true;VirtualizingPanel.SetVirtualizationMode(data,VirtualizationMode.Recycling);ScrollViewer.SetCanContentScroll(data,true);
   var rowStyle=new Style(typeof(DataGridRow));rowStyle.Setters.Add(new Setter(Control.ForegroundProperty,text));var selected=new Trigger{Property=DataGridRow.IsSelectedProperty,Value=true};selected.Setters.Add(new Setter(Control.BackgroundProperty,Brush("#2D6150")));selected.Setters.Add(new Setter(Control.ForegroundProperty,Brushes.White));rowStyle.Triggers.Add(selected);data.RowStyle=rowStyle;
   var hdr=new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));hdr.Setters.Add(new Setter(Control.ForegroundProperty,mint));hdr.Setters.Add(new Setter(Control.BackgroundProperty,card));hdr.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(9,8,9,8)));hdr.Setters.Add(new Setter(Control.FontWeightProperty,FontWeights.SemiBold));data.ColumnHeaderStyle=hdr;
   var cell=new Style(typeof(DataGridCell));cell.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(0)));cell.Setters.Add(new Setter(Control.ForegroundProperty,text));var sc=new Trigger{Property=DataGridCell.IsSelectedProperty,Value=true};sc.Setters.Add(new Setter(Control.BackgroundProperty,Brush("#2D6150")));sc.Setters.Add(new Setter(Control.ForegroundProperty,Brushes.White));cell.Triggers.Add(sc);data.CellStyle=cell;
  }
  void Column(DataGrid d,string heading,string binding,double width,string? sort=null,bool star=false){
   var c=new DataGridTextColumn{Header=heading,Binding=new Binding(binding),Width=star?new DataGridLength(width,DataGridLengthUnitType.Star):new DataGridLength(width),SortMemberPath=sort??binding};
   var st=new Style(typeof(TextBlock));st.Setters.Add(new Setter(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis));st.Setters.Add(new Setter(TextBlock.MarginProperty,new Thickness(8,0,4,0)));st.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty,VerticalAlignment.Center));st.Setters.Add(new Setter(TextBlock.TextWrappingProperty,TextWrapping.NoWrap));c.ElementStyle=st;d.Columns.Add(c);
  }
  void IconColumn(DataGrid d,string heading){
   var panel=new FrameworkElementFactory(typeof(StackPanel));panel.SetValue(StackPanel.OrientationProperty,Orientation.Horizontal);panel.SetValue(FrameworkElement.MarginProperty,new Thickness(9,0,4,0));
   var ico=new FrameworkElementFactory(typeof(TextBlock));ico.SetBinding(TextBlock.TextProperty,new Binding("Icon"));ico.SetValue(TextBlock.FontFamilyProperty,new FontFamily("Segoe MDL2 Assets"));ico.SetValue(TextBlock.ForegroundProperty,mint);ico.SetValue(TextBlock.FontSizeProperty,15.0);ico.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);ico.SetValue(FrameworkElement.MarginProperty,new Thickness(0,0,9,0));panel.AppendChild(ico);
   var name=new FrameworkElementFactory(typeof(TextBlock));name.SetBinding(TextBlock.TextProperty,new Binding("Name"));name.SetValue(TextBlock.ForegroundProperty,text);name.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);name.SetValue(TextBlock.TextWrappingProperty,TextWrapping.NoWrap);name.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);panel.AppendChild(name);
   d.Columns.Add(new DataGridTemplateColumn{Header=heading,SortMemberPath="Name",Width=new DataGridLength(3,DataGridLengthUnitType.Star),CellTemplate=new DataTemplate{VisualTree=panel}});
  }
  void BuildFilesGrid(){
   GridStyle(files);IconColumn(files,T("Name","Nama"));Column(files,T("Type","Jenis"),"Type",95);Column(files,T("Size","Ukuran"),"SizeLabel",110,"Bytes");Column(files,T("Modified","Diubah"),"ModifiedLabel",145,"Modified");
   files.MouseDoubleClick+=(_,e)=>{if(FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject)!=null)OpenSelected();};
   files.SelectionChanged+=(_,_)=>{if(files.SelectedItems.Count>0)status.Text=$"{files.SelectedItems.Count:N0} {T("selected","dipilih")}";};
   var menu=new ContextMenu();
   void Item(string name,Action action){var mi=new MenuItem{Header=name};mi.Click+=(_,_)=>action();menu.Items.Add(mi);}
   Item(T("Open","Buka"),OpenSelected);Item(T("Preview","Pratinjau"),Preview);Item(T("Copy path","Salin path"),CopyPath);Item(T("Copy","Salin"),()=>Capture(false));Item(T("Cut","Potong"),()=>Capture(true));Item(T("Paste","Tempel"),()=>_ = Paste());Item(T("Rename","Ubah nama"),Rename);Item(T("New folder","Folder baru"),NewFolder);Item(T("Send to Recycle Bin","Pindah ke Recycle Bin"),Recycle);Item(T("Analyze folder","Analisis folder"),AnalyzeSelected);files.ContextMenu=menu;
  }
  static T? FindAncestor<T>(DependencyObject? p)where T:DependencyObject {while(p!=null){if(p is T v)return v;try{p=VisualTreeHelper.GetParent(p);}catch{return null;}}return null;}
  void BuildStorageGrids(){
   GridStyle(groups);GridStyle(largest);foreach(var d in new[]{groups,largest}){IconColumn(d,T("Name","Nama"));Column(d,T("Size","Ukuran"),"SizeLabel",112,"Bytes");if(d==groups)Column(d,T("Share","Porsi"),"ShareLabel",80,"SharePercent");Column(d,T("Contents","Isi"),"CountLabel",170,"Files");d.MouseDoubleClick+=(_,e)=>{if(FindAncestor<DataGridRow>(e.OriginalSource as DependencyObject)!=null&&d.SelectedItem is ScanItem s){if(s.IsFolder){ShowStorage();StartScan(s.FullPath,false);}else Navigate(Path.GetDirectoryName(s.FullPath)!);}};}
  }
  void AddTab(string p){var t=new FileTab(p);pages.Add(t);current=t;RenderTabs();Navigate(p,true);}
  void RenderTabs(){
   tabs.Children.Clear();foreach(var t in pages){
    var strip=new StackPanel{Orientation=Orientation.Horizontal};string title=Path.GetFileName(t.Path.TrimEnd('\\','/'));if(string.IsNullOrEmpty(title))title=t.Path;
    var b=Btn(title,()=>{current=t;ShowBrowser();RenderTabs();SetTabLocation();if(t.Snapshot.Length==0)Navigate(t.Path,false);else ApplySearch();},t==current);b.ToolTip=t.Path;t.Button=b;strip.Children.Add(b);strip.Children.Add(Btn("×",()=>CloseTab(t)));tabs.Children.Add(strip);
   }tabs.Children.Add(Btn("+",()=>AddTab(current?.Path??Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))));
  }
  void CloseTab(FileTab t){if(pages.Count==1)return;pages.Remove(t);if(current==t){current=pages[^1];ShowBrowser();SetTabLocation();ApplySearch();}RenderTabs();}
  void SetTabLocation(){if(current==null)return;address.Text=current.Path;location.Text=current.Path;suppressSearch=true;search.Text=current.Search;suppressSearch=false;count.Text=$"{current.Snapshot.Length:N0} {T("items","item")}";}
  void ShowBrowser(){
   if(!storage&&content.Children.Count>0)return;storage=false;content.Children.Clear();
   var g=new Grid();g.RowDefinitions.Add(new(){Height=GridLength.Auto});g.RowDefinitions.Add(new(){Height=GridLength.Auto});g.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});
   var bar=new DockPanel{LastChildFill=true};var actions=new StackPanel{Orientation=Orientation.Horizontal};actions.Children.Add(Btn("←",()=>History(-1)));actions.Children.Add(Btn("→",()=>History(1)));actions.Children.Add(Btn("↑",Up));actions.Children.Add(Btn("↻",()=>{if(current!=null)Navigate(current.Path,false);}));DockPanel.SetDock(actions,Dock.Left);bar.Children.Add(actions);
   var searchable=new StackPanel{Orientation=Orientation.Horizontal};search.ToolTip=T("Search this folder","Cari folder ini");search.Margin=new Thickness(5,3,3,3);if(search.Parent is Panel sp)sp.Children.Remove(search);if(searchHint.Parent is Panel hp)hp.Children.Remove(searchHint);var searchWrap=new Grid();searchWrap.Children.Add(search);searchHint.Text=T("Search this folder","Cari folder ini");searchHint.Foreground=muted;searchHint.Visibility=string.IsNullOrEmpty(search.Text)?Visibility.Visible:Visibility.Collapsed;searchWrap.Children.Add(searchHint);searchable.Children.Add(searchWrap);DockPanel.SetDock(searchable,Dock.Right);bar.Children.Add(searchable);
   address.Margin=new Thickness(4,3,4,3);if(address.Parent is Panel p)p.Children.Remove(address);bar.Children.Add(address);g.Children.Add(bar);
   address.KeyDown-=AddressKey;address.KeyDown+=AddressKey;search.TextChanged-=SearchChanged;search.TextChanged+=SearchChanged;
   var tool=new DockPanel{Margin=new Thickness(0,6,0,6)};var buttons=new StackPanel{Orientation=Orientation.Horizontal};buttons.Children.Add(Btn(T("New","Baru"),NewFolder));buttons.Children.Add(Btn(T("Copy","Salin"),()=>Capture(false)));buttons.Children.Add(Btn(T("Cut","Potong"),()=>Capture(true)));buttons.Children.Add(Btn(T("Paste","Tempel"),()=>_ = Paste()));buttons.Children.Add(Btn(T("Rename","Rename"),Rename));buttons.Children.Add(Btn(T("Preview","Preview"),Preview));buttons.Children.Add(Btn(T("Analyze","Analisis"),AnalyzeSelected,true));DockPanel.SetDock(buttons,Dock.Left);tool.Children.Add(buttons);if(count.Parent is Panel countParent)countParent.Children.Remove(count);count.Foreground=muted;count.TextAlignment=TextAlignment.Right;count.VerticalAlignment=VerticalAlignment.Center;tool.Children.Add(count);Grid.SetRow(tool,1);g.Children.Add(tool);
   if(files.Parent is Panel old)old.Children.Remove(files);Grid.SetRow(files,2);g.Children.Add(files);content.Children.Add(g);SetTabLocation();
  }
  void AddressKey(object s,KeyEventArgs e){if(e.Key==Key.Enter){Navigate(address.Text);e.Handled=true;}}
  void SearchChanged(object s,TextChangedEventArgs e){searchHint.Visibility=string.IsNullOrEmpty(search.Text)?Visibility.Visible:Visibility.Collapsed;if(!suppressSearch&&current!=null){current.Search=search.Text;ApplySearch();}}
  void History(int step){if(current==null)return;int i=current.Index+step;if(i<0||i>=current.History.Count)return;current.Index=i;Navigate(current.History[i],false);}
  void Up(){if(current!=null){var p=Directory.GetParent(current.Path);if(p!=null)Navigate(p.FullName);}}
  async void Navigate(string raw,bool push=true){
   if(closed)return;string p;try{p=Path.GetFullPath(Environment.ExpandEnvironmentVariables(raw.Trim().Trim('"')));if(string.IsNullOrWhiteSpace(raw))throw new IOException(T("Enter a folder path.","Masukkan path folder."));}catch(Exception ex){status.Text=ex.Message;return;}
   if(current==null){AddTab(p);return;}ShowBrowser();var tab=current;navigation?.Cancel();filter?.Cancel();navigation=new();var token=navigation.Token;int version=++listingVersion;
   if(push&&(tab.Index<0||!string.Equals(tab.History[tab.Index],p,StringComparison.OrdinalIgnoreCase))){if(tab.Index+1<tab.History.Count)tab.History.RemoveRange(tab.Index+1,tab.History.Count-tab.Index-1);tab.History.Add(p);tab.Index=tab.History.Count-1;}
   tab.Path=p;tab.Search="";tab.Snapshot=Array.Empty<FileItem>();files.ItemsSource=null;SetTabLocation();RenderTabs();status.Text=T("Reading folder in background…","Membaca folder di background…");var sw=Stopwatch.StartNew();
   try{var entries=await Task.Run(()=>FileEngine.List(p,token),token);if(closed||version!=listingVersion||tab!=current||token.IsCancellationRequested)return;tab.Snapshot=entries;files.ItemsSource=entries;count.Text=$"{entries.Length:N0} {T("items","item")}";status.Text=$"{p}  ·  {entries.Length:N0} {T("items","item")}  ·  {sw.ElapsedMilliseconds} ms";if(tab.Search.Length>0)ApplySearch();}
   catch(OperationCanceledException){}catch(Exception ex){if(version==listingVersion&&!closed)status.Text=ex.Message;}
  }
  async void ApplySearch(){var tab=current;if(tab==null)return;filter?.Cancel();filter=new();var token=filter.Token;var input=tab.Snapshot;string query=tab.Search.Trim();try{await Task.Delay(120,token);var result=query.Length==0?input:await Task.Run(()=>input.Where(x=>{token.ThrowIfCancellationRequested();return x.Name.Contains(query,StringComparison.OrdinalIgnoreCase);}).ToArray(),token);if(closed||tab!=current||token.IsCancellationRequested)return;files.ItemsSource=result;count.Text=$"{result.Length:N0}/{input.Length:N0} {T("items","item")}";}catch(OperationCanceledException){}}
  void ShowStorage(){
   storage=true;content.Children.Clear();var g=new Grid();g.RowDefinitions.Add(new(){Height=GridLength.Auto});g.RowDefinitions.Add(new(){Height=GridLength.Auto});g.RowDefinitions.Add(new(){Height=GridLength.Auto});g.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});
   var header=new DockPanel();var title=Text(T("Storage intelligence","Analisis penyimpanan"),23,true,mint);header.Children.Add(title);var controls=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};controls.Children.Add(Btn(T("Scan personal folders","Scan folder pribadi"),()=>StartScan("",true),true));controls.Children.Add(Btn(T("Scan current folder","Scan folder aktif"),()=>{if(current!=null)StartScan(current.Path,false);}));controls.Children.Add(Btn(T("Cancel","Batal"),()=>{scan?.Cancel();}));DockPanel.SetDock(controls,Dock.Right);header.Children.Add(controls);g.Children.Add(header);
   if(driveCards.Parent is ContentControl oldHolder)oldHolder.Content=null;else if(driveCards.Parent is Panel old)old.Children.Remove(driveCards);driveCards.Children.Clear();foreach(var d in disks){var v=new StackPanel{Width=210};v.Children.Add(Text(d.Name,15,true));v.Children.Add(Text($"{FileEngine.Size(d.Used)} / {FileEngine.Size(d.Capacity)}",13,false,muted));v.Children.Add(new ProgressBar{Height=7,Maximum=100,Value=d.Capacity>0?100.0*d.Used/d.Capacity:0,Foreground=mint,Background=line,Margin=new Thickness(0,7,0,5)});v.Children.Add(Btn(T("Analyze","Analisis"),()=>StartScan(d.Path,false)));var b=Wrap(v,card);b.Margin=new Thickness(0,5,8,5);driveCards.Children.Add(b);}
   var h=new ScrollViewer{Content=driveCards,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};Grid.SetRow(h,1);g.Children.Add(h);
   var summary=new StackPanel{Margin=new Thickness(0,4,0,6)};foreach(var x in new[]{scanTitle,scanSummary,scanState}){if(x.Parent is Panel pp)pp.Children.Remove(x);summary.Children.Add(x);}scanTitle.Foreground=mint;scanTitle.FontSize=17;scanTitle.FontWeight=FontWeights.SemiBold;scanSummary.Foreground=text;scanState.Foreground=muted;scanState.FontSize=12;
   if(string.IsNullOrEmpty(scanTitle.Text)){scanTitle.Text=T("Choose a drive or personal folders","Pilih drive atau folder pribadi");scanSummary.Text=T("Report uses logical file sizes; protected folders and junctions are skipped.","Laporan ukuran logis file; folder terlindung dan junction dilewati.");}
   Grid.SetRow(summary,2);g.Children.Add(summary);
   var tableTabs=new TabControl();if(groups.Parent is ContentControl gc)gc.Content=null;if(largest.Parent is ContentControl lc)lc.Content=null;
   tableTabs.Items.Add(new TabItem{Header=T("Folder breakdown","Ukuran per folder"),Content=groups});tableTabs.Items.Add(new TabItem{Header=T("Largest files","File terbesar"),Content=largest});
   var foot=new DockPanel();var open=Btn(T("Open selected location","Buka lokasi terpilih"),()=>{var obj=tableTabs.SelectedIndex==1?largest.SelectedItem:groups.SelectedItem;if(obj is ScanItem s)Navigate(s.IsFolder?s.FullPath:Path.GetDirectoryName(s.FullPath)!);},true);DockPanel.SetDock(open,Dock.Bottom);foot.Children.Add(open);foot.Children.Add(tableTabs);Grid.SetRow(foot,3);g.Children.Add(foot);content.Children.Add(g);
  }
  async void StartScan(string p,bool personal){
   if(closed)return;scan?.Cancel();scan=new();var token=scan.Token;int version=++scanVersion;scanPath=p;scanPersonal=personal;scanning=true;scanTitle.Text=personal?T("Personal folders","Folder pribadi"):p;scanSummary.Text=T("Calculating file sizes (read-only)…","Menghitung ukuran file (read-only)…");scanState.Text=T("Scanning…","Memindai…");groups.ItemsSource=null;largest.ItemsSource=null;
   try{var result=await Task.Run(()=>personal?FileEngine.ScanFolders(shortcuts,token,Progress):FileEngine.Scan(p,token,Progress),token);
    if(closed||token.IsCancellationRequested||version!=scanVersion)return;groups.ItemsSource=result.Groups.Select(x=>x with {SharePercent=result.Bytes>0?100.0*x.Bytes/result.Bytes:0}).ToArray();largest.ItemsSource=result.Largest;scanSummary.Text=$"{FileEngine.Size(result.Bytes)}  ·  {result.Files:N0} {T("files","file")}  ·  {result.Groups.Count:N0} {T("groups","kelompok")}";scanState.Text=$"{T("Completed","Selesai")} · {result.Elapsed.TotalSeconds:0.0}s · {result.Skipped:N0} {T("skipped (links/access). Logical size; may differ from drive usage.","dilewati (link/akses). Ukuran logis; bisa berbeda dari penggunaan drive.")}";
   }catch(OperationCanceledException){if(version==scanVersion&&!closed)scanState.Text=T("Scan cancelled; no files changed.","Scan dibatalkan; tidak ada file diubah.");}catch(Exception ex){if(version==scanVersion&&!closed)scanState.Text=ex.Message;}finally{if(version==scanVersion)scanning=false;}
   void Progress(string message){if(token.IsCancellationRequested)return;Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{if(!closed&&version==scanVersion&&scanning)scanState.Text=message;}));}
  }
  void AnalyzeSelected(){var p=files.SelectedItem as FileItem;string? target=p?.IsFolder==true?p.FullPath:current?.Path;if(target==null)return;ShowStorage();StartScan(target,false);}
  FileItem[] Selection()=>files.SelectedItems.Cast<FileItem>().ToArray();
  void OpenSelected(){if(files.SelectedItem is not FileItem f)return;if(f.IsFolder)Navigate(f.FullPath);else try{Process.Start(new ProcessStartInfo(f.FullPath){UseShellExecute=true});}catch(Exception ex){status.Text=ex.Message;}}
  void CopyPath(){if(files.SelectedItem is FileItem f){try{Clipboard.SetText(f.FullPath);status.Text=T("Path copied.","Path disalin.");}catch(Exception ex){status.Text=ex.Message;}}}
  void Capture(bool moving){if(storage)return;var selected=Selection();if(selected.Length==0)return;transfer=selected.Select(x=>x.FullPath).ToArray();cut=moving;try{var sc=new System.Collections.Specialized.StringCollection();sc.AddRange(transfer);Clipboard.SetFileDropList(sc);}catch{}status.Text=$"{selected.Length} {T(moving?"cut":"copied",moving?"dipotong":"disalin")}";}
  async Task Paste(){
   if(current==null||storage||operation!=null)return;string target=current.Path;string[] paths=transfer;bool moving=cut;
   try{if(Clipboard.ContainsFileDropList()){var cb=Clipboard.GetFileDropList().Cast<string>().ToArray();if(!cb.SequenceEqual(transfer,StringComparer.OrdinalIgnoreCase)){paths=cb;moving=false;}}}catch{}
   if(paths.Length==0){status.Text=T("Nothing to paste.","Tidak ada yang ditempel.");return;}
   operation=new CancellationTokenSource();var token=operation.Token;status.Text=T("Transferring in background…","Memindahkan di background…");var errors=new List<string>();int done=0;
   try{await Task.Run(()=>{foreach(var f in paths){token.ThrowIfCancellationRequested();try{FileEngine.Transfer(f,target,moving,token);done++;}catch(Exception ex)when(ex is not OperationCanceledException){errors.Add(Path.GetFileName(f)+": "+ex.Message);}}},token);}
   catch(OperationCanceledException){errors.Add("Cancelled.");}finally{operation.Dispose();operation=null;}
   if(moving&&errors.Count==0){transfer=Array.Empty<string>();cut=false;}if(current?.Path==target)Navigate(target,false);
   if(errors.Count>0)MessageBox.Show(string.Join("\n",errors.Take(10)),T("Transfer incomplete; no overwrite","Transfer belum lengkap; tidak menimpa"),MessageBoxButton.OK,MessageBoxImage.Warning);else status.Text=$"{done} {T("transferred","dipindahkan")}";
  }
  string? AskName(string title,string old){
   var win=new Window{Owner=this,Title=title,Width=420,Height=160,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,Background=ink};var p=new StackPanel{Margin=new Thickness(12)};var input=new TextBox{Text=old,MinHeight=34};p.Children.Add(input);var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};row.Children.Add(Btn("Cancel",()=>win.DialogResult=false));row.Children.Add(Btn("OK",()=>win.DialogResult=true,true));p.Children.Add(row);win.Content=p;win.Loaded+=(_,_)=>{input.Focus();input.SelectAll();};input.KeyDown+=(_,e)=>{if(e.Key==Key.Enter)win.DialogResult=true;};return win.ShowDialog()==true?input.Text:null;
  }
  void NewFolder(){if(current==null||storage)return;var n=AskName(T("New folder","Folder baru"),"New folder");if(n==null)return;try{string p=Path.Combine(current.Path,FileEngine.SafeName(n));if(Directory.Exists(p)||File.Exists(p))throw new IOException("Name already exists.");Directory.CreateDirectory(p);Navigate(current.Path,false);}catch(Exception ex){MessageBox.Show(ex.Message);}}
  void Rename(){if(current==null||storage||Selection().Length!=1)return;var f=Selection()[0];var n=AskName(T("Rename","Ubah nama"),f.Name);if(n==null||n==f.Name)return;try{string target=Path.Combine(Path.GetDirectoryName(f.FullPath)!,FileEngine.SafeName(n));if(File.Exists(target)||Directory.Exists(target))throw new IOException("Name already exists.");if(f.IsFolder)Directory.Move(f.FullPath,target);else File.Move(f.FullPath,target);Navigate(current.Path,false);}catch(Exception ex){MessageBox.Show(ex.Message);}}
  async void Recycle(){
   if(storage||current==null)return;var selection=Selection();if(selection.Length==0)return;
   if(MessageBox.Show(T($"Send {selection.Length} selected items to Windows Recycle Bin?",$"Pindahkan {selection.Length} item terpilih ke Recycle Bin Windows?"),"Reon Files",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
   var errors=new List<string>();await Task.Run(()=>{foreach(var f in selection)try{var drive=new DriveInfo(Path.GetPathRoot(f.FullPath)!);if(drive.DriveType!=DriveType.Fixed||f.IsLink)throw new IOException("Recycle restricted to fixed drives and regular files/folders.");if(f.IsFolder)FileSystem.DeleteDirectory(f.FullPath,UIOption.OnlyErrorDialogs,RecycleOption.SendToRecycleBin);else FileSystem.DeleteFile(f.FullPath,UIOption.OnlyErrorDialogs,RecycleOption.SendToRecycleBin);}catch(Exception ex){errors.Add(f.Name+": "+ex.Message);}});
   if(!closed&&current!=null)Navigate(current.Path,false);if(errors.Count>0)MessageBox.Show(string.Join("\n",errors.Take(10)));
  }
  async void Preview(){
   if(storage||files.SelectedItem is not FileItem f||f.IsFolder)return;var w=new Window{Owner=this,Title="Quick Look · "+f.Name,Width=760,Height=560,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=ink,Foreground=text};var p=new DockPanel{Margin=new Thickness(14)};var info=Text($"{f.Name}   ·   {f.SizeLabel}   ·   {f.Type}",16,true,mint);DockPanel.SetDock(info,Dock.Top);p.Children.Add(info);var holder=new ContentControl{Margin=new Thickness(0,10,0,0),Content=Text(T("Loading preview…","Memuat preview…"))};p.Children.Add(holder);w.Content=p;w.KeyDown+=(_,e)=>{if(e.Key==Key.Escape||e.Key==Key.Space)w.Close();};w.Show();
   try{if(f.Type=="IMAGE"){var bm=await Task.Run(()=>{var i=new BitmapImage();i.BeginInit();i.UriSource=new Uri(f.FullPath);i.CacheOption=BitmapCacheOption.OnLoad;i.DecodePixelWidth=1000;i.EndInit();i.Freeze();return i;});holder.Content=new Image{Source=bm,Stretch=Stretch.Uniform};}
    else if(new[]{".txt",".md",".json",".cs",".js",".ts",".html",".css",".xml",".csv",".log",".ini",".toml",".py",".lua",".luau",".ps1",".yaml",".yml"}.Contains(Path.GetExtension(f.Name),StringComparer.OrdinalIgnoreCase)){var txt=await Task.Run(()=>{using var fs=new FileStream(f.FullPath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);using var sr=new StreamReader(fs);char[] b=new char[65536];int n=sr.ReadBlock(b,0,b.Length);return new string(b,0,n)+(n==b.Length?"\n\n[Preview truncated]":"");});holder.Content=new TextBox{Text=txt,IsReadOnly=true,TextWrapping=TextWrapping.NoWrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,FontFamily=new FontFamily("Cascadia Code")};}
    else holder.Content=Text(T("Preview not supported. Double-click the file to open its associated app.","Preview belum didukung. Klik dua kali file untuk buka aplikasi terkait."),15,false,muted);
   }catch(Exception ex){holder.Content=Text(ex.Message);}
  }
  void Keys(object sender,KeyEventArgs e){if(e.OriginalSource is TextBox)return;bool ctrl=(Keyboard.Modifiers&ModifierKeys.Control)!=0;if(ctrl&&e.Key==Key.T){AddTab(current?.Path??Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));e.Handled=true;}else if(ctrl&&e.Key==Key.L){ShowBrowser();address.Focus();address.SelectAll();e.Handled=true;}else if(!storage&&ctrl&&e.Key==Key.C){Capture(false);e.Handled=true;}else if(!storage&&ctrl&&e.Key==Key.X){Capture(true);e.Handled=true;}else if(!storage&&ctrl&&e.Key==Key.V){_ = Paste();e.Handled=true;}else if(!storage&&e.Key==Key.F2){Rename();e.Handled=true;}else if(!storage&&e.Key==Key.Delete){Recycle();e.Handled=true;}else if(!storage&&e.Key==Key.Space){Preview();e.Handled=true;}else if(!storage&&e.Key==Key.Enter&&files.IsKeyboardFocusWithin){OpenSelected();e.Handled=true;}}
 }
}

