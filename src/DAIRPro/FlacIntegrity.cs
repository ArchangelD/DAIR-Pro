using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;

namespace DAIRPro;
internal sealed record FlacCheckResult(string Path,bool Passed,bool HasMd5,string Detail)
{
 public string File=>System.IO.Path.GetFileName(Path);
 public string Status=>!Passed?"Ошибка":HasMd5?"Проверен · MD5 совпадает":"Поток проверен · MD5 отсутствует";
}
internal static class FlacIntegrity
{
 internal static async Task<FlacCheckResult> CheckAsync(string path,CancellationToken token)
 {
  token.ThrowIfCancellationRequested();
  try{
   var before=new FileInfo(path);long length=before.Length;DateTime modified=before.LastWriteTimeUtc;
   bool digest=false;using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){var header=new byte[42];if(file.Read(header)==42 && header.AsSpan(0,4).SequenceEqual("fLaC"u8) && (header[4]&127)==0)digest=header.AsSpan(26,16).ContainsAnyExcept((byte)0);}
   var start=new ProcessStartInfo(Decoder.FlacPath){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true,StandardErrorEncoding=Encoding.UTF8,StandardOutputEncoding=Encoding.UTF8};foreach(string argument in new[]{"--test","--silent","--",System.IO.Path.GetFullPath(path)})start.ArgumentList.Add(argument);
   using var process=Process.Start(start)??throw new IOException("Не удалось начать проверку FLAC.");try{process.PriorityClass=ProcessPriorityClass.BelowNormal;}catch(System.ComponentModel.Win32Exception){}
   using var registration=token.Register(()=>{try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}});
   var error=process.StandardError.ReadToEndAsync(token);var output=process.StandardOutput.ReadToEndAsync(token);
   try{await process.WaitForExitAsync(token);}catch(OperationCanceledException){try{if(!process.HasExited)process.Kill(true);await process.WaitForExitAsync(CancellationToken.None);}catch(InvalidOperationException){}throw;}
   string detail=(await error+Environment.NewLine+await output).Trim();token.ThrowIfCancellationRequested();
   var after=new FileInfo(path);if(after.Length!=length || after.LastWriteTimeUtc!=modified)return new(path,false,false,"Файл изменился во время проверки. Запусти проверку повторно.");
   bool passed=process.ExitCode==0;
   if(detail.Length==0)detail=passed?(digest?"Проверены поток, блоки метаданных и MD5 декодированного аудио.":"Поток и метаданные прочитаны без ошибок. В файле нет сохранённой MD5 для сравнения."):"Декодер обнаружил ошибку FLAC · код "+process.ExitCode;
   return new(path,passed,digest,detail);
  }catch(OperationCanceledException){throw;}catch(Exception ex){return new(path,false,false,ex.Message);}
 }
}
internal sealed class FlacCheckWindow : StudioDialog
{
 readonly CancellationTokenSource cancellation=new();readonly ObservableCollection<FlacCheckResult> results=[];
 internal FlacCheckWindow(IEnumerable<string> files)
 {
  var paths=files.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();Title=Localizer.T("Проверка FLAC · D’AIR Pro");Width=750;Height=460;MinWidth=520;MinHeight=330;
  var panel=new DockPanel{Margin=new Thickness(20)};var heading=new StackPanel();DockPanel.SetDock(heading,Dock.Top);panel.Children.Add(heading);var label=new TextBlock{Text=$"Проверка · {paths.Length} файлов",FontSize=20,Margin=new Thickness(0,0,0,8)};heading.Children.Add(label);var progress=new ProgressBar{Minimum=0,Maximum=Math.Max(1,paths.Length),Height=4,Foreground=(Brush)FindResource("Accent"),Background=(Brush)FindResource("Line"),Margin=new Thickness(0,0,0,14)};heading.Children.Add(progress);
  var bottom=new StackPanel{Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(bottom,Dock.Bottom);panel.Children.Add(bottom);var detail=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Height=80,Text=Localizer.T("Проверка не изменяет музыкальные файлы.")};bottom.Children.Add(detail);var stop=new Button{Content=Localizer.T("Остановить"),HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,10,0,0)};bottom.Children.Add(stop);stop.Click+=(_,_)=>{if(cancellation.IsCancellationRequested || progress.Value==paths.Length)Close();else{cancellation.Cancel();stop.IsEnabled=false;}};
  var grid=new DataGrid{AutoGenerateColumns=false,IsReadOnly=true,CanUserAddRows=false,ItemsSource=results,HeadersVisibility=DataGridHeadersVisibility.Column,RowHeaderWidth=0,BorderThickness=new Thickness(0),Background=(Brush)FindResource("Panel"),Foreground=(Brush)FindResource("Ink"),RowBackground=(Brush)FindResource("Panel"),GridLinesVisibility=DataGridGridLinesVisibility.Horizontal,HorizontalGridLinesBrush=(Brush)FindResource("Line"),RowHeight=34};
  var header=new Style(typeof(DataGridColumnHeader));header.Setters.Add(new Setter(Control.BackgroundProperty,FindResource("Panel")));header.Setters.Add(new Setter(Control.ForegroundProperty,FindResource("Muted")));header.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(8)));header.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(0)));grid.ColumnHeaderStyle=header;
  var cell=new Style(typeof(DataGridCell));cell.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(0)));cell.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(8,5,8,5)));cell.Setters.Add(new Setter(Control.ForegroundProperty,FindResource("Ink")));grid.CellStyle=cell;
  grid.Columns.Add(new DataGridTextColumn{Header=Localizer.T("Файл"),Binding=new Binding(nameof(FlacCheckResult.File)),Width=new DataGridLength(1,DataGridLengthUnitType.Star)});grid.Columns.Add(new DataGridTextColumn{Header=Localizer.T("Результат"),Binding=new Binding(nameof(FlacCheckResult.Status)),Width=265});grid.SelectionChanged+=(_,_)=>{if(grid.SelectedItem is FlacCheckResult r)detail.Text=r.Path+Environment.NewLine+r.Detail;};panel.Children.Add(grid);Content=panel;
  Closed+=(_,_)=>cancellation.Cancel();Loaded+=async (_,_)=>{
   try{foreach(string path in paths){cancellation.Token.ThrowIfCancellationRequested();label.Text=$"Проверка · {results.Count+1}/{paths.Length}";var result=await FlacIntegrity.CheckAsync(path,cancellation.Token);if(cancellation.IsCancellationRequested)return;results.Add(result);progress.Value=results.Count;}
    label.Text=$"Готово · {results.Count(r=>r.Passed)} без ошибок · {results.Count(r=>!r.Passed)} с ошибками";
   }catch(OperationCanceledException){label.Text=$"Остановлено · проверено {results.Count}/{paths.Length}";}catch(Exception ex){App.Log(ex);label.Text=Localizer.T("Не удалось завершить проверку");detail.Text=ex.Message;}
   finally{stop.Content=Localizer.T("Закрыть");stop.IsEnabled=true;}
  };
 }
}
