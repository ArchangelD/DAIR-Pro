using System.ComponentModel;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WinRT;
namespace DAIRPro;

// A shaped, passive Windows compositor surface immediately beneath the
// per-pixel WPF window. The host samples the live desktop in DWM; nothing is
// captured by the app. A single geometric clip antialiases backdrop and tint.
// The WPF overlay paints controls only, so there is no second opaque frame.
internal sealed class StudioCompositionHost : IDisposable
{
 const string ClassName="DAIRPro.StudioMaterial.CompositionHost";
 const uint NoRedirection=0x00200000,NoActivate=0x08000000,ToolWindow=0x80,Transparent=0x20,Popup=0x80000000,Disabled=0x08000000,NoOwnerOrder=0x200,NoActivation=0x10,ShowFlag=0x40;
 static Compositor? compositor;
 static IntPtr dispatcherController;
 static ushort classAtom;
 static readonly WndProc windowProc=HostWndProc;
 readonly Window? owner;
 readonly FrameworkElement surface;
 readonly Func<bool>? popupVisible;
 readonly Dispatcher dispatcher;
 readonly HwndSource source;
 readonly Action visibilityChanged;
 readonly DesktopWindowTarget target;
 readonly Windows.UI.Composition.ContainerVisual root;
 readonly SpriteVisual backdrop,tint;
 readonly CompositionRoundedRectangleGeometry geometry;
 readonly CompositionColorBrush tintBrush;
 readonly CompositionBackdropBrush backdropBrush;
 readonly CompositionGeometricClip clip;
 readonly DispatcherTimer restoreTimer;
 readonly DependencyPropertyDescriptor? opacityObserver;
 readonly IntPtr overlay;
 IntPtr hwnd;
 bool disposed,showing,queued,enabled;
 double radius;Color color;double factor=1;
 internal IntPtr NativeHandle=>hwnd;
 internal bool Active=>!disposed&&hwnd!=IntPtr.Zero&&IsWindow(hwnd);
 internal bool Visible=>showing&&Active&&IsWindowVisible(hwnd);
 internal double RadiusPixels=>geometry.CornerRadius.X;
 internal Color Tint=>color;
 internal double TransparencyFactor=>factor;
 internal double BackdropStrength=>backdrop.Opacity;
 internal bool ImmediatelyBelow{get{if(!Active)return false;var h=GetWindow(overlay,2);for(int i=0;i<256&&h!=IntPtr.Zero;i++,h=GetWindow(h,2)){if(h==hwnd)return true;if(IsWindowVisible(h)&&!IsIconic(h))return false;}return false;}}
 static void EnsureCompositor(){
  if(compositor!=null)return;
  if(Windows.System.DispatcherQueue.GetForCurrentThread() is null){
   var options=new DqOptions{Size=Marshal.SizeOf<DqOptions>(),ThreadType=2,ApartmentType=2};
   int hr=CreateDispatcherQueueController(options,out dispatcherController);if(hr<0)Marshal.ThrowExceptionForHR(hr);
  }
  compositor=new Compositor();
  if(Application.Current is {} app)app.Exit+=(_,_)=>{compositor?.Dispose();compositor=null;if(dispatcherController!=IntPtr.Zero){Marshal.Release(dispatcherController);dispatcherController=IntPtr.Zero;}};
 }
 static void EnsureClass(){
  if(classAtom!=0)return;var module=GetModuleHandle(null);
  var cls=new WndClass{Size=(uint)Marshal.SizeOf<WndClass>(),Instance=module,WindowProc=Marshal.GetFunctionPointerForDelegate(windowProc),ClassName=ClassName};
  classAtom=RegisterClassEx(ref cls);if(classAtom==0&&Marshal.GetLastWin32Error()!=1410)throw new Win32Exception(Marshal.GetLastWin32Error());
 }
 internal static StudioCompositionHost? TryCreate(Window window,Action visibilityChanged){
  if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,22000))return null;
  try{return new StudioCompositionHost(window,(window.Content as FrameworkElement)??window,HwndSource.FromHwnd(new WindowInteropHelper(window).Handle)??throw new InvalidOperationException("Missing WPF HWND"),null,visibilityChanged);}catch(Exception ex){App.Log(ex);return null;}
 }
 internal static StudioCompositionHost? TryCreatePopup(FrameworkElement child,Func<bool> visible,Action changed){
  if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,22000)||PresentationSource.FromVisual(child) is not HwndSource popupSource)return null;
  try{return new StudioCompositionHost(null,child,popupSource,visible,changed);}catch(Exception ex){App.Log(ex);return null;}
 }
 StudioCompositionHost(Window? window,FrameworkElement visual,HwndSource hwndSource,Func<bool>? isPopupOpen,Action changed){
  owner=window;surface=visual;popupVisible=isPopupOpen;visibilityChanged=changed;source=hwndSource;overlay=source.Handle;dispatcher=surface.Dispatcher;
  EnsureCompositor();EnsureClass();var comp=compositor!;
  var parent=GetWindow(overlay,4);
  hwnd=CreateWindowEx(NoRedirection|NoActivate|ToolWindow|Transparent,ClassName,"",Popup|Disabled,0,0,1,1,parent,IntPtr.Zero,GetModuleHandle(null),IntPtr.Zero);
  if(hwnd==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error());
  try{
   int yes=1,none=unchecked((int)0xfffffffe);int hr=DwmSetWindowAttribute(hwnd,17,ref yes,4);if(hr<0)Marshal.ThrowExceptionForHR(hr);
   DwmSetWindowAttribute(hwnd,2,ref yes,4);DwmSetWindowAttribute(hwnd,33,ref yes,4);DwmSetWindowAttribute(hwnd,34,ref none,4);
   comp.As<ICompositorDesktopInterop>().CreateDesktopWindowTarget(hwnd,false,out var abi);
   try{target=MarshalInterface<DesktopWindowTarget>.FromAbi(abi);}finally{Marshal.Release(abi);}
   root=comp.CreateContainerVisual();backdrop=comp.CreateSpriteVisual();tint=comp.CreateSpriteVisual();
   backdropBrush=comp.CreateHostBackdropBrush();backdrop.Brush=backdropBrush;
   tintBrush=comp.CreateColorBrush(Windows.UI.Color.FromArgb(255,17,17,17));tint.Brush=tintBrush;
   root.Children.InsertAtTop(backdrop);root.Children.InsertAtTop(tint);geometry=comp.CreateRoundedRectangleGeometry();clip=comp.CreateGeometricClip(geometry);root.Clip=clip;target.Root=root;
  }catch{DestroyWindow(hwnd);hwnd=IntPtr.Zero;throw;}
  restoreTimer=new DispatcherTimer(DispatcherPriority.Render,dispatcher){Interval=TimeSpan.FromMilliseconds(160)};restoreTimer.Tick+=RestoreTick;
  source.AddHook(OverlayMessage);
  if(owner!=null){
   owner.SizeChanged+=SizeChanged;owner.LocationChanged+=Changed;owner.StateChanged+=StateChanged;owner.Activated+=Changed;owner.Deactivated+=Changed;owner.IsVisibleChanged+=Visibility;owner.DpiChanged+=DpiChanged;
   opacityObserver=DependencyPropertyDescriptor.FromProperty(UIElement.OpacityProperty,typeof(Window));opacityObserver?.AddValueChanged(owner,Changed);
  }else{surface.SizeChanged+=SizeChanged;surface.IsVisibleChanged+=Visibility;}
 }
 internal void SetAppearance(Color tintColor,double transparencyFactor,double cornerRadius,bool enabledNow){
  color=tintColor;factor=Math.Clamp(transparencyFactor,0,1);radius=Math.Max(0,cornerRadius);enabled=enabledNow;
  // DWM's earlier system Acrylic included its own neutral tint. Reproduce
  // that depth over the raw host backdrop without introducing a second gradient.
  double alpha=1-.70*(1-color.A/255d*factor);
  tintBrush.Color=Windows.UI.Color.FromArgb((byte)Math.Round(Math.Clamp(alpha,0,1)*255),color.R,color.G,color.B);
  Synchronize();
 }
 // On the picker the native scene blur remains real at every nonzero
 // strength. Crossfade the blurred backdrop independently of the tint;
 // no WPF control is sampled or blurred, and at zero the scene is sharp.
 internal void SetPopupAppearance(Color tintColor,double strength,double cornerRadius,bool enabledNow){
  color=tintColor;factor=1;radius=Math.Max(0,cornerRadius);enabled=enabledNow;
  double value=Math.Clamp(strength,0,1);backdrop.Opacity=(float)(1-(1-value)*(1-value));
  tintBrush.Color=Windows.UI.Color.FromArgb(color.A,color.R,color.G,color.B);Synchronize();
 }
 internal void SetRadius(double cornerRadius){radius=Math.Max(0,cornerRadius);Synchronize();}
 void SizeChanged(object s,SizeChangedEventArgs e)=>Synchronize();
 void Changed(object? s,EventArgs e){Synchronize();Queue();}
 void StateChanged(object? s,EventArgs e){Synchronize();Queue();restoreTimer.Stop();restoreTimer.Start();}
 void Visibility(object s,DependencyPropertyChangedEventArgs e){Synchronize();Queue();restoreTimer.Stop();restoreTimer.Start();}
 void DpiChanged(object s,DpiChangedEventArgs e){Synchronize();Queue();}
 void RestoreTick(object? s,EventArgs e){restoreTimer.Stop();if(disposed)return;surface.InvalidateVisual();Synchronize();}
 void Queue(){if(queued||disposed||dispatcher.HasShutdownStarted)return;queued=true;dispatcher.BeginInvoke(DispatcherPriority.Render,new Action(()=>{queued=false;Synchronize();}));}
 IntPtr OverlayMessage(IntPtr h,int message,IntPtr w,IntPtr l,ref bool handled){
  if(message is 0x0005 or 0x0006 or 0x0018 or 0x0047 or 0x0086 or 0x02E0 or 0x031E)Queue();
  return IntPtr.Zero;
 }
 void SetShowing(bool value){if(showing==value)return;showing=value;visibilityChanged();}
 internal void Synchronize(){
  if(!Active)return;
  if(!enabled||SystemParameters.HighContrast||(owner!=null?(owner.Opacity<=.01||!owner.IsVisible||owner.WindowState==WindowState.Minimized):popupVisible?.Invoke()!=true||!surface.IsVisible)||IsIconic(overlay)||!IsWindowVisible(overlay)){
   if(IsWindowVisible(hwnd))ShowWindow(hwnd,0);SetShowing(false);return;
  }
  if(!GetWindowRect(overlay,out var rect))return;int width=rect.Right-rect.Left,height=rect.Bottom-rect.Top;
  if(width<=0||height<=0)return;var size=new Vector2(width,height);
  if(root.Size!=size){root.Size=size;backdrop.Size=size;tint.Size=size;geometry.Size=size;}
  float r=(float)Math.Min(Math.Min(width,height)/2d,(owner==null||owner.WindowState==WindowState.Normal)?radius*Math.Max(1,GetDpiForWindow(overlay)/96d):0);
  var corners=new Vector2(r,r);if(geometry.CornerRadius!=corners)geometry.CornerRadius=corners;
  bool aligned=GetWindowRect(hwnd,out var host)&&host.Left==rect.Left&&host.Top==rect.Top&&host.Right==rect.Right&&host.Bottom==rect.Bottom;
  if(!aligned||!ImmediatelyBelow||!IsWindowVisible(hwnd))SetWindowPos(hwnd,overlay,rect.Left,rect.Top,width,height,NoActivation|NoOwnerOrder|ShowFlag);
  // During a restore the WPF window can briefly be in a different z-order
  // band. Never allow the passive material to cover the interactive dialog.
  if(!ImmediatelyBelow){if(IsWindowVisible(hwnd))ShowWindow(hwnd,0);SetShowing(false);return;}
  SetShowing(IsWindowVisible(hwnd));
 }
 public void Dispose(){
  if(disposed)return;disposed=true;restoreTimer.Stop();restoreTimer.Tick-=RestoreTick;if(owner!=null){owner.SizeChanged-=SizeChanged;owner.LocationChanged-=Changed;owner.StateChanged-=StateChanged;owner.Activated-=Changed;owner.Deactivated-=Changed;owner.IsVisibleChanged-=Visibility;owner.DpiChanged-=DpiChanged;opacityObserver?.RemoveValueChanged(owner,Changed);}else{surface.SizeChanged-=SizeChanged;surface.IsVisibleChanged-=Visibility;}
  try{source.RemoveHook(OverlayMessage);}catch(ObjectDisposedException){}
  if(hwnd!=IntPtr.Zero)ShowWindow(hwnd,0);
  try{target.Root=null;target.Dispose();root.Dispose();backdrop.Dispose();tint.Dispose();geometry.Dispose();clip.Dispose();backdropBrush.Dispose();tintBrush.Dispose();}catch(Exception ex){App.Log(ex);}finally{if(hwnd!=IntPtr.Zero){DestroyWindow(hwnd);hwnd=IntPtr.Zero;}}
 }
 static IntPtr HostWndProc(IntPtr h,uint msg,IntPtr w,IntPtr l)=>msg switch{0x0084=>new IntPtr(-1),0x0021=>new IntPtr(3),0x0014=>new IntPtr(1),_=>DefWindowProc(h,msg,w,l)};
 [ComImport,Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface ICompositorDesktopInterop{void CreateDesktopWindowTarget(IntPtr hwnd,[MarshalAs(UnmanagedType.Bool)]bool topmost,out IntPtr target);void EnsureOnThread(uint threadId);}
 [UnmanagedFunctionPointer(CallingConvention.Winapi)]delegate IntPtr WndProc(IntPtr h,uint msg,IntPtr w,IntPtr l);
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct WndClass{public uint Size,Style;public IntPtr WindowProc;public int ClassExtra,WindowExtra;public IntPtr Instance,Icon,Cursor,Background;public string? MenuName,ClassName;public IntPtr SmallIcon;}
 [StructLayout(LayoutKind.Sequential)]struct DqOptions{public int Size,ThreadType,ApartmentType;}
 [StructLayout(LayoutKind.Sequential)]struct Bounds{public int Left,Top,Right,Bottom;}
 [DllImport("CoreMessaging.dll")]static extern int CreateDispatcherQueueController(DqOptions options,out IntPtr controller);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr GetModuleHandle(string? name);
 [DllImport("user32.dll",EntryPoint="RegisterClassExW",CharSet=CharSet.Unicode,SetLastError=true)]static extern ushort RegisterClassEx(ref WndClass c);
 [DllImport("user32.dll",EntryPoint="CreateWindowExW",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr CreateWindowEx(uint ex,string name,string text,uint style,int x,int y,int width,int height,IntPtr owner,IntPtr menu,IntPtr instance,IntPtr param);
 [DllImport("user32.dll",EntryPoint="DefWindowProcW")]static extern IntPtr DefWindowProc(IntPtr h,uint msg,IntPtr w,IntPtr l);
 [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int width,int height,uint flags);
 [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out Bounds rect);
 [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr h,uint relation);
 [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
 [DllImport("user32.dll")]static extern bool IsWindow(IntPtr h);
 [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr h);
 [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr h,int cmd);
 [DllImport("user32.dll")]static extern bool DestroyWindow(IntPtr h);
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int value,int size);
}
