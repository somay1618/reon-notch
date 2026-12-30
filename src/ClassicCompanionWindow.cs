using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
namespace ReonNotch {
 public sealed class ClassicCompanionWindow:Window {
  readonly Preferences prefs; readonly ContentControl content=new();
  readonly StackPanel nav=new(); readonly TextBlock status=new();
  readonly string classicExe;
  string current;
  public ClassicCompanionWindow(Preferences p,string initial,string exe){
   prefs=p;classicExe=exe;current=initial;
   Title="Reon Advanced Tools";Width=760;Height=540;MinWidth=520;MinHeight=390;WindowStartupLocation=WindowStartupLocation.CenterScreen;ShowInTaskbar=true;Topmost=false;
   SetResourceReference(BackgroundProperty,"NotchBackground");SetResourceReference(ForegroundProperty,"NotchText");
   var root=new Grid{Margin=new Thickness(15)};root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});root.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
   var header=new DockPanel{LastChildFill=true,Margin=new Thickness(0,0,0,12)};
   var title=new TextBlock{Text="REON  /  ADVANCED",FontSize=20,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};title.SetResourceReference(TextBlock.ForegroundProperty,"NotchAccent");
   var language=new Button{Content=Localizer.IsIndonesian?"English":"Bahasa Indonesia",MinHeight=29,FontSize=11};language.Click+=(_,_)=>{prefs.Language=Localizer.IsIndonesian?"English":"Bahasa Indonesia";Localizer.Set(prefs.Language);root.Language=System.Windows.Markup.XmlLanguage.GetLanguage(Localizer.IsIndonesian?"id-ID":"en-US");try{prefs.Save();}catch{}language.Content=Localizer.IsIndonesian?"English":"Bahasa Indonesia";Navigate(current);};DockPanel.SetDock(language,Dock.Right);header.Children.Add(language);
   var filesButton=new Button{Content=Localizer.T("Reon Files","Reon Files"),MinHeight=29,FontSize=12};filesButton.Click+=(_,_)=>{try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.Environment.ProcessPath!,"--files"){UseShellExecute=false});}catch(Exception ex){status.Text=ex.Message;}};DockPanel.SetDock(filesButton,Dock.Right);header.Children.Add(filesButton);header.Children.Add(title);root.Children.Add(header);
   var body=new Grid();body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(155)});body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});nav.Margin=new Thickness(0,0,10,0);body.Children.Add(nav);
   var panel=new Border{CornerRadius=new CornerRadius(12),Padding=new Thickness(6)};panel.SetResourceReference(Border.BackgroundProperty,"NotchBackground");panel.Child=content;Grid.SetColumn(panel,1);body.Children.Add(panel);Grid.SetRow(body,1);root.Children.Add(body);
   status.Text=Localizer.T("PixelPerch stays unchanged. Advanced tools open only when clicked.","PixelPerch tetap sama. Alat tambahan terbuka hanya saat diklik.");status.FontSize=11;status.SetResourceReference(TextBlock.ForegroundProperty,"NotchMuted");status.Margin=new Thickness(0,6,0,0);Grid.SetRow(status,2);root.Children.Add(status);Content=root;
   Loaded+=(_,_)=>ProductivityPanel.StartReminderService(message=>{status.Text=message;});
   Closed+=(_,_)=>{ProductivityPanel.StopReminderService();Application.Current.Shutdown();};
   Navigate(initial);
  }
  void Navigate(string section){
   string[] keys={"Hardware","Developer","ClassicCalendar","Productivity","Media","Windows"};
   current=keys.Contains(section)?section:"Hardware";nav.Children.Clear();
   foreach(var key in keys){var text=key=="ClassicCalendar"?Localizer.T("Classic reminders","Pengingat klasik"):Localizer.Tab(key);
    var b=new Button{Content=text,MinHeight=39,HorizontalContentAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,2,0,2),BorderThickness=new Thickness(0)};if(key==current){b.SetResourceReference(BackgroundProperty,"NotchAccent");b.Content=new TextBlock{Text=text,Foreground=Brushes.Black,FontWeight=FontWeights.SemiBold};}else b.Background=Brushes.Transparent;
    b.Click+=(_,_)=>Navigate(key);nav.Children.Add(b);
   }
   try{FrameworkElement view=current switch{"Hardware"=>HardwarePanel.Create(),"Developer"=>DeveloperPanel.Create(),"ClassicCalendar"=>ClassicReminderPanel.Create(classicExe),"Productivity"=>ProductivityPanel.Create(),"Media"=>MediaPanel.Create(),"Windows"=>WindowsPanel.Create(),_=>HardwarePanel.Create()};
    content.Content=view is ScrollViewer || current=="Productivity"?view:new ScrollViewer{Content=view,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    content.HorizontalContentAlignment=HorizontalAlignment.Stretch;content.VerticalContentAlignment=VerticalAlignment.Stretch;
   }catch(Exception ex){content.Content=new TextBlock{Text=Localizer.T("Cannot open this panel: ","Panel tidak bisa dibuka: ")+ex.Message};}
   status.Text=Localizer.T("Local tool • no new overlay • no account required","Alat lokal • tanpa notch tambahan • tanpa akun");
  }
 }
}
