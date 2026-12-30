using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace DAIRPro;

internal static partial class InterfaceMotion
{
 internal static IEasingFunction HoverEase(Preferences p)
 {
  double inertia=double.IsFinite(p.InterfaceInertia)?Math.Clamp(p.InterfaceInertia,0,1):.55;
  double amplitude=inertia*(p.InterfaceMotionStyle switch {0=>0,2=>1.35,_=>.75});
  return amplitude>0 ? new BackEase{Amplitude=amplitude,EasingMode=EasingMode.EaseOut} : new CubicEase{EasingMode=EasingMode.EaseOut};
 }
}

public partial class MainWindow
{
 bool? transportPlaying;
 void SetTransportSymbol(bool playing)
 {
  if(transportPlaying==playing)return;
  bool animate=transportPlaying.HasValue && PlayButton.IsVisible && preferences.AnimateControls && InterfaceMotion.Enabled(preferences);
  transportPlaying=playing;
  var icon=new TransportSymbol{Progress=playing?1:0,Width=19,Height=19};
  icon.SetBinding(TransportSymbol.InkProperty,new System.Windows.Data.Binding(nameof(Control.Foreground)){Source=PlayButton});
  PlayButton.Content=icon;
  if(animate)icon.BeginAnimation(TransportSymbol.ProgressProperty,new DoubleAnimation(playing?0:1,icon.Progress,InterfaceMotion.Time(preferences,175)){FillBehavior=FillBehavior.Stop,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}});
 }

 void SetAnimatedVolume(string value)
 {
  if(VolumeText.Text==value)return;
  VolumeText.Text=value;
  if(!controlsReady || !preferences.AnimateControls || !InterfaceMotion.Enabled(preferences) || !VolumeText.IsVisible)return;
  var move=new TranslateTransform();
  VolumeText.RenderTransform=move;
  move.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(2.5,0,InterfaceMotion.Time(preferences,150)){FillBehavior=FillBehavior.Stop});
 }

 void AnimateMenu(ContextMenu menu)
 {
  menu.Opened+=(_,_)=>AnimatePopup(menu);
 }
 void AnimatePopup(FrameworkElement surface)=>AnimatePopup(surface,preferences);
 internal static void AnimatePopup(FrameworkElement surface,Preferences preferences)
 {
  if(!preferences.AnimateControls || !InterfaceMotion.Enabled(preferences))return;
  InterfaceMotion.Slide(surface,preferences,-4,180);
  if(RenderCapability.Tier==0 || surface.Effect is not null)return;
  var blur=new BlurEffect{Radius=0,RenderingBias=RenderingBias.Performance};
  surface.Effect=blur;
  var fade=new DoubleAnimation(3,0,InterfaceMotion.Time(preferences,145)){FillBehavior=FillBehavior.Stop};
  fade.Completed+=(_,_)=>{if(ReferenceEquals(surface.Effect,blur))surface.ClearValue(UIElement.EffectProperty);};
  blur.BeginAnimation(BlurEffect.RadiusProperty,fade);
 }

 void InitializeInteractionMotion()
 {
  Loaded+=(_,_)=>SyncNavigationSelection();
  CoverFrame.IsVisibleChanged+=(_,_)=>{if(!CoverFrame.IsVisible)RemoveChangeVinyl();};
  foreach(var button in NavigationPanel.Children.OfType<Button>())button.Click+=(_,_)=>SyncNavigationSelection();
  AddButton.ContextMenu?.AddHandler(ContextMenu.OpenedEvent,new RoutedEventHandler((_,_)=>AnimatePopup(AddButton.ContextMenu)));
 }

 internal Button? ActiveNavigationTab()=>historyVisible?HistoryButton:waveVisible?WaveButton:category=="hires"?HiResButton:category=="favorites"?FavButton:librarySession?LibraryButton:preferences.AlbumView?AlbumsButton:AllButton;
 void SyncNavigationSelection()
 {
  if(NavigationPanel is null)return;var active=ActiveNavigationTab();var fill=(Brush)FindResource("Line");
  foreach(var tab in NavigationPanel.Children.OfType<Button>()){var target=ReferenceEquals(tab,active)?fill:Brushes.Transparent;if(!ReferenceEquals(tab.Background,target))tab.Background=target;}SyncTrackPresentation();
 }
}

internal sealed class TransportSymbol:FrameworkElement
{
 static readonly Geometry PlayTriangle=CreatePlayTriangle();
 static Geometry CreatePlayTriangle(){var triangle=Geometry.Parse("M3,1 L17,9.5 L3,18 Z");triangle.Freeze();return triangle;}
 internal static readonly DependencyProperty ProgressProperty=DependencyProperty.Register(nameof(Progress),typeof(double),typeof(TransportSymbol),new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));
 internal static readonly DependencyProperty InkProperty=DependencyProperty.Register("Ink",typeof(Brush),typeof(TransportSymbol),new FrameworkPropertyMetadata(Brushes.White,FrameworkPropertyMetadataOptions.AffectsRender));
 internal double Progress{get=>(double)GetValue(ProgressProperty);set=>SetValue(ProgressProperty,value);}
 protected override void OnRender(DrawingContext dc)
 {
  double t=Progress;
  // The two morphing polygons meet along an antialiased edge at rest.
  // Paint a single triangle in the Play state rather than a visible seam.
  if(t<=0){dc.DrawGeometry((Brush)GetValue(InkProperty),null,PlayTriangle);return;}
  void Draw(Point[] play,Point[] pause)
  {
   Point At(int i)=>play[i]+(pause[i]-play[i])*t;
   var geometry=new StreamGeometry();
   using(var context=geometry.Open()){context.BeginFigure(At(0),true,true);for(int i=1;i<4;i++)context.LineTo(At(i),true,false);}
   dc.DrawGeometry((Brush)GetValue(InkProperty),null,geometry);
  }
  Draw([new(3,1),new(10,5.25),new(10,13.75),new(3,18)],[new(4,2),new(7,2),new(7,17),new(4,17)]);
  Draw([new(10,5.25),new(17,9.5),new(17,9.5),new(10,13.75)],[new(12,2),new(15,2),new(15,17),new(12,17)]);
 }
}

public partial class MainWindow
{
 int albumBackgroundMotion;
 void ShowAlbumBackground(ImageSource? image)
 {
  var old=AlbumBackground.Source;
  int generation=++albumBackgroundMotion;
  PreviousAlbumBackground.BeginAnimation(OpacityProperty,null);
  PreviousAlbumBackground.Source=null;
  AlbumBackground.Source=image;RefreshMainBackdropLayers();
  if(old is null || image is null || !animateInspectorCover || !preferences.AnimateArtwork || !InterfaceMotion.Enabled(preferences))return;
  PreviousAlbumBackground.Source=old;
  var fade=new DoubleAnimation(1,0,InterfaceMotion.Time(preferences,380)){FillBehavior=FillBehavior.Stop};
  fade.Completed+=(_,_)=>{if(generation==albumBackgroundMotion)PreviousAlbumBackground.Source=null;};
  PreviousAlbumBackground.BeginAnimation(OpacityProperty,fade);
 }

 VinylAdornment? changeVinyl;
 AdornerLayer? changeVinylLayer;
 void RemoveChangeVinyl()
 {
  if(changeVinyl is not null)changeVinylLayer?.Remove(changeVinyl);
  changeVinyl=null;changeVinylLayer=null;
 }
 void AnimateVinylChange(ImageSource old)
 {
  RemoveChangeVinyl();
  if(preferences.GalleryHoverAnimation!=1 || !preferences.AnimateArtwork || !InterfaceMotion.Enabled(preferences) ||
   !CoverFrame.IsVisible || CoverFrame.ActualWidth<=0 || AdornerLayer.GetAdornerLayer(CoverFrame) is not {} layer)return;
  var slide=new TranslateTransform();
  var roll=new RotateTransform();
  var group=new TransformGroup();group.Children.Add(roll);group.Children.Add(slide);
  var disc=new VinylFace(old){IsHitTestVisible=false,RenderTransform=group,RenderTransformOrigin=new Point(.5,.5)};
  var adorner=new VinylAdornment(CoverFrame,disc);
  changeVinyl=adorner;changeVinylLayer=layer;layer.Add(adorner);
  var travel=new DoubleAnimation(0,Math.Min(110,CoverFrame.ActualWidth*.25),InterfaceMotion.Time(preferences,275)){AutoReverse=true,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};
  travel.Completed+=(_,_)=>{if(ReferenceEquals(changeVinyl,adorner))RemoveChangeVinyl();};
  slide.BeginAnimation(TranslateTransform.XProperty,travel);
  roll.BeginAnimation(RotateTransform.AngleProperty,new DoubleAnimation(0,130,InterfaceMotion.Time(preferences,550)));
 }
}

internal sealed class FileDragPreview(UIElement target,ImageSource[] covers,int count):Adorner(target)
{
 [StructLayout(LayoutKind.Sequential)] struct CursorPoint{internal int X,Y;}
 [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)] static extern bool GetCursorPos(out CursorPoint p);
 Point position;
 bool inside;
 internal static void Run(UIElement source, DataObject data,bool show,IEnumerable<ImageSource?> artwork)
 {
  var target=Window.GetWindow(source)?.Content as UIElement;
  var layer=show && target is not null?AdornerLayer.GetAdornerLayer(target):null;
  if(layer is null || target is null){DragDrop.DoDragDrop(source,data,TrackFileDragGesture.AllowedEffects);return;}
  int count=(data.GetData(DataFormats.FileDrop) as string[])?.Length??1;
  var preview=new FileDragPreview(target,artwork.OfType<ImageSource>().Take(3).ToArray(),count){IsHitTestVisible=false};
  GiveFeedbackEventHandler update=(_,_)=>preview.UpdatePosition();
  layer.Add(preview);
  source.AddHandler(DragDrop.GiveFeedbackEvent,update,true);
  try{DragDrop.DoDragDrop(source,data,TrackFileDragGesture.AllowedEffects);}
  finally{source.RemoveHandler(DragDrop.GiveFeedbackEvent,update);layer.Remove(preview);}
 }
 void UpdatePosition()
 {
  if(!GetCursorPos(out var cursor) || PresentationSource.FromVisual(this) is null)return;
  var point=PointFromScreen(new Point(cursor.X,cursor.Y));
  bool visible=new Rect(AdornedElement.RenderSize).Contains(point);
  if(point==position && inside==visible)return;
  position=point;inside=visible;InvalidateVisual();
 }
 protected override void OnRender(DrawingContext dc)
 {
  if(!inside)return;
  double x=Math.Max(0,Math.Min(position.X+15,ActualWidth-65)),y=Math.Max(0,Math.Min(position.Y+17,ActualHeight-60));
  for(int i=Math.Max(1,covers.Length)-1;i>=0;i--)
  {
   var rect=new Rect(x+i*5,y+i*4,42,42);
   dc.DrawRoundedRectangle(Brushes.DimGray,new Pen(Brushes.White,.6),rect,4,4);
   if(i<covers.Length)
   {
    dc.PushClip(new RectangleGeometry(rect,4,4));dc.DrawImage(covers[i],rect);dc.Pop();
   }
  }
  var center=new Point(x+43,y+39);dc.DrawEllipse(Brushes.Black,new Pen(Brushes.Silver,1),center,12,10);
  var text=new FormattedText(count.ToString(),System.Globalization.CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),11,Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip);
  dc.DrawText(text,new Point(center.X-text.Width/2,center.Y-text.Height/2));
 }
}
