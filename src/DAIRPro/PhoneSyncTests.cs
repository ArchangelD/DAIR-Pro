using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace DAIRPro;
internal static class PhoneSyncTests
{
 internal static void Run(string dir)
 {
  Directory.CreateDirectory(dir);var result=new List<string>();
  void Check(bool ok,string name){if(!ok)throw new Exception(name);result.Add(name);File.WriteAllLines(Path.Combine(dir,"phone-sync-tests.txt"),result);}
  var s=new PhoneSync(dir);var a=new Track{Path=Path.Combine(dir,"a.flac"),Title="A",Album="X",DurationSeconds=5};var b=new Track{Path=Path.Combine(dir,"b.flac"),Title="B",Album="X",IsFavorite=true};
  var c=new Track{Path=Path.Combine(dir,"c.flac"),CuePath="cover.cue",TrackNumber=1};var unavailable=new Track{Path=Path.Combine(dir,"d.flac"),IsUnavailable=true};
  var h=new ListeningEntry("history",DateTimeOffset.UtcNow,b.Path,null,0,b.Title,b.Artist,b.Album,5,1,false);
  var list=new[]{("playlist","My playlist",new[]{b,a,a})};
  Check(!s.Enabled&&s.Snapshot([a,b],[b],list,[h])==null,"disabled by default, no metadata export");
  s.Mark([a,a,c,unavailable],true);Check(s.Count==1&&!s.IsMarked(b),"explicit mark independent of favorite; CUE/unavailable blocked; duplicate dedup");
  Check(s.Snapshot([a,b],[b],list,[h])==null,"mark alone does not enable export");
  s.Enable(true);var m=s.Snapshot([a,b],[b],list,[h])!;
  Check(m.Tracks.Length==2&&m.Tracks.Single(x=>x.Id==PhoneSync.Id(a.Identity)).Path==a.Path,"chosen audio path exported to local LAN host");
  Check(m.Tracks.Single(x=>x.Id==PhoneSync.Id(b.Identity)).Path==null&&m.Favorites.Length==1&&m.History.Length==1,"favorite/history metadata without audio");
  Check(m.Playlists.Single().Tracks.SequenceEqual(new[]{PhoneSync.Id(b.Identity),PhoneSync.Id(a.Identity)}),"playlist order dedup");
  var restored=new PhoneSync(dir);Check(restored.Enabled&&restored.IsMarked(a)&&restored.Count==1&&restored.Snapshot([a,b],[b],list,[h])!.ServerId==m.ServerId,"persistent stable server id and marks");
  var differentFolder=restored.Snapshot([b],[b],[],[h])!;
  Check(differentFolder.Tracks.Any(t=>t.Id==PhoneSync.Id(a.Identity)&&t.Path==a.Path),"marked audio persists and is exported when navigating to another collection");
  var panel=restored.Panel(()=>[a,b],()=>list);
  var lb=(panel as StackPanel)!.Children.OfType<ListBox>().Single();
  lb.SelectedItem=lb.Items.Cast<object>().Single(x=>x.ToString()!.Contains("B"));
  var buttons=(panel as StackPanel)!.Children.OfType<WrapPanel>().Single().Children.OfType<Button>().ToArray();
  buttons[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Check(restored.IsMarked(b)&&restored.Count==2,"real Windows panel mark action");
  restored.UnmarkAll();Check(restored.Count==0&&restored.Snapshot([a,b],[b],list,[h])!.Tracks.All(x=>x.Path==null),"unmark preserves independent metadata");
  restored.Enable(false);Check(restored.Snapshot([a,b],[b],list,[h])==null,"disable removes export");
 }
}
