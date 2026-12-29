using System;
using System.IO;
using System.Text.Json;
using System.Collections.Generic;
using System.Linq;
namespace ReonNotch {
 public sealed class Preferences {
  public int LayoutVersion {get;set;} = 0;
  public string Language {get;set;} = "English";
  public string Theme {get;set;} = "Matcha";
  public string Position {get;set;} = "Center";
  public double PanelWidth {get;set;} = 600;
  public double PanelHeight {get;set;} = 340;
  public double DockOpacity {get;set;} = 0.98;
  public double Offset {get;set;} = 8;
  public int FrameRate {get;set;} = 60;
  public bool Animate {get;set;} = true;
  public bool Hover {get;set;} = true;
  public bool HideFullscreen {get;set;} = true;
  public bool EcoMode {get;set;} = false;
  public List<string> Widgets {get;set;} = new() {"Hardware","Developer","Productivity","Media","Windows"};
  public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ReonNotch");
  public static string PathName => Path.Combine(Folder,"preferences.json");
  public static Preferences Load(string? path=null){
   try { var p=JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path??PathName)); if(p!=null){p.Normalize();return p;} }catch{}
   return new Preferences();
  }
  public void Normalize(){
   if(LayoutVersion==0){if(PanelWidth==660&&PanelHeight==520){PanelWidth=600;PanelHeight=340;}LayoutVersion=1;}
   PanelWidth=Math.Clamp(double.IsFinite(PanelWidth)?PanelWidth:600,420,900);
   PanelHeight=Math.Clamp(double.IsFinite(PanelHeight)?PanelHeight:340,300,750);
   DockOpacity=Math.Clamp(double.IsFinite(DockOpacity)?DockOpacity:0.98,0.65,1);
   Offset=Math.Clamp(double.IsFinite(Offset)?Offset:8,0,80);
   if(Language is not ("English" or "Bahasa Indonesia")) Language="English";
   if(Theme is not ("Matcha" or "Glass" or "AMOLED" or "Purple" or "RGB")) Theme="Matcha";
   if(Position is not ("Left" or "Center" or "Right")) Position="Center";
   if(FrameRate is not (30 or 60 or 120)) FrameRate=60;
   Widgets=(Widgets??new()).Where(x=>x is "Hardware" or "Developer" or "Productivity" or "Media" or "Windows").Distinct().ToList();
  }
  public void Save(string? path=null){Normalize();var p=path??PathName;Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p)!);var t=p+".tmp";File.WriteAllText(t,JsonSerializer.Serialize(this,new JsonSerializerOptions{WriteIndented=true}));File.Move(t,p,true);}
 }
}



