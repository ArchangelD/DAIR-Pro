using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
namespace DAIRPro;

internal sealed record PlaybackIncident(DateTimeOffset When,string Title,string Explanation,string Advice,string Mode,string Device,string Track,string Path,double Position,string Detail,bool Recovered=false)
{
 public string Label=>When.ToLocalTime().ToString("dd.MM HH:mm:ss")+"  ·  "+Title;
 public string Description=>$"{Title}\n{When.ToLocalTime():dd.MM.yyyy HH:mm:ss}\n\n{Explanation}\n\nЧто сделать\n{Advice}\n\nРежим: {Mode}\nУстройство: {Device}\nТрек: {Track}\nПозиция: {Library.Time(Position)}\nФайл: {Path}\n\nПодробности\n{Detail}";
 public override string ToString()=>Label;
}
internal sealed class PlaybackJournal
{
 readonly string path;readonly List<PlaybackIncident> entries=[];readonly object gate=new();Task pending=Task.CompletedTask;
 internal IReadOnlyList<PlaybackIncident> Entries=>entries;
 internal event Action? Changed;
 internal PlaybackJournal(string directory)
 {
  path=System.IO.Path.Combine(directory,"playback-diagnostics.json");
  try{if(new FileInfo(path) is {Exists:true,Length:<2*1024*1024})entries.AddRange((JsonSerializer.Deserialize<List<PlaybackIncident>>(File.ReadAllText(path))??[]).Where(v=>v is not null && v.Title is not null && v.Detail is not null && double.IsFinite(v.Position)).TakeLast(100));}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException){}
 }
 internal void Add(PlaybackIncident incident)
 {
  entries.Add(incident);if(entries.Count>100)entries.RemoveRange(0,entries.Count-100);var snapshot=entries.ToArray();
  lock(gate)pending=pending.ContinueWith(_=>
  {
   string temporary=path+".tmp";try{Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);File.WriteAllText(temporary,JsonSerializer.Serialize(snapshot));File.Move(temporary,path,true);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){App.Log(ex);}finally{try{File.Delete(temporary);}catch{}}
  },System.Threading.CancellationToken.None,TaskContinuationOptions.None,TaskScheduler.Default);
  Changed?.Invoke();
 }
 internal Task FlushAsync(){lock(gate)return pending;}
 internal static (string Title,string Why,string Advice) Explain(Exception? error,string? reason=null,bool disconnected=false)
 {
  var chain=new List<Exception>();for(var e=error;e is not null;e=e.InnerException)chain.Add(e);
  string message=reason??error?.Message??"Устройство перестало быть доступно.";
  if(chain.Any(e=>e is FileNotFoundException or DirectoryNotFoundException))return ("Музыкальный файл недоступен","Файл или его папка не найдены. Возможно, диск отключён или файл перемещён.","Проверь подключение диска и расположение файла. Затем обнови библиотеку.");
  if(chain.Any(e=>e is UnauthorizedAccessException))return ("Нет доступа к файлу","Плеер не получил разрешение на чтение файла.","Проверь права доступа и доступность диска.");
  if(chain.Any(e=>e is InvalidDataException))return ("Не удалось прочитать аудио","Декодер сообщил о повреждённых или неподдерживаемых данных.","Проверь этот файл; для FLAC доступна проверка целостности через контекстное меню.");
  if(message.Contains("Чтение источника",StringComparison.OrdinalIgnoreCase))return ("Задержка чтения или декодирования","Запрос аудиодрайвера уже начался, но обработка данных ещё не завершена. Это не подтверждает остановку драйвера.","Проверь доступность диска. Подробности показывают длительность чтения; для FLAC отдельно отмечается чтение файла.");
  if(message.Contains("перестал запрашивать",StringComparison.OrdinalIgnoreCase))return ("Аудиодрайвер остановил передачу","Новые запросы аудиоданных не поступают, а предыдущий запрос завершён. Это признак остановки передачи, но не доказательство занятости выхода.","Проверь подключение устройства. При повторении выбери тот же выход заново и закрой другие приложения, использующие его.");
  if(message.Contains("частот",StringComparison.OrdinalIgnoreCase) && message.Contains("измен",StringComparison.OrdinalIgnoreCase))return ("Изменилась частота устройства","Драйвер изменил частоту во время воспроизведения.","Проверь настройки частоты в панели драйвера и выбранный профиль D’AIR Pro.");
  if(chain.Any(e=>unchecked((uint)e.HResult)==0x8889000a))return ("Аудиовыход занят","Windows сообщила, что выбранное устройство используется другим приложением.","Освободи устройство или выбери WASAPI Shared.");
  if(disconnected || chain.Any(e=>unchecked((uint)e.HResult)==0x88890004))return ("Аудиоустройство недоступно","Выбранный выход отключён или перестал определяться системой.","Подключи устройство и выбери нужный профиль. Плеер не запускает музыку на другом устройстве самостоятельно.");
  return ("Воспроизведение прервано","Не удалось открыть запись или продолжить работу аудиовыхода. Точная ошибка приведена ниже.","Проверь доступность файла и выбранного выхода. При повторении сохрани этот отчёт.");
 }
}

internal sealed class PlaybackDiagnosticsWindow:StudioDialog
{
 readonly PlaybackJournal journal;readonly ListBox list=new(){BorderThickness=new(0),MinHeight=100,Background=System.Windows.Media.Brushes.Transparent};
 readonly TextBox details=new(){IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,BorderThickness=new(0),Padding=new(10)};
 readonly TextBlock status=new(){TextWrapping=TextWrapping.Wrap,Margin=new(0,0,0,12)};readonly DispatcherTimer refresh=new(){Interval=TimeSpan.FromSeconds(1)};
 internal PlaybackDiagnosticsWindow(PlaybackJournal journal,Func<string> current)
 {
  this.journal=journal;Title=Localizer.T("Диагностика звука — D’AIR Pro");Width=790;Height=680;MinWidth=540;MinHeight=460;
  list.Foreground=(System.Windows.Media.Brush)FindResource("Ink");
  var itemStyle=new Style(typeof(ListBoxItem));itemStyle.Setters.Add(new Setter(Control.ForegroundProperty,new DynamicResourceExtension("Ink")));itemStyle.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(8,7,8,7)));itemStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch));
  var selected=new Trigger{Property=ListBoxItem.IsSelectedProperty,Value=true};selected.Setters.Add(new Setter(Control.BackgroundProperty,new DynamicResourceExtension("Line")));selected.Setters.Add(new Setter(Control.ForegroundProperty,new DynamicResourceExtension("Ink")));itemStyle.Triggers.Add(selected);list.ItemContainerStyle=itemStyle;
  var root=new DockPanel{Margin=new(20)};Content=root;DockPanel.SetDock(status,Dock.Top);root.Children.Add(status);
  var actions=new WrapPanel{Margin=new(0,12,0,0)};DockPanel.SetDock(actions,Dock.Bottom);root.Children.Add(actions);
  var copy=new Button{Content=Localizer.T("Копировать событие"),Padding=new(12,8,12,8),Margin=new(0,0,10,0)};actions.Children.Add(copy);copy.Click+=(_,_)=>{try{Clipboard.SetText(details.Text);}catch(Exception ex){status.Text=ex.Message;}};
  var export=new Button{Content=Localizer.T("Сохранить журнал…"),Padding=new(12,8,12,8)};actions.Children.Add(export);export.Click+=(_,_)=>{var dialog=new SaveFileDialog{Title=Localizer.T("Сохранить диагностику"),Filter="Текстовый отчёт|*.txt",FileName="D-AIR-Pro-diagnostics.txt"};if(dialog.ShowDialog(this)!=true)return;try{File.WriteAllText(dialog.FileName,current()+"\n\n"+string.Join("\n\n────────────────\n\n",journal.Entries.Reverse().Select(v=>v.Description)),Encoding.UTF8);}catch(Exception ex){status.Text=ex.Message;}};
  var grid=new Grid();grid.RowDefinitions.Add(new(){Height=new(150)});grid.RowDefinitions.Add(new(){Height=GridLength.Auto});grid.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});root.Children.Add(grid);grid.Children.Add(list);
  var splitter=new GridSplitter{Height=5,Background=(System.Windows.Media.Brush)FindResource("Line"),HorizontalAlignment=HorizontalAlignment.Stretch,Margin=new(0,4,0,4)};Grid.SetRow(splitter,1);grid.Children.Add(splitter);Grid.SetRow(details,2);grid.Children.Add(details);
  list.SelectionChanged+=(_,_)=>details.Text=(list.SelectedItem as PlaybackIncident)?.Description??"Здесь появятся причины сбоев и результаты восстановления. Журнал хранит последние 100 событий локально.";
  journal.Changed+=Update;Closed+=(_,_)=>{journal.Changed-=Update;refresh.Stop();};refresh.Tick+=(_,_)=>status.Text=current();status.Text=current();refresh.Start();Update();
 }
 void Update(){var selected=list.SelectedItem;list.ItemsSource=null;list.ItemsSource=journal.Entries.Reverse().ToArray();list.SelectedItem=selected??list.Items.OfType<PlaybackIncident>().FirstOrDefault();if(list.Items.Count==0)details.Text=Localizer.T("Событий пока нет. Журнал хранит последние 100 событий локально.");}
}

public partial class MainWindow
{
 readonly PlaybackJournal playbackJournal=new(App.DataDirectory);PlaybackDiagnosticsWindow? diagnosticsWindow;
 void InitializeLibraryEnhancements()
 {
  InitializeSmartPlaylists();var service=new MenuItem{Header=Localizer.T("Настройки и диагностика")};AddButton.ContextMenu.Items.Add(service);
  var backup=new MenuItem{Header=Localizer.T("Резервная копия настроек…")};backup.Click+=(_,_)=>ShowSettingsBackup();service.Items.Add(backup);
  var diagnostics=new MenuItem{Header=Localizer.T("Диагностика звука…")};diagnostics.Click+=(_,_)=>ShowPlaybackDiagnostics();service.Items.Add(diagnostics);
  OutputSettingsButton.ContextMenu??=new ContextMenu();var shortcut=new MenuItem{Header=Localizer.T("Диагностика звука…")};shortcut.Click+=(_,_)=>ShowPlaybackDiagnostics();OutputSettingsButton.ContextMenu.Items.Add(shortcut);
 }
 void ShowPlaybackDiagnostics(Window? owner=null)
 {
  if(diagnosticsWindow is not null){diagnosticsWindow.Activate();return;}
  diagnosticsWindow=new(playbackJournal,()=>
   (audio.IsPlaying?"Воспроизведение":audio.IsPaused?"Пауза":"Остановлено")+" · "+preferences.Mode+"\n"+FooterDevice.Text+"\n"+(current?.Title??"Трек не выбран")+" · "+Library.Time(audio.Position)+"\n"+AudioTract.Describe(audio.SourceFormat,audio.OutputFormat,preferences.Mode,audio.IsPaused,audio.ProcessingDescription)+"\n"+audio.HealthDiagnostics){Owner=owner??UtilityOwner};diagnosticsWindow.Closed+=(_,_)=>diagnosticsWindow=null;diagnosticsWindow.Show();
 }
 void RecordPlaybackProblem(Exception? error=null,string? reason=null,bool disconnected=false)
 {
  var info=PlaybackJournal.Explain(error,reason,disconnected);
  playbackJournal.Add(new(DateTimeOffset.UtcNow,info.Title,info.Why,info.Advice,preferences.Mode,FooterDevice.Text.Length>0?FooterDevice.Text:preferences.Device,current?.Title??"",current?.Path??"",Math.Max(0,audio.Position),(error?.ToString()??reason??"Выбранный выход больше не найден.")+"\n"+audio.HealthDiagnostics+(audio.LastIncidentSnapshot.Length>0 && (reason?.Contains("выход освобождён")==true || error?.Message.Contains("сбой",StringComparison.OrdinalIgnoreCase)==true || error?.Message.Contains("восстановить аудиовыход",StringComparison.OrdinalIgnoreCase)==true || error?.Message.Contains("Ошибка чтения аудио",StringComparison.OrdinalIgnoreCase)==true)?"\n\nНа момент сбоя:\n"+audio.LastIncidentSnapshot:"")));
 }
 void RecordPlaybackRecoveryConfirmed(string detail)=>playbackJournal.Add(new(DateTimeOffset.UtcNow,"Запросы драйвера возобновились","После перезапуска драйвер снова получил аудиоданные.","Если сбой повторится, сохрани журнал.",preferences.Mode,FooterDevice.Text,current?.Title??"",current?.Path??"",Math.Max(0,audio.Position),detail,true));
 void RecordPlaybackRecovery(string reason)=>playbackJournal.Add(new(DateTimeOffset.UtcNow,"Аудиовыход перезапущен",reason,"Если сбой повторится, сохрани журнал и проверь драйвер устройства.",preferences.Mode,FooterDevice.Text,current?.Title??"",current?.Path??"",Math.Max(0,audio.Position),reason+"\n\nНа момент сбоя:\n"+audio.LastIncidentSnapshot+"\n\nРезультат: выход перезапущен; ожидается подтверждение запросов драйвера.",false));
}
