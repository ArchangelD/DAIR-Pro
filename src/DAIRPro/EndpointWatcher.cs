using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
namespace DAIRPro;

internal sealed class EndpointWatcher : IMMNotificationClient,IDisposable
{
 readonly MMDeviceEnumerator enumerator=new();readonly Action<string> disconnected;bool disposed;
 public EndpointWatcher(Action<string> disconnected){this.disconnected=disconnected;enumerator.RegisterEndpointNotificationCallback(this);}
 public void OnDeviceStateChanged(string deviceId,DeviceState state){if(!disposed && state!=DeviceState.Active)disconnected(deviceId);}
 public void OnDeviceRemoved(string deviceId){if(!disposed)disconnected(deviceId);}
 public void OnDeviceAdded(string deviceId){}
 public void OnDefaultDeviceChanged(DataFlow flow,Role role,string defaultDeviceId){}
 public void OnPropertyValueChanged(string deviceId,PropertyKey key){}
 public void Dispose(){if(disposed)return;disposed=true;try{enumerator.UnregisterEndpointNotificationCallback(this);}finally{enumerator.Dispose();}}
}
