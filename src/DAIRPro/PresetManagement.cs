namespace DAIRPro;
public sealed partial class EqualizerWindow
{
 sealed record PresetDeletion(string Name,EqualizerPreset? Own,bool WasHidden,bool Favorite,string? Category);
 PresetDeletion? lastPresetDeletion;
 void InitializePresetManagement()
 {
  preferences.HiddenEqualizerPresets??=[];preferences.FavoriteEqualizerPresets??=[];
  presets.GroupFor=name=>PresetInventory.CustomCategory(preferences,name)??SignaturePresets.CategoryFor(preferences,name)??PresetInventory.Origin(preferences,name);
  presets.DisplayFor=name=>PresetInventory.DisplayName(preferences,name);
  presets.SearchText=name=>name.Replace('_',' ')+" "+name+" "+presets.DisplayFor(name)+" "+(choices.TryGetValue(name,out var value)?value.Description:"");
  presets.DeleteRequested=name=>DeletePresetNamed(name);presets.UndoRequested=UndoPresetDeletion;presets.RestoreRequested=RestoreHiddenPresets;
 }
 internal bool DeletePresetNamed(string name)
 {
  if(!choices.ContainsKey(name))return false;
  var deletion=new PresetDeletion(name,preferences.EqualizerPresets.TryGetValue(name,out var own)?own.Copy():null,preferences.HiddenEqualizerPresets.Contains(name),preferences.FavoriteEqualizerPresets.Contains(name),PresetInventory.CustomCategory(preferences,name));
  if(!PresetInventory.Delete(preferences,name))return false;
  lastPresetDeletion=deletion;preview(null);updating=true;RefreshChoices();RestorePresetSelection();updating=false;changed();Notice("Удалён: "+name+" · можно отменить в списке пресетов");return true;
 }
 internal void UndoPresetDeletion()
 {
  if(lastPresetDeletion is not {} deleted)return;
  if(preferences.EqualizerPresets.ContainsKey(deleted.Name)){lastPresetDeletion=null;RefreshChoices();Notice("Пресет с таким именем уже существует.");return;}
  if(deleted.Own is not null)preferences.EqualizerPresets[deleted.Name]=deleted.Own.Copy();
  PresetInventory.AssignCategory(preferences,deleted.Name,deleted.Category);if(!deleted.WasHidden)preferences.HiddenEqualizerPresets.RemoveAll(name=>name==deleted.Name);
  if(deleted.Favorite && !preferences.FavoriteEqualizerPresets.Contains(deleted.Name))preferences.FavoriteEqualizerPresets.Add(deleted.Name);
  lastPresetDeletion=null;updating=true;RefreshChoices();RestorePresetSelection();updating=false;changed();Notice("Удаление отменено: "+deleted.Name);
 }
 internal void RefreshAfterCatalogUndo(string name)
 {
  if(lastPresetDeletion?.Name==name)lastPresetDeletion=null;
  updating=true;RefreshChoices();RestorePresetSelection();updating=false;
 }
 internal void RestoreHiddenPresets()
 {
  if(preferences.HiddenEqualizerPresets.Count==0)return;preferences.HiddenEqualizerPresets.Clear();lastPresetDeletion=null;updating=true;RefreshChoices();RestorePresetSelection();updating=false;changed();Notice("Встроенные пресеты возвращены в список.");
 }
}
