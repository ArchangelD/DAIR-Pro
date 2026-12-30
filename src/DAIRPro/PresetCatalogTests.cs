using System.Globalization;
using System.IO;
using System.Text.Json;
using NAudio.Wave;
using System.Windows;
using System.Windows.Controls;
namespace DAIRPro;
public sealed partial class PresetCatalogWindow
{
 internal async Task VerifyResizableLayoutAsync(string directory,List<string> checks)
 {
  void Check(bool ok,string label){if(!ok)throw new Exception(label);checks.Add(label);}
  IEnumerable<T> Children<T>(DependencyObject node)where T:DependencyObject
  {for(int i=0;i<System.Windows.Media.VisualTreeHelper.GetChildrenCount(node);i++){var child=System.Windows.Media.VisualTreeHelper.GetChild(node,i);if(child is T match)yield return match;foreach(var nested in Children<T>(child))yield return nested;}}
  async Task Idle(){await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);await Task.Delay(250);UpdateLayout();}
  bool Unclipped(FrameworkElement element)
  {
   var point=new Point(Math.Max(1,element.ActualWidth-5),Math.Max(1,element.ActualHeight-5));
   for(DependencyObject? node=element;node is System.Windows.Media.Visual visual;node=System.Windows.Media.VisualTreeHelper.GetParent(node)){
    var g=System.Windows.Media.VisualTreeHelper.GetClip(visual);if(g!=null&&!g.FillContains(element.TransformToAncestor(visual).Transform(point)))return false;
   }
   return true;
  }
  void Image(string name)
  {
   var root=(FrameworkElement)Content;var dpi=System.Windows.Media.VisualTreeHelper.GetDpi(root);var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth*dpi.DpiScaleX),(int)Math.Ceiling(root.ActualHeight*dpi.DpiScaleY),96*dpi.DpiScaleX,96*dpi.DpiScaleY,System.Windows.Media.PixelFormats.Pbgra32);
   bitmap.Render(root);var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));using var fs=File.Create(Path.Combine(directory,name));encoder.Save(fs);
  }
  var splitters=Children<GridSplitter>((DependencyObject)Content).OrderBy(Grid.GetColumn).ToArray();
  Check(splitters.Length==2&&splitters.All(s=>s.ResizeBehavior==GridResizeBehavior.PreviousAndNext),"two independent native column splitters");
  var body=(Grid)splitters[0].Parent;
  string initialCategory=(string)category.SelectedItem;ChangeCategory("Свои");await Idle();
  var initial=body.ColumnDefinitions.Select(c=>c.ActualWidth).ToArray();
  Check(initial[2]<initial[4]*.55&&initial[2]>=205,"default middle column is compact");
  foreach(var split in splitters)
  {
   int col=Grid.GetColumn(split);double before=body.ColumnDefinitions[col-1].ActualWidth,next=body.ColumnDefinitions[col+1].ActualWidth;
   split.RaiseEvent(new System.Windows.Controls.Primitives.DragStartedEventArgs(0,0){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragStartedEvent});
   split.RaiseEvent(new System.Windows.Controls.Primitives.DragDeltaEventArgs(35,0){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragDeltaEvent});
   split.RaiseEvent(new System.Windows.Controls.Primitives.DragCompletedEventArgs(35,0,false){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragCompletedEvent});
   await Idle();Check(body.ColumnDefinitions[col-1].ActualWidth>before+10&&body.ColumnDefinitions[col+1].ActualWidth<next-10,"divider "+col+" drag resizes its two neighbors");
  }
  foreach(var state in new[]{WindowState.Maximized,WindowState.Normal})
  {
   WindowState=state;await Idle();
   Check(curve.ActualWidth>250&&Unclipped(curve)&&Unclipped(applyButton),"EQ curve and bottom actions are not clipped "+state);
   var trash=Children<Button>(category).First(b=>b.Tag is string&&b.Visibility==Visibility.Visible);
   Check(trash.BorderThickness.Left==0&&trash.Background==System.Windows.Media.Brushes.Transparent,"category trash is borderless "+state);
   var row=TrashForTest(((PresetEntry)((ListBoxItem)list.SelectedItem).Tag).Name);await Idle();
   var rowHost=(DockPanel)row.Parent;var labels=rowHost.Children.OfType<StackPanel>().Single();
   Check(labels.TransformToAncestor(rowHost).TransformBounds(new Rect(0,0,labels.ActualWidth,labels.ActualHeight)).Right<=row.TransformToAncestor(rowHost).TransformBounds(new Rect(0,0,row.ActualWidth,row.ActualHeight)).Left,"preset title never overlaps trash "+state);
   Image("catalog-layout-"+state+".png");
  }
  ChangeCategory(initialCategory);await Idle();
 }
 internal static void VerifyCatalog(string directory)
 {
  var checks=new List<string>();void Check(bool condition,string name){if(!condition)throw new Exception(name);checks.Add(name);}
  // Reference AutoEq export, including low/high shelves. Also exercise OFF and comments.
  const string fixture="""
Preamp: -3.9 dB
Filter 1: ON LSC Fc 105 Hz Gain -0.3 dB Q 0.70
Filter 2: ON PK Fc 642 Hz Gain -3.5 dB Q 0.24
Filter 3: ON PK Fc 831 Hz Gain 7.1 dB Q 1.99
Filter 4: ON PK Fc 4157 Hz Gain 3.6 dB Q 1.67
Filter 5: ON PK Fc 2185 Hz Gain 4.3 dB Q 3.03
Filter 6: ON HSC Fc 10000 Hz Gain 0.7 dB Q 0.70
Filter 7: ON PK Fc 86 Hz Gain -0.3 dB Q 0.96
Filter 8: ON PK Fc 199 Hz Gain 0.5 dB Q 1.78
Filter 9: ON PK Fc 2995 Hz Gain -0.6 dB Q 4.09
Filter 10: ON PK Fc 381 Hz Gain -0.4 dB Q 2.53
""";
  var old=CultureInfo.CurrentCulture;CultureInfo.CurrentCulture=new CultureInfo("ru-RU");
  try
  {
   var parsed=AutoEqImport.Parse(fixture);Check(parsed.Preamp==-3.9 && parsed.ParametricBands.Count==10 && parsed.ParametricBands[0].Type=="LSC" && parsed.ParametricBands[5].Type=="HSC","reference AutoEq text preserves shelves, Q, preamp in Russian locale");
   var off=AutoEqImport.Parse("# Comment\nPreamp: -1 dB\nFilter 1: OFF PK Fc 100 Hz Gain 3 dB Q 1 # ignored filter");Check(!off.ParametricBands[0].Enabled,"OFF and comments preserved");
   foreach(string invalid in new[]{fixture.Replace("LSC","LS"),fixture.Replace("105 Hz","5 Hz"),fixture.Replace("0.70","99"),fixture.Replace("-3.9 dB","2 dB"),fixture+"\nInclude: other.txt",fixture.Replace("Filter 2:","Filter 1:"),"GraphicEQ: 20 1; 100 0",fixture+"\nFilter 11: ON PK Fc 100 Hz Gain 1 dB Q 1\nFilter 12: ON PK Fc 100 Hz Gain 1 dB Q 1\nFilter 13: ON PK Fc 100 Hz Gain 1 dB Q 1"})
   {bool failed=false;try{AutoEqImport.Parse(invalid);}catch(InvalidDataException){failed=true;}Check(failed,"unsupported or invalid preset rejected atomically "+checks.Count);}
   foreach(int rate in new[]{44100,48000,96000,192000})foreach(string type in new[]{"PK","LSC","HSC"})
   {
    var filter=new PeakFilter(rate,2,1000,6,.7,type);double Db(double hz)=>20*Math.Log10(filter.Magnitude(2*Math.PI*hz/rate));
    Check(Math.Abs(Db(1000)-(type=="PK"?6:3))<1e-7,$"{type} midpoint {rate}");
    if(type!="PK")Check(Math.Abs(Db(0)-(type=="LSC"?6:0))<1e-6 && Math.Abs(Db(rate*.5)-(type=="HSC"?6:0))<1e-6,$"{type} asymptotic shelf gain {rate}");
    var cut=new PeakFilter(rate,2,1000,-6,.7,type);Check(Enumerable.Range(0,400).All(i=>Math.Abs(20*Math.Log10(filter.Magnitude(Math.PI*i/400)*cut.Magnitude(Math.PI*i/400)))<1e-6),$"{type} reciprocal boost/cut {rate}");
    double energy=0;for(int i=0;i<10000;i++){double l=filter.Process(i==0?1:0,0),r=filter.Process(0,1);if(!double.IsFinite(l)||r!=0)throw new Exception("Filter impulse failed");energy+=l*l;}Check(energy<100,$"{type} stable impulse and stereo independence {rate}");
   }
   foreach(string type in new[]{"PK","LSC","HSC"})
   {
    var format=WaveFormat.CreateIeeeFloatWaveFormat(48000,2);var input=new byte[format.AverageBytesPerSecond];for(int i=0;i<48000;i++)BitConverter.GetBytes((float)(.02*Math.Sin(2*Math.PI*1000*i/48000))).CopyTo(input,i*8);
    var dsp=new DspProvider(new TestPcm(input,format),new Preferences{EqualizerEnabled=true,EqualizerMode="parametric",AutoHeadroom=false,ParametricBands=[new(){Type=type,Frequency=1000,Gain=6,Q=.7}]});var output=new byte[input.Length];int read=dsp.Read(output,0,output.Length);double inEnergy=0,outEnergy=0;for(int i=4800;i<read/8;i++){double x=BitConverter.ToSingle(input,i*8),y=BitConverter.ToSingle(output,i*8);inEnergy+=x*x;outEnergy+=y*y;if(BitConverter.ToSingle(output,i*8+4)!=0)throw new Exception("DSP stereo leakage");}
    double gain=10*Math.Log10(outEnergy/inEnergy);Check(Math.Abs(gain-(type=="PK"?6:3))<.002,$"{type} actual PCM DSP gain, correct filter type and stereo isolation");
   }
   var path=Path.Combine(directory,"Focal Bathys ParametricEQ.txt");File.WriteAllText(path,fixture);
   var p=new Preferences();var signature=SignaturePresets.All().ToArray();Check(signature.Length==12&&signature.Select(v=>v.Key).Distinct().Count()==12,"12 distinct original Signature presets");foreach(var group in SignaturePresets.Categories)Check(PresetCatalog.Entries(p).Count(e=>e.Category==group)==4,"4 presets in "+group);foreach(var pair in signature){var v=pair.Value;Check(v.AutoHeadroom&&v.Preamp<=-1&&v.StereoWidth>=1&&v.StereoWidth<=1.10,"conservative headroom and width "+pair.Key);var response=EqualizerResponse.Curve(v,256);Check(response.All(double.IsFinite)&&response.Max()<4.5&&response.Min()>-4.5,"finite bounded curve "+pair.Key);if(v.Mode=="parametric")foreach(int rate in new[]{44100,48000,96000,192000}){var filters=v.ParametricBands.Where(b=>b.Frequency<rate*.499).Select(b=>new PeakFilter(rate,1,b.Frequency,b.Gain,b.Q,b.Type)).ToArray();double peak=Enumerable.Range(0,512).Select(i=>filters.Aggregate(1d,(m,f)=>m*f.Magnitude(2*Math.PI*20*Math.Pow((rate*.499)/20,i/511d)/rate))).Max();Check(double.IsFinite(peak)&&20*Math.Log10(peak)<4.5,"stable PEQ response "+pair.Key+" "+rate);}var exportPath=Path.Combine(directory,pair.Key+".json");Equalizer.Write(exportPath,v);var copy=Equalizer.Read(exportPath);Check(copy.Mode==v.Mode&&copy.ParametricBands.SequenceEqual(v.ParametricBands)&&copy.Bands.SequenceEqual(v.Bands)&&copy.StereoWidth==v.StereoWidth,"Signature round-trip "+pair.Key);}int callbacks=0;var eq=new EqualizerWindow(p,()=>{callbacks++;Library.Save(p);},()=> (0,0));var catalog=eq.CreateCatalog("Все");
   Check(callbacks==0 && !p.EqualizerEnabled,"opening catalogue leaves audio unchanged");Check(Library.FreshPreferences().Language=="en","new profiles default to English");var authorFixture=new Preferences();authorFixture.EqualizerPresets["Author fixture"]=new EqualizerPreset();PresetInventory.AssignCategory(authorFixture,"Author fixture",AuthorPresets.Category);Check(PresetCatalog.Entries(authorFixture).Count(e=>e.Category==AuthorPresets.Category)==3,"author category accepts more presets");Check(catalog.category.Items[0] as string==AuthorPresets.Category,"author category first");catalog.ChangeCategory(AuthorPresets.Category);Check(catalog.list.Items.Count==2&&catalog.list.Items.OfType<ListBoxItem>().All(item=>AuthorPresets.Contains(((PresetEntry)item.Tag).Name)),"two original author presets visible");catalog.RenderPreview(Path.Combine(directory,"catalog-author.png"));foreach(var group in SignaturePresets.Categories){catalog.ChangeCategory(group);Check(catalog.list.Items.Count==4&&catalog.list.Items.OfType<ListBoxItem>().All(item=>((PresetEntry)item.Tag).Category==group),"independent visible Signature category "+group);}catalog.ChangeCategory(SignaturePresets.Atmosphere);catalog.RenderPreview(Path.Combine(directory,"catalog-signature.png"));Check(callbacks==0&&!p.EqualizerEnabled,"Signature browsing does not apply or save EQ");
   string name=catalog.ImportPath(path);Check(callbacks==1 && !p.EqualizerEnabled && p.EqualizerPresets[name].Source=="AutoEq","import saves headphone preset without applying sound");
   catalog.RenderPreview(Path.Combine(directory,"catalog-autoeq.png"));catalog.list.ScrollIntoView(catalog.list.SelectedItem);catalog.list.UpdateLayout();catalog.RenderPreview(Path.Combine(directory,"catalog-autoeq.png"));catalog.ApplySelected();Check(p.EqualizerEnabled&&p.EqualizerMode=="parametric"&&p.EqualizerPresetName==name&&p.ParametricBands.SequenceEqual(parsed.ParametricBands)&&p.EqualizerPreamp==-3.9,"apply uses actual EQ controls and preserves every filter");
   catalog.Width=940;catalog.Height=570;catalog.RenderPreview(Path.Combine(directory,"catalog-compact.png"));var buttonRect=catalog.applyButton.TransformToAncestor((FrameworkElement)catalog.Content).TransformBounds(new Rect(0,0,catalog.applyButton.ActualWidth,catalog.applyButton.ActualHeight));Check(buttonRect.Bottom<=538 && buttonRect.Right<=940,"apply remains visible in minimum window");catalog.Width=1120;catalog.Height=700;
   eq.RenderPreview(Path.Combine(directory,"equalizer-autoeq.png"));catalog.ToggleFavorite();Check(Library.Load().FavoriteEqualizerPresets.Contains(name),"favorite persists");
   categoryCheck("Избранные",1);catalog.RenderPreview(Path.Combine(directory,"catalog-favorites.png"));
   catalog.category.SelectedItem="Наушники";Check(catalog.list.Items.OfType<ListBoxItem>().Any(item=>((PresetEntry)item.Tag).Name==name) && (BuildFlavor.Personal==catalog.list.Items.OfType<ListBoxItem>().Any(item=>((PresetEntry)item.Tag).Name.Contains("FiiO FT1 oratory1990"))),"headphone category contains imported and bundled AutoEq presets");
   catalog.search.Text="Not found";Check(catalog.list.Items.Count==0&&!catalog.applyButton.IsEnabled,"empty search disables apply");catalog.search.Text="";
   int before=callbacks;catalog.Refresh(name);Check(callbacks==before,"preview selection leaves active DSP unchanged");
   string duplicate=catalog.ImportPath(path);Check(duplicate!=name && p.EqualizerPresets.Count==2,"duplicate import does not overwrite an existing preset");
   var invalidPath=Path.Combine(directory,"invalid.txt");File.WriteAllText(invalidPath,fixture+"\nInclude: invalid");int count=p.EqualizerPresets.Count;try{catalog.ImportPath(invalidPath);}catch(InvalidDataException){}Check(p.EqualizerPresets.Count==count,"invalid import leaves catalogue intact");
   catalog.category.SelectedItem=BuildFlavor.Personal?"foobar2000":"Наушники";Check(BuildFlavor.Personal?catalog.list.Items.Count>10:catalog.list.Items.Count>=1,"private catalog or imported public preset available");catalog.RenderPreview(Path.Combine(directory,"catalog-foobar.png"));Check(!catalog.category.Items.Cast<string>().Contains("Все"),"all category removed from navigation");Check(catalog.search.Background==System.Windows.Media.Brushes.Transparent&&catalog.search.BorderThickness.Left==0,"search transparent and borderless");catalog.Width=940;catalog.Height=570;catalog.RenderPreview(Path.Combine(directory,"catalog-foobar-compact.png"));var trash=catalog.TrashForTest(((PresetEntry)((ListBoxItem)catalog.list.SelectedItem).Tag).Name);catalog.RenderPreview(Path.Combine(directory,"catalog-foobar-compact.png"));var bounds=trash.TransformToAncestor(catalog.list).TransformBounds(new Rect(0,0,trash.ActualWidth,trash.ActualHeight));Check(bounds.Left>=0&&bounds.Right<=catalog.list.ActualWidth&&trash.ActualWidth>=32,"trash fully contained at minimum width");catalog.search.Text="Focal Bathys";Check(catalog.list.Items.OfType<ListBoxItem>().Any(item=>((PresetEntry)item.Tag).Name==name),"search finds presets across categories");catalog.search.Clear();
   var export=Path.Combine(directory,"imported.json");Equalizer.Write(export,p.EqualizerPresets[name]);Check(Equalizer.Read(export).ParametricBands.SequenceEqual(parsed.ParametricBands)&&Equalizer.Read(export).Source=="AutoEq","JSON export preserves shelf types and AutoEq metadata");
   catalog.Close();eq.Close();var reloaded=Library.Load();Check(reloaded.EqualizerPresets[name].ParametricBands.SequenceEqual(parsed.ParametricBands)&&reloaded.EqualizerPresetName==name,"active preset and imported filters survive library reload");
   var reopenedEq=new EqualizerWindow(reloaded,()=>{},()=> (0,0));var reopened=reopenedEq.CreateCatalog("Избранные");Check(reopened.list.Items.Count==1&&reopened.selected?.Name==name,"favorites survive catalogue reopening");reopened.Close();reopenedEq.Close();
   var fresh=new Preferences();var own=new EqualizerPreset{Mode="parametric",ParametricBands=[new(){Frequency=500,Gain=-1,Q=1}]};fresh.EqualizerPresets["Own A"]=own.Copy();fresh.EqualizerPresets["Own B"]=own.Copy();fresh.FavoriteEqualizerPresets.Add("Own A");int saveCount=0;var bulk=new PresetCatalogWindow(fresh,(_,_)=>{},()=>saveCount++,"Свои");bulk.DeleteCategory("Свои",(_,n)=>{Check(n==2,"bulk confirmation counts exact category");return false;});Check(fresh.EqualizerPresets.Count==2&&saveCount==0,"declined category removal changes nothing");bulk.DeleteCategory("Свои",(_,_)=>true);Check(fresh.EqualizerPresets.Count==0&&!bulk.category.Items.Cast<string>().Contains("Свои"),"whole custom category removed and hidden");bulk.UndoDeletedPreset();Check(fresh.EqualizerPresets.Count==2&&fresh.EqualizerPresets["Own A"].ParametricBands.SequenceEqual(own.ParametricBands)&&fresh.FavoriteEqualizerPresets.Contains("Own A")&&bulk.category.Items.Cast<string>().Contains("Свои"),"one undo restores entire category, exact curves and favorites");bulk.DeleteCategory(SignaturePresets.HiFi,(_,_)=>true);Check(fresh.HiddenEqualizerPresets.Count==4&&!bulk.category.Items.Cast<string>().Contains(SignaturePresets.HiFi),"built-in Signature category removed via hidden presets");var hiddenReopen=new PresetCatalogWindow(fresh,(_,_)=>{},()=>{});Check(!hiddenReopen.category.Items.Cast<string>().Contains(SignaturePresets.HiFi),"hidden category stays absent on reopen");hiddenReopen.Close();bulk.UndoDeletedPreset();Check(fresh.HiddenEqualizerPresets.Count==0&&bulk.category.Items.Cast<string>().Contains(SignaturePresets.HiFi),"undo restores entire original Signature category");if(!BuildFlavor.Personal)fresh.EqualizerPresets["Synthetic headphones"]=new(){Source="AutoEq",Mode="parametric",ParametricBands=[new(){Frequency=500,Gain=-1,Q=1}]};var headphones=PresetCatalog.Entries(fresh).Where(e=>e.Category=="Наушники").Select(e=>e.Name).ToArray();foreach(var headphone in headphones)bulk.DeleteNamedPreset(headphone);Check(!bulk.category.Items.Cast<string>().Contains("Наушники"),"last individual headphone deletion removes empty category");bulk.UndoDeletedPreset();Check(bulk.category.Items.Cast<string>().Contains("Наушники"),"undo last preset restores the category");bulk.DeleteCategory("Избранные",(_,_)=>throw new Exception("Favorites must not be deleted as a source"));Check(fresh.FavoriteEqualizerPresets.Contains("Own A"),"favorites view protected from destructive bulk deletion");bulk.RenderPreview(Path.Combine(directory,"catalog-category-delete.png"));bulk.Close();
   var personal=new Preferences();personal.EqualizerPresets["Reference"]=own.Copy();personal.FavoriteEqualizerPresets.Add("Reference");personal.EqualizerPresetName="Reference";
   var editor=new PresetCatalogWindow(personal,(_,_)=>{},()=>Library.Save(personal),"Свои",capture:()=>own.Copy());
   Check(editor.CreateCategory("Focal Bathys")&&!editor.CreateCategory("focal bathys")&&editor.category.Items.Cast<string>().Contains("Focal Bathys"),"create unique empty persistent category");
   Check(editor.MovePreset("Reference","Focal Bathys")&&editor.list.Items.Count==1,"move existing preset to custom category");
   Check(editor.RenamePreset("Reference","Reference renamed")&&personal.EqualizerPresetName=="Reference renamed"&&personal.FavoriteEqualizerPresets.Contains("Reference renamed")&&personal.EqualizerPresets["Reference renamed"].ParametricBands.SequenceEqual(own.ParametricBands),"rename preserves active name favorite and exact curve");
   var customExport=Path.Combine(directory,"custom-export.json");editor.ExportPath(customExport);Check(Equalizer.Read(customExport).ParametricBands.SequenceEqual(own.ParametricBands),"catalog export selected preset");
   Check(editor.CreatePreset("New EQ")&&personal.EqualizerPresets["New EQ"].ParametricBands.SequenceEqual(own.ParametricBands)&&PresetInventory.CustomCategory(personal,"New EQ")=="Focal Bathys","save current EQ directly into category");
   editor.DeleteNamedPreset("New EQ");editor.UndoDeletedPreset();Check(PresetInventory.CustomCategory(personal,"New EQ")=="Focal Bathys","undo restores custom assignment");
   editor.DeleteCategory("Focal Bathys",(_,n)=>n==2);Check(!personal.CustomEqualizerCategories.Contains("Focal Bathys")&&personal.EqualizerPresets.Count==0,"delete custom group");editor.UndoDeletedPreset();Check(personal.CustomEqualizerCategories.Contains("Focal Bathys")&&personal.EqualizerPresets.Count==2,"undo custom group and assignments");
   Check(editor.CreateCategory("Empty"),"create empty category");editor.DeleteCategory("Empty",(_,n)=>n==0);editor.UndoDeletedPreset();Check(personal.CustomEqualizerCategories.Contains("Empty"),"empty group deletion undo");
   var saved=Library.Load();Check(saved.CustomEqualizerCategories.Contains("Empty")&&PresetInventory.CustomCategory(saved,"Reference renamed")=="Focal Bathys","custom categories persist across reload");editor.Close();
   void categoryCheck(string category,int expected){catalog.category.SelectedItem=category;Check(catalog.list.Items.Count==expected,"favorite filter shows only saved presets");}
  }
  finally{CultureInfo.CurrentCulture=old;}
  // Keep the report compact: per-frame assertions are summarized.
  checks=checks.Where(c=>!c.Contains(" frame ")).ToList();
  File.WriteAllText(Path.Combine(directory,"preset-catalog-verification.json"),JsonSerializer.Serialize(new{passed=true,version=App.VersionLabel,checks,soundPlayed=false,scope="Actual WPF catalogue/EQ handlers, persistent favorites, strict AutoEq import, RBJ response/impulse checks at 44.1–192 kHz. No physical playback."},new JsonSerializerOptions{WriteIndented=true}));
 }
 sealed class TestPcm(byte[] data,WaveFormat format):IWaveProvider
 {
  int position;public WaveFormat WaveFormat=>format;
  public int Read(byte[] target,int offset,int count){int n=Math.Min(count,data.Length-position);Array.Copy(data,position,target,offset,n);position+=n;return n;}
 }
}
