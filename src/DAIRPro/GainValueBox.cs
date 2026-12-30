using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
namespace DAIRPro;

// Editing is transactional: typing never changes the gain until Enter or focus loss.
internal sealed class GainValueBox : TextBox
{
 readonly Slider slider;readonly string hint;bool refreshing;
 internal GainValueBox(Slider slider,string name)
 {
  this.slider=slider;
  hint=$"{name} · {slider.Minimum:0}…{slider.Maximum:0} дБ\nВведи значение · Enter — применить · Esc — отменить";
  FontSize=10;TextAlignment=TextAlignment.Center;HorizontalContentAlignment=HorizontalAlignment.Center;
  VerticalContentAlignment=VerticalAlignment.Center;Margin=new Thickness(0,0,0,4);Padding=new Thickness(1,3,1,3);MinWidth=30;MinHeight=24;
  Background=Brushes.Transparent;BorderThickness=new Thickness(0,0,0,1);FocusVisualStyle=null;
  var style=new Style(typeof(TextBox),(Style)Application.Current.FindResource(typeof(TextBox)));
  style.Setters.Add(new Setter(BorderBrushProperty,Brushes.Transparent));style.Setters.Add(new Setter(ForegroundProperty,FindResource("Muted")));
  var hover=new Trigger{Property=IsMouseOverProperty,Value=true};hover.Setters.Add(new Setter(BorderBrushProperty,FindResource("Muted")));style.Triggers.Add(hover);
  var focus=new Trigger{Property=IsKeyboardFocusedProperty,Value=true};focus.Setters.Add(new Setter(BorderBrushProperty,FindResource("Ink")));focus.Setters.Add(new Setter(ForegroundProperty,FindResource("Ink")));style.Triggers.Add(focus);Style=style;
  AutomationProperties.SetName(this,name+", усиление в децибелах");
  PreviewMouseLeftButtonDown+=(_,e)=>{if(!IsKeyboardFocusWithin){Focus();SelectAll();e.Handled=true;}};
  GotKeyboardFocus+=(_,_)=>{SetText(slider.Value.ToString("G",CultureInfo.InvariantCulture));SelectAll();};
  LostKeyboardFocus+=(_,_)=>Commit();
  KeyDown+=(_,e)=>{if(e.Key==Key.Enter){Commit();SelectAll();e.Handled=true;}else if(e.Key==Key.Escape){RefreshValue();SelectAll();e.Handled=true;}};
  TextChanged+=(_,_)=>{if(!refreshing){ClearValue(BorderBrushProperty);ToolTip=hint;}};
  slider.ValueChanged+=(_,_)=>RefreshValue();RefreshValue();
 }
 void SetText(string value){refreshing=true;Text=value;refreshing=false;}
 internal void RefreshValue()
 {
  SetText(slider.Value.ToString("+0.0##;-0.0##;0.0",CultureInfo.InvariantCulture));ClearValue(BorderBrushProperty);
  ToolTip=hint+"\nТекущее: "+slider.Value.ToString("G",CultureInfo.InvariantCulture)+" дБ";
 }
 void Commit()
 {
  string text=Text.Trim().Replace(',','.').Replace('−','-');
  if(double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value) && double.IsFinite(value) && value>=slider.Minimum && value<=slider.Maximum)
  {slider.Value=value;RefreshValue();}
  else
  {BorderBrush=Brushes.IndianRed;ToolTip=$"Введи число от {slider.Minimum:0} до {slider.Maximum:0} дБ. Можно использовать точку или запятую.\nEsc — вернуть текущее значение.";}
 }
}
