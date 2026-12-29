using System;
using System.Collections.Generic;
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
using Windows.Devices.Radios;

namespace ReonNotch
{
    /// <summary>Read-only device telemetry; no network calls, admin permissions, or synthetic readings.</summary>
    public static class HardwarePanel
    {
        private static string Missing => Localizer.T("Unavailable","Tidak tersedia");
        private static TextBlock Label(string text,double size,string resource="NotchText")
        {
            var t=new TextBlock{Text=text,FontSize=size,TextWrapping=TextWrapping.Wrap};
            t.SetResourceReference(TextBlock.ForegroundProperty,resource);
            return t;
        }

        public static FrameworkElement Create()
        {
            var body=new StackPanel{Margin=new Thickness(10,6,10,12)};
            var title=Label(Localizer.T("SYSTEM MONITOR","MONITOR SISTEM"),16,"NotchAccent");title.FontWeight=FontWeights.SemiBold;body.Children.Add(title);
            body.Children.Add(Label(Localizer.T("Local readings • updated every 2 seconds while visible.","Pembacaan lokal • diperbarui setiap 2 detik saat panel terlihat."),11,"NotchMuted"));
            var grid=new UniformGridEx();
            body.Children.Add(grid);
            var values=new Dictionary<string,TextBlock>();
            void AddCard(string key,string name,string initial,string detail)
            {
                var box=new StackPanel{Margin=new Thickness(9,7,9,7)};
                box.Children.Add(Label(name,11,"NotchMuted"));
                var val=Label(initial,15,"NotchAccent");val.FontWeight=FontWeights.SemiBold;box.Children.Add(val);values[key]=val;
                box.Children.Add(Label(detail,10,"NotchMuted"));
                var frame=new Border{CornerRadius=new CornerRadius(10),Margin=new Thickness(3),Child=box};
                frame.SetResourceReference(Border.BackgroundProperty,"PanelBackground");grid.Children.Add(frame);
            }
            AddCard("cpu","CPU",Localizer.T("Waiting for sample…","Menunggu sampel…"),Localizer.T("Total processor usage","Total penggunaan prosesor"));
            AddCard("ram","RAM",Missing,Localizer.T("Physical memory used / total","Memori fisik terpakai / total"));
            AddCard("gpu","GPU",Localizer.T("Waiting for sample…","Menunggu sampel…"),Localizer.T("Measured GPU utilization","Utilisasi GPU terukur"));
            AddCard("temp",Localizer.T("TEMPERATURE","SUHU"),Missing,Localizer.T("GPU sensor / OS thermal zone","Sensor GPU / thermal zone OS"));
            AddCard("fps","FPS",Missing,Localizer.T("Requires FPS telemetry from the game or active process","Perlu sumber FPS dari game/proses aktif"));
            AddCard("battery",Localizer.T("BATTERY","BATERAI"),Missing,Localizer.T("Charge level and power status","Kapasitas dan status daya"));
            AddCard("net",Localizer.T("NETWORK","JARINGAN"),Localizer.T("Waiting for sample…","Menunggu sampel…"),Localizer.T("Upload / download across all active adapters","Upload / download semua adaptor aktif"));
            AddCard("bt","BLUETOOTH",Missing,Localizer.T("Windows radio status","Status radio Windows"));
            var foot=Label(Localizer.T("Unavailable means the sensor/API provides no reading. Display refresh rate is not game FPS.","Tidak tersedia berarti sensor/API tidak memberikan data. Refresh rate monitor bukan FPS game."),11,"NotchMuted");foot.Margin=new Thickness(3,7,3,0);body.Children.Add(foot);
            var scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=body};
            var timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(2)};
            Sampler? sampler=null;bool busy=false;
            async Task Tick()
            {
                var current=sampler;if(current==null||busy||!scroll.IsLoaded||!scroll.IsVisible)return;
                busy=true;
                try
                {
                    var data=await Task.Run(current.ReadAsync);
                    if(sampler!=current||!scroll.IsVisible||!scroll.IsLoaded)return;
                    foreach(var v in data)if(values.TryGetValue(v.Key,out var t))t.Text=v.Value;
                }
                catch(Exception){if(sampler==current)foot.Text=Localizer.T("Some sensors could not be read. Another reading will be attempted.","Sebagian sensor tidak dapat dibaca. Pembacaan berikutnya akan dicoba.");}
                finally {busy=false;if(sampler!=current){current.Dispose();if(sampler!=null)_=Tick();}}
            }
            void Sync()
            {
                if(scroll.IsLoaded&&scroll.IsVisible)
                {
                    if(sampler==null){sampler=new Sampler();timer.Start();_=Tick();}
                }
                else
                {
                    timer.Stop();var old=sampler;sampler=null;
                    if(old!=null&&!busy)old.Dispose();
                }
            }
            timer.Tick+=(_,_)=>{_=Tick();};
            scroll.Loaded+=(_,_)=>Sync();scroll.Unloaded+=(_,_)=>Sync();scroll.IsVisibleChanged+=(_,_)=>Sync();
            return scroll;
        }

        private sealed class UniformGridEx:System.Windows.Controls.Primitives.UniformGrid
        {
            public UniformGridEx(){Columns=3;SizeChanged+=(_,e)=>{var n=e.NewSize.Width<360?1:e.NewSize.Width<530?2:3;if(Columns!=n)Columns=n;};}
        }

        private sealed class Sampler:IDisposable
        {
            private ulong lastIdle,lastKernel,lastUser;private bool cpuReady;
            private readonly Dictionary<string,(long rx,long tx)> nets=new();
            private long lastNet;private int tick;private string bt=Missing,thermal=Missing,gpuCached=Missing;
            private GpuCounters? gpu;
            public async Task<Dictionary<string,string>> ReadAsync()
            {
                tick++;
                var data=new Dictionary<string,string>{
                    ["cpu"]=ReadCpu(),["ram"]=ReadRam(),["battery"]=ReadBattery(),["net"]=ReadNetwork(),
                    ["fps"]=Missing
                };
                // PDH is low overhead. NVIDIA's own read-only utility, if installed, provides actual GPU temp and utilization.
                var pdh=(gpu??=new GpuCounters()).Read();if(pdh!=null)gpuCached=pdh;
                if(tick==1||tick%5==0)
                {
                    var nv=ReadNvidia();
                    if(pdh==null)gpuCached=nv.gpu??Missing;
                    var zone=ReadThermalZone();
                    thermal=string.Join(" · ",new[]{zone,nv.temp}.Where(x=>!string.IsNullOrWhiteSpace(x)));
                    if(string.IsNullOrEmpty(thermal))thermal=Missing;
                    bt=await ReadBluetooth();
                }
                else if(pdh==null&&tick%2==0){var nv=ReadNvidia();gpuCached=nv.gpu??Missing;}
                data["gpu"]=gpuCached;data["temp"]=thermal;data["bt"]=bt;
                return data;
            }
            private string ReadCpu()
            {
                try{
                    if(!GetSystemTimes(out var idle,out var kernel,out var user))return Missing;
                    ulong i=idle.Value,k=kernel.Value,u=user.Value;
                    if(!cpuReady||i<lastIdle||k<lastKernel||u<lastUser){cpuReady=true;lastIdle=i;lastKernel=k;lastUser=u;return Localizer.T("Waiting for sample…","Menunggu sampel…");}
                    ulong total=(k-lastKernel)+(u-lastUser),idleDelta=i-lastIdle;
                    lastIdle=i;lastKernel=k;lastUser=u;
                    return total>0?$"{100*Math.Clamp(1-(double)idleDelta/total,0,1):0}%":Missing;
                }catch{return Missing;}
            }
            private static string ReadRam()
            {
                try{
                    var m=new MemoryStatus{Length=(uint)Marshal.SizeOf<MemoryStatus>()};
                    if(!GlobalMemoryStatusEx(ref m)||m.TotalPhys==0)return Missing;
                    double used=(m.TotalPhys-m.AvailPhys)/1073741824.0,total=m.TotalPhys/1073741824.0;
                    return $"{m.MemoryLoad}% · {used:0.0}/{total:0.0} GB";
                }catch{return Missing;}
            }
            private static string ReadBattery()
            {
                try{
                    if(!GetSystemPowerStatus(out var p))return Missing;
                    if(p.BatteryFlag!=255&&(p.BatteryFlag&128)!=0)return p.ACLineStatus==1?Localizer.T("No battery · AC","Tanpa baterai · AC"):Localizer.T("No battery","Tanpa baterai");
                    var level=p.BatteryLifePercent<=100?$"{p.BatteryLifePercent}%":Missing;
                    var state=p.BatteryFlag!=255&&(p.BatteryFlag&8)!=0?Localizer.T("Charging","Mengisi"):p.ACLineStatus==1?Localizer.T("AC connected","Terhubung AC"):p.ACLineStatus==0?Localizer.T("On battery","Daya baterai"):Localizer.T("Power status unavailable","Status daya tidak tersedia");
                    return $"{level} · {state}";
                }catch{return Missing;}
            }
            private string ReadNetwork()
            {
                try{
                    long now=Stopwatch.GetTimestamp();double seconds=(now-lastNet)/(double)Stopwatch.Frequency;
                    long rx=0,tx=0;int matched=0;
                    var seen=new HashSet<string>();
                    foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
                        if(nic.OperationalStatus!=OperationalStatus.Up||nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)continue;
                        try{
                            var s=nic.GetIPStatistics();seen.Add(nic.Id);
                            if(nets.TryGetValue(nic.Id,out var old)&&s.BytesReceived>=old.rx&&s.BytesSent>=old.tx){rx+=s.BytesReceived-old.rx;tx+=s.BytesSent-old.tx;matched++;}
                            nets[nic.Id]=(s.BytesReceived,s.BytesSent);
                        }catch{}
                    }
                    foreach(var key in nets.Keys.Where(k=>!seen.Contains(k)).ToArray())nets.Remove(key);
                    bool first=lastNet==0;lastNet=now;
                    if(seen.Count==0)return Localizer.T("No active adapters","Tidak ada adaptor aktif");
                    if(first||seconds<=0||matched==0)return Localizer.T("Waiting for sample…","Menunggu sampel…");
                    return $"↑ {Rate(tx/seconds)} · ↓ {Rate(rx/seconds)}";
                }catch{return Missing;}
            }
            private static string Rate(double b)=>b>=1048576?$"{b/1048576:0.0} MB/s":$"{b/1024:0.0} KB/s";
            private static async Task<string> ReadBluetooth()
            {
                try{
                    // Read only: no RequestAccessAsync prompt and no SetStateAsync.
                    var radios=await Radio.GetRadiosAsync();
                    var bluetooth=radios.Where(r=>r.Kind==RadioKind.Bluetooth).ToArray();
                    if(bluetooth.Length==0)return Localizer.T("Radio not detected","Radio tidak terdeteksi");
                    if(bluetooth.Any(r=>r.State==RadioState.On))return Localizer.T("On","Aktif");
                    if(bluetooth.All(r=>r.State==RadioState.Off))return Localizer.T("Off","Nonaktif");
                    if(bluetooth.Any(r=>r.State==RadioState.Disabled))return Localizer.T("Disabled by system","Dinonaktifkan sistem");
                    return Missing;
                }catch{return Missing;}
            }
            private static (string? gpu,string? temp) ReadNvidia()
            {
                string exe=System.IO.Path.Combine(Environment.SystemDirectory,"nvidia-smi.exe");
                if(!System.IO.File.Exists(exe))return(null,null);
                try{
                    using var p=new Process{StartInfo=new ProcessStartInfo(exe,"--query-gpu=utilization.gpu,temperature.gpu --format=csv,noheader,nounits"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true}};
                    if(!p.Start())return(null,null);
                    var output=p.StandardOutput.ReadToEndAsync();var error=p.StandardError.ReadToEndAsync();
                    if(!p.WaitForExit(1200)){try{p.Kill();}catch{}return(null,null);}
                    if(p.ExitCode!=0||!output.Wait(300))return(null,null);
                    var loads=new List<double>();var temps=new List<double>();
                    foreach(var line in output.Result.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries))
                    {
                        var cols=line.Split(',');if(cols.Length<2)continue;
                        if(double.TryParse(cols[0].Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out var l)&&l>=0&&l<=100)loads.Add(l);
                        if(double.TryParse(cols[1].Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out var t)&&t>=0&&t<130)temps.Add(t);
                    }
                    return(loads.Count>0?$"{loads.Max():0}% NVIDIA":null,temps.Count>0?$"GPU {temps.Max():0} °C":null);
                }catch{return(null,null);}
            }
            private static string? ReadThermalZone()
            {
                // Generic ACPI thermal zones are not necessarily CPU package sensors.
                // COM WMI avoids adding a package and gracefully reports access-denied/unexposed sensors.
                object? locator=null,service=null,result=null;
                try{
                    var type=Type.GetTypeFromProgID("WbemScripting.SWbemLocator");if(type==null)return null;
                    locator=Activator.CreateInstance(type);if(locator==null)return null;
                    dynamic loc=locator;service=loc.ConnectServer(".",@"root\wmi");
                    dynamic svc=service!;result=svc.ExecQuery("SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
                    var temps=new List<double>();
                    foreach(dynamic obj in (dynamic)result!){try{double c=Convert.ToDouble(obj.CurrentTemperature,CultureInfo.InvariantCulture)/10-273.15;if(c>0&&c<130)temps.Add(c);}finally{if(Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);}}
                    return temps.Count>0?$"{Localizer.T("ACPI zone","Zona ACPI")} {temps.Max():0} °C":null;
                }catch{return null;}
                finally{foreach(var obj in new[]{result,service,locator})if(obj!=null&&Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);}
            }
            public void Dispose()=>gpu?.Dispose();
        }

        private sealed class GpuCounters:IDisposable
        {
            private IntPtr query,counter;private bool supported,primed;
            public GpuCounters()
            {
                try{
                    supported=PdhOpenQuery(null,UIntPtr.Zero,out query)==0&&
                        PdhAddEnglishCounter(query,@"\GPU Engine(*)\Utilization Percentage",UIntPtr.Zero,out counter)==0;
                    if(!supported)Dispose();
                }catch{supported=false;Dispose();}
            }
            public string? Read()
            {
                if(!supported)return null;
                try{
                    if(PdhCollectQueryData(query)!=0)return null;
                    if(!primed){primed=true;return null;}
                    uint bytes=0,count=0;PdhGetFormattedCounterArray(counter,0x200,ref bytes,ref count,IntPtr.Zero);
                    if(bytes==0||bytes>8*1024*1024)return null;
                    IntPtr buffer=Marshal.AllocHGlobal((int)bytes);
                    try{
                        if(PdhGetFormattedCounterArray(counter,0x200,ref bytes,ref count,buffer)!=0)return null;
                        int stride=Marshal.SizeOf<PdhItem>();
                        var groups=new Dictionary<string,double>();
                        for(int i=0;i<count&&((long)i+1)*stride<=bytes;i++){
                            var p=Marshal.PtrToStructure<PdhItem>(IntPtr.Add(buffer,i*stride));
                            if(p.Value.Status>1||!double.IsFinite(p.Value.DoubleValue)||p.Value.DoubleValue<0)continue;
                            string name=Marshal.PtrToStringUni(p.Name)??"";
                            // GPU Engine instances differ per PID; aggregate per adapter/physical engine.
                            int luid=name.IndexOf("luid_",StringComparison.OrdinalIgnoreCase);
                            if(luid<0)continue;
                            string key=name[luid..];groups[key]=groups.GetValueOrDefault(key)+p.Value.DoubleValue;
                        }
                        return groups.Count>0?$"{Math.Clamp(groups.Values.Max(),0,100):0}% ({Localizer.T("engine","mesin GPU")})":null;
                    }finally{Marshal.FreeHGlobal(buffer);}
                }catch{return null;}
            }
            public void Dispose(){supported=false;if(query!=IntPtr.Zero){PdhCloseQuery(query);query=IntPtr.Zero;}}
        }
        [StructLayout(LayoutKind.Sequential)]private struct FileTime{public uint Low,High;public ulong Value=>((ulong)High<<32)|Low;}
        [StructLayout(LayoutKind.Sequential)]private struct MemoryStatus{public uint Length,MemoryLoad;public ulong TotalPhys,AvailPhys,TotalPageFile,AvailPageFile,TotalVirtual,AvailVirtual,AvailExtendedVirtual;}
        [StructLayout(LayoutKind.Sequential)]private struct PowerStatus{public byte ACLineStatus,BatteryFlag,BatteryLifePercent,SystemStatusFlag;public uint BatteryLifeTime,BatteryFullLifeTime;}
        [StructLayout(LayoutKind.Explicit,Size=16)]private struct PdhValue{[FieldOffset(0)]public uint Status;[FieldOffset(8)]public double DoubleValue;}
        [StructLayout(LayoutKind.Sequential)]private struct PdhItem{public IntPtr Name;public PdhValue Value;}
        [DllImport("kernel32.dll",SetLastError=true)]private static extern bool GetSystemTimes(out FileTime idle,out FileTime kernel,out FileTime user);
        [DllImport("kernel32.dll",SetLastError=true)]private static extern bool GlobalMemoryStatusEx(ref MemoryStatus memory);
        [DllImport("kernel32.dll",SetLastError=true)]private static extern bool GetSystemPowerStatus(out PowerStatus status);
        [DllImport("pdh.dll",CharSet=CharSet.Unicode)]private static extern uint PdhOpenQuery(string? dataSource,UIntPtr userData,out IntPtr query);
        [DllImport("pdh.dll",CharSet=CharSet.Unicode)]private static extern uint PdhAddEnglishCounter(IntPtr query,string fullPath,UIntPtr userData,out IntPtr counter);
        [DllImport("pdh.dll")]private static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll",CharSet=CharSet.Unicode)]private static extern uint PdhGetFormattedCounterArray(IntPtr counter,uint format,ref uint bytes,ref uint count,IntPtr buffer);
        [DllImport("pdh.dll")]private static extern uint PdhCloseQuery(IntPtr query);
    }
}


