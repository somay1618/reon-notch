using System.Globalization;
using System.Threading;
using System.Windows.Markup;
namespace ReonNotch {
 public static class Localizer {
  public static string Language {get;private set;}="English";
  public static bool IsIndonesian => Language == "Bahasa Indonesia";
  public static string T(string english,string indonesian)=>IsIndonesian?indonesian:english;
  public static string Tab(string key)=>key switch {
   "Hardware"=>T("Hardware","Perangkat"),"Developer"=>T("Developer","Pengembang"),"Productivity"=>T("Productivity","Produktivitas"),"Media"=>T("Media","Media"),"Windows"=>T("Windows","Windows"),"Settings"=>T("Settings","Pengaturan"),_=>key};
  public static void Set(string value){
   Language=value=="Bahasa Indonesia"?"Bahasa Indonesia":"English";
   var culture=CultureInfo.GetCultureInfo(IsIndonesian?"id-ID":"en-US");
   Thread.CurrentThread.CurrentUICulture=culture;
   Thread.CurrentThread.CurrentCulture=culture;
  }
 }
}
