using System.Windows.Automation.Peers;
using System.Windows.Controls;
namespace DAIRPro;
// Decorative graphics carry no independent information for assistive technology.
public sealed class DecorativeImage : Image { protected override AutomationPeer? OnCreateAutomationPeer()=>null; }
public sealed class DecorativeTextBlock : TextBlock { protected override AutomationPeer? OnCreateAutomationPeer()=>null; }
