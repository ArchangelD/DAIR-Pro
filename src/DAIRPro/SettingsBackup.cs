using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
namespace DAIRPro;

internal sealed record SettingsBackupDocument(string Format,int Version,string AppVersion,DateTimeOffset CreatedUtc,JsonElement Settings,string Checksum);
internal static class SettingsBackup
{
 // Stable envelope ID intentionally allows backup files across rollback. New UI uses D’AIR Pro.
 const string LegacyFormat="\u0041\u0055\u0052\u0041-LD-settings";
 const int MaximumBytes=16*1024*1024;
 internal static Preferences Clone(Preferences p)=>JsonSerializer.Deserialize<Preferences>(JsonSerializer.SerializeToUtf8Bytes(p))??throw new InvalidDataException("Настройки пусты.");
 internal static void Write(string path,Preferences p)
 {
  var settings=JsonSerializer.SerializeToElement(p);var checksum=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(settings)));
  var data=JsonSerializer.SerializeToUtf8Bytes(new SettingsBackupDocument(LegacyFormat,1,App.VersionLabel,DateTimeOffset.UtcNow,settings,checksum),new JsonSerializerOptions{WriteIndented=true});
  if(data.Length>MaximumBytes)throw new IOException("Резервная копия настроек превышает 16 МБ.");
  string temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{using(var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None)){file.Write(data);file.Flush(true);}File.Move(temporary,path,true);}
  finally{if(File.Exists(temporary))File.Delete(temporary);}
 }
 internal static Preferences Read(string path)
 {
  using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
  if(file.Length>MaximumBytes)throw new InvalidDataException("Файл слишком большой для резервной копии настроек.");
  var document=JsonSerializer.Deserialize<SettingsBackupDocument>(file)??throw new InvalidDataException("Резервная копия пуста.");
  if(document.Format is not (LegacyFormat or "\u0044\u0041\u004c\u0049-settings") || document.Version!=1 || document.Settings.ValueKind!=JsonValueKind.Object)throw new InvalidDataException("Неизвестный формат или версия резервной копии.");
  var checksum=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(document.Settings)));
  if(!checksum.Equals(document.Checksum,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Проверка целостности не пройдена: файл изменён или повреждён.");
  var p=document.Settings.Deserialize<Preferences>()??throw new InvalidDataException("Настройки отсутствуют.");WindowCorners.Migrate(p,document.Settings);Validate(p);return p;
 }
 internal static void Validate(Preferences p)
 {
  if(p.Mode is not ("ASIO" or "WASAPI Shared" or "WASAPI Exclusive"))throw new InvalidDataException("Неизвестный режим вывода.");
  var defaults=new Preferences();foreach(var property in typeof(Preferences).GetProperties().Where(p=>p.CanWrite))if(property.GetValue(p) is null && property.GetValue(defaults) is {} fallback)property.SetValue(p,fallback);
  p.Language=Localizer.Normalize(p.Language);
  if(p.DeviceProfiles.Any(v=>v is null) || p.EqualizerPresets.Values.Any(v=>v is null) || p.OutputMemories.Values.Any(v=>v is null) || p.SmartPlaylists.Any(v=>v is null) || p.Bookmarks.Any(v=>v is null))throw new InvalidDataException("Повреждён список настроек.");
  Appearance.Normalize(p);p.Volume=Math.Clamp(p.Volume,0,1);p.ChannelBalance=ChannelBalanceControl.Normalize(p.ChannelBalance);p.ChannelOffset=p.ChannelOffset==2?2:0;
  p.MultichannelMode=ChannelLayout.Mode(p.MultichannelMode);
  p.TrackCardScale=double.IsFinite(p.TrackCardScale)?Math.Clamp(p.TrackCardScale,.65,1.8):1;
  p.HiResCardScale=double.IsFinite(p.HiResCardScale)?Math.Clamp(p.HiResCardScale,.65,1.8):1;
  p.FavoriteCardScale=double.IsFinite(p.FavoriteCardScale)?Math.Clamp(p.FavoriteCardScale,.65,1.8):1;
  p.AlbumScale=double.IsFinite(p.AlbumScale)?Math.Clamp(p.AlbumScale,.65,1.65):1;
  p.AlbumFullscreenScale=double.IsFinite(p.AlbumFullscreenScale??p.AlbumScale)?Math.Clamp(p.AlbumFullscreenScale??p.AlbumScale,.65,1.65):1;
  if(p.RelocatedPaths.Any(pair=>!Path.IsPathFullyQualified(pair.Key) || string.IsNullOrWhiteSpace(pair.Value) || !Path.IsPathFullyQualified(pair.Value)) || p.MissingMusic.Any(m=>m is null || !Path.IsPathFullyQualified(m.Path) || m.Title is null || m.Artist is null || m.Album is null || !double.IsFinite(m.Duration)))throw new InvalidDataException("Повреждены сведения о перемещённой музыке.");
  p.RelocatedPaths=new(p.RelocatedPaths,StringComparer.OrdinalIgnoreCase);
  p.EqualizerBands=Equalizer.Normalize(p.EqualizerBands);p.ParametricBands=ParametricBand.Normalize(p.ParametricBands);p.EqualizerMode=p.EqualizerMode=="parametric"?"parametric":"graphic";p.EqualizerPreamp=Math.Clamp(p.EqualizerPreamp,-20,0);p.EqualizerStereoWidth=Equalizer.NormalizeWidth(p.EqualizerStereoWidth);p.ReplayGainMode=ReplayGain.NormalizeMode(p.ReplayGainMode);p.CompareGain=1;
  foreach(string key in p.EqualizerPresets.Keys.ToArray())p.EqualizerPresets[key]=p.EqualizerPresets[key].Copy();
  foreach(var profile in p.DeviceProfiles.Concat(p.OutputMemories.Values))
  {
   if(profile.Mode is not ("ASIO" or "WASAPI Shared" or "WASAPI Exclusive") || profile.Id is null || profile.Name is null || profile.Device is null || profile.Equalizer is null)throw new InvalidDataException("Повреждён профиль устройства.");
   profile.DeviceLabel??="";profile.ReplayGainMode=ReplayGain.NormalizeMode(profile.ReplayGainMode);profile.Equalizer=profile.Equalizer.Copy();profile.Volume=Math.Clamp(profile.Volume,0,1);profile.ChannelBalance=ChannelBalanceControl.Normalize(profile.ChannelBalance);profile.ChannelOffset=profile.ChannelOffset==2?2:0;
  }
  if(p.SmartPlaylists.Any(v=>string.IsNullOrWhiteSpace(v.Id) || string.IsNullOrWhiteSpace(v.Name) || v.Query is null || v.Query.Length>1024 || v.Root is null || v.Root.Length>0 && !Path.IsPathFullyQualified(v.Root)) || p.SmartPlaylists.Select(v=>v.Id).Distinct().Count()!=p.SmartPlaylists.Count)throw new InvalidDataException("Повреждён умный плейлист.");
  p.Favorites=p.Favorites.Where(v=>v is not null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();p.Bookmarks=p.Bookmarks.Where(v=>v.TrackId is not null && v.Name is not null && double.IsFinite(v.Seconds) && v.Seconds>=0).ToList();
  p.Comparison??=new();p.Comparison.A=(p.Comparison.A??new()).Copy();p.Comparison.B=(p.Comparison.B??new()).Copy();p.Comparison.NameA??="A";p.Comparison.NameB??="B";p.Comparison.GainA=p.Comparison.GainB=1;
 }
 internal static string Summary(Preferences p)=>$"Профили устройств: {p.DeviceProfiles.Count}\nСвои пресеты EQ: {p.EqualizerPresets.Count}\nИзбранные треки: {p.Favorites.Count}\nЗакладки: {p.Bookmarks.Count}\nУмные плейлисты: {p.SmartPlaylists.Count}\nВывод: {p.Mode}\nГромкость: {p.Volume:P0}";
}

internal sealed class SettingsBackupWindow:StudioDialog
{
 internal readonly TextBlock Notice=new(){TextWrapping=TextWrapping.Wrap};readonly TextBlock preview=new(){TextWrapping=TextWrapping.Wrap,Margin=new(0,15,0,10)};
 Preferences? pending;readonly Button restore=new(){Content=Localizer.T("Восстановить выбранную копию"),Padding=new(14,10,14,10),IsEnabled=false};
 internal SettingsBackupWindow(Func<Preferences> capture,Func<Preferences,Task<string>> apply)
 {
  Title=Localizer.T("Резервная копия — D’AIR Pro");Width=610;Height=570;MinWidth=480;MinHeight=460;
  var root=new DockPanel{Margin=new(24)};Content=root;var footer=new StackPanel();DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);footer.Children.Add(Notice);footer.Children.Add(restore);
  var body=new StackPanel();root.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
  body.Children.Add(new TextBlock{Text=Localizer.T("Настройки в одном файле"),FontSize=23,Margin=new(0,0,0,12)});
  body.Children.Add(new TextBlock{Text=Localizer.T("Профили, эквалайзер, избранное, закладки и умные плейлисты. Музыка, обложки и кэш в копию не входят."),TextWrapping=TextWrapping.Wrap});
  var export=new Button{Content=Localizer.T("Сохранить резервную копию…"),HorizontalAlignment=HorizontalAlignment.Left,Padding=new(14,9,14,9),Margin=new(0,15,0,8)};body.Children.Add(export);
  var load=new Button{Content=Localizer.T("Выбрать копию для восстановления…"),HorizontalAlignment=HorizontalAlignment.Left,Padding=new(14,9,14,9)};body.Children.Add(load);body.Children.Add(preview);
  body.Children.Add(new TextBlock{Text=Localizer.T("Восстановление остановит воспроизведение. Перед заменой будет автоматически сохранена копия текущих настроек. Текущий список треков останется на месте; музыку нужно хранить отдельно."),TextWrapping=TextWrapping.Wrap,Foreground=(Brush)FindResource("Muted"),Margin=new(0,8,0,16)});
  export.Click+=async(_,_)=>{var dialog=new SaveFileDialog{Title=Localizer.T("Сохранить настройки D’AIR Pro"),Filter="Копия настроек D’AIR Pro|*.dairpro-backup.json",FileName="D-AIR-Pro-"+DateTime.Now.ToString("yyyy-MM-dd-HHmm")+".dairpro-backup.json"};if(dialog.ShowDialog(this)!=true)return;export.IsEnabled=false;try{var snapshot=capture();await Task.Run(()=>SettingsBackup.Write(dialog.FileName,snapshot));Notice.Text=Localizer.T("Резервная копия сохранена.");}catch(Exception ex){Notice.Text=ex.Message;}finally{export.IsEnabled=true;}};
  load.Click+=async(_,_)=>{var dialog=new OpenFileDialog{Title=Localizer.T("Выбрать настройки D’AIR Pro"),Filter="Копия настроек D’AIR Pro|*.dairpro-backup.json;*.json"};if(dialog.ShowDialog(this)!=true)return;pending=null;restore.IsEnabled=false;load.IsEnabled=false;try{pending=await Task.Run(()=>SettingsBackup.Read(dialog.FileName));preview.Text=SettingsBackup.Summary(pending);Notice.Text=Localizer.T("Копия проверена. Для применения нажми «Восстановить».");restore.IsEnabled=true;}catch(Exception ex){preview.Text="";Notice.Text=Localizer.T("Копия не загружена: ")+ex.Message;}finally{load.IsEnabled=true;}};
  restore.Click+=async(_,_)=>{if(pending is null)return;restore.IsEnabled=load.IsEnabled=false;try{Notice.Text=await apply(pending);pending=null;preview.Text="";}catch(Exception ex){Notice.Text=Localizer.T("Не удалось восстановить: ")+ex.Message;}finally{load.IsEnabled=true;restore.IsEnabled=pending is not null;}};
 }
}

public partial class MainWindow
{
 SettingsBackupWindow? settingsBackupWindow;
 Preferences CaptureSettings(){SavePreferences();return SettingsBackup.Clone(preferences);}
 void ShowSettingsBackup()
 {
  if(settingsBackupWindow is not null){settingsBackupWindow.Activate();return;}
  settingsBackupWindow=new(CaptureSettings,RestoreSettingsAsync){Owner=UtilityOwner};settingsBackupWindow.Closed+=(_,_)=>settingsBackupWindow=null;settingsBackupWindow.Show();
 }
 internal async Task<string> RestoreSettingsAsync(Preferences restored)
 {
  if(importing || editingTags || committingArtwork)throw new InvalidOperationException("Дождись завершения текущей операции.");
  var replacement=SettingsBackup.Clone(restored);SettingsBackup.Validate(replacement);var previous=CaptureSettings();
  string folder=Path.Combine(App.DataDirectory,"SettingsBackups");Directory.CreateDirectory(folder);string point=Path.Combine(folder,"before-restore-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..6]+".json");
  await Task.Run(()=>SettingsBackup.Write(point,previous));
  if(closing)throw new OperationCanceledException();if(importing || editingTags || committingArtwork)throw new InvalidOperationException("Началась другая операция. Повтори восстановление после её завершения.");
  smartPlaylistsWindow?.Close();equalizer?.Close();comparisonWindow?.Close();profilesWindow?.Close();disconnectedWindow?.Close();StopPlayback();ConfigureSleep("off");deviceBlocked=false;
  replacement.Paths=preferences.Paths;replacement.Folders=preferences.Folders;
  if(replacement.LibraryMusicFolder!=preferences.LibraryMusicFolder)ExitLibrarySession();
  try{ApplyRestoredSettings(replacement);}catch{ApplyRestoredSettings(previous);throw;}
  return "Настройки восстановлены. Воспроизведение остановлено.\nПредыдущие настройки: "+point;
 }
 void ApplyRestoredSettings(Preferences value)
 {
  foreach(var property in typeof(Preferences).GetProperties().Where(p=>p.CanWrite))property.SetValue(preferences,property.GetValue(value));
  var favoriteIds=preferences.Favorites.ToHashSet(StringComparer.OrdinalIgnoreCase);foreach(var track in tracks.Concat(queue).Concat(new[]{current}.OfType<Track>()).Distinct())track.IsFavorite=favoriteIds.Contains(track.Identity);
  controlsReady=false;VolumeSlider.Value=preferences.Volume*100;GaplessToggle.IsChecked=preferences.Gapless;controlsReady=true;if(preferences.Volume>0)lastVolume=preferences.Volume;
  ApplyNavigationOrder();DeviceProfile.Initialize(preferences);UpdateVolumeLabels();audio.UpdateDsp(preferences);ProfileButton.Content=ProfileLabel()+" ▾";ApplyTheme();ApplyCollectionSort(false);SetAlbumView(preferences.AlbumView,false);RefreshLibraryTab();view?.Refresh();UpdateCounts();UpdateOutputLabels();SetPlayIcon();SavePreferences();
 }
}
