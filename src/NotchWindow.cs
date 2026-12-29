using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Interop;
using Forms=System.Windows.Forms;
namespace ReonNotch{
 public sealed class NotchWindow:Window {
  readonly Preferences prefs;
  readonly Border frame;
  readonly Grid layout;
  readonly DockPanel header;
  readonly TextBlock clock, mark, mode, info;
  readonly StackPanel tabs;
  readonly ScrollViewer scroller;
  readonly ContentControl content;
  readonly DispatcherTimer positionTimer,collapseTimer,hoverTimer,clockTimer;
  readonly Forms.NotifyIcon tray;
  readonly Dictionary<string,FrameworkElement> panels=new();
  readonly string[] tabNames={"Hardware","Developer","Productivity","Media","Windows","Settings"};
  string current="Hardware";
  bool expanded, pinned, forcedHidden, explicitlyHidden, initializing=true;
  DateTime nextPositionCheck=DateTime.MinValue;
  const double MiniWidth=272,MiniHeight=36; int transitionId; bool transitioning;
  public NotchWindow(Preferences p,bool testMode=false){
   prefs=p;
   Title="Reon Notch";Width=MiniWidth;Height=MiniHeight;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
   AllowsTransparency=true;Background=Brushes.Transparent;Topmost=true;ShowInTaskbar=false;ShowActivated=false;
   WindowStartupLocation=WindowStartupLocation.Manual; SnapsToDevicePixels=true;UseLayoutRounding=true;
   frame=new Border{CornerRadius=new CornerRadius(19),BorderThickness=new Thickness(1),Padding=new Thickness(11,2,11,3),ClipToBounds=true};
   frame.SetResourceReference(Border.BackgroundProperty,"NotchBackground");frame.SetResourceReference(Border.BorderBrushProperty,"NotchOutline");
   layout=new Grid();layout.RowDefinitions.Add(new RowDefinition{Height=new GridLength(30)});layout.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});layout.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});layout.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});frame.Child=layout;Content=frame;
   header=new DockPanel{LastChildFill=true,Background=Brushes.Transparent,Cursor=Cursors.Hand};
   mark=Label("●  REON",14,true,"NotchAccent");DockPanel.SetDock(mark,Dock.Left);header.Children.Add(mark);
   clock=Label("",13,true);clock.HorizontalAlignment=HorizontalAlignment.Right;DockPanel.SetDock(clock,Dock.Right);header.Children.Add(clock);
   mode=Label(T("  ·  NOTCH","  ·  NOTCH"),11,false,"NotchMuted");mode.TextTrimming=TextTrimming.CharacterEllipsis;mode.Margin=new Thickness(6,0,0,0);header.Children.Add(mode);
   layout.Children.Add(header);
   header.MouseLeftButtonUp+=(s,e)=>{if(expanded){pinned=false;SetExpanded(false);}else{SetExpanded(true);pinned=true;}e.Handled=true;};
   tabs=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,2,0,4)};
   var tabsScroll=new ScrollViewer{Content=tabs,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,Visibility=Visibility.Collapsed};
   Grid.SetRow(tabsScroll,1);layout.Children.Add(tabsScroll);
   content=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
   scroller=new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new Thickness(1,0,1,2),Visibility=Visibility.Collapsed};
   Grid.SetRow(scroller,2);layout.Children.Add(scroller);
   var footer=new DockPanel{LastChildFill=false,Visibility=Visibility.Collapsed,Margin=new Thickness(3,0,3,0)};
   info=Label(T("LOCAL • NO SERVER","LOKAL • TANPA SERVER"),10,false,"NotchMuted");DockPanel.SetDock(info,Dock.Left);footer.Children.Add(info);
   var pin=Btn(T("Pin","Sematkan"),()=>{pinned=!pinned; info.Text=pinned?T("PINNED • CLICK HEADER TO CLOSE","DISEMATKAN • KLIK HEADER UNTUK TUTUP"):T("HOVER • LOCAL ONLY","ARAHKAN KURSOR • LOKAL");});pin.MinHeight=22;pin.Padding=new Thickness(7,2,7,2);pin.FontSize=10;DockPanel.SetDock(pin,Dock.Right);footer.Children.Add(pin);
   var close=Btn(T("Collapse","Ciutkan"),()=>{pinned=false;SetExpanded(false);});close.MinHeight=22;close.Padding=new Thickness(7,2,7,2);close.FontSize=10;DockPanel.SetDock(close,Dock.Right);footer.Children.Add(close);Grid.SetRow(footer,3);layout.Children.Add(footer);
   void UpdateVisibility(){var v=expanded&&!transitioning?Visibility.Visible:Visibility.Collapsed;tabsScroll.Visibility=v;scroller.Visibility=v;footer.Visibility=v;}
   expandedChanged=UpdateVisibility;
   clockTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};clockTimer.Tick+=(s,e)=>UpdateClock();if(!testMode)clockTimer.Start();UpdateClock();
   collapseTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(550)};collapseTimer.Tick+=(s,e)=>{collapseTimer.Stop();if(!IsMouseOver&&!pinned)SetExpanded(false);};
   hoverTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};hoverTimer.Tick+=(s,e)=>{hoverTimer.Stop();if(IsMouseOver&&prefs.Hover&&!forcedHidden&&!explicitlyHidden)SetExpanded(true);};
   positionTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(1000)};positionTimer.Tick+=(s,e)=>CheckEnvironment();if(!testMode)positionTimer.Start();
   MouseEnter+=(s,e)=>{collapseTimer.Stop();if(!expanded&&prefs.Hover)hoverTimer.Start();};
   MouseLeave+=(s,e)=>{hoverTimer.Stop();if(expanded&&!pinned)collapseTimer.Start();};
   PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){pinned=false;SetExpanded(false);e.Handled=true;}};
   SizeChanged+=(s,e)=>{if(e.WidthChanged)Reposition();};
   Loaded+=(s,e)=>{Reposition();initializing=false;ApplyPrefs();};
   tray=new Forms.NotifyIcon{Icon=System.Drawing.SystemIcons.Application,Text="Reon Notch",Visible=!testMode};
   var menu=new Forms.ContextMenuStrip();menu.Items.Add(T("Show / hide notch","Tampilkan / sembunyikan notch"),null,(s,e)=>Dispatcher.Invoke(ToggleHidden));menu.Items.Add(T("Open settings","Buka pengaturan"),null,(s,e)=>Dispatcher.Invoke(()=>{explicitlyHidden=false;forcedHidden=false;Show();pinned=true;SetExpanded(true);ActivateTab("Settings");}));menu.Items.Add(T("Exit Reon Notch","Keluar Reon Notch"),null,(s,e)=>Dispatcher.Invoke(()=>Close()));tray.ContextMenuStrip=menu;updateLabels=()=>{pin.Content=T("Pin","Sematkan");close.Content=T("Collapse","Ciutkan");info.Text=T("LOCAL • NO SERVER","LOKAL • TANPA SERVER");menu.Items[0].Text=T("Show / hide notch","Tampilkan / sembunyikan notch");menu.Items[1].Text=T("Open settings","Buka pengaturan");menu.Items[2].Text=T("Exit Reon Notch","Keluar Reon Notch");mode.Text=expanded?T("  ·  CONTROL CENTER","  ·  PUSAT KONTROL"):"  ·  NOTCH";};
   if(!testMode)ProductivityPanel.StartReminderService(message=>{info.Text=message;tray.BalloonTipTitle="Reon Notch";tray.BalloonTipText=message.Length>240?message.Substring(0,240):message;tray.ShowBalloonTip(4000);}); tray.DoubleClick+=(s,e)=>Dispatcher.Invoke(()=>{explicitlyHidden=false;forcedHidden=false;Show();pinned=true;SetExpanded(true);});
   Closed+=(s,e)=>{if(!testMode)ProductivityPanel.StopReminderService();positionTimer.Stop();clockTimer.Stop();collapseTimer.Stop();hoverTimer.Stop();tray.Visible=false;tray.Dispose();System.Windows.Application.Current.Shutdown();};
   BuildTabs();
  }
  public void SelfTest(string imagePath){
   SetExpanded(true);ActivateTab("Settings");
   void Capture(string path){frame.Measure(new Size(600,340));frame.Arrange(new Rect(0,0,600,340));frame.UpdateLayout();var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(600,340,96,96,PixelFormats.Pbgra32);bitmap.Render(frame);var enc=new System.Windows.Media.Imaging.PngBitmapEncoder();enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));using var f=File.Create(path);enc.Save(f);}
   Capture(imagePath);
   current="Productivity";BuildTabs();content.Content=ProductivityPanel.CreatePreview();scroller.VerticalScrollBarVisibility=ScrollBarVisibility.Disabled;Capture(imagePath+".calendar.png");
   foreach(var n in tabNames)ActivateTab(n);SetExpanded(false);frame.Measure(new Size(MiniWidth,MiniHeight));frame.Arrange(new Rect(0,0,MiniWidth,MiniHeight));tray.Dispose();
  }
  Action? expandedChanged, updateLabels;
  static string T(string en,string id)=>Localizer.T(en,id);
  static TextBlock Label(string text,double size=13,bool bold=false,string resource="NotchText"){var t=new TextBlock{Text=text,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center};t.SetResourceReference(TextBlock.ForegroundProperty,resource);return t;}
  static Button Btn(string text,Action action){var b=new Button{Content=text,MinHeight=30};b.Click+=(s,e)=>action();return b;}
  void UpdateClock(){clock.Text=DateTime.Now.ToString("HH:mm"); if(!expanded){var power=Forms.SystemInformation.PowerStatus;bool available=power.BatteryChargeStatus!=Forms.BatteryChargeStatus.NoSystemBattery && power.BatteryChargeStatus!=Forms.BatteryChargeStatus.Unknown && power.BatteryLifePercent>=0;mode.Text=available?$"  ·  {(power.PowerLineStatus==Forms.PowerLineStatus.Online?"AC ":"")}{Math.Round(power.BatteryLifePercent*100)}%":"  ·  NOTCH";}}
  void ToggleHidden(){explicitlyHidden=!explicitlyHidden;if(explicitlyHidden){SetExpanded(false);Hide();}else{forcedHidden=false;Show();Reposition();}}
  void Reposition(){
   var area=SystemParameters.WorkArea;
   double w=ActualWidth>0?ActualWidth:Width;
   Left=prefs.Position switch{"Left"=>area.Left+12,"Right"=>area.Right-w-12,_=>area.Left+(area.Width-w)/2};
   Top=area.Top+prefs.Offset;
  }
  void CheckEnvironment(){
   if(explicitlyHidden)return;
   bool hide=prefs.HideFullscreen&&IsOtherFullscreen();
   if(hide&&!forcedHidden){forcedHidden=true;pinned=false;SetExpanded(false);Hide();}
   else if(!hide&&forcedHidden){forcedHidden=false;Show();Reposition();}
   else if(!hide)Reposition();
   if(expanded&&prefs.Theme=="RGB"&&!prefs.EcoMode){
    var hue=DateTime.Now.Second*6; var c=Color.FromRgb((byte)(128+117*Math.Sin(hue*Math.PI/180)),(byte)(128+117*Math.Sin((hue+120)*Math.PI/180)),(byte)(128+117*Math.Sin((hue+240)*Math.PI/180)));frame.BorderBrush=new SolidColorBrush(c);
   }
  }
  bool IsOtherFullscreen(){
   var hwnd=GetForegroundWindow();if(hwnd==IntPtr.Zero||hwnd==new WindowInteropHelper(this).Handle||IsIconic(hwnd))return false;
   if(!GetWindowRect(hwnd,out RECT r))return false;
   var monitor=Forms.Screen.FromHandle(hwnd).Bounds;
   if(r.Left<=monitor.Left+2&&r.Top<=monitor.Top+2&&r.Right>=monitor.Right-2&&r.Bottom>=monitor.Bottom-2){
    int len=GetClassName(hwnd,buf,buf.Capacity);string cls=len>0?buf.ToString():"";
    return cls!="Progman"&&cls!="WorkerW"&&cls!="Shell_TrayWnd";
   }return false;
  }
  readonly System.Text.StringBuilder buf=new(128);
  [StructLayout(LayoutKind.Sequential)]struct RECT{public int Left,Top,Right,Bottom;}
  [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out RECT r);
  [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,System.Text.StringBuilder b,int max);
  void SetExpanded(bool value){
   if(expanded==value)return;
   expanded=value;transitioning=true;expandedChanged?.Invoke();content.Content=null;
   if(expanded){mode.Text=T("  ·  CONTROL CENTER","  ·  PUSAT KONTROL");if(!prefs.Widgets.Contains(current)&&current!="Settings")current=prefs.Widgets.FirstOrDefault()??"Settings";}
   else UpdateClock();
   ResizeAnimated(true);
  }
  double ExpandedWidth()=>Math.Max(320,Math.Min(prefs.PanelWidth,SystemParameters.WorkArea.Width-24));
  double ExpandedHeight()=>Math.Max(240,Math.Min(prefs.PanelHeight,SystemParameters.WorkArea.Height-prefs.Offset-16));
  void FinishTransition(int id,bool fade){
   if(id!=transitionId)return;
   transitioning=false;expandedChanged?.Invoke();
   if(!expanded){content.Content=null;return;}
   ActivateTab(current);
   if(fade){scroller.Opacity=1;var a=new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(105)){FillBehavior=FillBehavior.Stop};Timeline.SetDesiredFrameRate(a,prefs.FrameRate);scroller.BeginAnimation(OpacityProperty,a);}
  }
  void ResizeAnimated(bool toggle=false){
   int id=++transitionId;double w=expanded?ExpandedWidth():MiniWidth,h=expanded?ExpandedHeight():MiniHeight;
   double fromW=ActualWidth>0?ActualWidth:Width,fromH=ActualHeight>0?ActualHeight:Height;
   BeginAnimation(WidthProperty,null);BeginAnimation(HeightProperty,null);Width=w;Height=h;
   if(!prefs.Animate||prefs.EcoMode||initializing||!IsVisible||!toggle){Reposition();FinishTransition(id,false);return;}
   // Only the small border/header participates in motion. Expensive panels are detached
   // until the resize completes, avoiding layout, polling and rebuilding during every frame.
   var duration=TimeSpan.FromMilliseconds(expanded?170:155);
   var aw=new DoubleAnimation(fromW,w,duration){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
   var ah=new DoubleAnimation(fromH,h,duration){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
   Timeline.SetDesiredFrameRate(aw,prefs.FrameRate);Timeline.SetDesiredFrameRate(ah,prefs.FrameRate);
   ah.Completed+=(s,e)=>FinishTransition(id,true);
   BeginAnimation(WidthProperty,aw,HandoffBehavior.SnapshotAndReplace);BeginAnimation(HeightProperty,ah,HandoffBehavior.SnapshotAndReplace);
  }
  static string IconPath(string name)=>name switch{
   "Hardware"=>"M2,14 L2,3 18,3 18,14 Z M6,18 L14,18 M10,14 L10,18 M4,10 L7,10 9,6 12,12 14,8 16,8",
   "Developer"=>"M7,5 L2,10 7,15 M13,5 L18,10 13,15 M11,3 L9,17",
   "Productivity"=>"M2,5 L18,5 18,18 2,18 Z M2,9 L18,9 M6,2 L6,7 M14,2 L14,7 M6,12 L10,12 M12,15 L15,15",
   "Media"=>"M8,4 L16,2 16,13 M8,4 L8,15 M8,15 C8,12 2,12 2,15 C2,18 8,18 8,15 M16,13 C16,10 10,10 10,13 C10,16 16,16 16,13",
   "Windows"=>"M2,4 L18,4 M2,10 L18,10 M2,16 L18,16 M6,2 L6,6 M14,8 L14,12 M9,14 L9,18",
   _=>"M10,3 L12,4 15,3 17,5 16,8 18,10 16,12 17,15 15,17 12,16 10,18 8,16 5,17 3,15 4,12 2,10 4,8 3,5 5,3 8,4 Z M10,7 A3,3 0 1 1 9.99,7"
  };
  void BuildTabs(){
   tabs.Children.Clear();
   foreach(var name in tabNames.Where(x=>x=="Settings"||prefs.Widgets.Contains(x))){
    bool active=name==current;
    var glyph=new System.Windows.Shapes.Path{Data=Geometry.Parse(IconPath(name)),StrokeThickness=1.55,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round,Stretch=Stretch.Uniform,Width=16,Height=16};
    glyph.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,active?"NotchAccent":"NotchMuted");
    var icon=new StackPanel{Orientation=Orientation.Vertical,HorizontalAlignment=HorizontalAlignment.Center};icon.Children.Add(glyph);
    var dot=new Border{Width=3,Height=3,CornerRadius=new CornerRadius(2),Margin=new Thickness(0,3,0,0),Visibility=active?Visibility.Visible:Visibility.Hidden};dot.SetResourceReference(Border.BackgroundProperty,"NotchAccent");icon.Children.Add(dot);
    var b=Btn("",()=>ActivateTab(name));b.Content=icon;b.ToolTip=Localizer.Tab(name);System.Windows.Automation.AutomationProperties.SetName(b,Localizer.Tab(name));b.Width=43;b.Height=33;b.MinHeight=0;b.Padding=new Thickness(5,3,5,2);b.Margin=new Thickness(3,0,3,0);b.BorderThickness=new Thickness(0);b.Background=active?(Brush)Application.Current.Resources["PanelBackground"]:Brushes.Transparent;tabs.Children.Add(b);
   }
  }

  void ActivateTab(string name){
   current=name;if(transitioning)return;BuildTabs();
   try{
    if(name=="Settings"){content.Content=CreateSettings();}
    else {
     if(!panels.TryGetValue(name,out var result)){
      result=name switch{"Hardware"=>HardwarePanel.Create(),"Developer"=>DeveloperPanel.Create(),"Productivity"=>ProductivityPanel.Create(),"Media"=>MediaPanel.Create(),"Windows"=>WindowsPanel.Create(),_=>Label(T("Unavailable","Tidak tersedia"))};
      panels.Add(name,result);
     }content.Content=result;
    }
   }catch(Exception ex){content.Content=Label(T("Panel unavailable: ","Panel belum tersedia: ")+ex.Message);}
   scroller.VerticalScrollBarVisibility=(name=="Hardware"||name=="Developer"||name=="Productivity")?ScrollBarVisibility.Disabled:ScrollBarVisibility.Auto;scroller.ScrollToTop();
  }
  void ApplyPrefs(){
   prefs.Normalize();Localizer.Set(prefs.Language);frame.Language=System.Windows.Markup.XmlLanguage.GetLanguage(Localizer.IsIndonesian?"id-ID":"en-US");updateLabels?.Invoke();ThemeResources.Apply(System.Windows.Application.Current.Resources,prefs.Theme);
   frame.SetResourceReference(Border.BorderBrushProperty,"NotchOutline");Opacity=prefs.DockOpacity;positionTimer.Interval=TimeSpan.FromMilliseconds(prefs.EcoMode?2500:1000);
   ResizeAnimated();Reposition();
  }
  sealed class OptionPicker:Button {
   public string SelectedItem{get;private set;}
   public OptionPicker(string[] items,string initial){
    SelectedItem=initial;
    HorizontalContentAlignment=HorizontalAlignment.Stretch;MinHeight=26;Margin=new Thickness(0,2,0,5);Padding=new Thickness(8,3,8,3);
    SetResourceReference(BackgroundProperty,"PanelBackground");SetResourceReference(BorderBrushProperty,"NotchOutline");
    var menu=new ContextMenu();menu.SetResourceReference(BackgroundProperty,"PanelBackground");menu.SetResourceReference(ForegroundProperty,"NotchText");
    void Refresh(){Content=new TextBlock{Text=SelectedItem+"   ▾",FontSize=11};}
    foreach(var item in items){var mi=new MenuItem{Header=item};mi.SetResourceReference(ForegroundProperty,"NotchText");mi.Click+=(_,_)=>{SelectedItem=item;Refresh();};menu.Items.Add(mi);}
    ContextMenu=menu;Click+=(_,_)=>{menu.PlacementTarget=this;menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;menu.IsOpen=true;};Refresh();
   }
  }
  FrameworkElement CreateSettings(){
   var s=new StackPanel{Margin=new Thickness(6,2,6,3)};
   s.Children.Add(Label(T("Appearance & behavior","Tampilan & perilaku"),16,true));
   var form=new Grid{Margin=new Thickness(0,5,0,3)};form.ColumnDefinitions.Add(new ColumnDefinition());form.ColumnDefinitions.Add(new ColumnDefinition());
   var left=new StackPanel{Margin=new Thickness(0,0,7,0)};var right=new StackPanel{Margin=new Thickness(7,0,0,0)};form.Children.Add(left);Grid.SetColumn(right,1);form.Children.Add(right);s.Children.Add(form);
   OptionPicker Choice(string label,string[] items,string selected){left.Children.Add(Label(label,11,true,"NotchMuted"));var c=new OptionPicker(items,selected);left.Children.Add(c);return c;}
   var language=Choice(T("Language","Bahasa"),new[]{"English","Bahasa Indonesia"},prefs.Language);
   var theme=Choice(T("Theme","Tema"),new[]{"Matcha","Glass","AMOLED","Purple","RGB"},prefs.Theme);
   string DisplayPosition(string k)=>k switch{"Left"=>T("Left","Kiri"),"Right"=>T("Right","Kanan"),_=>T("Center","Tengah")};
   var pos=Choice(T("Position","Posisi"),new[]{DisplayPosition("Left"),DisplayPosition("Center"),DisplayPosition("Right")},DisplayPosition(prefs.Position));
   var fps=Choice(T("Animation target","Target animasi"),new[]{"30","60","120"},prefs.FrameRate.ToString());
   Slider Range(string label,double min,double max,double val,double tick){var caption=Label(label+"  "+val.ToString("0.##"),11,true,"NotchMuted");right.Children.Add(caption);var slider=new Slider{Minimum=min,Maximum=max,Value=val,TickFrequency=tick,IsSnapToTickEnabled=true,Margin=new Thickness(1,2,1,8)};slider.ValueChanged+=(a,b)=>caption.Text=label+"  "+slider.Value.ToString("0.##");right.Children.Add(slider);return slider;}
   var width=Range(T("Width","Lebar"),420,900,prefs.PanelWidth,10);var height=Range(T("Height","Tinggi"),300,750,prefs.PanelHeight,10);var opacity=Range(T("Opacity","Transparansi"),0.65,1,prefs.DockOpacity,0.05);var offset=Range(T("Top offset","Jarak dari atas"),0,80,prefs.Offset,2);
   var compact=Btn(T("Reset compact size","Reset ukuran compact"),()=>{width.Value=600;height.Value=340;});compact.MinHeight=24;compact.FontSize=10;compact.Padding=new Thickness(3);right.Children.Add(compact);
   var behavior=new WrapPanel();s.Children.Add(behavior);
   CheckBox Check(Panel host,string text,bool enabled){var c=new CheckBox{Content=text,IsChecked=enabled,FontSize=11,Margin=new Thickness(0,3,10,3)};host.Children.Add(c);return c;}
   var animate=Check(behavior,T("Smooth motion","Gerak halus"),prefs.Animate);var hover=Check(behavior,T("Expand on hover","Buka saat hover"),prefs.Hover);var fullscreen=Check(behavior,T("Hide during fullscreen","Sembunyi saat fullscreen"),prefs.HideFullscreen);var eco=Check(behavior,T("Eco mode","Mode hemat"),prefs.EcoMode);
   s.Children.Add(Label(T("Visible widgets","Widget yang ditampilkan"),12,true,"NotchMuted"));var widgetRow=new WrapPanel();s.Children.Add(widgetRow);
   var widgets=tabNames.Where(x=>x!="Settings").Select(x=>{var cb=Check(widgetRow,Localizer.Tab(x),prefs.Widgets.Contains(x));cb.Tag=x;return cb;}).ToArray();
   var save=Btn(T("Apply & save","Terapkan & simpan"),()=>{
    var changed=prefs.Language!=language.SelectedItem;prefs.Language=language.SelectedItem;
    prefs.Theme=theme.SelectedItem;prefs.Position=pos.SelectedItem==DisplayPosition("Left")?"Left":pos.SelectedItem==DisplayPosition("Right")?"Right":"Center";prefs.FrameRate=int.Parse(fps.SelectedItem);
    prefs.PanelWidth=width.Value;prefs.PanelHeight=height.Value;prefs.DockOpacity=opacity.Value;prefs.Offset=offset.Value;
    prefs.Animate=animate.IsChecked==true;prefs.Hover=hover.IsChecked==true;prefs.HideFullscreen=fullscreen.IsChecked==true;prefs.EcoMode=eco.IsChecked==true;prefs.Widgets=widgets.Where(x=>x.IsChecked==true).Select(x=>x.Tag.ToString()!).ToList();
    try{prefs.Save();if(changed)panels.Clear();ApplyPrefs();BuildTabs();if(changed)ActivateTab("Settings");info.Text=T("SAVED · LOCAL","TERSIMPAN · LOKAL");}catch(Exception ex){info.Text=T("Save failed: ","Gagal simpan: ")+ex.Message;}
   });save.MinHeight=26;s.Children.Add(save);s.Children.Add(Label(T("v0.3 · Native Windows · No account required","v0.3 · Windows native · Tanpa akun"),10,false,"NotchMuted"));return s;
  }
 }
}


