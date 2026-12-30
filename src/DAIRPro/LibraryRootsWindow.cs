using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
namespace DAIRPro;
internal sealed class LibraryRootsWindow:StudioDialog
{
 readonly ListBox list=new(){MinHeight=110,HorizontalContentAlignment=HorizontalAlignment.Stretch,Background=Brushes.Transparent,BorderThickness=new(1),Padding=new(8)};
 internal List<string> Folders=>list.Items.Cast<string>().ToList();
 internal LibraryRootsWindow(IEnumerable<string> folders)
 {
  Title=Localizer.T("Папки библиотеки — D’AIR Pro");Width=650;Height=410;MinWidth=450;MinHeight=320;list.SetResourceReference(Control.BorderBrushProperty,"Line");
  var root=new DockPanel{Margin=new(24)};Content=root;var text=new TextBlock{Text=Localizer.T("Музыка из этих папок отображается вместе. Отключённые диски сохраняются в индексе с отметкой «Недоступно»."),TextWrapping=TextWrapping.Wrap,Margin=new(0,0,0,15)};DockPanel.SetDock(text,Dock.Top);root.Children.Add(text);
  var actions=new WrapPanel{Margin=new(0,14,0,0)};DockPanel.SetDock(actions,Dock.Bottom);root.Children.Add(actions);root.Children.Add(list);foreach(var folder in folders)list.Items.Add(folder);
  var add=new Button{Content=Localizer.T("Добавить папки…"),Padding=new(12,8,12,8)};var remove=new Button{Content=Localizer.T("Убрать из библиотеки"),Padding=new(12,8,12,8),Margin=new(8,0,8,0)};var save=new Button{IsEnabled=list.Items.Count>0,Content=Localizer.T("Применить"),Padding=new(12,8,12,8)};actions.Children.Add(add);actions.Children.Add(remove);actions.Children.Add(save);
  add.Click+=(_,_)=>{var picker=new OpenFolderDialog{Title=Localizer.T("Папки с музыкой"),Multiselect=true};if(picker.ShowDialog(this)!=true)return;var roots=LibraryWatchIndex.NormalizeRoots(Folders.Concat(picker.FolderNames));list.Items.Clear();foreach(var folder in roots)list.Items.Add(folder);save.IsEnabled=list.Items.Count>0;};
  remove.Click+=(_,_)=>{if(list.SelectedItem is {} item)list.Items.Remove(item);save.IsEnabled=list.Items.Count>0;};save.Click+=(_,_)=>{if(list.Items.Count>0)DialogResult=true;};
 }
}
public partial class MainWindow
{
 List<string> ConfiguredLibraryRoots()=>LibraryWatchIndex.NormalizeRoots(new[]{preferences.LibraryMusicFolder}.Concat(preferences.LibraryMusicFolders??[]));
 async Task ManageLibraryRootsAsync()
 {
  if(importing){StatusText.Text=Localizer.T("Дождись завершения добавления.");return;}
  var dialog=new LibraryRootsWindow(ConfiguredLibraryRoots()){Owner=UtilityOwner};if(dialog.ShowDialog()!=true)return;
  string previous=preferences.LibraryMusicFolder;var old=preferences.LibraryMusicFolders;var roots=dialog.Folders;
  preferences.LibraryMusicFolder=roots[0];preferences.LibraryMusicFolders=roots;ExitLibrarySession();
  if(await OpenLibraryFolderAsync(roots[0]))SavePreferences();
  else{preferences.LibraryMusicFolder=previous;preferences.LibraryMusicFolders=old;if(previous.Length>0)await OpenLibraryFolderAsync(previous);}
 }
}
