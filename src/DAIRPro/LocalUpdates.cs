using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
namespace DAIRPro;
internal sealed record LocalRelease(Version Version,string Name,string Digest,long Length);
internal static class LocalUpdates{
 // Canonical local update channel.
 // The old release envelope has no build flavor identity: until a signed
 // flavor-aware channel is implemented, never launch an updater from it.
 internal static string Channel=>Path.Combine(AppContext.BaseDirectory,"Updates",BuildFlavor.Id);
 internal static bool LegacyChannelAllowed=>false;
 internal static string FlavorUpdateNotice=>Localizer.Phrase("Автообновление раздельных сборок пока недоступно. Установите вручную пакет той же редакции; профиль будет сохранён. Подписанные каналы Public, Unofficial и Private будут настроены отдельно.","Automatic updates for separate editions are not available yet. Install a package of the same edition manually; the profile is preserved. Signed Public, Unofficial and Private channels will be configured separately.");
 const string Modulus="yqtYRxmivMXbF98DqI3+dA5dWqtjIvakhDmR/seloqo+0V8zSbaTY3g9QYM1DCMZFkWb/uCUYRKmsjMK2uyzHbcUffUX4wOFsoZnPYNFmYEOM3TPD6V7vtSwuGbEuRQHSPp+UE7U3cGXm+VFS6OQHmrijAscHCVeRO01iTkrddOHmg9xTMFv+85noH//Ge28on7CmwbYVdtggSFZ5GTpWf0sLzzd52/DZhh379A70MEuldthSJ++vW3/cAwfey3oYLsWnZLV7knRmk3u0luXzhkPVEYFdu5B4MdGI8R8mIhMapNL6gDgAwZm822MmXHvbvMsLqtLc1ArmhUwZDiiD9XFLxD424cR9LERHG6Nhzc1uka634MtSl7AWox+MsV+zfX6ewLRjI1PrTeVIjvTzMv5uVyNjm1dpK+nrtR6xNiCknCPeN0lzNP9h1i2iVin/OLUJD/ztPisIg4bF2OmfwSSFCxfkX+i0P/MAVI4GHnQtKCiZFkJYoYuqJmj6t0t";
 internal static RSA Trust(){var k=RSA.Create();k.ImportParameters(new RSAParameters{Modulus=Convert.FromBase64String(Modulus),Exponent=[1,0,1]});return k;}
 internal static byte[] Small(string path,int max){using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);if(f.Length<1||f.Length>max)throw new InvalidDataException("Недопустимый размер описания релиза.");var b=new byte[(int)f.Length];f.ReadExactly(b);return b;}
 internal static LocalRelease Read(string folder,RSA trust){
  string canonical=Path.Combine(folder,"DAIRPro.release");string legacy=Path.Combine(folder,"\u0044\u0041\u004c\u0049.release");var data=Small(File.Exists(canonical)?canonical:File.Exists(legacy)?legacy:Path.Combine(folder,"\u0041\u0055\u0052\u0041-LD.release"),4096);
  string[] envelope=new UTF8Encoding(false,true).GetString(data).Split('\n');if(envelope.Length!=2)throw new InvalidDataException("Некорректный манифест.");
  var payload=Convert.FromBase64String(envelope[0]);var signature=Convert.FromBase64String(envelope[1]);
  if(!trust.VerifyData(payload,signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pss))throw new InvalidDataException("Подпись релиза недействительна.");
  string[] rows=Encoding.ASCII.GetString(payload).Split('\n');
  if(rows.Length!=5||(rows[0]!="DAIRPro/WINDOWS-X64/1"&&rows[0]!="\u0044\u0041\u004c\u0049/WINDOWS-X64/1"&&rows[0]!="\u0041\u0055\u0052\u0041-LD/WINDOWS-X64/1")||!Version.TryParse(rows[1],out var v)||v.Build<0||v.Revision!=-1||v.ToString(3)!=rows[1]||rows[2]!=(rows[0]=="DAIRPro/WINDOWS-X64/1"?$"DAIRPro-{v}-Setup.exe":rows[0]=="\u0044\u0041\u004c\u0049/WINDOWS-X64/1"?$"\u0044\u0041\u004c\u0049-{v}-Setup.exe":$"\u0041\u0055\u0052\u0041-LD-{v}-Setup.exe")||rows[3].Length!=64||!rows[3].All(Uri.IsHexDigit)||!long.TryParse(rows[4],System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out var length)||length is <1 or >536870912)throw new InvalidDataException("Манифест не подходит для D’AIR Pro под Windows.");
  return new(v,rows[2],rows[3],length);
 }
 internal static bool Newer(LocalRelease r,Version current)=>r.Version>new Version(current.Major,current.Minor,Math.Max(0,current.Build));
 internal static FileStream Stage(string folder, string staging,LocalRelease release,Version current){
  if(!Newer(release,current))throw new InvalidDataException("Обновление не новее установленной версии.");
  Directory.CreateDirectory(staging);if((new DirectoryInfo(staging).Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Некорректная папка подготовки.");
  var dest=Path.Combine(staging,release.Name);using(var src=new FileStream(Path.Combine(folder,release.Name),FileMode.Open,FileAccess.Read,FileShare.Read)){
   if(src.Length!=release.Length)throw new InvalidDataException("Размер установщика не совпал.");
   using(var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None)){src.CopyTo(output);output.Flush(true);}
  }
  var guard=new FileStream(dest,FileMode.Open,FileAccess.Read,FileShare.Read);
  try{if(guard.Length!=release.Length||!CryptographicOperations.FixedTimeEquals(SHA256.HashData(guard),Convert.FromHexString(release.Digest)))throw new InvalidDataException("Контрольная сумма установщика не совпала.");return guard;}catch{guard.Dispose();try{File.Delete(dest);}catch(IOException){}throw;}
 }
}
public partial class MainWindow{
 bool updateChecking;
 bool UpdateBusy=>audio.IsPlaying||openingTrack||offlineLyrics?.IsBusy==true||missingWindow?.IsBusy==true;
 async void CheckLocalUpdates(Window owner){
  if(!LocalUpdates.LegacyChannelAllowed){MessageBox.Show(owner,LocalUpdates.FlavorUpdateNotice,Localizer.Phrase("Обновления","Updates"),MessageBoxButton.OK,MessageBoxImage.Information);return;}
  if(updateChecking)return;updateChecking=true;string? dir=null;FileStream? guard=null;
  try{using var trust=LocalUpdates.Trust();var current=typeof(App).Assembly.GetName().Version!;
   var release=await Task.Run(()=>LocalUpdates.Read(LocalUpdates.Channel,trust));
   if(!LocalUpdates.Newer(release,current)){MessageBox.Show(owner,$"Установлена {App.VersionLabel}. В локальном канале более новой версии нет.","Обновления D’AIR Pro");return;}
   if(UpdateBusy){MessageBox.Show(owner,$"Доступна {release.Version}. Приостановите воспроизведение и фоновые очереди перед установкой.","Обновления D’AIR Pro");return;}
   if(MessageBox.Show(owner,$"Установлена {App.VersionLabel}. Доступна подписанная версия {release.Version}. Проверить установщик и открыть мастер обновления? Плеер не закроется автоматически.","Обновления D’AIR Pro",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
   dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DAIRPro","UpdateStaging",Guid.NewGuid().ToString("N"));
   guard=await Task.Run(()=>LocalUpdates.Stage(LocalUpdates.Channel,dir,release,current));if(UpdateBusy){MessageBox.Show(owner,"Возобновилось воспроизведение или загрузка. Установщик не запущен.");return;}
   var p=Process.Start(new ProcessStartInfo(guard.Name){UseShellExecute=false,WorkingDirectory=dir,ArgumentList={"/CURRENTUSER","/NOCLOSEAPPLICATIONS","/NORESTARTAPPLICATIONS","/NORESTART"}})??throw new IOException("Не удалось запустить мастер.");
   var hold=guard;var staging=dir;guard=null;dir=null;_=Task.Run(async()=>{try{await p.WaitForExitAsync();}finally{p.Dispose();hold.Dispose();Cleanup(staging,release.Name);}});
  }catch(DirectoryNotFoundException){MessageBox.Show(owner,"Локальный канал недоступен. Проверьте диск J: и папку «Установщик».");}catch(FileNotFoundException){MessageBox.Show(owner,"В локальной папке нет опубликованного манифеста или установщика.");}catch(Exception e){MessageBox.Show(owner,"Обновление не запущено: "+e.Message,"Обновления D’AIR Pro");}
  finally{string? name=guard==null?null:Path.GetFileName(guard.Name);guard?.Dispose();if(dir!=null)Cleanup(dir,name);updateChecking=false;}
 }
 static void Cleanup(string? path,string? name){if(path==null)return;try{if(name!=null)File.Delete(Path.Combine(path,name));Directory.Delete(path,false);}catch(IOException){}catch(UnauthorizedAccessException){}}
}