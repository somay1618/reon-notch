using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
namespace ReonNotch{
 public sealed class MiniCalendar : DockPanel {
  DateTime month = DateTime.Today;
  DateTime? selected=DateTime.Today;
  readonly TextBlock heading;
  readonly UniformGrid days;
  public event EventHandler? SelectedDatesChanged;
  public DateTime? SelectedDate { get=>selected; set{if(selected==value)return;selected=value?.Date;if(selected.HasValue)month=selected.Value;Draw();SelectedDatesChanged?.Invoke(this,EventArgs.Empty);} }
  public DateTime DisplayDate {get=>month;set{month=value;Draw();}}
  public MiniCalendar(){
   LastChildFill=true;Margin=new Thickness(3);var bar=new Grid();bar.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});bar.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});bar.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
   var prev=Button("‹",()=>{month=month.AddMonths(-1);Draw();});var next=Button("›",()=>{month=month.AddMonths(1);Draw();});
   heading=new TextBlock{FontSize=13,FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
   bar.Children.Add(prev);Grid.SetColumn(heading,1);bar.Children.Add(heading);Grid.SetColumn(next,2);bar.Children.Add(next);SetDock(bar,Dock.Top);Children.Add(bar);
   var week=new UniformGrid{Columns=7,Rows=1,Margin=new Thickness(0,1,0,2)};var cul=CultureInfo.CurrentCulture;
   foreach(var name in cul.DateTimeFormat.AbbreviatedDayNames){var t=new TextBlock{Text=name,FontSize=10,HorizontalAlignment=HorizontalAlignment.Center};t.SetResourceReference(TextBlock.ForegroundProperty,"NotchMuted");week.Children.Add(t);}SetDock(week,Dock.Top);Children.Add(week);
   var today=Button(Localizer.T("Today","Hari ini"),()=>{SelectedDate=DateTime.Today;DisplayDate=DateTime.Today;});today.FontSize=10;SetDock(today,Dock.Bottom);Children.Add(today);
   days=new UniformGrid{Columns=7,Rows=6};Children.Add(days);Draw();
  }
  static Button Button(string label,Action action){
   var b=new Button{Content=label,MinHeight=20,Padding=new Thickness(2),Margin=new Thickness(1),BorderThickness=new Thickness(0),Background=Brushes.Transparent,FontSize=11};
   b.Click+=(_,_)=>action();return b;
  }
  void Draw(){
   if(days==null)return;heading.Text=month.ToString("MMMM yyyy",CultureInfo.CurrentCulture);
   days.Children.Clear();var first=new DateTime(month.Year,month.Month,1);var start=first.AddDays(-(int)first.DayOfWeek);
   for(int i=0;i<42;i++){var day=start.AddDays(i);var b=Button(day.Day.ToString(),()=>SelectedDate=day);b.ToolTip=day.ToString("D");
    if(day==selected){b.SetResourceReference(Control.BackgroundProperty,"NotchAccent");b.Content=new TextBlock{Text=day.Day.ToString(),Foreground=Brushes.Black,FontWeight=FontWeights.SemiBold};}
    else if(day==DateTime.Today){b.SetResourceReference(Control.BackgroundProperty,"PanelBackground");b.Content=new TextBlock{Text=day.Day.ToString(),Foreground=(Brush)Application.Current.Resources["NotchAccent"]};}
    else if(day.Month!=month.Month){b.Content=new TextBlock{Text=day.Day.ToString(),Opacity=.35};}
    days.Children.Add(b);
   }
  }
 }
}
