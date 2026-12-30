using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NAudio.Wave;
namespace DAIRPro;
public partial class MainWindow
{
 internal static async Task VerifyNetworkControls258Async(string dir)
 {
  Directory.CreateDirectory(dir);var checks=new List<string>();void Check(bool ok,string s){if(!ok)throw new InvalidOperationException(s);checks.Add(s);File.AppendAllText(Path.Combine(dir,"network-controls-258.txt"),s+Environment.NewLine);}
  Library.Save(new Preferences{Theme="glass",Mode="WASAPI Shared",Device="fixture",RestoreQueue=false,AutoFindLyrics=false,InterfaceAnimations=false,WindowRounding=.5});
  var tracks=Enumerable.Range(0,7000).Select(i=>new Track{Path=Path.Combine(dir,$"track-{i:0000}.wav"),Title=$"Fixture track {i:0000}",Artist="Fixture artist",Album=$"Album {i/100:00}",Format="WAV",SampleRate=44100,Bits=16,DurationSeconds=5}).ToArray();
  var player=new AudioPlayer((_,_)=>Task.FromResult(MemoryTrack(new byte[44100*4],new WaveFormat(44100,16,2))),source=>new CollectionOutput(source));
  var w=new MainWindow(player,_=>[new("fixture","Fixture")]){Width=1140,Height=760,Opacity=0,WindowStartupLocation=WindowStartupLocation.Manual,Left=-28000,Top=-28000,ShowInTaskbar=false,ShowActivated=false};w.timer.Stop();OutputSettings? d=null;Window? back=null;
  IEnumerable<DependencyObject> Desc(DependencyObject o){yield return o;for(int i=0;i<VisualTreeHelper.GetChildrenCount(o);i++)foreach(var child in Desc(VisualTreeHelper.GetChild(o,i)))yield return child;}
  async Task Idle(Window owner,int ms=80){await owner.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(ms);owner.UpdateLayout();}
  void Save(BitmapSource bmp,string name){var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));using var fs=File.Create(Path.Combine(dir,name));enc.Save(fs);}
  double luminance(Color c){double Channel(byte v){double a=v/255d;return a<=.04045?a/12.92:Math.Pow((a+.055)/1.055,2.4);}return .2126*Channel(c.R)+.7152*Channel(c.G)+.0722*Channel(c.B);}
  Color Blend(Color c,Color on){double a=c.A/255d;byte B(byte x,byte y)=>(byte)Math.Round(x*a+y*(1-a));return Color.FromRgb(B(c.R,on.R),B(c.G,on.G),B(c.B,on.B));}
  double Contrast(Color a,Color b)=>(Math.Max(luminance(a),luminance(b))+.05)/(Math.Min(luminance(a),luminance(b))+.05);
  Rect Box(FrameworkElement el,FrameworkElement owner)=>new(el.TranslatePoint(new Point(),owner),el.RenderSize);
  try{
   w.Show();w.tracks.AddRange(tracks);w.UpdateCounts();await Idle(w);
   // Run the user's actual settings gear handler and modal dialog; no Apply,
   // no server start, no actual file transfer or user profile is used.
   w.Dispatcher.BeginInvoke(new Action(()=>w.OutputSettingsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent))));for(int i=0;i<50&&d is null;i++){await Task.Delay(50);d=Application.Current.Windows.OfType<OutputSettings>().FirstOrDefault();}
   if(d is null)throw new InvalidOperationException("Settings gear did not open OutputSettings");d.Opacity=0;d.ShowInTaskbar=false;d.ShowActivated=false;await Idle(d);
   var tabs=Desc(d).OfType<TabControl>().Single();var lan=tabs.Items.OfType<TabItem>().Single(t=>Equals(t.Tag,"lan"));tabs.SelectedItem=lan;await Idle(d);Check(lan.IsSelected&&lan.Content is ScrollViewer&&!w.phoneSync.Enabled&&w.homeNetwork.Info==null,"real playback settings Home network entry leaves LAN/sync off");
   var page=(ScrollViewer)lan.Content;var expander=Desc(page).OfType<Expander>().Single(e=>e.Header.ToString()!.Contains("синхронизация"));expander.IsExpanded=true;await Idle(d);Check(expander.IsExpanded,"actual sync expander opened");
   var list=Desc(expander).OfType<ListBox>().Single(x=>x.Name=="PhoneSyncTrackList");var search=Desc(expander).OfType<TextBox>().Single(x=>x.Name=="PhoneSyncSearch");var port=Desc(page).OfType<TextBox>().Single(x=>x.Name=="HomeNetworkPort");Check(list.Items.Count==7000&&list.SelectionMode==SelectionMode.Extended&&VirtualizingPanel.GetIsVirtualizing(list)&&VirtualizingPanel.GetVirtualizationMode(list)==VirtualizationMode.Recycling,"7000 choices retain extended selection and recycling virtualization");
   list.BringIntoView();await Idle(d);var surface=(Border)list.Template.FindName("SyncListSurface",list);Check(surface.CornerRadius==new CornerRadius(8)&&surface.Background is SolidColorBrush&&surface.BorderBrush is SolidColorBrush,"list uses rounded matte surface, no default white WPF face");
   var panel=Desc(list).OfType<VirtualizingStackPanel>().Single();Check(panel.Children.Count>0&&panel.Children.Count<40,"only viewport rows realized: "+panel.Children.Count);
   foreach(var field in new[]{port,search}){field.ApplyTemplate();var face=(Border)field.Template.FindName("NetworkTextSurface",field);Check(face.CornerRadius==new CornerRadius(8)&&field.Template.FindName("PART_ContentHost",field) is ScrollViewer&&field.Focusable&&!field.IsReadOnly&&field.ActualHeight>=31&&field.ActualHeight<=38,"editable rounded native textbox aligned to combo height "+field.Name+" "+field.ActualHeight);}
   search.Focus();search.SelectAll();search.SelectedText="Fixture track 000";await Idle(d);Check(list.Items.Count==10&&search.Text=="Fixture track 000","real text editing filters 7000 rows to 10");
   list.SelectedItems.Add(list.Items[0]);list.SelectedItems.Add(list.Items[1]);await Idle(d);Check(list.SelectedItems.Count==2,"extended selection retained");var selected=(ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);var selectedFace=(Border)selected.Template.FindName("SyncRowSurface",selected);Check(selectedFace.CornerRadius==new CornerRadius(7)&&selectedFace.Background is SolidColorBrush&&selectedFace.BorderBrush is SolidColorBrush,"selected row uses rounded themed surface and outline");
   var action=Desc(expander).OfType<Button>().Single(b=>Equals(b.Content,"Скачать на телефон"));action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Idle(d);Check(w.phoneSync.Count==2&&!w.phoneSync.Enabled&&w.homeNetwork.Info==null,"mark action retains real behavior, no network/transfer");
   Check(list.Items.Cast<object>().Count(x=>x.ToString()!.StartsWith("✓"))==2,"mark glyphs appear in actual choices");var unmark=Desc(expander).OfType<Button>().Single(b=>Equals(b.Content,"Снять все отметки"));unmark.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(w.phoneSync.Count==0,"unmark all works on synthetic profile");
   search.Text="Fixture track 000";await Idle(d);list.SelectedIndex=0;await Idle(d);var row=(ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);row.Focus();await Idle(d);Check(row.Focusable&&row.Template.Triggers.Count>=4&&search.Template.Triggers.Count>=3,"keyboard focus and hover/selected/disabled states retained");
   // Theme resources are exactly the same ones already used by the combo boxes.
   foreach(var theme in Appearance.Themes){w.preferences.Theme=theme.Id;w.ApplyTheme();await w.BackdropReady;d.RefreshAppearance();await Idle(d);list.BringIntoView();await Idle(d);surface=(Border)list.Template.FindName("SyncListSurface",list);var field=(Border)search.Template.FindName("NetworkTextSurface",search);var item=(ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);var itemFace=(Border)item.Template.FindName("SyncRowSurface",item);var text=Desc(item).OfType<TextBlock>().First();var bg=((SolidColorBrush)surface.Background).Color;var ink=((SolidColorBrush)text.Foreground).Color;var active=Blend(((SolidColorBrush)itemFace.Background).Color,bg);
    Check(Contrast(ink,active)>=4.5&&Contrast(((SolidColorBrush)search.Foreground).Color,((SolidColorBrush)field.Background).Color)>=4.5&&bg.R<120&&bg.G<120&&bg.B<120,"theme "+theme.Id+" readable selected row / search and dark list, contrast="+Contrast(ink,active).ToString("F2"));
    foreach(var scale in new[]{1d,1.5})d.RenderPreview(Path.Combine(dir,$"network-{theme.Id}-{(int)(scale*100)}.png"),scale);
   }
   w.preferences.Theme="glass";w.ApplyTheme();d.RefreshAppearance();d.Width=620;d.Height=620;await Idle(d);list.BringIntoView();await Idle(d);Check(list.ActualWidth>160&&list.ActualHeight>=150&&search.ActualWidth>150,"compact dialog retains readable list and editor");d.RenderPreview(Path.Combine(dir,"network-compact-150.png"),1.5);
   d.Width=940;d.Height=Math.Min(730,d.MaxHeight);await Idle(d);page.ScrollToTop();await Idle(d);d.RenderPreview(Path.Combine(dir,"network-glass-port-150.png"),1.5);list.BringIntoView();await Idle(d);d.RenderPreview(Path.Combine(dir,"network-glass-list-150.png"),1.5);
   // Transparent corners of the WPF render, independent of bitmap black backing.
   var bitmap=new PngBitmapDecoder(File.OpenRead(Path.Combine(dir,"network-glass-list-150.png")),BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];var pixels=new byte[bitmap.PixelWidth*bitmap.PixelHeight*4];new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0).CopyPixels(pixels,bitmap.PixelWidth*4,0);
   Check(d.AllowsTransparency&&((FrameworkElement)d.Content).Clip is RectangleGeometry geometry&&geometry.RadiusX>0,"dialog retains real per-pixel rounded WPF clip");
   foreach(var (x,y) in new[]{(1,1),(bitmap.PixelWidth-2,1),(1,bitmap.PixelHeight-2),(bitmap.PixelWidth-2,bitmap.PixelHeight-2)})Check(pixels[(y*bitmap.PixelWidth+x)*4+3]<8,"preview exterior corner transparent, no black plate");
   // Actual screen: exclusively synthetic magenta fixture behind this modal.
   var area=SystemParameters.WorkArea;double bw=Math.Min(1050,area.Width-20),bh=Math.Min(820,area.Height-20);back=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.Manual,Left=area.Left+(area.Width-bw)/2,Top=area.Top+(area.Height-bh)/2,Width=bw,Height=bh,ShowInTaskbar=false,Topmost=true,Background=new SolidColorBrush(Color.FromRgb(235,5,215))};back.Show();await Idle(back);d.Width=Math.Min(940,bw-60);d.Height=Math.Min(730,bh-60);d.Left=back.Left+30;d.Top=back.Top+30;d.Topmost=true;d.Opacity=1;d.Activate();await Idle(d,300);list.BringIntoView();await Idle(d,150);
   var vis=(FrameworkElement)d.Content;var dpi=VisualTreeHelper.GetDpi(vis);int pw=(int)Math.Round(vis.ActualWidth*dpi.DpiScaleX),ph=(int)Math.Round(vis.ActualHeight*dpi.DpiScaleY);IntPtr hwnd=new WindowInteropHelper(d).Handle,bhWnd=new WindowInteropHelper(back).Handle,host=d.CompositionHost?.NativeHandle??IntPtr.Zero;
   if(GetWindowRect(hwnd,out var rc)&&GetWindowRect(bhWnd,out var br)&&rc.Left>=br.Left&&rc.Top>=br.Top&&rc.Right<=br.Right&&rc.Bottom<=br.Bottom){var points=new[]{(rc.Left+1,rc.Top+1),(rc.Right-2,rc.Top+1),(rc.Left+1,rc.Bottom-2),(rc.Right-2,rc.Bottom-2),((rc.Left+rc.Right)/2,(rc.Top+rc.Bottom)/2)};bool verified=points.All(pt=>{var h=CornerWindow215(new ProbePoint215{X=pt.Item1,Y=pt.Item2});return h==hwnd||h==host||h==bhWnd;})&&CornerWindow215(new ProbePoint215{X=points[4].Item1,Y=points[4].Item2})==hwnd;if(verified&&ThemeScreenCapture.Capture(d,vis,pw,ph,dpi,true) is {} screen){Save(screen,"network-actual-composited.png");var px=new byte[pw*ph*4];screen.CopyPixels(px,pw*4,0);foreach(var (x,y) in new[]{(1,1),(pw-2,1),(1,ph-2),(pw-2,ph-2)}){int i=(y*pw+x)*4;Check(px[i+2]>150&&px[i]>150&&px[i+2]-px[i+1]>100,"actual corner reveals synthetic magenta behind modal, not black");}Check(d.CompositionHost?.Active==true,"active native composition host; real DPI "+dpi.PixelsPerInchX);}else checks.Add("screen capture unavailable: controlled fixture not foreground");}else checks.Add("screen capture unavailable: fixture geometry did not cover entire window");
   Check(!w.phoneSync.Enabled&&w.phoneSync.Count==0&&w.homeNetwork.Info==null,"no sharing, no transfer and no remaining marks");
   File.WriteAllLines(Path.Combine(dir,"network-controls-258.txt"),checks);
  }finally{if(d?.IsVisible==true)d.Close();back?.Close();w.Close();w.DisposePlayer();}
 }
}