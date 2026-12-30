using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows.Media.Imaging;
namespace DAIRPro;
public sealed class Track : INotifyPropertyChanged
{
 internal long? IndexedFileSize {get;set;}
 bool unavailable;[System.Text.Json.Serialization.JsonIgnore] public bool IsUnavailable {get=>unavailable;set{if(unavailable==value)return;unavailable=value;OnChanged();OnChanged(nameof(ArtistAlbum));}}
 internal Track MetadataCopy()
 {
  var copy=new Track{Path=Path,CuePath=CuePath,StartSeconds=StartSeconds,EndSeconds=EndSeconds,IndexedFileSize=IndexedFileSize,AddedUtc=AddedUtc,IsUnavailable=IsUnavailable};copy.CopyMetadata(this);return copy;
 }
 public string Path { get; set; }="";
 public string Title { get; set; }="";
 public string Artist { get; set; }="";
 public string Album { get; set; }="";
 public string Genre { get; set; }="";
 public string Format { get; set; }="";
 public int SampleRate { get; set; }
 public int Bits { get; set; }
 public int Channels { get; set; }
 public double DurationSeconds { get; set; }
 public string? CuePath {get;set;}
 public int TrackNumber {get;set;}
 public int DiscNumber {get;set;}
 public int Year {get;set;}
 public DateTimeOffset? AddedUtc {get;set;}
 public int Bitrate {get;set;}
 public string AlbumArtist {get;set;}="";
 public string Edition {get;set;}="";
 public double StartSeconds {get;set;}
 public double? EndSeconds {get;set;}
 public double? ReplayGainTrackGain {get;set;}
 public double? ReplayGainTrackPeak {get;set;}
 public double? ReplayGainAlbumGain {get;set;}
 public double? ReplayGainAlbumPeak {get;set;}
 [System.Text.Json.Serialization.JsonIgnore] public double? AnalyzedGain {get;set;}
 [System.Text.Json.Serialization.JsonIgnore] public double? AnalyzedLufs {get;set;}
 [System.Text.Json.Serialization.JsonIgnore] public double? AnalyzedAlbumLufs {get;set;}
 [System.Text.Json.Serialization.JsonIgnore] public double? AnalyzedPeak {get;set;}
 [System.Text.Json.Serialization.JsonIgnore] public double? AnalyzedAlbumGain {get;set;}
 [System.Text.Json.Serialization.JsonIgnore] public double? AnalyzedAlbumPeak {get;set;}
 public string Identity=>CuePath is null?Path:$"{CuePath}|{TrackNumber}";
 public string ImportPath=>CuePath??Path;
 BitmapImage? thumbnail;Task<BitmapImage?>? thumbnailTask;int thumbnailVersion;
 internal long ThumbnailPriority;
 public BitmapImage? Thumbnail {get{if(thumbnail is not null)ThumbnailCache.Touch(this);_ = EnsureThumbnailAsync();return thumbnail;}}
 internal void EvictThumbnail(){thumbnailVersion++;thumbnail=null;thumbnailTask=null;}
 internal event Action<Track>? ArtworkInvalidated;
 internal void InvalidateArtwork(){InspectorArtworkCache.Invalidate(this);EvictThumbnail();OnChanged(nameof(Thumbnail));ArtworkInvalidated?.Invoke(this);}
 internal Task<BitmapImage?> EnsureThumbnailAsync()=>thumbnailTask??=LoadThumbnailAsync();
 async Task<BitmapImage?> LoadThumbnailAsync(){int version=thumbnailVersion;await Task.Yield();var loaded=await Library.ThumbnailAsync(this);if(version!=thumbnailVersion)return thumbnail;thumbnail=loaded;if(thumbnail is not null)ThumbnailCache.Touch(this);OnChanged(nameof(Thumbnail));return thumbnail;}
 string number="";
 public string Number {get=>number;set{number=value;OnChanged();}}
 public bool HiRes => Bits>16 || SampleRate>48000;
 public string ArtistAlbum => (string.IsNullOrWhiteSpace(Album)?Artist:$"{Artist} · {Album}")+(IsUnavailable?" · Недоступно":"");
 public string Resolution => SampleRate>0 ? $"{(Bits>0 ? Bits+(Localizer.Language=="en"?" bit / ":" бит / ") : "")}{SampleRate/1000d:0.###}{(Localizer.Language=="en"?" kHz":" кГц")}" : "";
 [System.Text.Json.Serialization.JsonIgnore] public string AlbumQuality => string.IsNullOrWhiteSpace(Format)?(string.IsNullOrWhiteSpace(Resolution)?"—":Resolution):string.IsNullOrWhiteSpace(Resolution)?Format:$"{Format} · {Resolution}";
 public string Duration => Library.Time(DurationSeconds);
 bool favorite; PlaybackIndicatorState indicator;
 public bool IsFavorite { get=>favorite; set {if(favorite==value)return;favorite=value; OnChanged();} }
 public bool IsPlaying { get=>indicator.IsPlaying; set=>indicator.Set(value,indicator.IsPausedTile,OnChanged); }
 [System.Text.Json.Serialization.JsonIgnore] public bool IsActiveTile=>indicator.IsActiveTile;
 [System.Text.Json.Serialization.JsonIgnore] public bool IsPausedTile=>indicator.IsPausedTile;
 internal void SetPausedTile(bool value)=>indicator.Set(indicator.IsPlaying,value,OnChanged);
 internal bool CopyMetadata(Track source)
 {
  string format=string.IsNullOrWhiteSpace(source.Format)?System.IO.Path.GetExtension(source.Path).TrimStart('.').ToUpperInvariant():source.Format;
  AddedUtc??=source.AddedUtc;bool availabilityChanged=IsUnavailable!=source.IsUnavailable;IsUnavailable=source.IsUnavailable;
  if(IndexedFileSize==source.IndexedFileSize && StartSeconds==source.StartSeconds && EndSeconds==source.EndSeconds && Title==source.Title && Artist==source.Artist && Album==source.Album && Genre==source.Genre && Format==format && AlbumArtist==source.AlbumArtist && Edition==source.Edition && Year==source.Year && TrackNumber==source.TrackNumber && DiscNumber==source.DiscNumber && Bitrate==source.Bitrate && DurationSeconds==source.DurationSeconds && SampleRate==source.SampleRate && Bits==source.Bits && Channels==source.Channels && ReplayGainTrackGain==source.ReplayGainTrackGain && ReplayGainTrackPeak==source.ReplayGainTrackPeak && ReplayGainAlbumGain==source.ReplayGainAlbumGain && ReplayGainAlbumPeak==source.ReplayGainAlbumPeak)return availabilityChanged;
  IndexedFileSize=source.IndexedFileSize;StartSeconds=source.StartSeconds;EndSeconds=source.EndSeconds;Title=source.Title;Artist=source.Artist;Album=source.Album;Genre=source.Genre;Format=format;AlbumArtist=source.AlbumArtist;Edition=source.Edition;Year=source.Year;TrackNumber=source.TrackNumber;DiscNumber=source.DiscNumber;Bitrate=source.Bitrate;DurationSeconds=source.DurationSeconds;SampleRate=source.SampleRate;Bits=source.Bits;Channels=source.Channels;ReplayGainTrackGain=source.ReplayGainTrackGain;ReplayGainTrackPeak=source.ReplayGainTrackPeak;ReplayGainAlbumGain=source.ReplayGainAlbumGain;ReplayGainAlbumPeak=source.ReplayGainAlbumPeak;InvalidateArtwork();OnChanged(null);return true;
 }
 public event PropertyChangedEventHandler? PropertyChanged;
 void OnChanged([CallerMemberName]string? name=null)=>PropertyChanged?.Invoke(this,new(name));
}
public sealed class Preferences
{
 public string Language {get;set;}="ru";
 public bool AutomaticReleaseCheck {get;set;}
 public string LastNotifiedRelease {get;set;}="";
 public string Mode { get; set; }="ASIO";
 public string Device { get; set; }="";
 public string MultichannelMode {get;set;}="auto";
 public int ChannelOffset { get; set; }
 public double Volume {get;set;}=1;
 public bool EqualizerEnabled {get;set;}
 public string EqualizerMode {get;set;}="graphic";
 public string EqualizerEngine {get;set;}="fir";
 [System.Text.Json.Serialization.JsonIgnore] public bool CompareEngines {get;set;}
 public List<ParametricBand> ParametricBands {get;set;}=[];
 public double[] EqualizerBands {get;set;}=new double[18];
 public double EqualizerPreamp {get;set;}
 public double EqualizerStereoWidth {get;set;}=1;
 public double ChannelBalance {get;set;}
 public string CollectionSort {get;set;}="manual";
 public List<string> NavigationOrder {get;set;}=[];
 public string LibraryMusicFolder {get;set;}="";
 public List<string> LibraryMusicFolders {get;set;}=[];
 public int GalleryGap {get;set;}
 public int GalleryLabels {get;set;}
 public int? LibraryGalleryGap {get;set;}
 public int? LibraryGalleryLabels {get;set;}
 public bool TracksAsCards {get;set;}
 public bool HiResAsCards {get;set;}
 public bool FavoritesAsCards {get;set;}
 public double TrackCardScale {get;set;}=1;
 public double HiResCardScale {get;set;}=1;
 public double FavoriteCardScale {get;set;}=1;
 public int GalleryHoverAnimation {get;set;}
 public double AlbumScale {get;set;}=1;
 public bool BrowserShowCovers {get;set;}
 public double BrowserCoverSize {get;set;}=140;
 public List<string> BrowserPinnedFolders {get;set;}=[];
 public double? AlbumFullscreenScale {get;set;}
 public bool RestoreQueue {get;set;}=true;
 public Dictionary<string,string> RelocatedPaths {get;set;}=[];
 public List<MissingMusic> MissingMusic {get;set;}=[];
 public bool RestoreLastSession {get;set;}
 public bool AutoHeadroom {get;set;}=true;
 public string? EqualizerPresetName {get;set;}
 public Dictionary<string,EqualizerPreset> EqualizerPresets {get;set;}=[];
 public List<string> FavoriteEqualizerPresets {get;set;}=[];
 public List<string> HiddenEqualizerPresets {get;set;}=[];
 public List<string> CustomEqualizerCategories {get;set;}=[];
 public Dictionary<string,string> EqualizerPresetCategories {get;set;}=[];
 public List<DeviceProfile> DeviceProfiles {get;set;}=[];
 public string? ActiveProfileId {get;set;}
 public int ActiveProfileRevision {get;set;}
 public bool Gapless {get;set;}=true;
 public string TrackTransition {get;set;}="off";
 public int CrossfadeSeconds {get;set;}=6;
 public bool AutoFindLyrics {get;set;}=BuildFlavor.Personal;
 public string LyricsStorage {get;set;}="sidecar";
 public bool AlbumView {get;set;}
 public bool AlbumTrackTileView {get;set;}
 public string? AlbumTrackLayout {get;set;}
 public string Theme {get;set;}="glass"; public double WindowRounding {get;set;}=.5; public int WindowRoundingVersion {get;set;}=2; public double WindowTransparency {get;set;}=0;
 public bool InterfaceAnimations {get;set;}=true;
 public int LogoAnimation {get;set;}=1;
 [System.Text.Json.Serialization.JsonPropertyName("ShowIceLogo")] public bool ShowHeaderLogo {get;set;}=true;
 public string HeaderLogoStyle {get;set;}="ice"; public bool AnimateGlassLogo {get;set;}=true;
 public int HeaderLogoDefaultsVersion {get;set;}
 public double InterfaceAnimationSpeed {get;set;}=1;
 public double ArtworkRevealSeconds {get;set;}=ArtworkDissolve.DefaultSeconds;
 public int ArtworkRevealSettingsVersion {get;set;}=1;
 public double InterfaceInertia {get;set;}=.55;
 public int InterfaceMotionStyle {get;set;}=1;
 public bool AnimateArtwork {get;set;}=true;
 public bool AnimateNavigation {get;set;}=true;
 public bool AnimateControls {get;set;}=true;
 public bool EconomicalMotion {get;set;}
 public double BackgroundBrightness {get;set;}=1;
 public double GlassOpacity {get;set;}=.6;
 public double MainCoverRounding {get;set;}=.35;
 public double FooterTransparency {get;set;}=.35;
 public double FooterBlurAmount {get;set;}=1; public int FooterRenderQuality {get;set;}=1;
 // null preserves the original, theme-dependent fade width.
 public double? FooterEdgeSoftness {get;set;}
 public double ThemePickerBlur {get;set;}=1;
 public string AccentColor {get;set;}="#C5C5C5";
 public bool MiniAlwaysOnTop {get;set;}
 public string ReplayGainMode {get;set;}="off";
 public bool ReplayGainPreventClipping {get;set;}=true;
 public bool ReplayGainAnalyzeMissing {get;set;}
 public bool RememberOutputSettings {get;set;}=true;
 public Dictionary<string,DeviceProfile> OutputMemories {get;set;}=[];
 public Dictionary<string,string> AlbumVersionChoices {get;set;}=[];
 public EqComparison Comparison {get;set;}=new();
 [System.Text.Json.Serialization.JsonIgnore] public double CompareGain {get;set;}=1;
 public List<string> Paths { get; set; }=[];
 public List<string> Folders { get; set; }=[];
 public List<string> Favorites { get; set; }=[];
 public List<TrackBookmark> Bookmarks {get;set;}=[];
 public List<SmartPlaylist> SmartPlaylists {get;set;}=[];
 internal Preferences ForEqualizerPreview(EqualizerPreset preset)
 {
  // Only EQ fields are replaced. Volume, ReplayGain and output settings keep
  // their current values; the persisted Preferences instance is never edited.
  var copy=(Preferences)MemberwiseClone();var value=preset.Copy();
  copy.EqualizerEnabled=true;copy.EqualizerMode=value.Mode;copy.ParametricBands=value.ParametricBands;copy.EqualizerBands=value.Bands;copy.EqualizerPreamp=value.Preamp;copy.AutoHeadroom=value.AutoHeadroom;copy.EqualizerStereoWidth=value.StereoWidth;copy.CompareGain=1;
  return copy;
 }
}
public static class Library
{
 internal const int ThumbnailDecodeWidth=256;
 static readonly ThumbnailQueue cachedThumbnails=new(4),uncachedThumbnails=new(2);
 internal static async Task<BitmapImage?> ThumbnailAsync(Track track)
 {
  var cached=await cachedThumbnails.Run(track,()=>
  {
   var image=PersistentThumbnails.TryRead(track,out var path);return (image,path);
  }).ConfigureAwait(false);
  if(cached.image is not null)return cached.image;
  return await uncachedThumbnails.Run(track,()=>
  {
   MediaWork.Checkpoint(CancellationToken.None);
   return PersistentThumbnails.ExtractAndStore(track,cached.path);
  }).ConfigureAwait(false);
 }
 public static readonly HashSet<string> Extensions=new(StringComparer.OrdinalIgnoreCase){".flac",".wav",".aif",".aiff",".mp3",".m4a",".aac",".wma"};
 public static bool IsSupported(string path)=>Extensions.Contains(System.IO.Path.GetExtension(path)) || System.IO.Path.GetExtension(path).Equals(".cue",StringComparison.OrdinalIgnoreCase);
 public static List<Track> ReadTracks(string path)=>System.IO.Path.GetExtension(path).Equals(".cue",StringComparison.OrdinalIgnoreCase)?CueSheet.Read(path):[ReadTrack(path)];
 public static string Time(double value) { var t=TimeSpan.FromSeconds(Math.Max(0,value));return t.TotalHours>=1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{(int)t.TotalMinutes}:{t.Seconds:00}"; }
 public static Track ReadTrack(string path)
 {
  using var file=TagLib.File.Create(path);
  return new Track {Path=System.IO.Path.GetFullPath(path),Title=string.IsNullOrWhiteSpace(file.Tag.Title)?System.IO.Path.GetFileNameWithoutExtension(path):file.Tag.Title,
   Artist=file.Tag.FirstPerformer??"Неизвестный исполнитель",Album=file.Tag.Album??"",Genre=string.Join(" · ",file.Tag.Genres.Where(g=>!string.IsNullOrWhiteSpace(g)).Select(g=>g.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)),Format=System.IO.Path.GetExtension(path).TrimStart('.').ToUpperInvariant(),
   Bits=file.Properties.BitsPerSample,SampleRate=file.Properties.AudioSampleRate,Channels=file.Properties.AudioChannels,DurationSeconds=System.IO.Path.GetExtension(path).Equals(".mp3",StringComparison.OrdinalIgnoreCase)?Mp3Input.TaggedDuration(path,file.InvariantStartPosition,file.Properties.Duration.TotalSeconds):file.Properties.Duration.TotalSeconds,TrackNumber=(int)file.Tag.Track,DiscNumber=(int)file.Tag.Disc,Year=(int)file.Tag.Year,Bitrate=file.Properties.AudioBitrate,AlbumArtist=file.Tag.FirstAlbumArtist??"",Edition=ReadEdition(file),
   ReplayGainTrackGain=ReplayGain.ValidGain(file.Tag.ReplayGainTrackGain),ReplayGainTrackPeak=ReplayGain.ValidPeak(file.Tag.ReplayGainTrackPeak),ReplayGainAlbumGain=ReplayGain.ValidGain(file.Tag.ReplayGainAlbumGain),ReplayGainAlbumPeak=ReplayGain.ValidPeak(file.Tag.ReplayGainAlbumPeak)};
 }
 static string ReadEdition(TagLib.File file)
 {
  var xiph=file.GetTag(TagLib.TagTypes.Xiph,false) as TagLib.Ogg.XiphComment;
  var id3=file.GetTag(TagLib.TagTypes.Id3v2,false) as TagLib.Id3v2.Tag;
  foreach(string name in new[]{"EDITION","ALBUMVERSION","VERSION"}){string? value=xiph?.GetFirstField(name);if(string.IsNullOrWhiteSpace(value) && id3 is not null)value=TagLib.Id3v2.UserTextInformationFrame.Get(id3,name,false)?.Text.FirstOrDefault();if(!string.IsNullOrWhiteSpace(value))return value.Trim();}
  return "";
 }
 public static IEnumerable<string> ScanFolder(string folder,bool recursive=true) => Directory.EnumerateFiles(folder,"*",new EnumerationOptions {RecurseSubdirectories=recursive,IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.System}).Where(IsSupported);
 public static string FileSizeLabel(Track track)
 {
  string label=Localizer.T(track.CuePath is null?"Размер файла":"Исходный файл");
  try{return $"{label}: {new FileInfo(track.Path).Length/1_000_000d:0.0} {(Localizer.Language=="en"?"MB":"МБ")}";}
  catch(IOException){return label+": —";}
  catch(UnauthorizedAccessException){return label+": —";}
 }
 public static BitmapImage? Cover(Track track,int decodeWidth=480)
 {
  // A malformed embedded picture or sidecar must not mask a valid fallback.
  BitmapImage? Decode(byte[] bytes){try{return Bitmap(bytes,decodeWidth);}catch(Exception ex) when(ex is not OutOfMemoryException){return null;}}
  BitmapImage? ReadImage(string path){try{var info=new FileInfo(path);return info.Exists&&info.Length<16*1024*1024?Decode(File.ReadAllBytes(path)):null;}catch(Exception ex)when(ex is not OutOfMemoryException){return null;}}
  try
  {
   using var file=TagLib.File.Create(track.Path,TagLib.ReadStyle.None);
   foreach(var picture in file.Tag.Pictures.OrderByDescending(p=>p.Type==TagLib.PictureType.FrontCover))
    if(picture.Data.Count<16*1024*1024&&Decode(picture.Data.Data) is {} embedded)return embedded;
  }catch(Exception ex)when(ex is not OutOfMemoryException){}
  var folder=System.IO.Path.GetDirectoryName(track.Path);
  if(folder!=null)foreach(var name in new[]{"cover.jpg","folder.jpg","front.jpg","cover.png","folder.png","cover.jpeg"})
   if(ReadImage(System.IO.Path.Combine(folder,name)) is {} sidecar)return sidecar;
  if(LocalCover.ImageFile(track) is {} cached&&ReadImage(cached) is {} local)return local;
  return null;
 }
 internal static BitmapImage Bitmap(byte[] bytes,int decodeWidth)
 {
  using var stream=new MemoryStream(bytes);var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=decodeWidth;image.StreamSource=stream;image.EndInit();image.Freeze();return image;
 }
 internal static void NormalizeEqEngine(Preferences p)
 {
  p.EqualizerEngine="fir";p.CompareEngines=false;
  p.Comparison??=new();
  if(p.Comparison.EngineComparison){p.Comparison.EngineComparison=false;p.Comparison.Active="";p.CompareGain=1;}
 }
 internal static string NormalizeHeaderLogo(string? value)=>value switch {"pearl"=>"pearl","plain"=>"plain",_=>"ice"};
 internal static Preferences FreshPreferences(){var p=new Preferences{Language="en",Mode="WASAPI Shared",Device="",Volume=.25};DeviceProfile.SeedDefaults(p);return p;}
 public static Preferences Load()
 {
  try
  {
   using var raw=JsonDocument.Parse(File.ReadAllText(System.IO.Path.Combine(App.DataDirectory,"library.json")));var p=raw.RootElement.Deserialize<Preferences>()??new();if(!raw.RootElement.TryGetProperty(nameof(Preferences.Mode),out _))p.Mode="WASAPI Shared";if(!raw.RootElement.TryGetProperty(nameof(Preferences.Volume),out _))p.Volume=.25;WindowCorners.Migrate(p,raw.RootElement);
   if(!raw.RootElement.TryGetProperty(nameof(Preferences.ArtworkRevealSettingsVersion),out _) && p.ArtworkRevealSeconds==1.05)p.ArtworkRevealSeconds=ArtworkDissolve.DefaultSeconds;
   NormalizeEqEngine(p);p.Theme=Appearance.NormalizeTheme(p.Theme);p.HeaderLogoStyle=NormalizeHeaderLogo(p.HeaderLogoStyle);p.HeaderLogoDefaultsVersion=Math.Max(3,p.HeaderLogoDefaultsVersion);
   return p;
  }
  catch{return FreshPreferences();}
 }
 public static void Save(Preferences p)
 {
  NormalizeEqEngine(p);p.Theme=Appearance.NormalizeTheme(p.Theme);p.HeaderLogoStyle=NormalizeHeaderLogo(p.HeaderLogoStyle);p.HeaderLogoDefaultsVersion=Math.Max(3,p.HeaderLogoDefaultsVersion);var path=System.IO.Path.Combine(App.DataDirectory,"library.json");File.WriteAllText(path+".tmp",JsonSerializer.Serialize(p,new JsonSerializerOptions{WriteIndented=true}));File.Move(path+".tmp",path,true);
 }
}
