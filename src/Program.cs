using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Threading;
namespace ReonNotch {
 public static class Program {
  [STAThread] public static int Main(string[] args){
   var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
   var prefs=Preferences.Load();Localizer.Set(prefs.Language);ThemeResources.Apply(app.Resources,prefs.Theme);
   if(args.Contains("--self-test")) {
    string target=args.SkipWhile(x=>x!="--self-test").Skip(1).FirstOrDefault()??System.IO.Path.Combine(Preferences.Folder,"self-test.txt");
    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
    try{
     var types=new[]{typeof(HardwarePanel),typeof(DeveloperPanel),typeof(ProductivityPanel),typeof(MediaPanel),typeof(WindowsPanel)};
     var lines=new System.Collections.Generic.List<string>();lines.Add(ProductivityPanel.SelfTest());lines.Add(ClassicReminderPanel.SelfTest());var classic=ClassicReminderPanel.Create(@"C:\test-only\pixelperch.exe");classic.Measure(new Size(560,420));classic.Arrange(new Rect(0,0,560,420));lines.Add("Classic reminder editor layout OK; no real data read");var cal=new MiniCalendar();var dt=new DateTime(2031,5,6);bool changed=false;cal.SelectedDatesChanged+=(a,b)=>changed=true;cal.SelectedDate=dt;if(cal.SelectedDate!=dt||!changed)throw new Exception("Calendar selection failed");lines.Add("Compact calendar selection OK");
     foreach(var t in types){
      var e=(FrameworkElement)t.GetMethod("Create")!.Invoke(null,null)!; e.Measure(new Size(580,260)); e.Arrange(new Rect(0,0,580,260)); lines.Add(t.Name+" OK (creation + measure + layout)");
     }
     string p=target+".prefs";new Preferences{PanelWidth=2000,FrameRate=120,Theme="AMOLED",Language="Bahasa Indonesia"}.Save(p);var loaded=Preferences.Load(p);
     if(loaded.PanelWidth!=900||loaded.Theme!="AMOLED"||loaded.FrameRate!=120||loaded.Language!="Bahasa Indonesia")throw new Exception("Preferences roundtrip failed");
     File.Delete(p); lines.Add("Preferences persistence + validation OK"); Localizer.Set("English");var compact=new Preferences{PanelWidth=660,PanelHeight=520};compact.Normalize();if(compact.PanelWidth!=600||compact.PanelHeight!=340)throw new Exception("Compact layout migration failed");lines.Add("Compact layout migration OK");var win=new NotchWindow(new Preferences{Animate=false},true);win.SelfTest(target+".png");Localizer.Set("Bahasa Indonesia");var idWin=new NotchWindow(new Preferences{Animate=false,Language="Bahasa Indonesia"},true);idWin.SelfTest(target+".id.png");if(Localizer.Tab("Settings")!="Pengaturan")throw new Exception("Language selection failed");Localizer.Set("English");lines.Add("Notch shell layout / navigation / English + Bahasa Indonesia previews OK");
     File.WriteAllLines(target,lines);return 0;
    }catch(Exception ex){File.WriteAllText(target,ex.ToString());return 1;}
   }
   if(args.Contains("--files-self-test")){
    var target=args.SkipWhile(x=>x!="--files-self-test").Skip(1).FirstOrDefault()??Path.Combine(Preferences.Folder,"files-self-test.txt");
    try{Directory.CreateDirectory(Path.GetDirectoryName(target)!);File.WriteAllText(target,FileEngine.SelfTest());return 0;}catch(Exception ex){File.WriteAllText(target,ex.ToString());return 1;}
   }
   if(args.Contains("--files")){
    using var wake=new EventWaitHandle(false,EventResetMode.AutoReset,@"LocalReonNotch.Files.Wake");
    using var single=new Mutex(true,@"LocalReonNotch.Files.SingleInstance",out bool createdFiles);
    if(!createdFiles){wake.Set();return 0;}
    try{
     var initial=args.SkipWhile(x=>x!="--files").Skip(1).FirstOrDefault();
     var window=new ReonFilesWindow(prefs,initial);app.MainWindow=window;
     window.Closed+=(_,_)=>app.Shutdown();
     var registered=ThreadPool.RegisterWaitForSingleObject(wake,(_,__)=>app.Dispatcher.BeginInvoke(new Action(()=>{if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;window.Activate();window.Topmost=true;window.Topmost=false;})),null,-1,false);
     try{app.Run(window);}finally{registered.Unregister(null);}
     return 0;
    }catch(Exception ex){try{Directory.CreateDirectory(Preferences.Folder);File.WriteAllText(Path.Combine(Preferences.Folder,"files-error.txt"),ex.ToString());}catch{}return 1;}
   }
   if(args.Contains("--setup-classic")){var exe=args.SkipWhile(x=>x!="--setup-classic").Skip(1).FirstOrDefault();return exe==null?1:ClassicSetup.Run(exe);}
   if(args.Contains("--companion")){
    string panel=args.SkipWhile(x=>x!="--companion").Skip(1).FirstOrDefault()??"Hardware";
    string exe=args.SkipWhile(x=>x!="--classic-exe").Skip(1).FirstOrDefault()??Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","PixelPerch","pixelperch.exe"));
    using var companionMutex=new Mutex(true,@"Local\ReonNotch.ClassicCompanion",out bool ready);if(!ready)return 0;
    try{var companion=new ClassicCompanionWindow(prefs,panel,exe);app.MainWindow=companion;app.Run(companion);return 0;}catch(Exception ex){try{Directory.CreateDirectory(Preferences.Folder);File.WriteAllText(Path.Combine(Preferences.Folder,"companion-error.txt"),ex.ToString());}catch{}return 1;}
   }
   using var mutex=new Mutex(true,@"Local\ReonNotch.Native.SingleInstance",out bool created);
   if(!created){return 0;}
   try {var win=new NotchWindow(prefs);app.MainWindow=win;app.Run(win);return 0;} 
   catch(Exception ex){try{Directory.CreateDirectory(Preferences.Folder);File.WriteAllText(Path.Combine(Preferences.Folder,"last-error.txt"),ex.ToString());}catch{};return 1;}
  }
 }
 public static class ThemeResources {
  static SolidColorBrush Brush(string hex)=>new((Color)ColorConverter.ConvertFromString(hex));
  public static void Apply(ResourceDictionary d,string theme){
   string bg=theme switch{"AMOLED"=>"#08090B","Glass"=>"#20242D","Purple"=>"#171322","RGB"=>"#111723",_=>"#111C1D"};
   string panel=theme switch{"AMOLED"=>"#16171B","Glass"=>"#2C323E","Purple"=>"#272038","RGB"=>"#202A39",_=>"#1C2B2A"};
   string accent=theme switch{"AMOLED"=>"#E9ECF4","Glass"=>"#8DCFFF","Purple"=>"#D2A4FF","RGB"=>"#60F0ED",_=>"#9BE8BE"};
   void SetBrush(string key,string hex){if(d.Contains(key)&&d[key] is SolidColorBrush old&&!old.IsFrozen)old.Color=(Color)ColorConverter.ConvertFromString(hex);else d[key]=Brush(hex);} SetBrush("NotchBackground",bg);SetBrush("PanelBackground",panel);SetBrush("NotchAccent",accent);SetBrush("NotchText","#F2F5F8");SetBrush("NotchMuted","#AABBB8");SetBrush("NotchOutline","#243A35");
   var text=new Style(typeof(TextBlock));text.Setters.Add(new Setter(TextBlock.ForegroundProperty,d["NotchText"]));text.Setters.Add(new Setter(TextBlock.TextWrappingProperty,TextWrapping.Wrap));d[typeof(TextBlock)]=text;
   var b=new Style(typeof(Button));b.Setters.Add(new Setter(Control.ForegroundProperty,d["NotchText"]));b.Setters.Add(new Setter(Control.BackgroundProperty,d["PanelBackground"]));b.Setters.Add(new Setter(Control.BorderBrushProperty,Brush("#50655F")));b.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(10,6,10,6)));b.Setters.Add(new Setter(Control.MarginProperty,new Thickness(3)));b.Setters.Add(new Setter(FrameworkElement.CursorProperty,System.Windows.Input.Cursors.Hand));var tpl=new ControlTemplate(typeof(Button));var border=new FrameworkElementFactory(typeof(Border));border.Name="ButtonBorder";border.SetValue(Border.CornerRadiusProperty,new CornerRadius(8));border.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});border.SetBinding(Border.BorderBrushProperty,new System.Windows.Data.Binding("BorderBrush"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});border.SetBinding(Border.BorderThicknessProperty,new System.Windows.Data.Binding("BorderThickness"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});border.SetBinding(Border.PaddingProperty,new System.Windows.Data.Binding("Padding"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});var presenter=new FrameworkElementFactory(typeof(ContentPresenter));presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);presenter.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);border.AppendChild(presenter);tpl.VisualTree=border;var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};hover.Setters.Add(new Setter(UIElement.OpacityProperty,0.82,"ButtonBorder"));tpl.Triggers.Add(hover);var pressed=new Trigger{Property=System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty,Value=true};pressed.Setters.Add(new Setter(UIElement.OpacityProperty,0.65,"ButtonBorder"));tpl.Triggers.Add(pressed);var disabled=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};disabled.Setters.Add(new Setter(UIElement.OpacityProperty,0.42,"ButtonBorder"));tpl.Triggers.Add(disabled);b.Setters.Add(new Setter(Control.TemplateProperty,tpl));b.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(1)));d[typeof(Button)]=b;
   var tb=new Style(typeof(TextBox));tb.Setters.Add(new Setter(Control.BackgroundProperty,d["PanelBackground"]));tb.Setters.Add(new Setter(Control.ForegroundProperty,d["NotchText"]));tb.Setters.Add(new Setter(TextBox.CaretBrushProperty,d["NotchAccent"]));tb.Setters.Add(new Setter(Control.BorderBrushProperty,Brush("#596B68")));tb.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(8)));d[typeof(TextBox)]=tb;
   var check=new Style(typeof(CheckBox));check.Setters.Add(new Setter(Control.ForegroundProperty,d["NotchText"]));check.Setters.Add(new Setter(Control.MarginProperty,new Thickness(0,5,0,5)));d[typeof(CheckBox)]=check;
   var label=new Style(typeof(Label));label.Setters.Add(new Setter(Control.ForegroundProperty,d["NotchText"]));d[typeof(Label)]=label;
      var ti=new Style(typeof(TabItem));ti.Setters.Add(new Setter(Control.ForegroundProperty,d["NotchText"]));ti.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(9,4,9,4)));ti.Setters.Add(new Setter(Control.MarginProperty,new Thickness(1,0,1,2)));
   var tit=new ControlTemplate(typeof(TabItem));var tib=new FrameworkElementFactory(typeof(Border));tib.Name="TabBG";tib.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));tib.SetValue(Border.BackgroundProperty,Brushes.Transparent);tib.SetBinding(Border.PaddingProperty,new System.Windows.Data.Binding("Padding"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});var tih=new FrameworkElementFactory(typeof(ContentPresenter));tih.SetValue(ContentPresenter.ContentSourceProperty,"Header");tih.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);tih.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);tib.AppendChild(tih);tit.VisualTree=tib;var selected=new Trigger{Property=TabItem.IsSelectedProperty,Value=true};selected.Setters.Add(new Setter(Border.BackgroundProperty,d["PanelBackground"],"TabBG"));tit.Triggers.Add(selected);ti.Setters.Add(new Setter(Control.TemplateProperty,tit));d[typeof(TabItem)]=ti;
   var tcs=new Style(typeof(TabControl));tcs.Setters.Add(new Setter(Control.BackgroundProperty,Brushes.Transparent));tcs.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(0)));var tct=new ControlTemplate(typeof(TabControl));var dock=new FrameworkElementFactory(typeof(DockPanel));var tbar=new FrameworkElementFactory(typeof(System.Windows.Controls.Primitives.TabPanel));tbar.SetValue(Panel.IsItemsHostProperty,true);tbar.SetValue(DockPanel.DockProperty,Dock.Top);dock.AppendChild(tbar);var tch=new FrameworkElementFactory(typeof(ContentPresenter));tch.Name="PART_SelectedContentHost";tch.SetValue(ContentPresenter.ContentSourceProperty,"SelectedContent");dock.AppendChild(tch);tct.VisualTree=dock;tcs.Setters.Add(new Setter(Control.TemplateProperty,tct));d[typeof(TabControl)]=tcs;
   var barStyle=new Style(typeof(System.Windows.Controls.Primitives.ScrollBar));barStyle.Setters.Add(new Setter(Control.BackgroundProperty,Brushes.Transparent));barStyle.Setters.Add(new Setter(Control.ForegroundProperty,d["NotchMuted"]));barStyle.Setters.Add(new Setter(FrameworkElement.WidthProperty,7.0));d[typeof(System.Windows.Controls.Primitives.ScrollBar)]=barStyle;
d[SystemColors.ControlBrushKey]=d["PanelBackground"]; d[SystemColors.ControlTextBrushKey]=d["NotchText"];d[SystemColors.WindowBrushKey]=d["PanelBackground"];d[SystemColors.WindowTextBrushKey]=d["NotchText"];
  }
 }
}












