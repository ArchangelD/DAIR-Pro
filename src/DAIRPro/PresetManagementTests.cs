using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace DAIRPro;

public sealed partial class EqualizerWindow
{
 internal static async Task VerifyPresetManagementAsync(string directory)
 {
  var checks=new List<string>();void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  string active=Equalizer.WidePrefix+"воздух";const string own="Мой купол",imported="AutoEq · Imported headphones";
  var basis=Equalizer.BuiltIns()[active];var p=new Preferences{EqualizerEnabled=false,EqualizerPresetName=active,EqualizerBands=basis.Bands.ToArray(),EqualizerPreamp=basis.Preamp,AutoHeadroom=basis.AutoHeadroom,EqualizerStereoWidth=basis.StereoWidth};
  p.EqualizerPresets[own]=new(){Bands=Enumerable.Repeat(-2d,18).ToArray()};p.EqualizerPresets[imported]=new(){Source="AutoEq",Mode="parametric",ParametricBands=[new(){Frequency=1000,Gain=-3,Q=1}]};p.FavoriteEqualizerPresets=[own,active];
  int changes=0,previews=0;EqualizerWindow Open(Preferences settings)=>new(settings,()=>{changes++;Library.Save(settings);},()=> (0,0),_=>previews++);
  var window=Open(p);window.ShowActivated=true;window.ShowInTaskbar=false;
  async Task Idle(){await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);window.UpdateLayout();}
  IEnumerable<T> Children<T>(DependencyObject parent)where T:DependencyObject
  {for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){var child=VisualTreeHelper.GetChild(parent,i);if(child is T match)yield return match;foreach(var descendant in Children<T>(child))yield return descendant;}}
  void PopupImage(string name)
  {
   var surface=(FrameworkElement)window.presets.popup.Child;surface.UpdateLayout();var dpi=VisualTreeHelper.GetDpi(surface);var image=new RenderTargetBitmap((int)Math.Ceiling(surface.ActualWidth*dpi.DpiScaleX),(int)Math.Ceiling(surface.ActualHeight*dpi.DpiScaleY),96*dpi.DpiScaleX,96*dpi.DpiScaleY,PixelFormats.Pbgra32);image.Render(surface);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using var file=File.Create(Path.Combine(directory,name));encoder.Save(file);
  }
  try
  {
   window.Show();await Idle();Check(changes==0 && !p.EqualizerEnabled && window.presets.SelectedItem==active,"opening the new picker preserves the disabled EQ and exact active preset");
   window.presets.OpenPopup();await Idle();Check(window.presets.popup.IsOpen && FocusManager.GetFocusedElement(window.presets.popup.Child)==window.presets.search,"picker opens with the search field as its logical keyboard target");var surface=(Border)window.presets.popup.Child;Check(surface.CornerRadius.TopLeft==12&&surface.BorderThickness.Left==0,"preset picker shares the rounded rimless surface");if(OperatingSystem.IsWindowsVersionAtLeast(10,0,22000)&&!SystemParameters.HighContrast){await Task.Delay(350);var material=HaloPopupGlass.GetHost(surface);Check(material?.Visible==true&&material.ImmediatelyBelow&&material.BackdropStrength==1,"native full-strength passive blur behind the preset picker");}
   Check(PresetInventory.Origin(p,own)==PresetInventory.Own && PresetInventory.Origin(p,active)==PresetInventory.Bundled && PresetInventory.Origin(p,imported)==PresetInventory.Imported,"saved custom, bundled DAIRPro and imported sources have separate origins");
   Check(PresetInventory.Origin(p,"foobar · KEF_Q350_Smooth_Room")==PresetInventory.Imported,"bundled foobar files retain their imported origin");
   window.presets.search.Text=BuildFlavor.Personal?"Q350 ВОЗДУХ":"ОБЪЁМ ВОЗДУХ";await Idle();Check(window.presets.list.Items.Cast<string>().Contains(active) && window.presets.list.Items.Cast<string>().All(n=>n.Contains(BuildFlavor.Personal?"Q350":"Объём") && n.Contains("воздух")),"search matches multiple words in any case");
   int before=changes;window.presets.search.Text="no such preset 12345";await Idle();Check(window.presets.list.Items.Count==0 && window.presets.SelectedItem==active && p.EqualizerPresetName==active && changes==before && !p.EqualizerEnabled,"an empty search never clears or reapplies the current sound settings");
   window.presets.search.Clear();window.presets.category.SelectedItem=PresetInventory.Own;await Idle();Check(window.presets.list.Items.Cast<string>().SequenceEqual(new[]{own}),"Own category contains only saved user presets");PopupImage("preset-search-own.png");
   var deletion=Children<Button>(window.presets.popup.Child).Single(b=>b.Tag as string==own);var curve=window.Snapshot();deletion.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));await Idle();Check(!p.EqualizerPresets.ContainsKey(own) && !p.FavoriteEqualizerPresets.Contains(own) && Matches(window.Snapshot(),curve) && window.presets.SelectedItem==active,"inline row deletion removes the user preset and favorite without selecting a new EQ");
   window.UndoPresetDeletion();Check(p.EqualizerPresets.ContainsKey(own) && p.FavoriteEqualizerPresets.Contains(own) && Matches(window.Snapshot(),curve),"undo restores the deleted custom curve and favorite without applying it");
   window.presets.category.SelectedItem=PresetInventory.Bundled;await Idle();Check(window.presets.list.Items.Cast<string>().Any() && window.presets.list.Items.Cast<string>().All(n=>PresetInventory.Origin(p,n)==PresetInventory.Bundled),"bundled category excludes own and imported presets");
   window.presets.category.SelectedItem=PresetInventory.Imported;await Idle();Check(window.presets.list.Items.Cast<string>().Contains(imported) && (BuildFlavor.Personal==window.presets.list.Items.Cast<string>().Any(n=>n.StartsWith("foobar · "))),"imported category includes user imports and packaged foobar presets");
   window.presets.category.SelectedItem="Все";window.presets.search.Text=BuildFlavor.Personal?"Q350":"Объём";await Idle();PopupImage("preset-search-q350.png");window.presets.search.Clear();await Idle();PopupImage("preset-search-groups.png");
   window.presets.SelectedItem=active;curve=window.Snapshot();bool enabledBefore=p.EqualizerEnabled;Check(window.DeletePresetNamed(active) && p.HiddenEqualizerPresets.Contains(active) && !window.choices.ContainsKey(active),"bundled deletion hides the entry from the actual EQ choices");
   Check(window.presets.SelectedItem is null && p.EqualizerPresetName=="" && p.EqualizerEnabled==enabledBefore && Matches(window.Snapshot(),curve),"deleting the active preset preserves all DSP values and displays custom settings");
   Check(!PresetCatalog.Entries(p).Any(e=>e.Name==active),"deleted bundled presets also disappear from the catalogue");
   Library.Save(p);var loaded=Library.Load();Check(loaded.HiddenEqualizerPresets.Contains(active) && !PresetInventory.Available(loaded).ContainsKey(active),"bundled deletion survives settings reload and application updates");
   window.UndoPresetDeletion();Check(window.choices.ContainsKey(active) && p.FavoriteEqualizerPresets.Contains(active) && Matches(window.Snapshot(),curve),"undo restores bundled visibility and favorite without changing the curve");
   window.DeletePresetNamed(active);window.DeletePresetNamed("Ровно");window.RestoreHiddenPresets();Check(window.choices.ContainsKey(active) && window.choices.ContainsKey("Ровно") && p.HiddenEqualizerPresets.Count==0,"Restore built-ins returns all hidden packaged entries");
   window.DeletePresetNamed("Ровно");window.ResetPreset();Check(window.presets.SelectedItem=="Ровно" && p.EqualizerPresetName=="Ровно" && Matches(window.Snapshot(),new()),"Reset remains usable even when the flat preset was hidden");
   window.presets.ClosePopup();var catalog=window.CreateCatalog("Все");catalog.Owner=window;catalog.ShowActivated=false;catalog.ShowInTaskbar=false;catalog.Show();await Idle();await catalog.VerifyResizableLayoutAsync(directory,checks);catalog.SelectForPreviewTest(active);curve=window.Snapshot();catalog.ChangeCategory(PresetInventory.Own);var trash=catalog.TrashForTest(own);await Idle();trash.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));await Idle();Check(!p.EqualizerPresets.ContainsKey(own)&&Matches(window.Snapshot(),curve),"catalog row trash deletes the named nonselected preset, without changing audio");ApplicationCommands.Undo.Execute(null,catalog);await Idle();Check(p.EqualizerPresets.ContainsKey(own)&&p.FavoriteEqualizerPresets.Contains(own)&&Matches(window.Snapshot(),curve),"catalog Ctrl+Z command restores exact custom preset and favorite");catalog.DeleteNamedPreset(imported);catalog.DeleteNamedPreset(own);ApplicationCommands.Undo.Execute(null,catalog);ApplicationCommands.Undo.Execute(null,catalog);Check(p.EqualizerPresets.ContainsKey(own)&&p.EqualizerPresets.ContainsKey(imported),"multiple catalogue deletions undo in reverse order");catalog.DeleteNamedPreset(own);Check(!p.EqualizerPresets.ContainsKey(own) && Matches(window.Snapshot(),curve) && previews>0,"catalogue deletion cancels audition and retains the saved EQ");catalog.Close();
   window.UndoPresetDeletion();Check(p.EqualizerPresets.ContainsKey(own),"deletion from the catalogue can also be undone in the EQ picker");
   window.DeletePresetNamed(imported);Check(!PresetCatalog.Entries(p).Any(e=>e.Name==imported),"imported preset deletion is reflected in the shared catalogue");window.UndoPresetDeletion();
   var shadow=p.EqualizerPresets[own].Copy();p.EqualizerPresets[active]=shadow;window.updating=true;window.RefreshChoices();window.updating=false;Check(PresetInventory.Origin(p,active)==PresetInventory.Own,"legacy custom overrides are classified by saved data rather than name guessing");window.DeletePresetNamed(active);Check(!window.choices.ContainsKey(active),"deleting an override does not unexpectedly expose the packaged curve with the same name");window.UndoPresetDeletion();Check(p.EqualizerPresets.ContainsKey(active) && window.choices[active].Bands.SequenceEqual(shadow.Bands),"undo restores the exact custom override");
   window.DeletePresetNamed(active);Library.Save(p);var reopened=Open(Library.Load());Check(!reopened.choices.ContainsKey(active) && Matches(reopened.Snapshot(),window.Snapshot()),"deleted items remain absent after reopening while the active curve is preserved");reopened.Close();
   string importedJson=Path.Combine(directory,"Unmarked import.json");Equalizer.Write(importedJson,new());string importName=PresetCatalog.Import(p,importedJson);Check(PresetInventory.Origin(p,importName)==PresetInventory.Imported && PresetCatalog.Entries(p).Single(e=>e.Name==importName).Category==PresetInventory.Imported,"new JSON imports without source metadata are still classified as imported");
   var backup=SettingsBackup.Clone(p);SettingsBackup.Validate(backup);Check(backup.HiddenEqualizerPresets.Contains(active),"hidden bundled choices are included in settings backups");
   window.presets.category.SelectedItem="Все";window.presets.OpenPopup();await Idle();window.Close();Check(!window.presets.popup.IsOpen,"closing EQ releases the floating popup");
  }
  finally{window.presets.ClosePopup(false);window.Close();}
  File.WriteAllText(Path.Combine(directory,"preset-management.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Real WPF searchable grouped popup, routed inline delete button, disabled/active EQ preservation, own/import/bundled origin, deletion undo, hidden bundled persistence, catalogue audition and exact custom override recovery."},new JsonSerializerOptions{WriteIndented=true}));
 }
}
