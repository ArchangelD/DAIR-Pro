using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DAIRPro;

internal sealed class CoverViewer : Window
{
 internal readonly Grid Surface;
 internal readonly Image Artwork;
 readonly System.Collections.Generic.IReadOnlyList<BookletPage>? pages;
 internal int PageIndex {get;private set;}
 int navigationRequest;
 readonly TextBlock pageLabel=new(){Foreground=Brushes.White,FontSize=13,MaxWidth=540,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(18,0,18,0)};
 internal CoverViewer(System.Collections.Generic.IReadOnlyList<BookletPage> pages,BitmapSource cover,Rect screen,int firstIndex=0):this(cover,screen)
 {
  this.pages=pages;PageIndex=firstIndex;
  if(pages.Count<2)return;
  Artwork.Margin=new Thickness(32,32,32,80);
  var bar=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(12,0,12,22),Background=new SolidColorBrush(Color.FromArgb(200,24,24,24))};
  var previous=new Button{Content="‹",Padding=new Thickness(18,5,18,5),ToolTip=Localizer.T("Предыдущее изображение · ←")};var next=new Button{Content="›",Padding=new Thickness(18,5,18,5),ToolTip=Localizer.T("Следующее изображение · →")};
  previous.Click+=async(_,_)=>await MovePageAsync(-1);next.Click+=async(_,_)=>await MovePageAsync(1);bar.Children.Add(previous);bar.Children.Add(pageLabel);bar.Children.Add(next);Surface.Children.Add(bar);UpdatePageLabel();
  PreviewMouseWheel+=async(_,e)=>{e.Handled=true;await MovePageAsync(e.Delta<0?1:-1);};
 }
 void UpdatePageLabel()=>pageLabel.Text=$"{PageIndex+1} / {pages?.Count} · {pages?[PageIndex].Title}";
 internal async Task MovePageAsync(int delta)
 {
  if(pages is null || pages.Count<2)return;int request=++navigationRequest;int index=(PageIndex+delta+pages.Count)%pages.Count;
  for(int attempt=0;attempt<pages.Count;attempt++,index=(index+delta+pages.Count)%pages.Count)
  {
   var image=await Task.Run(pages[index].Decode);if(request!=navigationRequest || !IsVisible)return;
   if(image is null)continue;PageIndex=index;Artwork.Source=image;UpdatePageLabel();return;
  }
 }
 public CoverViewer(BitmapSource cover,Rect screen)
 {
  Title=Localizer.T("Обложка — D’AIR Pro");WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
  AllowsTransparency=true;Background=Brushes.Transparent;
  ShowInTaskbar=false;Topmost=true;WindowStartupLocation=WindowStartupLocation.CenterOwner;
  Width=800;Height=600;
  Surface=new Grid{Background=new SolidColorBrush(Color.FromArgb(220,0,0,0))};
  Artwork=new Image{Source=cover,Stretch=Stretch.Uniform,Margin=new Thickness(32),IsHitTestVisible=false};
  RenderOptions.SetBitmapScalingMode(Artwork,BitmapScalingMode.HighQuality);RoundedArtwork.SetRadius(Artwork,12);
  Surface.Children.Add(Artwork);Content=Surface;
  // Apply physical monitor bounds after WPF finishes startup positioning, also
  // for a monitor with a negative origin or a different display scale.
  SourceInitialized+=(_,_)=>OuterWindowMaterial.DisableNativeFrame(this);
  Loaded+=(_,_)=>SetWindowPos(new WindowInteropHelper(this).Handle,IntPtr.Zero,(int)screen.X,(int)screen.Y,(int)screen.Width,(int)screen.Height,0x0014);
  MouseLeftButtonDown+=DismissByClick;PreviewKeyDown+=DismissByKey;
 }
 [DllImport("user32.dll",SetLastError=true)]static extern bool SetWindowPos(IntPtr hwnd,IntPtr insertAfter,int x,int y,int width,int height,uint flags);
 internal void DismissByClick(object sender,MouseButtonEventArgs e){e.Handled=true;Close();}
 internal async void DismissByKey(object sender,KeyEventArgs e){if(e.Key==Key.Escape){e.Handled=true;Close();}else if(e.Key is Key.Left or Key.Right){e.Handled=true;await MovePageAsync(e.Key==Key.Left?-1:1);}}
}

public partial class MainWindow
{
 Track? inspectorTrack;
 CoverViewer? coverViewer;
 bool openingCover;
 async void Cover_MouseDown(object sender,MouseButtonEventArgs e)
 {
  if(e.ClickCount!=2 || inspectorTrack is not Track track || CoverImage.Source is null)return;
  e.Handled=true;await OpenCoverAsync();
 }
 async Task OpenCoverAsync()
 {
  if(inspectorTrack is not Track track)return;
  if(openingCover || coverViewer is not null)return;
  openingCover=true;
  try
  {
   var pages=await Task.Run(()=>AlbumBooklet.Read(track));
   var first=await Task.Run(()=>{for(int i=0;i<pages.Count;i++)if(pages[i].Decode() is BitmapSource image)return (image,index:i);return (image:(BitmapSource?)null,index:0);});var cover=first.image;
   if(closing || inspectorTrack!=track)return;
   if(cover is null){StatusText.Text=Localizer.T("В тегах и папке альбома нет доступных изображений.");return;}
   Window owner=miniPlayer?.IsVisible==true?miniPlayer:this;
   var info=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};
   if(!GetMonitorInfo(MonitorFromWindow(new WindowInteropHelper(owner).Handle,2),ref info))return;
   var screen=new Rect(info.Monitor.Left,info.Monitor.Top,info.Monitor.Right-info.Monitor.Left,info.Monitor.Bottom-info.Monitor.Top);
   coverViewer=new CoverViewer(pages,cover,screen,first.index){Owner=owner};
   coverViewer.ShowDialog();
  }
  catch(Exception ex){App.Log(ex);StatusText.Text=Localizer.T("Не удалось открыть обложку.");}
  finally{coverViewer=null;openingCover=false;}
 }
}
