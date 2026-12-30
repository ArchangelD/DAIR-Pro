using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
namespace DAIRPro;

// An open named mutex elects one player per user and library directory. No
// thread owns the mutex, so async shutdown can safely dispose the handle.
internal sealed class SingleInstance : IDisposable
{
 readonly Mutex marker;
 readonly string pipeName;
 readonly CancellationTokenSource stopped=new();
 readonly Func<string[],Task> receive;
 readonly NamedPipeServerStream? server;
 internal bool IsPrimary {get;}
 internal string PipeName=>pipeName;
 internal SingleInstance(string dataDirectory,Func<string[],Task> receive)
 {
  var identity=WindowsIdentity.GetCurrent().User?.Value??Environment.UserName;
  var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity+"|"+Path.GetFullPath(dataDirectory).TrimEnd(Path.DirectorySeparatorChar).ToUpperInvariant())));
  // Stable legacy pipe prefix prevents concurrent old/new builds using the same profile.
  const string legacyPipePrefix="\u0053\u004f\u004e\u0041-";pipeName=legacyPipePrefix+hash;
  marker=new Mutex(false,"Local\\"+pipeName,out var first);IsPrimary=first;this.receive=receive;
  if(first)
  {
   try{server=new NamedPipeServerStream(pipeName,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);}
   catch{marker.Dispose();throw;}
   _=Task.Run(ListenAsync);
  }
 }
 internal async Task ForwardAsync(string[] paths)
 {
  using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(8));
  await using var pipe=new NamedPipeClientStream(".",pipeName,PipeDirection.InOut,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
  await pipe.ConnectAsync(timeout.Token);
  using var reader=new StreamReader(pipe,Encoding.UTF8,false,1024,true);
  using var writer=new StreamWriter(pipe,new UTF8Encoding(false),1024,true){AutoFlush=true};
  var owner=await reader.ReadLineAsync(timeout.Token);
  if(uint.TryParse(owner,out var process))AllowSetForegroundWindow(process);
  await writer.WriteLineAsync(JsonSerializer.Serialize(paths).AsMemory(),timeout.Token);
  if(await reader.ReadLineAsync(timeout.Token)!="OK")throw new IOException("Открытое окно D’AIR Pro не приняло файл.");
 }
 async Task ListenAsync()
 {
  while(!stopped.IsCancellationRequested)
  {
   try
   {
    var pipe=server!;
    await pipe.WaitForConnectionAsync(stopped.Token);
    using var reader=new StreamReader(pipe,Encoding.UTF8,false,1024,true);
    using var writer=new StreamWriter(pipe,new UTF8Encoding(false),1024,true){AutoFlush=true};
    await writer.WriteLineAsync(Environment.ProcessId.ToString().AsMemory(),stopped.Token);
    var message=await reader.ReadLineAsync(stopped.Token);
    if(message is null || message.Length>65536)continue;
    var paths=JsonSerializer.Deserialize<string[]>(message);
    if(paths is null || paths.Length>256)continue;
    // Acknowledge acceptance before a large library import; the caller needn't
    // wait for decoding, and its short lifetime cannot close the active player.
    await writer.WriteLineAsync("OK".AsMemory(),stopped.Token);
    await receive(paths);
   }
   catch(OperationCanceledException) when(stopped.IsCancellationRequested){break;}
   catch(Exception ex){if(!stopped.IsCancellationRequested){App.Log(ex);try{await Task.Delay(200,stopped.Token);}catch(OperationCanceledException){break;}}}
   finally{try{if(server?.IsConnected==true)server.Disconnect();}catch{}}
  }
 }
 [DllImport("user32.dll")]static extern bool AllowSetForegroundWindow(uint processId);
 public void Dispose(){stopped.Cancel();server?.Dispose();marker.Dispose();}
}
