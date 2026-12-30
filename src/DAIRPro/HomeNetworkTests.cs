using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DAIRPro;
internal static class HomeNetworkTests
{
    internal static async Task Run(string dir)
    {
        if(Environment.GetEnvironmentVariable("DAIR_QA_NETWORK_CONTROLS_258")=="1"){await MainWindow.VerifyNetworkControls258Async(dir);return;}
        var lines=new List<string>();void Assert(bool yes,string msg){if(!yes)throw new Exception(msg);lines.Add("PASS "+msg);}
        var lan=new HomeNetwork();OutputSettings? settings=null;
        try{
            var fixture=Path.Combine(dir,"Silent fixture.wav");
            if(!File.Exists(fixture))throw new Exception("Run Check-Lan.py in qa-data first.");
            var favorite=new Track{Title="Тест",Path=fixture,IsFavorite=false};var notFavorite=new Track{Title="Другой",Path=fixture};
            settings=new OutputSettings(new Preferences(),networkPanel:()=>lan.Panel(()=>[favorite,notFavorite])){WindowStartupLocation=WindowStartupLocation.Manual,Left=-28000,Top=-28000,ShowInTaskbar=false,ShowActivated=false};
            settings.Show();await settings.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            var tabs=Children(settings).OfType<TabControl>().First();var tab=tabs.Items.OfType<TabItem>().Single(t=>Equals(t.Tag,"lan"));Assert(tabs.SelectedItem!=tab && lan.Info==null,"Settings contain LAN tab; startup does not start sharing");
            tabs.SelectedItem=tab;await settings.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            var scroll=(ScrollViewer)tab.Content;var box=(StackPanel)scroll.Content;var choices=Children(box).OfType<ComboBox>().ToArray();
            Assert(choices.Length==2&&choices[1].SelectedIndex==0,"Default share scope is favorites, selected explicitly before enabling");
            var toggle=box.Children.OfType<Button>().First();Assert(toggle.Content.ToString()!.Contains("доступ")&&toggle.IsEnabled,"Share control visible and enabled");var fields=Children(box).OfType<TextBox>().ToList();fields[0].Text="48744";
            settings.UpdateLayout();var bmp=new RenderTargetBitmap((int)settings.ActualWidth,(int)settings.ActualHeight,96,96,PixelFormats.Pbgra32);bmp.Render(settings);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));using(var stream=File.Create(Path.Combine(dir,"desktop-settings.png")))enc.Save(stream);
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await settings.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            var feedback=(TextBlock)box.Children[box.Children.IndexOf(toggle)+1];
            Assert(lan.Info==null&&toggle.IsEnabled&&feedback.Text.Contains("В избранном нет треков")&&feedback.Text.Contains("Вся текущая коллекция"),"Empty favorites show actionable feedback immediately below button; sharing stays off");
            choices[1].SelectedIndex=1;Assert(feedback.Text=="","Selecting collection clears stale feedback");
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));for(int i=0;i<320&&lan.Info==null;i++)await Task.Delay(100);
            Assert(lan.Info?.count==1,"Actual settings button starts separately packaged server for chosen test collection");
            using(var handler=new HttpClientHandler{UseProxy=false})using(var client=new HttpClient(handler)){var r=await client.GetAsync(lan.Info!.url+"/api/tracks");Assert(r.StatusCode==HttpStatusCode.Unauthorized,"Candidate's desktop connection is authenticated by default");}
            Assert(choices.All(c=>!c.IsEnabled)&&fields[1].Text==lan.Info!.url,"UI shows listening address and locks active connection choices");
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Assert(lan.Info==null && choices.All(c=>c.IsEnabled),"Stop control disables sharing, unlocks configuration");
            await MainWindow.VerifyHomeNetworkBrowserFavoritesAsync(dir,fixture,Assert);
        }finally{lan.Stop();settings?.Close();File.WriteAllLines(Path.Combine(dir,"desktop-report.txt"),lines);}
    }
    static IEnumerable<DependencyObject> Children(DependencyObject root){for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var c=VisualTreeHelper.GetChild(root,i);yield return c;foreach(var n in Children(c))yield return n;}}
}
public partial class MainWindow
{
    internal static async Task VerifyHomeNetworkBrowserFavoritesAsync(string dir,string fixture,Action<bool,string> check)
    {
        var folder=Path.Combine(dir,"Browser queue");Directory.CreateDirectory(folder);
        var a=Path.Combine(folder,"First.wav");var b=Path.Combine(folder,"Second.wav");File.Copy(fixture,a,true);File.Copy(fixture,b,true);
        Library.Save(new Preferences{Mode="WASAPI Shared",Gapless=false,Volume=0});
        var format=new NAudio.Wave.WaveFormat(44100,16,2);
        var w=new MainWindow(new AudioPlayer((_,_)=>Task.FromResult(MemoryTrack(new byte[format.AverageBytesPerSecond*3],format)),s=>new CollectionOutput(s))){Opacity=0,ShowInTaskbar=false,ShowActivated=false};
        w.timer.Stop();
        try{
            w.Show();await w.InitializeLibraryAsync([]);
            check(await w.PlayBrowserFileAsync(a)&&w.tracks.Count==0&&w.queue.Count==2&&w.current?.Path==a,"Reproduced real browser playback with empty collection and two queued silent files");
            check(w.HomeNetworkCollection().Length==2&&w.HomeNetworkFavorites().Length==0,"Empty visible collection falls back to queue; favorites do not share unmarked tracks");
            w.ToggleFavorite(w.current!);
            check(w.HomeNetworkFavorites().Select(t=>t.Path).SequenceEqual([a])&&Library.Load().Favorites.Contains(a),"Current browser favorite is selected and saved despite empty main list");
            var panel=(ScrollViewer)w.HomeNetworkPanel();var box=(StackPanel)panel.Content;
            var toggle=box.Children.OfType<Button>().First();var fields=Children<TextBox>(box).ToList();fields[0].Text="48744";
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));for(int i=0;i<320&&w.homeNetwork.Info==null;i++)await Task.Delay(100);
            check(w.homeNetwork.Info?.count==1,"Actual home network panel starts with exactly the marked browser track");
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(w.homeNetwork.Info==null,"Stop sharing after browser favorite test");
            w.ToggleFavorite(w.current!);
            check(w.HomeNetworkFavorites().Length==0&&!Library.Load().Favorites.Contains(a),"Removing browser favorite persists and excludes it from sharing");
            await w.ImportPathsAsync([b]);check(w.HomeNetworkCollection().Select(t=>t.Path).SequenceEqual([b]),"Nonempty collection does not silently expand entire-collection sharing with queue files");
            w.ToggleFavorite(w.current!);check(w.HomeNetworkFavorites().Select(t=>t.Path).SequenceEqual([a]),"Marked current track is available even alongside different collection");
        }finally{w.homeNetwork.Stop();w.Close();}
    }
}