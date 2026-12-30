using System.Runtime.InteropServices;
namespace DAIRPro;

// Notify Explorer about this HWND only. Windows restores its taskbar when
// another application becomes active; no global taskbar visibility is changed.
internal static class ShellFullscreen
{
 [ComImport,Guid("602D4995-B13A-429B-A66E-1935E44F4317"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface ITaskbarList2
 {
  void HrInit();void AddTab(IntPtr hwnd);void DeleteTab(IntPtr hwnd);void ActivateTab(IntPtr hwnd);void SetActiveAlt(IntPtr hwnd);
  void MarkFullscreenWindow(IntPtr hwnd,[MarshalAs(UnmanagedType.Bool)]bool fullscreen);
 }
 internal static bool Mark(IntPtr hwnd,bool fullscreen)
 {
  if(hwnd==IntPtr.Zero)return false;object? shell=null;
  try
  {
   shell=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("56FDF344-FD6D-11D0-958A-006097C9A090"),true)!);
   var taskbar=(ITaskbarList2)shell!;taskbar.HrInit();taskbar.MarkFullscreenWindow(hwnd,fullscreen);return true;
  }
  catch(Exception ex){App.Log(ex);return false;}
  finally{if(shell is not null && Marshal.IsComObject(shell))Marshal.ReleaseComObject(shell);}
 }
}
