using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
namespace DAIRPro;

// Shared compositor material for interactive app popups. WPF remains the only
// interactive surface; the passive host is destroyed as soon as the popup closes.
public static class HaloPopupGlass
{
 public static readonly DependencyProperty EnabledProperty=DependencyProperty.RegisterAttached("Enabled",typeof(bool),typeof(HaloPopupGlass),new PropertyMetadata(false,Changed));
 public static bool GetEnabled(DependencyObject o)=>(bool)o.GetValue(EnabledProperty);
 public static void SetEnabled(DependencyObject o,bool value)=>o.SetValue(EnabledProperty,value);
 static readonly ConditionalWeakTable<Border,Material> materials=new();
 static readonly SolidColorBrush Clear=MakeClear();
 static SolidColorBrush MakeClear(){var b=new SolidColorBrush(Color.FromArgb(1,0,0,0));b.Freeze();return b;}
 internal static StudioCompositionHost? GetHost(Border b)=>materials.TryGetValue(b,out var m)?m.Host:null;
 static void Changed(DependencyObject o,DependencyPropertyChangedEventArgs e)
 {
  if(o is not Border b)return;
  if(e.NewValue is true){var m=materials.GetValue(b,x=>new Material(x));m.Attach();}
  else if(materials.TryGetValue(b,out var m)){m.Detach();materials.Remove(b);}
 }
 sealed class Material(Border surface)
 {
  MainWindow? main;
  bool attached,attempted;
  internal StudioCompositionHost? Host{get;private set;}
  internal void Attach(){if(attached)return;attached=true;surface.Loaded+=Loaded;surface.Unloaded+=Unloaded;surface.IsVisibleChanged+=Visibility;if(surface.IsLoaded)Queue();}
  internal void Detach(){if(!attached)return;attached=false;surface.Loaded-=Loaded;surface.Unloaded-=Unloaded;surface.IsVisibleChanged-=Visibility;Stop();}
  void Loaded(object sender,RoutedEventArgs e)=>Queue();
  void Unloaded(object sender,RoutedEventArgs e)=>Stop();
  void Visibility(object sender,DependencyPropertyChangedEventArgs e){if(surface.IsVisible)Queue();else Stop();}
  void Queue(){surface.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(Refresh));}
  void BackgroundForHost()
  {
   if(Host?.Visible==true){if(!ReferenceEquals(surface.Background,Clear))surface.Background=Clear;}
   else if(ReferenceEquals(surface.Background,Clear))surface.SetResourceReference(Border.BackgroundProperty,"HaloPopupFill");
  }
  void Refresh()
  {
   if(!attached||!surface.IsLoaded||!surface.IsVisible)return;
   if(PresentationSource.FromVisual(surface) is not HwndSource source||source.RootVisual?.GetType().Name!="PopupRoot")return;
   if(main==null&&Application.Current.MainWindow is MainWindow m){main=m;main.DialogAppearanceChanged+=Refresh;main.Closed+=MainClosed;}
   if(SystemParameters.HighContrast){Stop();return;}
   if(Host==null&&!attempted){attempted=true;Host=StudioCompositionHost.TryCreatePopup(surface,()=>attached&&surface.IsLoaded&&surface.IsVisible,BackgroundForHost);}
   if(Host!=null){
    var tint=main?.HaloPaletteTint??HaloSurface.Tint(main?.DialogBackdrop);
    double opacity=HaloSurface.PopupOpacity(main?.DialogGlassEnabled==true,main?.DialogGlassOpacity??.6,main?.DialogWindowTransparency??0);
    Host.SetPopupAppearance(HaloSurface.Mix(tint,17,.16,opacity),1,surface.CornerRadius.TopLeft,true);
    BackgroundForHost();
   }
  }
  void MainClosed(object? sender,EventArgs e)=>Stop();
  void Stop()
  {
   if(main!=null){main.DialogAppearanceChanged-=Refresh;main.Closed-=MainClosed;main=null;}
   var host=Host;Host=null;host?.Dispose();attempted=false;BackgroundForHost();
  }
 }
}