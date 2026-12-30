using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
namespace DAIRPro;
public partial class MainWindow{
 internal static async Task VerifyHiFiSettingsAsync(string dir){
  Directory.CreateDirectory(dir);Library.Save(new Preferences{Theme="aurora",Mode="WASAPI Shared",RestoreQueue=false,InterfaceAnimations=false});
  var w=new MainWindow(){Width=1100,Height=760,ShowActivated=false,ShowInTaskbar=false};var checks=new List<string>();
  void Check(bool yes,string s){if(!yes)throw new InvalidOperationException(s);checks.Add(s);}
  IEnumerable<DependencyObject> Desc(DependencyObject a){yield return a;for(int i=0;i<VisualTreeHelper.GetChildrenCount(a);i++)foreach(var b in Desc(VisualTreeHelper.GetChild(a,i)))yield return b;}
  IEnumerable<T> Children<T>(DependencyObject a)=>Desc(a).OfType<T>();
  async Task Idle(Window owner){await owner.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(150);owner.UpdateLayout();}
  void Capture(StudioDialog dialog,string name){dialog.RenderPreview(Path.Combine(dir,name+"-100.png"),1);dialog.RenderPreview(Path.Combine(dir,name+"-150.png"),1.5);}
  void CheckFlat(FrameworkElement control){
   Check(control.Parent is Grid {Parent:Border row} && row.Padding==new Thickness(11,7,11,7) && row.Background is null && row.BorderBrush is null && row.BorderThickness==new Thickness(0) && row.CornerRadius==new CornerRadius(0),"Transparent settings row: "+control.GetType().Name+" "+AutomationProperties.GetName(control));
  }
  void InspectSlider(Slider slider){
   slider.BringIntoView();slider.ApplyTemplate();slider.UpdateLayout();
   Check(slider.ActualWidth>40&&slider.ActualHeight>=23&&slider.Focusable&&slider.IsEnabled,"Slider visible accessible: "+AutomationProperties.GetName(slider));
   var track=(System.Windows.Controls.Primitives.Track)slider.Template.FindName("PART_Track",slider);Check(track?.Thumb is not null,"Native track and thumb");
   Check(slider.ToolTip is ToolTip {Content:string str}&&str.EndsWith("%"),"Percentage available via hover");
   var value=(IRangeValueProvider)new SliderAutomationPeer(slider).GetPattern(PatternInterface.RangeValue)!;
   double destination=slider.Minimum+(slider.Maximum-slider.Minimum)*.61;value.SetValue(destination);Check(Math.Abs(slider.Value-destination)<.00001,"RangeValue changes native slider");
   track!.Thumb.RaiseEvent(new DragStartedEventArgs(0,0){RoutedEvent=Thumb.DragStartedEvent});Check(((ToolTip)slider.ToolTip).IsOpen,"Drag opens percent tooltip");track.Thumb.RaiseEvent(new DragCompletedEventArgs(0,0,false){RoutedEvent=Thumb.DragCompletedEvent});Check(!((ToolTip)slider.ToolTip).IsOpen,"Release closes percent tooltip");
  }
  try{
   w.Show();await Idle(w);w.OpenAppearance();var a=w.appearanceWindow!;await Idle(a);Check(a.IsVisible,"Opened via normal appearance entry");
   var sliders=Children<Slider>(a).ToArray();var combos=Children<ComboBox>(a).ToArray();var toggles=Children<CheckBox>(a).ToArray();
   Check(sliders.Length==13&&combos.Length==9&&toggles.Length==7,"All original appearance controls retained plus two independent Library density selectors");var galleryNames=new[]{Localizer.Phrase("Альбомы · интервалы обложек","Albums · cover spacing"),Localizer.Phrase("Альбомы · подписи обложек","Albums · cover captions"),Localizer.Phrase("Библиотека · интервалы обложек","Library · cover spacing"),Localizer.Phrase("Библиотека · подписи обложек","Library · cover captions")};Check(galleryNames.All(name=>combos.Count(c=>AutomationProperties.GetName(c)==name)==1),"Four independent named Album and Library gallery settings are accessible");foreach(var control in sliders.Cast<FrameworkElement>().Concat(combos).Concat(toggles))CheckFlat(control);
   Check(a.SelectedThemeIndex==1,"Existing Aurora profile remains selected, second item");Capture(a,"appearance-aurora");
   Check(Children<Border>(a.Navigation.Surface).Any(b=>b.Child is DockPanel && b.Background==Brushes.Transparent && b.BorderThickness.Right==1),"Appearance sidebar shares the same transparent surface");var navItems=Children<RadioButton>(a).ToArray();Check(navItems.Length==5&&navItems.All(x=>x.Focusable&&AutomationProperties.GetName(x).Length>0),"Sidebar categories are focusable and named");for(int i=0;i<navItems.Length;i++){var peer=new RadioButtonAutomationPeer(navItems[i]);var selection=(ISelectionItemProvider)peer.GetPattern(PatternInterface.SelectionItem)!;selection.Select();await Idle(a);Check(a.Navigation.SelectedIndex==i&&navItems.Count(x=>x.IsChecked==true)==1,"Actual accessibility selection switches details page "+i);Capture(a,"appearance-wide-page-"+i);}a.Navigation.Select(0);await Idle(a);
   foreach(var slider in sliders){a.Navigation.SelectFor(slider);await Idle(a);InspectSlider(slider);await Idle(a); } a.Navigation.Select(0);await Idle(a);
   Check(Math.Abs(w.preferences.BackgroundBrightness-(.2+1.1*.61))<.0001&&Math.Abs(w.preferences.AlbumScale-(.65+1*.61))<.0001,"Existing brightness/scale callbacks work");
   w.SavePreferences();var p=Library.Load();Check(p.BackgroundBrightness==w.preferences.BackgroundBrightness&&p.AlbumScale==w.preferences.AlbumScale,"Settings saved and reloaded");var defaults=new Preferences();Check(defaults.Theme=="glass"&&defaults.BackgroundBrightness!=p.BackgroundBrightness,"New/reset profile retains original default values");
   // Existing theme settings and explicit style still route through the main window.
   combos[0].SelectedIndex=2;await Idle(a);await w.BackdropReady;Check(w.preferences.Theme=="graphite","Theme selection changes theme");Capture(a,"appearance-graphite");
   combos[0].SelectedIndex=0;await Idle(a);await w.BackdropReady;
   a.Width=a.MinWidth;await Idle(a);var sc=a.Navigation.Details;Check(a.Navigation.Count==5,"Five genuine category pages");for(int i=0;i<a.Navigation.Count;i++){a.Navigation.Select(i);await Idle(a);Capture(a,"appearance-section-"+i); }
   foreach(var control in sliders.Cast<FrameworkElement>().Concat(combos).Concat(toggles)){a.Navigation.SelectFor(control);await Idle(a);control.BringIntoView();await Idle(a);Check(control.ActualWidth<=sc.ViewportWidth+.5&&control.ActualWidth>0,"Narrow control fits");}
   a.Navigation.Select(0);sc.ScrollToTop();await Idle(a);Capture(a,"appearance-narrow");a.Close();
   var o=new OutputSettings(w.preferences){Owner=w,ShowActivated=false,ShowInTaskbar=false};o.Show();await Idle(o);
   var tabs=Children<TabControl>(o).Single();for(int i=0;i<tabs.Items.Count;i++){tabs.SelectedIndex=i;await Idle(o);foreach(var control in Children<ComboBox>(o).Cast<FrameworkElement>().Concat(Children<CheckBox>(o)))CheckFlat(control);Capture(o,"output-tab-"+i);}tabs.SelectedIndex=0;await Idle(o);Check(Children<ComboBox>(o).Count()>=4,"Output controls retained");o.Width=o.MinWidth;await Idle(o);Capture(o,"output-narrow");o.Close();
   var fixture=new Preferences{DeviceProfiles=[new DeviceProfile{Name="Fixture",Device="QA",Mode="WASAPI Shared",Volume=.25}]};var d=new DeviceProfilesWindow(fixture,()=>{},()=>{},_=>[new OutputDevice("QA","Fixture")]){Owner=w,ShowActivated=false,ShowInTaskbar=false};d.Show();await Idle(d);
   var volume=Children<Slider>(d).Single();foreach(var control in Children<ComboBox>(d).Cast<FrameworkElement>().Concat(Children<CheckBox>(d)).Append(volume))CheckFlat(control);InspectSlider(volume);Check(volume.Value==61,"Device profile slider retains actual 0-100 scaling");Capture(d,"device-profiles");d.Width=d.MinWidth;await Idle(d);Capture(d,"device-profiles-narrow");d.Close();
   File.WriteAllLines(Path.Combine(dir,"result.txt"),checks);
  }finally{w.Close();w.DisposePlayer();}
 }
}

