using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyHoverAndSplitAsync(string directory)
 {
  var checks=new List<string>();
  void Check(bool success,string label){if(!success)throw new Exception(label);checks.Add(label);}
  foreach(double dpi in new[]{96d,120d,144d,192d}){
   var icon=new TransportSymbol{Width=19,Height=19,Progress=0};icon.Measure(new Size(19,19));icon.Arrange(new Rect(0,0,19,19));icon.UpdateLayout();
   int n=(int)Math.Ceiling(19*dpi/96);byte[] Capture(Visual visual){var b=new System.Windows.Media.Imaging.RenderTargetBitmap(n,n,dpi,dpi,PixelFormats.Pbgra32);b.Render(visual);var bytes=new byte[n*n*4];b.CopyPixels(bytes,n*4,0);return bytes;}
   var expected=new DrawingVisual();using(var dc=expected.RenderOpen())dc.DrawGeometry(Brushes.White,null,Geometry.Parse("M3,1 L17,9.5 L3,18 Z"));
   Check(Capture(icon).SequenceEqual(Capture(expected)),"play triangle has no internal seam at DPI "+dpi);
   icon.Progress=1;icon.UpdateLayout();var pause=Capture(icon);int x=(int)(9.5*dpi/96),y=(int)(9.5*dpi/96);Check(pause[(y*n+x)*4+3]==0,"pause gap remains at DPI "+dpi);
  }
  Library.Save(new Preferences{Mode="WASAPI Shared",Device="fixture",Volume=.2,InterfaceAnimations=true,AnimateArtwork=true,GalleryHoverAnimation=0,InterfaceMotionStyle=1});
  var window=new MainWindow(new AudioPlayer(),_=>[new("fixture","Fixture")]){Width=1500,Height=880,ShowInTaskbar=false,ShowActivated=false,Opacity=0,IsHitTestVisible=false};
  window.timer.Stop();
  async Task Idle(){await Task.Delay(650);await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();}
  try{
   window.Show();await Idle();
   window.tracks.Clear();
   for(int i=0;i<80;i++)window.tracks.Add(new Track{Path=Path.Combine(directory,i+".wav"),Title="Track "+i,Album="Album "+i,Artist="Fixture"});
   window.SetAlbumView(true,false);window.UpdateLayout();window.LayoutAlbums(window.AlbumList.ActualWidth);await Idle();
   var panel=Children<AlbumVirtualPanel>(window.AlbumList).Single();
   var rows=panel.Children.OfType<ListBoxItem>().Where(x=>GalleryTarget(x)!=null&&x.IsVisible&&x.ActualHeight>0).ToArray();
   Check(rows.Length>=6,"gallery realized at least six tiles");
   Check(InterfaceMotion.Enabled(window.preferences),"animation enabled");
   var original=rows.ToDictionary(x=>x,x=>VisualTreeHelper.GetOffset(x));
   var focus=rows.OrderBy(r=>Math.Abs(VisualTreeHelper.GetOffset(r).X-panel.ActualWidth*.45)+Math.Abs(VisualTreeHelper.GetOffset(r).Y-panel.ActualHeight*.4)).First();
   var eventArgs=new MouseEventArgs(Mouse.PrimaryDevice,0);
   async Task VerifyFocus(ListBoxItem row,string label){
    window.TrackHover_Enter(row,eventArgs);await Idle();
    Check(window.trackHovers.TryGetValue(row,out var pose)&&pose.Scale.ScaleX>1.004 && pose.Scale.ScaleX<=1.03501,label+" focus gently enlarges (max 3.5%)");
    Check(window.galleryHoverRows.Count<=9&&window.galleryHoverRows.Any(r=>r!=row&&window.trackHovers[r].Scale.ScaleX<.995),label+" nearby cards shrink");
    Check(window.galleryHoverRows.Where(r=>r!=row).All(r=>window.trackHovers[r].Scale.ScaleX>=.96499),label+" neighboring cards shrink at most 3.5%");
    var target=GalleryTarget(row)!;var bounds=target.TransformToAncestor(panel).TransformBounds(new Rect(target.RenderSize));
    foreach(var other in rows.Where(r=>r!=row&&GalleryTarget(r)!=null)){
     var t=GalleryTarget(other)!;var rect=t.TransformToAncestor(panel).TransformBounds(new Rect(t.RenderSize));var overlap=Rect.Intersect(bounds,rect);
     if(!overlap.IsEmpty&&overlap.Width>.75&&overlap.Height>.75)throw new Exception(label+" tile intersection "+overlap);
    }
    Check(rows.All(r=>VisualTreeHelper.GetOffset(r)==original[r]),label+" grid stays fixed");
    Check(rows.Where(r=>r!=row).All(r=>Panel.GetZIndex(r)<Panel.GetZIndex(row)),label+" focus is above neighbors");
   }
   await VerifyFocus(focus,"center");
   window.TrackHover_Leave(focus,eventArgs);
   await VerifyFocus(rows[0],"edge");
   window.TrackHover_Leave(rows[0],eventArgs);await Idle();Check(window.galleryHoverRows.Count==0&&window.trackHovers.Count==0,"all transforms restored: "+window.galleryHoverRows.Count+"/"+window.trackHovers.Count);
   window.TrackHover_Enter(focus,eventArgs);await Task.Delay(40);window.TrackHover_Leave(focus,eventArgs);await VerifyFocus(rows[1],"quick transition");
   window.preferences.InterfaceAnimations=false;window.TrackHover_Leave(rows[1],eventArgs);Check(window.trackHovers.Count==0,"motion disable restores immediately");
   window.ResetTrackHovers();
   var eq=new EqualizerWindow(window.preferences,()=>{},()=> (0,0)){ShowActivated=false,ShowInTaskbar=false,Opacity=0};
   var catalog=new PresetCatalogWindow(window.preferences,(_,_)=>{},()=>{}){ShowActivated=false,ShowInTaskbar=false,Opacity=0};
   try{
    eq.Show();catalog.Show();await Idle();
    var dpi=VisualTreeHelper.GetDpi(window);var hwnd=new System.Windows.Interop.WindowInteropHelper(window).Handle;
    var info=new MonitorInfo{Size=System.Runtime.InteropServices.Marshal.SizeOf<MonitorInfo>()};
    Check(GetMonitorInfo(MonitorFromWindow(hwnd,2),ref info),"monitor work area detected");
    double width=(info.Work.Right-info.Work.Left)/dpi.DpiScaleX/2,height=(info.Work.Bottom-info.Work.Top)/dpi.DpiScaleY;
    catalog.WindowStartupLocation=WindowStartupLocation.Manual;eq.WindowStartupLocation=WindowStartupLocation.Manual;
    catalog.Left=info.Work.Left/dpi.DpiScaleX;eq.Left=catalog.Left+width;catalog.Top=eq.Top=info.Work.Top/dpi.DpiScaleY;catalog.Width=eq.Width=width;catalog.Height=eq.Height=height;
    await Idle();eq.UpdateLayout();catalog.UpdateLayout();
    Check(catalog.ActualWidth<=width+1&&eq.ActualWidth<=width+1&&catalog.Left+catalog.ActualWidth<=eq.Left+1,"side-by-side windows fit actual half work area");
    var curve=Children<PresetCurve>(catalog).Single();
    Check(curve.ActualWidth>=200&&curve.ActualHeight>=150,"catalog chart retains usable size");
    bool Fits(FrameworkElement element,Window host){var b=element.TransformToAncestor(host).TransformBounds(new Rect(element.RenderSize));return b.Left>=-1&&b.Right<=host.ActualWidth+1&&b.Top>=-1&&b.Bottom<=host.ActualHeight+1;}
    Check(Fits(curve,catalog),"catalog chart entirely in bounds");
    Check(Children<GainValueBox>(eq).Count(x=>x.IsVisible&&Fits(x,eq))==19,"all nineteen gain controls fit");
    Check(Children<Button>(catalog).Where(x=>x.IsVisible&&x.Content is string s&&(s.Contains("Экспорт")||s.Contains("Категор")||s.Contains("Пресет")||s.Contains("Сохранить выбор"))).All(x=>Fits(x,catalog)),"catalog actions fit");
    Check(Children<Button>(eq).Where(x=>x.IsVisible&&x.Content is string s&&(s.Contains("Экспорт")||s.Contains("Каталог")||s.Contains("Сохранить"))).All(x=>Fits(x,eq)),"EQ actions fit");
   }finally{catalog.Close();eq.Close();}
  }finally{window.Close();}
  File.WriteAllText(Path.Combine(directory,"hover-split-verification.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks},new JsonSerializerOptions{WriteIndented=true}));
 }
}