using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace DAIRPro;
internal sealed class HomeNetwork
{
    Process? host;
    internal sealed record Address(string Name,string Ip){public override string ToString()=>Name+" · "+Ip;}
    internal sealed record Connected(string url,string token,string code,int count);
    internal Connected? Info=>host is {HasExited:false}?info:null;
    string TrustFile=>Path.Combine(App.DataDirectory,"lan-trusted-devices.json");
    Connected? info; string? activeIp; int activePort=48739,activeScope;
    internal static Address[] Addresses()=>NetworkInterface.GetAllNetworkInterfaces()
      .Where(n=>n.OperationalStatus==OperationalStatus.Up && n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)
      .SelectMany(n=>n.GetIPProperties().UnicastAddresses.Where(u=>u.Address.AddressFamily==AddressFamily.InterNetwork && IsPrivate(u.Address)).Select(u=>new Address(n.Name,u.Address.ToString())))
      .OrderBy(x=>x.Ip.StartsWith("192.168.")?0:1).ToArray();
    static bool IsPrivate(IPAddress ip){var b=ip.GetAddressBytes();return b[0]==10 || b[0]==172 && b[1] is >=16 and <=31 || b[0]==192 && b[1]==168;}
    internal void Stop()
    {
        var p=host;host=null;info=null;if(p==null)return;
        try{p.StandardInput.Close();if(!p.HasExited && !p.WaitForExit(1700))p.Kill(entireProcessTree:true);}catch(InvalidOperationException){}finally{p.Dispose();}
    }
    internal async Task<Connected> StartAsync(Address address,int port,IEnumerable<Track> selection,SyncSpec? sync=null)
    {
        Stop();var dir=Path.Combine(AppContext.BaseDirectory,"LanServer");var dotnet=Path.Combine(dir,"runtime","dotnet.exe");var dll=Path.Combine(dir,"DairProLanHost.dll");
        if(!File.Exists(dotnet)||!File.Exists(dll))throw new IOException(Localizer.Phrase("Сетевой модуль отсутствует. Локальный плеер работает независимо.","Network component missing. Local playback is unaffected."));
        var items=selection.Where(t=>!t.IsUnavailable && t.CuePath==null).Select(t=>new{t.Path,t.Title,t.Artist,t.Album}).ToArray();
        var psi=new ProcessStartInfo(dotnet){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=dir,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
        psi.ArgumentList.Add(dll);psi.Environment["DOTNET_ROOT"]=Path.GetDirectoryName(dotnet);psi.Environment["DOTNET_MULTILEVEL_LOOKUP"]="0";psi.Environment.Remove("ASPNETCORE_URLS");psi.Environment.Remove("DOTNET_URLS");
        var p=Process.Start(psi)??throw new IOException("D’AIR Pro LAN: start failed");host=p;_ = p.StandardError.ReadToEndAsync();
        try{await p.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new{Ip=address.Ip,Port=port,Files=items,TrustFile=TrustFile,Sync=sync}));await p.StandardInput.FlushAsync();
            var reply=await p.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30));
            if(reply==null||host!=p)throw new IOException(Localizer.Phrase("Не удалось открыть сервер. Проверь выбранный адрес и попробуй другой порт.","Unable to open server. Check the address and try a different port."));
            info=JsonSerializer.Deserialize<Connected>(reply)??throw new IOException("D’AIR Pro LAN: invalid response");return info;
        }catch{if(host==p)Stop();throw;}
    }
    internal FrameworkElement Panel(Func<Track[]> collection,Func<Track[]>? favorites=null,Func<SyncSpec?>? sync=null,Func<FrameworkElement>? syncPanel=null)
    {
        string L(string ru,string en)=>Localizer.Phrase(ru,en);
        var box=new StackPanel{Margin=new(0,12,4,0)};
        TextBlock Text(string text){var t=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Margin=new(0,4,0,6)};box.Children.Add(t);return t;}
        Text(L("Слушай коллекцию D’AIR Pro в D’AIR или браузере телефона через домашний Wi-Fi. Выход ПК не переключается.","Listen in D’AIR or a phone browser on your home Wi-Fi. The PC audio output is unchanged."));
        Text(L("Сетевой адаптер","Network adapter"));var adapter=new ComboBox{ItemsSource=Addresses(),SelectedIndex=0};box.Children.Add(adapter);
        Text(L("Порт","Port"));var port=new TextBox{Name="HomeNetworkPort",Text="48739",Style=(Style)Application.Current.FindResource("NetworkRoundedTextBox")};System.Windows.Automation.AutomationProperties.SetName(port,L("Порт","Port"));box.Children.Add(port);
        Text(L("Чем поделиться","Share"));var which=new ComboBox{ItemsSource=new[]{L("Избранное","Favorites"),L("Вся текущая коллекция","Entire current collection")},SelectedIndex=0};box.Children.Add(which);
        Expander? syncExpander=null;if(syncPanel!=null){syncExpander=new Expander{Header=L("Скачать на телефон / синхронизация","Download to phone / sync"),Content=syncPanel(),Margin=new(0,8,0,6)};box.Children.Add(syncExpander);}
        var scopeHint=Text("");scopeHint.Tag="lan-scope-hint";scopeHint.Margin=new(0,4,0,0);
        void RefreshScopeHint()=>scopeHint.Text=which.SelectedIndex==0
            ?L("Отмеченные треки из коллекции и очереди.","Marked tracks from the collection and queue.")
            :L("Вся текущая коллекция; если она пуста — очередь.","Entire current collection; if empty, the queue.");
        RefreshScopeHint();
        var scopeRules=Text(L("Только локальные аудиофайлы без CUE и сетевых дисков. Список обновится при следующем включении.","Local audio files only (no CUE or network drives). Restart sharing to refresh the list."));scopeRules.Margin=new(0,0,0,0);
        var safety=Text(L("HTTP без шифрования. Только доверенная домашняя сеть. Не открывай порт в интернет.","Unencrypted HTTP. Trusted home network only. Never forward the port to the internet."));safety.Tag="lan-safety-warning";safety.Margin=new(0,4,0,2);
        var toggle=new Button{Padding=new(12,7,12,7),HorizontalAlignment=HorizontalAlignment.Left};box.Children.Add(toggle);
        var message=Text("");var status=Text("");var link=new TextBox{Name="HomeNetworkLink",IsReadOnly=true,Visibility=Visibility.Collapsed,Style=(Style)Application.Current.FindResource("NetworkRoundedTextBox")};box.Children.Add(link);
        var copy=new Button{Content=L("Копировать личную ссылку","Copy private link"),Visibility=Visibility.Collapsed,HorizontalAlignment=HorizontalAlignment.Left,Margin=new(0,6,0,0)};box.Children.Add(copy);
        var helpTitle=L("Если телефон не подключается","If the phone cannot connect");
        var troubleshooting=new Expander{Header=helpTitle,IsExpanded=false,Margin=new(0,4,0,6),Content=new TextBlock{Text=L("Проверь доступность локальной сети и настройку VPN (разрешение LAN).","Check local network access and VPN settings (allow LAN)."),TextWrapping=TextWrapping.Wrap,Margin=new(0,4,0,0)}};
        troubleshooting.SetResourceReference(Control.ForegroundProperty,"Ink");
        System.Windows.Automation.AutomationProperties.SetName(troubleshooting,helpTitle);
        box.Children.Add(troubleshooting);
        var revoke=new Button{Content=L("Забыть все доверенные устройства","Forget all trusted devices"),HorizontalAlignment=HorizontalAlignment.Left,Margin=new(0,8,0,0)};box.Children.Add(revoke);
        Text(L("D’AIR запоминает устройство после ввода кода. При следующем включении доступа повторный код не нужен. Для нового устройства выключи и снова включи доступ.","D’AIR remembers paired devices. No new code is needed when sharing restarts. To pair a new device, stop and start sharing."));
        void Feedback(string text){message.Text=text;if(!string.IsNullOrEmpty(text))message.BringIntoView();}
        void Refresh(){
            var c=Info;var on=c!=null;adapter.IsEnabled=port.IsEnabled=which.IsEnabled=!on;if(syncExpander!=null)syncExpander.IsEnabled=!on;toggle.Content=on?L("Отключить доступ","Stop sharing"):L("Включить доступ","Start sharing");
            status.Text=c==null?L("Доступ выключен.","Sharing is off."):L($"Открой адрес на телефоне. Одноразовый 4-значный код: {c.code} (5 минут, 5 попыток). Доступно треков: {c.count}.",$"Open the address on your phone. One-time 4-digit code: {c.code} (5 minutes, 5 attempts). Tracks: {c.count}.");
            link.Visibility=copy.Visibility=on?Visibility.Visible:Visibility.Collapsed;link.Text=c?.url??"";
        }
        which.SelectionChanged+=(_,_)=>{message.Text="";RefreshScopeHint();};
        if(Info!=null){adapter.SelectedItem=adapter.Items.OfType<Address>().FirstOrDefault(x=>x.Ip==activeIp);port.Text=activePort.ToString();which.SelectedIndex=activeScope;} Refresh();copy.Click+=(_,_)=>{if(Info is {} c){try{Clipboard.SetText(c.url+"/#"+c.token);message.Text=L("Ссылка скопирована. Она даёт доступ до отключения.","Link copied. It grants access until you stop sharing.");}catch{message.Text=L("Буфер обмена недоступен. Используй адрес и код.","Clipboard unavailable. Use the address and code.");}}};
        revoke.Click+=(_,_)=>{
            if(MessageBox.Show(L("Отключить доступ и забыть все ранее подключённые устройства? Для них понадобится новый код.","Stop sharing and forget all previously paired devices? They will need a new code."),L("Домашняя сеть","Home network"),MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            try{Stop();File.Delete(TrustFile);File.Delete(TrustFile+".tmp");message.Text=L("Доверие отозвано. Включи доступ для нового сопряжения.","Trust revoked. Enable sharing to pair again.");}catch(Exception e){message.Text=e.Message;}finally{Refresh();}
        };
        toggle.Click+=async(_,_)=>{message.Text="";if(Info!=null){Stop();Refresh();return;}if(adapter.SelectedItem is not Address a || !int.TryParse(port.Text,out int p)||p is <1024 or >65535){Feedback(L("Выбери домашний IPv4 и порт от 1024 до 65535.","Select a home IPv4 address and a port from 1024 to 65535."));return;}
            toggle.IsEnabled=false;toggle.Content=L("Запуск…","Starting…");try{var all=collection();bool fav=which.SelectedIndex==0;var sel=fav?(favorites?.Invoke()??all.Where(t=>t.IsFavorite).ToArray()):all;
            var snapshot=sync?.Invoke();if(sel.Length==0&&snapshot==null){Feedback(fav&&all.Length>0?L("В избранном нет треков. Выбери «Вся текущая коллекция» и снова нажми «Включить доступ».","Favorites are empty. Select Entire current collection and click Start sharing again."):L("В коллекции нет треков. Сначала добавь музыку в D’AIR Pro.","The collection is empty. Add music to D’AIR Pro first."));return;}
            activeIp=a.Ip;activePort=p;activeScope=which.SelectedIndex;var c=await StartAsync(a,p,sel,snapshot);if(c.count==0&&snapshot==null){Stop();Feedback(L("Нет поддерживаемых локальных файлов в этом списке.","No supported local files in this selection."));}
            }catch(Exception e){Feedback(e.Message);}finally{toggle.IsEnabled=true;Refresh();}};
        SettingsNavigation.Cardify(box);return new ScrollViewer{Content=box,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    }
}