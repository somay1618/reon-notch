using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
namespace ReonNotch {
 internal static class ClassicSetup {
  static readonly (string Name,string Panel)[] Tiles={("Advanced Tools","Hardware"),("AI Agent HUD","Developer"),("Edit Reminders","ClassicCalendar"),("Reon Files","Files")};
  static string J(string value)=>JsonSerializer.Serialize(value);
  public static int Run(string classicExe){
   string root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..")); string status=Path.Combine(root,"setup-status.txt");
   try{
    classicExe=Path.GetFullPath(classicExe);
    string expected=Path.Combine(root,"PixelPerch","pixelperch.exe");
    if(!string.Equals(classicExe,expected,StringComparison.OrdinalIgnoreCase)||!File.Exists(classicExe))throw new IOException("PixelPerch executable is not in the portable package.");
    string helper=Path.Combine(AppContext.BaseDirectory,"ReonNotch.exe");if(!File.Exists(helper))throw new IOException("Advanced Tools executable not found.");
    string launches=Path.Combine(AppContext.BaseDirectory,"Launchers");Directory.CreateDirectory(launches);
    var catalog=Tiles.Select(t=>(t.Name,t.Panel,Path:Path.Combine(launches,t.Name+".lnk"))).ToArray();
    var shellType=Type.GetTypeFromProgID("WScript.Shell")??throw new IOException("Windows shortcut API unavailable.");
    dynamic shell=Activator.CreateInstance(shellType)!;
    try{foreach(var tile in catalog){dynamic link=shell.CreateShortcut(tile.Path);try{link.TargetPath=helper;link.Arguments=tile.Panel=="Files"?"--files":"--companion "+tile.Panel+" --classic-exe \""+classicExe+"\"";link.WorkingDirectory=AppContext.BaseDirectory;link.IconLocation=classicExe+",0";link.Description="Reon Advanced Tools / "+tile.Name;link.Save();}finally{Marshal.FinalReleaseComObject(link);}}}finally{Marshal.FinalReleaseComObject(shell);}
    string cfg=Path.Combine(root,"PixelPerch","data","config.toml");
    if(!File.Exists(cfg))throw new IOException("Default config.toml is missing from the portable package.");
    string old=File.ReadAllText(cfg);
    // A pre-existing custom AI configuration is never overwritten. The user can add
    // any of the generated .lnk files from PixelPerch's built-in AI Settings instead.
    if(Regex.IsMatch(old,@"(?m)^\s*\[\[?ai(?:\.|\]|\s)")){
     if(catalog.All(t=>old.Contains(J(t.Path),StringComparison.OrdinalIgnoreCase))){File.WriteAllText(status,"Reon extensions already registered.");return 0;}
     File.WriteAllText(status,"Existing AI customization preserved. Add the generated shortcuts from AdvancedTools/Launchers manually in PixelPerch AI settings.");return 0;
    }
    var block=new StringBuilder("\n\n# Reon optional extensions\n[ai]\norder = [");
    block.Append(string.Join(", ",catalog.Select(t=>J("app:"+t.Path.ToLowerInvariant())))).Append("]\n");
    foreach(var t in catalog)block.Append("\n[[ai.apps]]\nname = ").Append(J(t.Name)).Append("\ntarget = ").Append(J(t.Path)).Append('\n');
    string temp=cfg+".reon-tmp";if(File.Exists(temp))throw new IOException("Existing temporary configuration; no overwrite.");
    File.Copy(cfg,cfg+".before-reon-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"),false);
    try{File.WriteAllText(temp,old.TrimEnd()+block.ToString(),new UTF8Encoding(false));if(File.ReadAllText(cfg)!=old)throw new IOException("Config changed; no overwrite.");File.Move(temp,cfg,true);}finally{if(File.Exists(temp))File.Delete(temp);}
    File.WriteAllText(status,"Advanced Tools, AI Agent HUD, Edit Reminders and Reon Files are registered in PixelPerch's AI tab.");return 0;
   }catch(Exception ex){try{File.WriteAllText(status,"Setup refused: "+ex.Message);}catch{}return 1;}
  }
 }
}
