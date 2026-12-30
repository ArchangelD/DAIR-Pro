namespace DAIRPro;

internal static class PresetInventory
{
 internal const string Own="Свои",Bundled="Встроенные D’AIR Pro",Imported="Импортированные";
 internal static string DisplayName(Preferences preferences,string name)=>Origin(preferences,name)==Bundled?Localizer.T(name):name;
 internal static Dictionary<string,EqualizerPreset> Available(Preferences p)
 {
  var result=Equalizer.Bundled();foreach(var pair in p.EqualizerPresets)result[pair.Key]=pair.Value.Copy();
  foreach(string name in p.HiddenEqualizerPresets??[])result.Remove(name);return result;
 }
 internal static string Origin(Preferences p,string name)
 {
  if(p.EqualizerPresets.TryGetValue(name,out var own))return string.IsNullOrWhiteSpace(own.Source)?Own:Imported;
  return name.StartsWith("foobar · ",StringComparison.Ordinal)?Imported:Bundled;
 }
 internal static bool Search(string text,string query)=>query.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).All(word=>text.Contains(word,StringComparison.CurrentCultureIgnoreCase));
 internal static bool CanAssignCategory(Preferences p,string group)=>group==AuthorPresets.Category||p.CustomEqualizerCategories?.Contains(group)==true;
 internal static string? CustomCategory(Preferences p,string name)=>p.EqualizerPresetCategories?.TryGetValue(name,out var group)==true && CanAssignCategory(p,group)?group:null;
 internal static void AssignCategory(Preferences p,string name,string? group)
 {
  p.EqualizerPresetCategories??=[];if(group is null)p.EqualizerPresetCategories.Remove(name);else if(CanAssignCategory(p,group))p.EqualizerPresetCategories[name]=group;
 }
 internal static bool Delete(Preferences p,string name)
 {
  bool bundled=Equalizer.Bundled().ContainsKey(name);if(!p.EqualizerPresets.Remove(name) && !bundled)return false;
  p.HiddenEqualizerPresets??=[];if(bundled && !p.HiddenEqualizerPresets.Contains(name))p.HiddenEqualizerPresets.Add(name);
  AssignCategory(p,name,null);p.FavoriteEqualizerPresets.RemoveAll(n=>n==name);if(p.EqualizerPresetName==name)p.EqualizerPresetName="";return true;
 }
}
