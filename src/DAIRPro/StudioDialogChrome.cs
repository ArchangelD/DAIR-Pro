using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
namespace DAIRPro;

public partial class StudioDialog
{
 internal Grid? UnifiedCaption {get;private set;}
 internal Button? CaptionMinimize {get;private set;}
 internal Button? CaptionMaximize {get;private set;}
 internal Button? CaptionClose {get;private set;}
 readonly SolidColorBrush captionInk=new(Colors.White);
 BitmapSource? captionImage;BackdropInk? captionContrast;
 void EnsureUnifiedCaption()
 {
  // Existing custom chrome (browser, audio path, mini-player) already shares its backdrop.
  if((WindowStyle==WindowStyle.None&&!SettingsStudio)||UnifiedCaption!=null||Content is not UIElement body)return;
  WindowStyle=WindowStyle.None;
  WindowChrome.SetWindowChrome(this,new WindowChrome{CaptionHeight=36,ResizeBorderThickness=new(6),GlassFrameThickness=new(0),CornerRadius=new(SettingsStudio?0:8),UseAeroCaptionButtons=false});
  var surface=new Grid();surface.RowDefinitions.Add(new(){Height=new(36)});surface.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});
  UnifiedCaption=new Grid{Background=Brushes.Transparent};
  UnifiedCaption.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});UnifiedCaption.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
  var title=new DockPanel{Margin=new(12,0,8,0),VerticalAlignment=VerticalAlignment.Center};
  var icon=new Image{Width=16,Height=16,Margin=new(0,0,9,0)};icon.SetBinding(Image.SourceProperty,new Binding(nameof(Icon)){Source=this});title.Children.Add(icon);
  var text=new TextBlock{VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,FontSize=12,Foreground=captionInk};text.SetBinding(TextBlock.TextProperty,new Binding(nameof(Title)){Source=this});title.Children.Add(text);UnifiedCaption.Children.Add(title);
  var controls=new StackPanel{Orientation=Orientation.Horizontal};Grid.SetColumn(controls,1);UnifiedCaption.Children.Add(controls);
  Button Button(string glyph,string label,bool close=false){
   var button=new Button{Content=glyph,Style=null,Width=46,Height=36,Padding=new(0),Margin=new(0),BorderThickness=new(0),FontFamily=new("Segoe MDL2 Assets"),FontSize=10,Foreground=captionInk,ToolTip=label};
   System.Windows.Automation.AutomationProperties.SetName(button,label);WindowChrome.SetIsHitTestVisibleInChrome(button,true);
   var border=new FrameworkElementFactory(typeof(Border));border.Name="CaptionSurface";border.SetValue(Border.BackgroundProperty,Brushes.Transparent);
   var presenter=new FrameworkElementFactory(typeof(ContentPresenter));presenter.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);presenter.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);border.AppendChild(presenter);
   var template=new ControlTemplate(typeof(Button)){VisualTree=border};
   foreach(var property in new[]{IsMouseOverProperty,IsKeyboardFocusedProperty}){
    var trigger=new Trigger{Property=property,Value=true};trigger.Setters.Add(new Setter(Border.BackgroundProperty,new SolidColorBrush(close?Color.FromRgb(196,43,51):Color.FromArgb(32,128,128,128)),"CaptionSurface"));if(close)trigger.Setters.Add(new Setter(ForegroundProperty,Brushes.White));template.Triggers.Add(trigger);
   }
   var disabled=new Trigger{Property=IsEnabledProperty,Value=false};disabled.Setters.Add(new Setter(OpacityProperty,.4));template.Triggers.Add(disabled);button.Template=template;controls.Children.Add(button);return button;
  }
  CaptionMinimize=Button("\uE921",Localizer.Phrase("Свернуть","Minimize"));CaptionMaximize=Button("\uE922",Localizer.Phrase("Развернуть","Maximize"));CaptionClose=Button("\uE8BB",Localizer.Phrase("Закрыть","Close"),true);
  CaptionMinimize.Visibility=CaptionMaximize.Visibility=ResizeMode==ResizeMode.NoResize?Visibility.Collapsed:Visibility.Visible;
  CaptionMaximize.IsEnabled=ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip;
  CaptionMinimize.Click+=(_,_)=>WindowState=WindowState.Minimized;CaptionMaximize.Click+=(_,_)=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;CaptionClose.Click+=(_,_)=>Close();
  StateChanged+=(_,_)=>{bool maximized=WindowState==WindowState.Maximized;CaptionMaximize.Content=maximized?"\uE923":"\uE922";var label=Localizer.Phrase(maximized?"Восстановить":"Развернуть",maximized?"Restore":"Maximize");CaptionMaximize.ToolTip=label;System.Windows.Automation.AutomationProperties.SetName(CaptionMaximize,label);};
  Content=null;surface.Children.Add(UnifiedCaption);Grid.SetRow(body,1);surface.Children.Add(body);Content=surface;
 }
 void UpdateUnifiedCaptionInk(BitmapSource? image)
 {
  if(UnifiedCaption is null)return;
  if(SystemParameters.HighContrast){captionInk.Color=SystemColors.WindowTextColor;return;}
  if(SettingsStudio&&nativeGlass){captionInk.Color=Colors.White;return;}
  if(captionContrast is null || !ReferenceEquals(captionImage,image)){captionImage=image;captionContrast=image is null?new(Color.FromRgb(23,25,29)):new(image);}
  var layers=materialFrame?.Background is LinearGradientBrush fill?new[]{fill.GradientStops[0].Color}:Array.Empty<Color>();
  captionInk.Color=captionContrast.ChooseOnLayers(new Rect(0,0,1,Math.Min(1,36/Math.Max(36,ActualHeight))),layers,Brushes.White,false).Color;
 }
}
