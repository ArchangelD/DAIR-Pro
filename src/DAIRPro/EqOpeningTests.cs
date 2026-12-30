using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow
{
 [DllImport("user32.dll",EntryPoint="WindowFromPoint")] static extern IntPtr EqTestWindowFromPoint(NativePoint p);
 [DllImport("user32.dll",EntryPoint="GetWindow")] static extern IntPtr EqTestGetWindow(IntPtr h,uint relation);
 internal static async Task VerifyEqOpeningAsync(string directory)
 {
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="fixture",Volume=.2});
  var window=new MainWindow(new AudioPlayer(),_=>[new("fixture","Fixture")]){Left=80,Top=80,Width=1140,Height=790,ShowInTaskbar=false,ShowActivated=true};
  window.timer.Stop();var previous=GetForegroundWindow();var checks=new List<object>();bool passed=true;
  async Task Idle(){await window.FullscreenReady;await Task.Delay(350);await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();}
  NativePoint Screen(FrameworkElement e){var p=e.PointToScreen(new Point(e.ActualWidth/2,e.ActualHeight/2));return new(){X=(int)Math.Round(p.X),Y=(int)Math.Round(p.Y)};}
  try{
   window.Show();window.Activate();await Idle();
   foreach(var state in new[]{"normal","maximized","fullscreen"}){
    if(state=="maximized")window.WindowState=WindowState.Maximized;
    if(state=="fullscreen")window.EnterFullscreen();
    await Idle();
    var b=window.EqualizerButton;var p=Screen(b);var hwnd=new WindowInteropHelper(window).Handle;
    var nativeHit=SendMessage(hwnd,0x84,IntPtr.Zero,new IntPtr((ushort)p.X|((long)(ushort)p.Y<<16))).ToInt32();
    var hit=window.InputHitTest(b.TranslatePoint(new Point(b.ActualWidth/2,b.ActualHeight/2),window)) as DependencyObject;
    bool wpfHit=false;for(var node=hit;node!=null;node=node is FrameworkContentElement content?content.Parent:VisualTreeHelper.GetParent(node)){if(node==b){wpfHit=true;break;}}
    var pointHandle=EqTestWindowFromPoint(p);
    var peer=new ButtonAutomationPeer(b);((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
    await Idle();
    var dialog=window.equalizer;var eh=dialog==null?IntPtr.Zero:new WindowInteropHelper(dialog).Handle;
    NativeRect eqRect=default;bool rect=eh!=IntPtr.Zero&&GetWindowRect(eh,out eqRect);
    var center=new NativePoint{X=(eqRect.Left+eqRect.Right)/2,Y=(eqRect.Top+eqRect.Bottom)/2};
    var centerHandle=EqTestWindowFromPoint(center);bool aboveOwner=false;for(var h=EqTestGetWindow(hwnd,3);h!=IntPtr.Zero;h=EqTestGetWindow(h,3)){if(h==eh){aboveOwner=true;break;}}
    var info=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};GetMonitorInfo(MonitorFromWindow(hwnd,2),ref info);
    bool onscreen=rect&&center.X>=info.Work.Left&&center.X<info.Work.Right&&center.Y>=info.Work.Top&&center.Y<info.Work.Bottom;
    bool visible=dialog?.IsVisible==true&&dialog.Opacity>.01;
    checks.Add(new{state,nativeHit,wpfHit,mainAtButton=pointHandle==hwnd,dialogVisible=visible,onscreen,dialogAtCenter=centerHandle==eh,aboveOwner,dialogActive=dialog?.IsActive,mainHandle=hwnd.ToInt64(),eqHandle=eh.ToInt64(),buttonHandle=pointHandle.ToInt64(),centerHandle=centerHandle.ToInt64(),rect=new{eqRect.Left,eqRect.Top,eqRect.Right,eqRect.Bottom},foreground=GetForegroundWindow().ToInt64()});
    passed &= nativeHit==1&&wpfHit&&visible&&onscreen&&aboveOwner;
    if(dialog!=null){dialog.WindowState=WindowState.Minimized;await Idle();((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();await Idle();passed &= dialog.WindowState!=WindowState.Minimized && ReferenceEquals(dialog,window.equalizer);dialog.Close();}await Idle();window.Activate();await Idle();
   }
   File.WriteAllText(Path.Combine(directory,"eq-opening.json"),JsonSerializer.Serialize(new{passed,checks},new JsonSerializerOptions{WriteIndented=true}));
   if(!passed)throw new Exception("EQ opening validation failed; see eq-opening.json");
  }finally{window.Close();if(previous!=IntPtr.Zero)SetForegroundWindow(previous);}
 }
}