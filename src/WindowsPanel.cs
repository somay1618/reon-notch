using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ReonNotch;

/// <summary>Explicit, honest Windows controls; settings are never changed just by opening the notch.</summary>
public static class WindowsPanel
{
    private static readonly SolidColorBrush Primary = Brush("#FFF0F2F5");
    private static readonly SolidColorBrush Secondary = Brush("#FFB5BDCB");
    private static readonly SolidColorBrush Accent = Brush("#FF9ED7C6");
    private static readonly SolidColorBrush Card = Brush("#FF252A34");
    private static readonly SolidColorBrush Control = Brush("#FF3B4656");

    public static FrameworkElement Create()
    {
        var root = new StackPanel { Margin = new Thickness(0, 0, 0, 2) };
        root.Children.Add(Text(Localizer.T("Windows controls","Kontrol Windows"), 15, Primary, FontWeights.SemiBold));
        root.Children.Add(Text(Localizer.T("Quick settings for this PC","Pengaturan cepat untuk PC ini"), 11, Secondary));

        var brightness = new Slider { Minimum=0, Maximum=100, Value=50, TickFrequency=5,
            IsSnapToTickEnabled=false, IsEnabled=false, Margin=new Thickness(0,4,0,4), Focusable=true };
        var brightnessValue = Text(Localizer.T("Detecting internal display...","Mendeteksi layar internal..."), 11, Secondary);
        var brightnessInfo = Text(Localizer.T("External displays may require their own controls.","Layar eksternal mungkin memerlukan kontrol tersendiri."), 10, Secondary);
        var apply = Button(Localizer.T("Apply brightness","Terapkan kecerahan"));
        apply.IsEnabled=false;
        System.Windows.Automation.AutomationProperties.SetName(brightness, Localizer.T("Display brightness percentage","Persentase kecerahan layar"));
        var display = new StackPanel();
        display.Children.Add(Text(Localizer.T("Display brightness","Kecerahan layar"), 12, Primary, FontWeights.SemiBold));
        display.Children.Add(brightnessValue); display.Children.Add(brightness);
        var displayActions=new WrapPanel();
        displayActions.Children.Add(apply);
        displayActions.Children.Add(Action(Localizer.T("Display settings","Pengaturan layar"), "ms-settings:display", brightnessInfo));
        display.Children.Add(displayActions); display.Children.Add(brightnessInfo);
        root.Children.Add(Box(display));

        var netLabel = Text(Localizer.T("Checking connection...","Memeriksa koneksi..."), 11, Secondary);
        var net = new StackPanel();
        net.Children.Add(Text(Localizer.T("Network & Wi-Fi","Jaringan & Wi-Fi"), 12, Primary, FontWeights.SemiBold));
        net.Children.Add(netLabel);
        var netActions=new WrapPanel();netActions.Children.Add(Action(Localizer.T("Wi-Fi settings","Pengaturan Wi-Fi"), "ms-settings:network-wifi", netLabel));
        netActions.Children.Add(Action(Localizer.T("Network settings","Pengaturan jaringan"), "ms-settings:network-status", netLabel));
        net.Children.Add(netActions);root.Children.Add(Box(net));

        var btLabel=Text(Localizer.T("Manage wireless devices in Windows.","Kelola perangkat nirkabel di Windows."), 11, Secondary);
        var bluetooth = new StackPanel();
        bluetooth.Children.Add(Text(Localizer.T("Bluetooth","Bluetooth"), 12, Primary, FontWeights.SemiBold));
        bluetooth.Children.Add(btLabel);bluetooth.Children.Add(Action(Localizer.T("Bluetooth settings","Pengaturan Bluetooth"), "ms-settings:bluetooth", btLabel));
        root.Children.Add(Box(bluetooth));

        var batteryLabel=Text(Localizer.T("Reading power status...","Membaca status daya..."), 11, Secondary);
        var power = new StackPanel();
        power.Children.Add(Text(Localizer.T("Power & battery","Daya & baterai"), 12, Primary, FontWeights.SemiBold));
        power.Children.Add(batteryLabel);
        var powerActions=new WrapPanel();powerActions.Children.Add(Action(Localizer.T("Battery saver","Penghemat baterai"), "ms-settings:batterysaver", batteryLabel));
        powerActions.Children.Add(Action(Localizer.T("Power settings","Pengaturan daya"), "ms-settings:powersleep", batteryLabel));
        power.Children.Add(powerActions);root.Children.Add(Box(power));

        var focusLabel=Text(Localizer.T("Open Windows to start Focus or manage Do Not Disturb.","Buka Windows untuk memulai Fokus atau mengelola Jangan Ganggu."), 11, Secondary);
        var focus=new StackPanel();
        focus.Children.Add(Text(Localizer.T("Focus & notifications","Fokus & notifikasi"), 12, Primary, FontWeights.SemiBold));focus.Children.Add(focusLabel);
        var focusActions=new WrapPanel();
        focusActions.Children.Add(Action(Localizer.T("Focus settings","Pengaturan fokus"), "ms-settings:focus", focusLabel));
        focusActions.Children.Add(Action(Localizer.T("Notification settings","Pengaturan notifikasi"), "ms-settings:notifications", focusLabel));
        focus.Children.Add(focusActions);root.Children.Add(Box(focus));

        var refresh=Button(Localizer.T("Refresh device status","Perbarui status perangkat"));root.Children.Add(refresh);
        bool loaded=false,busy=false,known=false,loadingSlider=false;
        int current=50;
        brightness.ValueChanged+=(_,__)=> {
            if(loadingSlider)return;
            if(known){brightnessValue.Text=Localizer.T($"{(int)Math.Round(brightness.Value)}% selected | current {current}%",$"{(int)Math.Round(brightness.Value)}% dipilih | saat ini {current}%");
                apply.IsEnabled=!busy&&Math.Abs(brightness.Value-current)>=1;}
        };
        void RefreshStatus(){
            netLabel.Text=NetworkStatus();
            batteryLabel.Text=PowerStatus();
        }
        async Task ReadBrightness() {
            if(busy)return; busy=true;refresh.IsEnabled=false;apply.IsEnabled=false;
            try{
                int? value=await GetBrightnessAsync();
                if(value.HasValue){known=true;current=value.Value;loadingSlider=true;brightness.Value=current;loadingSlider=false;
                    brightness.IsEnabled=true;brightnessValue.Text=Localizer.T($"{current}% | internal display",$"{current}% | layar internal");
                    brightnessInfo.Text=Localizer.T("Move slider and press Apply brightness to make a change.","Geser slider lalu tekan Terapkan kecerahan untuk mengubahnya.");
                }else{known=false;brightness.IsEnabled=false;brightnessValue.Text=Localizer.T("Internal brightness control unavailable","Kontrol kecerahan internal tidak tersedia");
                    brightnessInfo.Text=Localizer.T("Use Display settings or monitor hardware buttons.","Gunakan Pengaturan layar atau tombol fisik monitor.");
                }
            }catch{known=false;brightness.IsEnabled=false;brightnessInfo.Text=Localizer.T("Could not read brightness. Use Display settings.","Kecerahan tidak dapat dibaca. Gunakan Pengaturan layar.");}
            finally{busy=false;refresh.IsEnabled=true;apply.IsEnabled=known&&Math.Abs(brightness.Value-current)>=1;}
        }
        apply.Click+=async (_,__)=>{
            if(busy||!known)return;
            int level=Math.Clamp((int)Math.Round(brightness.Value),0,100);
            busy=true;apply.IsEnabled=false;brightness.IsEnabled=false;refresh.IsEnabled=false;
            brightnessInfo.Text=Localizer.T("Applying brightness...","Menerapkan kecerahan...");
            try{
                bool ok=await SetBrightnessAsync(level);
                int? result=await GetBrightnessAsync();
                if(ok&&result.HasValue){
                    current=result.Value;loadingSlider=true;brightness.Value=current;loadingSlider=false;
                    brightnessValue.Text=Localizer.T($"{current}% | internal display",$"{current}% | layar internal");
                    brightnessInfo.Text=current==level?Localizer.T("Brightness applied and verified.","Kecerahan diterapkan dan terverifikasi."):Localizer.T("Requested value was adjusted by the display.","Nilai yang diminta disesuaikan oleh layar.");
                }else{brightnessInfo.Text=ok?Localizer.T("Request sent, but brightness could not be verified.","Permintaan dikirim, tetapi kecerahan tidak dapat diverifikasi."):Localizer.T("Brightness was not changed by Windows. Use Display settings.","Windows tidak mengubah kecerahan. Gunakan Pengaturan layar.");}
            }catch{brightnessInfo.Text=Localizer.T("Brightness could not be changed. Use Display settings.","Kecerahan tidak dapat diubah. Gunakan Pengaturan layar.");}
            finally{busy=false;refresh.IsEnabled=true;brightness.IsEnabled=known;apply.IsEnabled=known&&Math.Abs(brightness.Value-current)>=1;}
        };
        refresh.Click+=async (_,__)=>{RefreshStatus();await ReadBrightness();};
        var timer=new DispatcherTimer {Interval=TimeSpan.FromSeconds(5)};
        timer.Tick+=(_,__)=>RefreshStatus();
        root.Loaded+=async (_,__)=>{timer.Start();RefreshStatus();if(!loaded){loaded=true;await ReadBrightness();}};
        root.Unloaded+=(_,__)=>timer.Stop();
        return root;
    }

    private static SolidColorBrush Brush(string s) {
        var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(s)); b.Freeze();return b;
    }
    private static TextBlock Text(string text,double size,Brush color,FontWeight weight=default)
        =>new(){Text=text,FontSize=size,Foreground=color,FontWeight=weight==default?FontWeights.Normal:weight,
            TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,1,0,3)};
    private static FrameworkElement Box(FrameworkElement child)=>new Border {
        Background=Card,CornerRadius=new CornerRadius(9),Padding=new Thickness(8), Margin=new Thickness(0,5,0,0),Child=child
    };
    private static Button Button(string title)=>new(){
        Content=title,Foreground=Primary,Background=Control,BorderBrush=Control,
        Padding=new Thickness(7,4,7,4),Margin=new Thickness(0,3,4,0),FontSize=10,MinHeight=27,
        Focusable=true,HorizontalAlignment=HorizontalAlignment.Left
    };
    private static Button Action(string title,string uri,TextBlock status){
        var b=Button(title);
        b.Click+=(_,__)=>{
            try{Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});}
            catch(Exception ex) when(ex is Win32Exception||ex is InvalidOperationException){
                status.Text=Localizer.T("Unable to open this Settings page. Open Windows Settings manually.","Halaman Pengaturan ini tidak dapat dibuka. Buka Pengaturan Windows secara manual.");
            }
        };
        return b;
    }
    private static string NetworkStatus(){
        try{
            var adapters=NetworkInterface.GetAllNetworkInterfaces();
            var wifi=adapters.Where(a=>a.NetworkInterfaceType==NetworkInterfaceType.Wireless80211).ToArray();
            var connected=wifi.FirstOrDefault(a=>a.OperationalStatus==OperationalStatus.Up);
            if(connected!=null)return Localizer.T("Wi-Fi connected | ","Wi-Fi terhubung | ")+connected.Name;
            var ethernet=adapters.FirstOrDefault(a=>a.NetworkInterfaceType==NetworkInterfaceType.Ethernet&&a.OperationalStatus==OperationalStatus.Up);
            if(ethernet!=null)return Localizer.T("Ethernet active | ","Ethernet aktif | ")+ethernet.Name+(wifi.Length>0?Localizer.T(" | Wi-Fi not connected"," | Wi-Fi tidak terhubung"):"");
            if(wifi.Length>0)return Localizer.T("Wi-Fi adapter present | not connected","Adaptor Wi-Fi tersedia | tidak terhubung");
            return NetworkInterface.GetIsNetworkAvailable()?Localizer.T("Network available | other adapter","Jaringan tersedia | adaptor lain"):Localizer.T("No active connection detected","Tidak ada koneksi aktif terdeteksi");
        }catch{return Localizer.T("Network status unavailable","Status jaringan tidak tersedia");}
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public uint BatteryLifeTime, BatteryFullLifeTime;
    }
    [DllImport("kernel32.dll", SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);
    private static string PowerStatus(){
        try{
            if(!GetSystemPowerStatus(out var p))return Localizer.T("Power status unavailable","Status daya tidak tersedia");
            if(p.BatteryFlag==128)return Localizer.T("Desktop / no battery detected","Desktop / baterai tidak terdeteksi");
            string charge=p.ACLineStatus==1?Localizer.T("Plugged in","Terhubung ke charger"):p.ACLineStatus==0?Localizer.T("On battery","Menggunakan baterai"):Localizer.T("Power source unknown","Sumber daya tidak diketahui");
            string percent=p.BatteryLifePercent<=100?$"{p.BatteryLifePercent}% | ":"";
            return percent+charge+(p.SystemStatusFlag==1?Localizer.T(" | Battery saver on"," | Penghemat baterai aktif"):"");
        }catch{return Localizer.T("Power status unavailable","Status daya tidak tersedia");}
    }
    private static async Task<string?> PowerShellAsync(string script){
        try{
            var info=new ProcessStartInfo("powershell.exe"){
                UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
                RedirectStandardOutput=true,RedirectStandardError=true
            };
            info.ArgumentList.Add("-NoProfile");info.ArgumentList.Add("-NonInteractive");info.ArgumentList.Add("-Command");info.ArgumentList.Add(script);
            using var proc=new Process{StartInfo=info};
            if(!proc.Start())return null;
            Task<string> output=proc.StandardOutput.ReadToEndAsync(), error=proc.StandardError.ReadToEndAsync();
            var exit=proc.WaitForExitAsync();
            if(await Task.WhenAny(exit,Task.Delay(TimeSpan.FromSeconds(5)))!=exit){
                try{proc.Kill();}catch{}return null;
            }
            var result=await output;await error;
            return proc.ExitCode==0?result.Trim():null;
        }catch{return null;}
    }
    private static async Task<int?> GetBrightnessAsync(){
        const string script="$ErrorActionPreference='Stop'; $m=Get-CimInstance -Namespace root/WMI -ClassName WmiMonitorBrightness | Where-Object Active | Select-Object -First 1; if($null -eq $m){exit 1}; [int]$m.CurrentBrightness";
        var text=await PowerShellAsync(script);
        return int.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out var n)&&n>=0&&n<=100?n:null;
    }
    private static async Task<bool> SetBrightnessAsync(int value){
        string n=Math.Clamp(value,0,100).ToString(CultureInfo.InvariantCulture);
        string script="$ErrorActionPreference='Stop'; $m=Get-CimInstance -Namespace root/WMI -ClassName WmiMonitorBrightnessMethods | Where-Object Active | Select-Object -First 1; if($null -eq $m){exit 1}; $r=Invoke-CimMethod -InputObject $m -MethodName WmiSetBrightness -Arguments @{Timeout=[uint32]1;Brightness=[byte]"+n+"}; if($r.ReturnValue -ne 0){exit 1}; 'OK'";
        return await PowerShellAsync(script)=="OK";
    }
}

