using System.Windows;
using System.Windows.Controls;
namespace DAIRPro;
public partial class MainWindow
{
 public static readonly DependencyProperty AlbumCaptionFontSizeProperty=DependencyProperty.Register(nameof(AlbumCaptionFontSize),typeof(double),typeof(MainWindow),new PropertyMetadata(12d));
 public double AlbumCaptionFontSize{get=>(double)GetValue(AlbumCaptionFontSizeProperty);set=>SetValue(AlbumCaptionFontSizeProperty,value);}
 public static readonly DependencyProperty AlbumArtistFontSizeProperty=DependencyProperty.Register(nameof(AlbumArtistFontSize),typeof(double),typeof(MainWindow),new PropertyMetadata(10d));
 public double AlbumArtistFontSize{get=>(double)GetValue(AlbumArtistFontSizeProperty);set=>SetValue(AlbumArtistFontSizeProperty,value);}
 public static readonly DependencyProperty AlbumCaptionHeightProperty=DependencyProperty.Register(nameof(AlbumCaptionHeight),typeof(double),typeof(MainWindow),new PropertyMetadata(68d));
 public double AlbumCaptionHeight{get=>(double)GetValue(AlbumCaptionHeightProperty);set=>SetValue(AlbumCaptionHeightProperty,value);}
 public static readonly DependencyProperty AlbumTrackCoverSizeProperty=DependencyProperty.Register(nameof(AlbumTrackCoverSize),typeof(double),typeof(MainWindow),new PropertyMetadata(23d));
 public double AlbumTrackCoverSize{get=>(double)GetValue(AlbumTrackCoverSizeProperty);set=>SetValue(AlbumTrackCoverSizeProperty,value);}
 public static readonly DependencyProperty AlbumTrackFontSizeProperty=DependencyProperty.Register(nameof(AlbumTrackFontSize),typeof(double),typeof(MainWindow),new PropertyMetadata(10d));
 public double AlbumTrackFontSize{get=>(double)GetValue(AlbumTrackFontSizeProperty);set=>SetValue(AlbumTrackFontSizeProperty,value);}
 public static readonly DependencyProperty AlbumTrackMetaFontSizeProperty=DependencyProperty.Register(nameof(AlbumTrackMetaFontSize),typeof(double),typeof(MainWindow),new PropertyMetadata(9d));
 public double AlbumTrackMetaFontSize{get=>(double)GetValue(AlbumTrackMetaFontSizeProperty);set=>SetValue(AlbumTrackMetaFontSizeProperty,value);}
 public static readonly DependencyProperty AlbumDurationWidthProperty=DependencyProperty.Register(nameof(AlbumDurationWidth),typeof(double),typeof(MainWindow),new PropertyMetadata(38d));
 public double AlbumDurationWidth{get=>(double)GetValue(AlbumDurationWidthProperty);set=>SetValue(AlbumDurationWidthProperty,value);}
 public static readonly DependencyProperty AlbumFormatWidthProperty=DependencyProperty.Register(nameof(AlbumFormatWidth),typeof(double),typeof(MainWindow),new PropertyMetadata(0d));
 public double AlbumFormatWidth{get=>(double)GetValue(AlbumFormatWidthProperty);set=>SetValue(AlbumFormatWidthProperty,value);}
 void ApplyLibraryPresentation()
 {
  AlbumCaptionFontSize=librarySession?14:12;AlbumArtistFontSize=librarySession?12:10;AlbumCaptionHeight=librarySession?88:68;
  AlbumTrackCoverSize=44;AlbumTrackFontSize=14;AlbumTrackMetaFontSize=11;
  AlbumDurationWidth=55;
  AlbumHeaderArtwork.Width=AlbumHeaderArtwork.Height=96;
  AlbumHeader.ColumnDefinitions[0].Width=new GridLength(110);
  AlbumTitle.FontSize=18;AlbumArtist.FontSize=13;AlbumDetails.FontSize=11;
 }
 async Task ActivateSelectedAlbumAsync()
 {
  if(selectedAlbum is not {} album || committingArtwork || editingTags)return;
  // Selection, layout and indexing never start sound. Only explicit activation
  // (double-click or Enter) skips the one-track drilldown.
  if(album.Tracks.Count==1){queue=album.Tracks.ToList();RefreshQueue();await StartTrackAsync(album.Tracks[0],false);}
  else OpenAlbumTracks();
 }
 void ReturnToLibraryAlbums()
 {
  bool returning=compactAlbumTracks;compactAlbumTracks=false;
  if(!returning && category!="all")SetCategory("all","Библиотека");
  if(!preferences.AlbumView)SetAlbumView(true,false);
  LayoutAlbums(albumWidth);RefreshLibraryTab();
  if(returning)RestoreAlbumReturn();else QueueRevealPlayingItem(true);
 }
}
