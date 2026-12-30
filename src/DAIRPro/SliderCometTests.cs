using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace DAIRPro;

internal static class SliderCometTests
{
 internal static async Task Run(string dir)
 {
  Directory.CreateDirectory(dir);var passed=new List<string>();
  void Check(bool yes,string s){if(!yes)throw new InvalidOperationException(s);passed.Add(s);}
  var prefs=new Preferences{InterfaceAnimations=true,AnimateControls=true,EconomicalMotion=false,InterfaceAnimationSpeed=1};
  var root=new StackPanel{Width=485,Background=new SolidColorBrush(Color.FromRgb(20,25,32)),Margin=new Thickness(0)};
  var w=new Window{Title="Slider comet QA",Content=root,Width=510,Height=510,WindowStyle=WindowStyle.None,ShowInTaskbar=false,ShowActivated=false,Opacity=0,ResizeMode=ResizeMode.NoResize};
  var ink=new SolidColorBrush(Color.FromRgb(205,226,240));
  Slider Create(string name,double width,double height,string? style=null,bool vertical=false,bool reverse=false){
   var s=new Slider{Minimum=0,Maximum=100,Value=30,Width=width,Height=height,Orientation=vertical?Orientation.Vertical:Orientation.Horizontal,IsDirectionReversed=reverse,IsMoveToPointEnabled=true,HorizontalAlignment=HorizontalAlignment.Center,SmallChange=1,LargeChange=5};
   if(style is not null)s.Style=(Style)Application.Current.FindResource(style);
   return s;
  }
  void Label(string name){root.Children.Add(new TextBlock{Text=name,FontSize=14,Foreground=ink,Margin=new Thickness(17,8,17,0)});}
  Label("Обычный ползунок — громкость / mini");var volume=Create("volume",102,36);root.Children.Add(volume);
  Label("Настройки — плавный хвост");var hifi=Create("hifi",430,28,"HiFiSettingsSlider");root.Children.Add(hifi);
  Label("Длинный ползунок");var plain=Create("plain",430,36);root.Children.Add(plain);
  Label("Эквалайзер — вертикально, оба направления");
  var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
  var eq=Create("eq",25,156,"EqSlider",true);var eqReverse=Create("eqReverse",25,156,"EqSlider",true,true);eq.Margin=new Thickness(32,0,32,0);eqReverse.Margin=eq.Margin;row.Children.Add(eq);row.Children.Add(eqReverse);root.Children.Add(row);
  var seek=Create("seek",430,36,"HaloMainSeek");root.Children.Add(seek);
  var scroll=new ScrollBar{Orientation=Orientation.Horizontal,Minimum=0,Maximum=100,Value=50,Width=430,Height=16,ViewportSize=20,HorizontalAlignment=HorizontalAlignment.Center};root.Children.Add(scroll);
  var sliders=new[]{volume,hifi,plain,eq,eqReverse};
  SliderComet Presenter(Slider s)=>s.Template.FindName("CometTestUnused",s) as SliderComet??Desc(s).OfType<SliderComet>().Single();
  IEnumerable<DependencyObject> Desc(DependencyObject a){yield return a;for(int i=0;i<VisualTreeHelper.GetChildrenCount(a);i++)foreach(var b in Desc(VisualTreeHelper.GetChild(a,i)))yield return b;}
  System.Windows.Controls.Primitives.Track TrackOf(Slider s)=>(System.Windows.Controls.Primitives.Track)s.Template.FindName("PART_Track",s);
  async Task Render(){await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Render);await Task.Delay(25);w.UpdateLayout();}
  void Capture(string name,double scale){
   root.UpdateLayout();
   var bmp=new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth*scale),(int)Math.Ceiling(root.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);
   bmp.Render(root);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using var fs=File.Create(Path.Combine(dir,name+"-"+(int)(scale*100)+".png"));png.Save(fs);
  }
  void Drag(Slider s,bool start)=>TrackOf(s).Thumb.RaiseEvent(start?(RoutedEventArgs)new DragStartedEventArgs(0,0){RoutedEvent=Thumb.DragStartedEvent}:new DragCompletedEventArgs(0,0,false){RoutedEvent=Thumb.DragCompletedEvent});
  void KeyInput(Slider s,Key k){s.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(s),Environment.TickCount,k){RoutedEvent=Keyboard.PreviewKeyDownEvent});}
  try{
   w.Show();await Render();
   var original=sliders.Select(s=>(s.ActualWidth,s.ActualHeight,TrackOf(s).Thumb)).ToArray();
   foreach(var s in sliders){var p=Presenter(s);p.FixturePreferences=prefs;Check(Desc(TrackOf(s).Thumb).OfType<Border>().Any(b=>b.Background==Brushes.Transparent)&&!Desc(TrackOf(s).Thumb).OfType<System.Windows.Shapes.Shape>().Any(),"Transparent native thumb without marker: "+s.Orientation);Check(!p.IsHitTestVisible && !p.Focusable && TrackOf(s).Thumb.IsHitTestVisible,"Input and native thumb intact: "+s.Width+" / "+s.Orientation);}
   Check(!Desc(seek).OfType<SliderComet>().Any()&&!Desc(scroll).OfType<SliderComet>().Any(),"Playback and scrollbar remain untouched");
   foreach(var s in sliders)s.Value=40;
   await Render();Check(sliders.All(s=>Presenter(s).Light<.001),"Programmatic/binding value changes produce no comet");
   Capture("idle",1);Capture("idle",1.5);
   var enabled=InterfaceMotion.Enabled(prefs);
   Check(enabled,"Test environment permits client-area animations/high-contrast off");
   foreach(var s in sliders){Drag(s,true);s.Value=68;}
   await Render();Check(sliders.All(s=>Presenter(s).Light>.65),"Visible drag comet for all slider templates at once");
   Check(Presenter(plain).Direction==1&&Presenter(eq).Direction==-1&&Presenter(eqReverse).Direction==1,"Actual horizontal/vertical/reversed movement directions");
   Capture("drag",1);Capture("drag",1.5);
   foreach(var s in sliders){s.Value=46;Drag(s,false);}
   await Render();Check(Presenter(plain).Direction==-1&&Presenter(eq).Direction==1&&Presenter(eqReverse).Direction==-1,"Reverse drag tail follows opposite direction");
   Capture("reverse",1);Capture("reverse",1.5);
   await Task.Delay(650);await Render();Check(sliders.All(s=>Presenter(s).Light<.001),"Tail fades back to zero after input; no idle animation");
   foreach(var s in sliders){
    KeyInput(s,Key.Right);s.Value=58;
   }
   await Render();Check(sliders.All(s=>Presenter(s).Light>.65),"Keyboard input triggers the same trail");
   foreach(var s in sliders)Check(s.Value==58,"Value was never interpolated");
   prefs.InterfaceAnimations=false;
   foreach(var s in sliders){Drag(s,true);s.Value=20;Drag(s,false);}
   await Render();Check(sliders.All(s=>Presenter(s).Light<.001),"InterfaceAnimations off suppresses and clears trail");
   prefs.InterfaceAnimations=true;prefs.EconomicalMotion=true;
   foreach(var s in sliders){Drag(s,true);s.Value=60;Drag(s,false);}
   await Render();Check(sliders.All(s=>Presenter(s).Light<.001),"Reduced-motion profile suppresses trail");
   prefs.EconomicalMotion=false;prefs.AnimateControls=false;
   foreach(var s in sliders){Drag(s,true);s.Value=40;Drag(s,false);}
   await Render();Check(sliders.All(s=>Presenter(s).Light<.001),"AnimateControls off suppresses trail");
   for(int i=0;i<sliders.Length;i++){
    var s=sliders[i];var old=original[i];Check(s.ActualWidth==old.ActualWidth&& s.ActualHeight==old.ActualHeight && ReferenceEquals(TrackOf(s).Thumb,old.Thumb),"Geometry and thumb identity unchanged: "+i);
   }
   File.WriteAllLines(Path.Combine(dir,"result.txt"),passed);
  }finally{w.Close();}
 }
}