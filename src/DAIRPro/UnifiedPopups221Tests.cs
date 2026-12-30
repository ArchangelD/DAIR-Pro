using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyUnifiedPopups221Async(string dir)
 {
  Directory.CreateDirectory(dir);var checks=new List<string>();
  void Check(bool good,string label){if(!good)throw new Exception(label);checks.Add(label);File.WriteAllLines(Path.Combine(dir,"result.txt"),checks);}
    Check(Math.Abs(HaloSurface.PopupOpacity(true,.62,.81)-.58*WindowBackdrop.PopupFactor(.81))<.001,"glass popup uses matched picker opacity");
  Check(HaloSurface.PopupOpacity(true,.62,0)<.65&&HaloSurface.PopupOpacity(false,.62,0)==.91,"only matte glass becomes lighter");
  Library.Save(new Preferences{Theme="glass",GlassOpacity=.62,WindowTransparency=.81,InterfaceAnimations=false,RestoreQueue=false,AutoFindLyrics=false});
  var w=new MainWindow{Width=1060,Height=760,ShowInTaskbar=false,Topmost=true,WindowStartupLocation=WindowStartupLocation.CenterScreen};w.timer.Stop();
  async Task Idle(){await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(350);}
  Border Surface(DependencyObject node)=>node is Border b&&HaloPopupGlass.GetEnabled(b)?b:Children<Border>(node).Single(HaloPopupGlass.GetEnabled);
  async Task<IntPtr> Verify(Border surface,Window owner,string name)
  {
   await Idle();var h=HaloPopupGlass.GetHost(surface);
   Check(h?.Active==true&&h.Visible&&h.ImmediatelyBelow&&h.BackdropStrength==1,name+" real passive native blur");
   Check(surface.CornerRadius.TopLeft==12&&surface.BorderThickness.Left==0&&surface.Opacity==1&&surface.Effect==null&&surface.Background is SolidColorBrush clear&&clear.Color.A==1,name+" single smooth round shape, sharp foreground");
   var dpi=VisualTreeHelper.GetDpi(surface);
      Check(Math.Abs(h!.RadiusPixels-12*dpi.DpiScaleX)<1,name+" actual native radius");
   Check(Math.Abs(h.Tint.A-255*HaloSurface.PopupOpacity(true,.62,.81))<=1,name+" actual tint opacity reduced, material remains active");
   var bitmap=ThemeScreenCapture.Capture(owner,surface,(int)Math.Round(surface.ActualWidth*dpi.DpiScaleX),(int)Math.Round(surface.ActualHeight*dpi.DpiScaleY),dpi,true);
   if(bitmap!=null){var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var fs=File.Create(Path.Combine(dir,name+".png"));encoder.Save(fs);}
   return h.NativeHandle;
  }
  async Task Closed(Border surface,IntPtr h,string name){await Idle();Check(HaloPopupGlass.GetHost(surface)==null&&!CornerIsWindow215(h),name+" releases compositor HWND immediately after closing");}
  try{
   w.Show();await Idle();
   w.QueuePopup.IsOpen=true;var q=Surface(w.QueuePopup.Child);var qh=await Verify(q,w,"queue");w.QueuePopup.IsOpen=false;await Closed(q,qh,"queue");
   w.ShowListeningHistory();w.HistoryFiltersPopup.IsOpen=true;var f=Surface(w.HistoryFiltersPopup.Child);var fh=await Verify(f,w,"history");
   w.HistoryDateFilter.IsDropDownOpen=true;var d=(Popup)w.HistoryDateFilter.Template.FindName("PART_Popup",w.HistoryDateFilter);var ds=Surface(d.Child);var dh=await Verify(ds,w,"history-combo");w.HistoryDateFilter.IsDropDownOpen=false;await Closed(ds,dh,"history-combo");w.HistoryFiltersPopup.IsOpen=false;await Closed(f,fh,"history");w.HideHistory();
   var menu=new ContextMenu{PlacementTarget=w.ThemeButton,Placement=PlacementMode.Bottom};menu.Items.Add(new MenuItem{Header="Test menu"});w.ThemeButton.ContextMenu=menu;menu.IsOpen=true;await Idle();var ms=Surface(menu);var mh=await Verify(ms,w,"context-menu");menu.IsOpen=false;await Closed(ms,mh,"context-menu");
   w.EnterMiniPlayer();var mini=w.miniPlayer!;await Idle();mini.OptionsPopup.IsOpen=true;var m=Surface(mini.OptionsPopup.Child);var hi=await Verify(m,mini,"mini-options");mini.OptionsPopup.IsOpen=false;await Closed(m,hi,"mini-options");w.ReturnFromMini();await Idle();
  }finally{if(w.miniPlayer!=null)w.ReturnFromMini();w.Close();}
 }
}