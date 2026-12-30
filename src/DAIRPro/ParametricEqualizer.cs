using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace DAIRPro;

public sealed record ParametricBand
{
 public bool Enabled {get;set;}=true;
 public double Frequency {get;set;}=1000;
 public double Gain {get;set;}
 public double Q {get;set;}=1;
 public string Type {get;set;}="PK";
 public static List<ParametricBand> Normalize(IEnumerable<ParametricBand>? bands)=>(bands??[]).Where(b=>b is not null).Take(12).Select(b=>new ParametricBand{Enabled=b.Enabled,Frequency=Math.Clamp(double.IsFinite(b.Frequency)?b.Frequency:1000,20,20000),Gain=Math.Clamp(double.IsFinite(b.Gain)?b.Gain:0,-20,20),Q=Math.Clamp(double.IsFinite(b.Q)?b.Q:1,.1,10),Type=b.Type is "PK" or "LSC" or "HSC"?b.Type:throw new ArgumentException("Неизвестный тип фильтра: "+b.Type)}).ToList();
}
public sealed partial class EqualizerWindow
{
 readonly TabControl eqTabs=new(){Background=Brushes.Transparent,BorderThickness=new Thickness(0)};
 readonly StackPanel parametricRows=new();List<ParametricBand> parametricValues=[];
 readonly Slider parametricPreamp=new(){Minimum=-20,Maximum=0,Width=160,SmallChange=.1,IsMoveToPointEnabled=true};
 void InitializeParametricTab(Grid root,Grid faders)
 {
  root.Children.Remove(faders);Grid.SetRow(eqTabs,2);root.Children.Add(eqTabs);
  eqTabs.Items.Add(new TabItem{Header=Localizer.T("18 полос"),Content=faders});
  var panel=new DockPanel{Margin=new Thickness(0,10,0,0)};
  var bottom=new StackPanel();DockPanel.SetDock(bottom,Dock.Bottom);panel.Children.Add(bottom);
  var actions=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,8,0,0)};bottom.Children.Add(actions);
  actions.Children.Add(Button("Добавить полосу",()=>{if(parametricValues.Count>=12){Notice("Максимум 12 полос.");return;}parametricValues.Add(new());BuildParametricRows();ForgetPreset();Push();},new Thickness(0,0,12,0)));
  actions.Children.Add(new TextBlock{Text="Preamp",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,10,0)});actions.Children.Add(parametricPreamp);
  var value=new TextBlock{Text=$"{preamp.Value:0.0} дБ",Width=65,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,0,0)};actions.Children.Add(value);
  parametricPreamp.ValueChanged+=(_,_)=>{value.Text=$"{parametricPreamp.Value:0.0} дБ";if(!updating)preamp.Value=parametricPreamp.Value;};
  preamp.ValueChanged+=(_,_)=>{if(parametricPreamp.Value!=preamp.Value)parametricPreamp.Value=preamp.Value;};
  bottom.Children.Add(new TextBlock{Text=Localizer.T("20–20 000 Гц · −20…+20 дБ · Q 0,1–10: больше Q — уже полоса.\nПрименяется выбранная вкладка EQ. Частоты выше диапазона записи пропускаются."),FontSize=10,Foreground=(Brush)FindResource("Muted"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,0)});
  var scroll=new ScrollViewer{Content=parametricRows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};panel.Children.Add(scroll);
  eqTabs.Items.Add(new TabItem{Header=Localizer.T("Параметрический"),Content=panel});
  parametricValues=ParametricBand.Normalize(preferences.ParametricBands);
  if(parametricValues.Count==0)parametricValues=new[]{60d,150,500,1500,5000,10000}.Select(hz=>new ParametricBand{Frequency=hz}).ToList();
  BuildParametricRows();eqTabs.SelectedIndex=preferences.EqualizerMode=="parametric"?1:0;
  eqTabs.SelectionChanged+=(_,e)=>{if(e.Source==eqTabs && !updating){ForgetPreset();Push();}};
 }
 void BuildParametricRows()
 {
  parametricRows.Children.Clear();var header=new Grid{Margin=new Thickness(0,0,0,6)};
  foreach(double w in new[]{44d,110,100,0,70,42,125})header.ColumnDefinitions.Add(new(){Width=w==0?new GridLength(1,GridUnitType.Star):new GridLength(w)});
  foreach(var (text,column) in new[]{("Вкл.",0),("Частота, Гц",1),("Усиление, дБ",2),("Q",4),("Тип",6)}){var t=new TextBlock{Text=text,FontSize=11};Grid.SetColumn(t,column);header.Children.Add(t);}parametricRows.Children.Add(header);
  foreach(var band in parametricValues)
  {
   var row=new Grid{Margin=new Thickness(0,0,0,6)};foreach(var col in header.ColumnDefinitions)row.ColumnDefinitions.Add(new(){Width=col.Width});parametricRows.Children.Add(row);
   var on=new CheckBox{IsChecked=band.Enabled,VerticalAlignment=VerticalAlignment.Center};row.Children.Add(on);on.Click+=(_,_)=>{band.Enabled=on.IsChecked==true;ForgetPreset();Push();};
   var types=new ComboBox{ItemsSource=new[]{"Полоса","Басовая полка","Верхняя полка"},SelectedIndex=band.Type=="LSC"?1:band.Type=="HSC"?2:0,FontSize=10,Margin=new Thickness(8,0,0,0)};Grid.SetColumn(types,6);row.Children.Add(types);
   types.SelectionChanged+=(_,_)=>{band.Type=types.SelectedIndex==1?"LSC":types.SelectedIndex==2?"HSC":"PK";ForgetPreset();Push();};
   TextBox Number(double number,int column,double min,double max,Action<double> set)
   {
    var box=new TextBox{Text=number.ToString("0.##",CultureInfo.InvariantCulture),Margin=new Thickness(0,0,12,0),Padding=new Thickness(8,5,8,5),ToolTip=$"{min}…{max}"};Grid.SetColumn(box,column);row.Children.Add(box);
    void Commit(){if(double.TryParse(box.Text.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out double v) && double.IsFinite(v) && v>=min && v<=max){set(v);box.BorderBrush=(Brush)FindResource("Line");ForgetPreset();Push();}else{box.BorderBrush=Brushes.IndianRed;Notice($"Введи число от {min} до {max}.");}}
    box.LostKeyboardFocus+=(_,_)=>Commit();box.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter){Commit();e.Handled=true;}};return box;
   }
   Number(band.Frequency,1,20,20000,v=>band.Frequency=v);var gain=Number(band.Gain,2,-20,20,v=>band.Gain=v);
   var slider=new Slider{Minimum=-20,Maximum=20,Value=band.Gain,SmallChange=.1,LargeChange=1,IsMoveToPointEnabled=true,Margin=new Thickness(0,0,15,0),VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(slider,3);row.Children.Add(slider);
   slider.ValueChanged+=(_,_)=>{band.Gain=Math.Round(slider.Value,2);gain.Text=band.Gain.ToString("0.##",CultureInfo.InvariantCulture);ForgetPreset();Push();};
   gain.LostKeyboardFocus+=(_,_)=>slider.Value=band.Gain;Number(band.Q,4,.1,10,v=>band.Q=v);
   var remove=Button("×",()=>{parametricValues.Remove(band);BuildParametricRows();ForgetPreset();Push();},new Thickness(0));remove.ToolTip=Localizer.T("Удалить полосу");Grid.SetColumn(remove,5);row.Children.Add(remove);
  }
 }
}
