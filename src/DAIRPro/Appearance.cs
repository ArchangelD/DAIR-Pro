using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;

namespace DAIRPro;

internal static class Appearance
{
 internal static readonly (string Id,string Name)[] Themes=[("glass","Матовое стекло"),("aurora","Северное сияние"),("graphite","Графит"),("album","Обложка"),("deep","Глубокая палитра"),("live","Живая палитра"),("live-pulse","Живая палитра · Динамичная"),("breath","Дыхание обложки"),("cinema-pulse","Кинозал")];
 internal static Brush MainBackground(bool nativeGlass,double opacity)=>new SolidColorBrush(nativeGlass?Color.FromArgb((byte)Math.Round(opacity*255),16,16,16):Color.FromRgb(23,25,29));
 internal static bool SupportsWindowTransparency(string theme)=>theme is not ("graphite" or "album");
 internal static double EffectiveWindowTransparency(string theme,double saved)=>SupportsWindowTransparency(theme)?WindowBackdrop.Normalize(saved):0;
 internal static double EffectiveWindowTransparency(Preferences p)=>EffectiveWindowTransparency(p.Theme,p.WindowTransparency);
 internal static bool IsLivingPalette(string id)=>id is "live" or "live-pulse";
 internal static bool IsAmbientPalette(string id)=>id is "aurora" or "cinema" or "cinema-pulse";
 internal static string Label(string id)=>id switch{"graphite"=>Localizer.Phrase("Графит","Graphite"),"album"=>Localizer.Phrase("Обложка","Album artwork"),"live"=>Localizer.Phrase("Живая палитра","Living palette"),"live-pulse"=>Localizer.Phrase("Живая палитра · Динамичная","Living palette · Dynamic"),"aurora"=>Localizer.Phrase("Северное сияние","Northern lights"),"breath"=>Localizer.Phrase("Дыхание обложки","Breathing artwork"),"cinema-pulse"=>Localizer.Phrase("Кинозал","Cinema"),"deep"=>Localizer.Phrase("Глубокая палитра","Deep palette"),"glass"=>Localizer.Phrase("Матовое стекло","Frosted glass"),_=>id};
 internal static string NormalizeTheme(string? id)=>id=="cinema"?"cinema-pulse":Themes.Any(t=>t.Id==id)?id!:"glass";
 internal static double DefaultFooterEdgeSoftness(string theme)=>theme is "glass" or "graphite" or "breath"?34d/72:18d/72;
 internal static void Normalize(Preferences p)
 {
  p.Theme=NormalizeTheme(p.Theme);
  p.ArtworkRevealSeconds=ArtworkDissolve.NormalizeSeconds(p.ArtworkRevealSeconds);
  p.LogoAnimation=Math.Clamp(p.LogoAnimation,0,2);p.HeaderLogoStyle=Library.NormalizeHeaderLogo(p.HeaderLogoStyle);
  p.GalleryHoverAnimation=Math.Clamp(p.GalleryHoverAnimation,0,1);
  p.BackgroundBrightness=Math.Clamp(double.IsFinite(p.BackgroundBrightness)?p.BackgroundBrightness:1,.2,1.3);
  p.WindowRounding=WindowCorners.Normalize(p.WindowRounding);p.WindowTransparency=WindowBackdrop.Normalize(p.WindowTransparency);
  p.MainCoverRounding=Math.Clamp(double.IsFinite(p.MainCoverRounding)?p.MainCoverRounding:.35,0,1);
  if(p.FooterEdgeSoftness is double edge)p.FooterEdgeSoftness=double.IsFinite(edge)?Math.Clamp(edge,0,1):null;
  p.ThemePickerBlur=Math.Clamp(double.IsFinite(p.ThemePickerBlur)?p.ThemePickerBlur:1,0,1);
  p.FooterRenderQuality=Math.Clamp(p.FooterRenderQuality,0,2);p.FooterBlurAmount=Math.Clamp(double.IsFinite(p.FooterBlurAmount)?p.FooterBlurAmount:1,0,1);
  p.FooterTransparency=Math.Clamp(double.IsFinite(p.FooterTransparency)?p.FooterTransparency:.35,0,.4);
  p.GlassOpacity=Math.Clamp(double.IsFinite(p.GlassOpacity)?p.GlassOpacity:.6,.3,.85);
  try{_=(Color)ColorConverter.ConvertFromString(p.AccentColor);}catch{p.AccentColor="#C5C5C5";}
 }
 [StructLayout(LayoutKind.Sequential)]struct Margins{public int Left,Right,Top,Bottom;}
 [DllImport("dwmapi.dll")]static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd,ref Margins margins);
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
 internal static bool NativeGlass(Window window,bool glass)
 {
  var handle=new WindowInteropHelper(window).Handle;if(handle==IntPtr.Zero)return false;
  try
  {
   int backdrop=glass?3:1;
   bool supported=DwmSetWindowAttribute(handle,38,ref backdrop,sizeof(int))==0;
   var chrome=WindowChrome.GetWindowChrome(window);
   if(chrome is not null)chrome.GlassFrameThickness=glass && supported?new Thickness(-1):new Thickness(0);
   var frame=new Margins();if(glass && supported)frame.Left=frame.Right=frame.Top=frame.Bottom=-1;
   DwmExtendFrameIntoClientArea(handle,ref frame);
   if(HwndSource.FromHwnd(handle)?.CompositionTarget is HwndTarget target)target.BackgroundColor=glass && supported?Colors.Transparent:Color.FromRgb(23,25,29);
   return glass && supported;
  }
  catch{return false;}
 }
}

internal sealed class AppearanceWindow : StudioDialog
{
 readonly ComboBox themes;
 readonly Preferences appearancePreferences;
 readonly Slider footerEdgeSlider;
 readonly Slider windowTransparencySlider;
 readonly TextBlock windowTransparencyHint;
 internal SettingsNavigation Navigation {get;}
 bool updatingTheme;
 public AppearanceWindow(Preferences p,Action changed,Action? scaleChanged=null,Action<string>? themeChanged=null,Action? footerChanged=null,Action? pickerChanged=null)
 {
  appearancePreferences=p;
  Title=Localizer.T("Оформление — D’AIR Pro");Width=940;Height=730;MinWidth=430;MinHeight=400;MaxHeight=Math.Max(MinHeight,SystemParameters.WorkArea.Height*.94);Height=Math.Min(Height,MaxHeight);ResizeMode=ResizeMode.CanResize;
  CompactSettings.Apply(this);var root=new StackPanel{Margin=new Thickness(25,18,25,18)};var navigation=new SettingsNavigation(this,root);Navigation=navigation;Content=navigation.Surface;
  navigation.Section(Localizer.T("Оформление"),"\uE790");
  themes=new ComboBox{ItemsSource=Appearance.Themes.Select(t=>Appearance.Label(t.Id)).ToArray(),SelectedIndex=Array.FindIndex(Appearance.Themes,t=>t.Id==p.Theme),Margin=new Thickness(0,0,0,16)};root.Children.Add(themes);
  themes.SelectionChanged+=(_,_)=>{if(updatingTheme || themes.SelectedIndex<0)return;var id=Appearance.Themes[themes.SelectedIndex].Id;if(themeChanged is null){p.Theme=id;SyncTheme(id);changed();}else themeChanged(id);};
  Panel target=root;CompactSettings.Heading(target,Localizer.Phrase("Фон и стекло","Background and glass"));
  Slider SliderSetting(string label,double minimum,double maximum,double value,Action<double> update,Action? notify=null,Func<double,string>? format=null)
  {
   var caption=CompactSettings.Label(format is null?label:$"{label} · {format(value)}");target.Children.Add(caption);
   var slider=new Slider{Minimum=minimum,Maximum=maximum,Value=value,IsMoveToPointEnabled=true,Margin=new Thickness(0,3,0,4)};target.Children.Add(slider);
   CompactSettings.Slider(slider,label,format:format);
   slider.ValueChanged+=(_,e)=>{update(e.NewValue);if(format is not null)caption.Text=$"{label} · {format(slider.Value)}";(notify??changed)();};return slider;
  }
  SliderSetting("Яркость фона обложки",.2,1.3,p.BackgroundBrightness,v=>p.BackgroundBrightness=v);
  SliderSetting("Затемнение стекла",.3,.85,p.GlassOpacity,v=>p.GlassOpacity=v);
  SliderSetting(Localizer.Phrase("Прозрачность нижней панели","Playback panel transparency"),0,.4,p.FooterTransparency,v=>p.FooterTransparency=v);
  SliderSetting(Localizer.Phrase("Размытие нижней панели","Playback panel blur"),0,1,p.FooterBlurAmount,v=>p.FooterBlurAmount=v,footerChanged??changed);
  var qualityLabel=Localizer.Phrase("Качество размытия нижней панели","Playback panel blur quality");
  target.Children.Add(CompactSettings.Label(qualityLabel));
  var quality=new ComboBox{ItemsSource=new[]{Localizer.Phrase("Авто · приоритет плавности","Auto · prioritize smoothness"),Localizer.Phrase("Полное размытие","Full blur"),Localizer.Phrase("Без размытия","No blur")},SelectedIndex=p.FooterRenderQuality,Margin=new(0,3,0,8)};
  System.Windows.Automation.AutomationProperties.SetName(quality,qualityLabel);target.Children.Add(quality);
  quality.SelectionChanged+=(_,_)=>{if(quality.SelectedIndex>=0){p.FooterRenderQuality=quality.SelectedIndex;(footerChanged??changed)();}};
  footerEdgeSlider=SliderSetting(Localizer.Phrase("Мягкость границы нижней панели","Playback panel edge softness"),0,1,p.FooterEdgeSoftness??Appearance.DefaultFooterEdgeSoftness(p.Theme),v=>{if(!updatingTheme)p.FooterEdgeSoftness=v;},()=>{if(!updatingTheme)(footerChanged??changed)();});
  SliderSetting(Localizer.Phrase("Скругление окон","Window rounding"),0,1,p.WindowRounding,v=>p.WindowRounding=v);
  windowTransparencySlider=SliderSetting(Localizer.Phrase("Прозрачность фона окон","Window background transparency"),0,1,Appearance.EffectiveWindowTransparency(p),v=>{if(!updatingTheme&&Appearance.SupportsWindowTransparency(p.Theme))p.WindowTransparency=v;},()=>{if(!updatingTheme&&Appearance.SupportsWindowTransparency(p.Theme))changed();});
  windowTransparencyHint=new TextBlock{Text=Localizer.Phrase("В этой теме фон окон непрозрачный. Значение сохранено для других тем.","This theme uses an opaque window background. Your transparency setting is retained for other themes."),FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new(0,0,0,8)};
  windowTransparencyHint.SetResourceReference(TextBlock.ForegroundProperty,"Muted");target.Children.Add(windowTransparencyHint);SyncWindowTransparency(p.Theme);
  SliderSetting(Localizer.Phrase("Размытие палитры тем","Theme picker blur"),0,1,p.ThemePickerBlur,v=>p.ThemePickerBlur=v,pickerChanged??changed);
  navigation.Section(Localizer.Phrase("Обложки","Artwork"),"\uE91B");target=root;CompactSettings.Heading(target,Localizer.Phrase("Размер и форма","Size and shape"));
  SliderSetting(Localizer.Phrase("Скругление большой обложки","Main artwork rounding"),0,1,p.MainCoverRounding,v=>p.MainCoverRounding=v);
  SliderSetting("Обложки · оконный режим",.65,1.65,p.AlbumScale,v=>p.AlbumScale=v,scaleChanged??changed);
  SliderSetting("Обложки · полный экран",.65,1.65,p.AlbumFullscreenScale??p.AlbumScale,v=>p.AlbumFullscreenScale=v,scaleChanged??changed);
  navigation.Section(Localizer.Phrase("Библиотека","Library"),"\uE8B7");target=root;CompactSettings.Heading(target,Localizer.Phrase("Библиотека","Library"));
  void GalleryOption(string title,string[] labels,int value,Action<int> set){target.Children.Add(CompactSettings.Label(title));var box=new ComboBox{ItemsSource=labels,SelectedIndex=Math.Clamp(value,0,labels.Length-1),Margin=new(0,3,0,8)};System.Windows.Automation.AutomationProperties.SetName(box,title);target.Children.Add(box);box.SelectionChanged+=(_,_)=>{if(box.SelectedIndex>=0){set(box.SelectedIndex);(scaleChanged??changed)();}};}
  p.LibraryGalleryGap??=p.GalleryGap;p.LibraryGalleryLabels??=p.GalleryLabels;
  var gapLabels=new[]{Localizer.Phrase("Обычные","Normal"),Localizer.Phrase("Уменьшенные","Reduced"),Localizer.Phrase("Минимальные","Minimum")};
  var captionLabels=new[]{Localizer.Phrase("Название и исполнитель","Title and artist"),Localizer.Phrase("Только исполнитель","Artist only"),Localizer.Phrase("Без подписей","No captions")};
  GalleryOption(Localizer.Phrase("Альбомы · интервалы обложек","Albums · cover spacing"),gapLabels,p.GalleryGap,x=>p.GalleryGap=x);
  GalleryOption(Localizer.Phrase("Альбомы · подписи обложек","Albums · cover captions"),captionLabels,p.GalleryLabels,x=>p.GalleryLabels=x);
  GalleryOption(Localizer.Phrase("Библиотека · интервалы обложек","Library · cover spacing"),gapLabels,p.LibraryGalleryGap.Value,x=>p.LibraryGalleryGap=x);
  GalleryOption(Localizer.Phrase("Библиотека · подписи обложек","Library · cover captions"),captionLabels,p.LibraryGalleryLabels.Value,x=>p.LibraryGalleryLabels=x);
  target=root;CompactSettings.Heading(target,Localizer.Phrase("Обложки и акцент","Artwork and accent"));
  var hoverLabel=Localizer.Phrase("Анимация обложек при наведении","Cover hover animation");
  target.Children.Add(CompactSettings.Label(hoverLabel));
  var hover=new ComboBox{ItemsSource=new[]{Localizer.Phrase("Стандартная","Standard"),Localizer.Phrase("Виниловая пластинка","Vinyl record")},SelectedIndex=Math.Clamp(p.GalleryHoverAnimation,0,1),Margin=new Thickness(0,3,0,8)};
  System.Windows.Automation.AutomationProperties.SetName(hover,hoverLabel);target.Children.Add(hover);
  hover.SelectionChanged+=(_,_)=>{if(hover.SelectedIndex>=0){p.GalleryHoverAnimation=hover.SelectedIndex;changed();}};
  target.Children.Add(new TextBlock{Text=Localizer.T("Акцентный цвет"),Margin=new Thickness(0,2,0,7)});
  var colors=new[]{("Серебро","#C5C5C5"),("Янтарь","#D9AD70"),("Шалфей","#A2C2AE"),("Дымчатый синий","#A4B7CC")};
  var accents=new ComboBox{ItemsSource=colors.Select(c=>c.Item1).ToArray(),SelectedIndex=Array.FindIndex(colors,c=>c.Item2==p.AccentColor)};target.Children.Add(accents);
  accents.SelectionChanged+=(_,_)=>{if(accents.SelectedIndex<0)return;p.AccentColor=colors[accents.SelectedIndex].Item2;changed();};
  navigation.Section(Localizer.Phrase("Логотип","Logo"),"\uE8D4");target=root;
  var showHeaderLogo=new CheckBox{Content=Localizer.Phrase("Показывать логотип","Show logo"),IsChecked=p.ShowHeaderLogo,Margin=new Thickness(0,3,0,4)};
  root.Children.Add(showHeaderLogo);
  showHeaderLogo.Click+=(_,_)=>{p.ShowHeaderLogo=showHeaderLogo.IsChecked==true;changed();};
  var logoStyleLabel=Localizer.Phrase("Стиль логотипа","Logo style");root.Children.Add(CompactSettings.Label(logoStyleLabel));
  var logoStyle=new ComboBox{ItemsSource=new[]{Localizer.Phrase("Ледяной","Ice"),Localizer.Phrase("Перламутр","Mother-of-pearl"),Localizer.Phrase("Без стиля","Plain")},SelectedIndex=p.HeaderLogoStyle switch {"pearl"=>1,"plain"=>2,_=>0},Margin=new Thickness(0,3,0,8)};
  System.Windows.Automation.AutomationProperties.SetName(logoStyle,logoStyleLabel);root.Children.Add(logoStyle);
  var glassWater=new CheckBox{IsChecked=p.AnimateGlassLogo,Margin=new Thickness(0,3,0,4)};
  void MotionLabel()
  {
   glassWater.Content=Localizer.Phrase("Движение внутри буквы D","Motion inside D");glassWater.IsEnabled=p.ShowHeaderLogo&&p.HeaderLogoStyle!="plain";
   glassWater.ToolTip=Localizer.Phrase("Плавное движение воздушной вуали внутри D, до 30 кадров/с. Контур и остальные буквы неподвижны.","Soft moving air veil inside D, up to 30 FPS. The outline and other letters stay still.");
  }
  showHeaderLogo.Click+=(_,_)=>MotionLabel();MotionLabel();logoStyle.SelectionChanged+=(_,_)=>{if(logoStyle.SelectedIndex>=0){p.HeaderLogoStyle=logoStyle.SelectedIndex switch{1=>"pearl",2=>"plain",_=>"ice"};MotionLabel();changed();}};
  root.Children.Add(glassWater);glassWater.Click+=(_,_)=>{p.AnimateGlassLogo=glassWater.IsChecked==true;changed();};
  navigation.Section(Localizer.Phrase("Анимации","Animations"),"\uE768");target=root;CompactSettings.Heading(target,Localizer.Phrase("Анимации","Animations"));
  var motion=new CheckBox{Content=Localizer.Phrase("Дополнительные анимации","Additional animations"),IsChecked=p.InterfaceAnimations,Margin=new Thickness(0,3,0,4)};target.Children.Add(motion);
  motion.Click+=(_,_)=>{p.InterfaceAnimations=motion.IsChecked==true;changed();};
  SliderSetting(Localizer.Phrase("Скорость дополнительных анимаций","Additional animation speed"),.5,1.5,InterfaceMotion.Speed(p),v=>p.InterfaceAnimationSpeed=v);
  var artworkDuration=SliderSetting(Localizer.Phrase("Появление обложки","Artwork reveal duration"),ArtworkDissolve.MinSeconds,ArtworkDissolve.MaxSeconds,ArtworkDissolve.NormalizeSeconds(p.ArtworkRevealSeconds),v=>p.ArtworkRevealSeconds=ArtworkDissolve.NormalizeSeconds(v),format:v=>$"{v:0.00} {Localizer.Phrase("с","s")}");
  artworkDuration.TickFrequency=.05;artworkDuration.IsSnapToTickEnabled=true;artworkDuration.SmallChange=.05;artworkDuration.LargeChange=.1;
  target.Children.Add(CompactSettings.Label(Localizer.Phrase("Стиль анимаций","Animation style")));
  var motionStyle=new ComboBox{ItemsSource=new[]{Localizer.Phrase("Минималистичный","Minimal"),Localizer.Phrase("Плавный","Smooth"),Localizer.Phrase("Выразительный","Expressive")},SelectedIndex=Math.Clamp(p.InterfaceMotionStyle,0,2),Margin=new Thickness(0,0,0,10)};
  System.Windows.Automation.AutomationProperties.SetName(motionStyle,Localizer.Phrase("Стиль анимаций","Animation style"));target.Children.Add(motionStyle);
  motionStyle.SelectionChanged+=(_,_)=>{if(motionStyle.SelectedIndex>=0){p.InterfaceMotionStyle=motionStyle.SelectedIndex;changed();}};
  SliderSetting(Localizer.Phrase("Инерция","Inertia"),0,1,Math.Clamp(p.InterfaceInertia,0,1),v=>p.InterfaceInertia=v);
  target=root;CompactSettings.Heading(target,Localizer.Phrase("Эффекты и экономия","Effects and economy"));
  void MotionToggle(string ru,string en,bool initial,Action<bool> apply)
  {
   var toggle=new CheckBox{Content=Localizer.Phrase(ru,en),IsChecked=initial,Margin=new Thickness(0,3,0,4)};
   target.Children.Add(toggle);toggle.Click+=(_,_)=>{apply(toggle.IsChecked==true);changed();};
  }
  MotionToggle("Анимации обложек","Artwork animations",p.AnimateArtwork,v=>p.AnimateArtwork=v);
  MotionToggle("Переходы между разделами","Navigation transitions",p.AnimateNavigation,v=>p.AnimateNavigation=v);
  MotionToggle("Анимации элементов управления","Control animations",p.AnimateControls,v=>p.AnimateControls=v);
  MotionToggle("Экономичный режим","Economy mode",p.EconomicalMotion,v=>p.EconomicalMotion=v);
  root.Children.Add(new TextBlock{Text=Localizer.T("Размытие стекла обеспечивает Windows. Темы и цвета не меняют обработку звука."),Foreground=(Brush)FindResource("Muted"),FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,18,0,0)});
  navigation.Finish();
 }
 void SyncWindowTransparency(string id)
 {
  bool enabled=Appearance.SupportsWindowTransparency(id);
  windowTransparencySlider.IsEnabled=enabled;
  windowTransparencySlider.Value=Appearance.EffectiveWindowTransparency(id,appearancePreferences.WindowTransparency);
  windowTransparencyHint.Visibility=enabled?Visibility.Collapsed:Visibility.Visible;
  System.Windows.Automation.AutomationProperties.SetHelpText(windowTransparencySlider,enabled?"":windowTransparencyHint.Text);
 }
 internal void SyncTheme(string id){updatingTheme=true;try{themes.SelectedIndex=Array.FindIndex(Appearance.Themes,t=>t.Id==id);footerEdgeSlider.Value=appearancePreferences.FooterEdgeSoftness??Appearance.DefaultFooterEdgeSoftness(id);SyncWindowTransparency(id);}finally{updatingTheme=false;}}
 internal int SelectedThemeIndex=>themes.SelectedIndex;
}

public partial class MainWindow
{
 internal bool DialogGlassEnabled=>preferences.Theme=="glass" && !SystemParameters.HighContrast;
 internal Color? DialogDeepTint=>preferences.Theme=="deep"&&!SystemParameters.HighContrast?deepTarget:null;
 internal double DialogGlassOpacity=>preferences.GlassOpacity;
 AppearanceWindow? appearanceWindow;
 void Themes_Click(object sender,RoutedEventArgs e){if(themePicker is not null)themePicker.IsOpen=false;int index=Array.FindIndex(Appearance.Themes,t=>t.Id==preferences.Theme);ChangeTheme(Appearance.Themes[(index+1)%Appearance.Themes.Length].Id);}
 void Themes_OpenPicker(object sender,RoutedEventArgs e)=>ShowThemePicker(sender as UIElement??ThemeButton);
 void Themes_RightClick(object sender,System.Windows.Input.MouseButtonEventArgs e)
 {
  ShowThemePicker(sender as UIElement??ThemeButton);e.Handled=true;
 }
 void OpenAppearance()
 {
  if(appearanceWindow is not null){appearanceWindow.PresentModeless();return;}
  appearanceWindow=new(preferences,AppearanceChanged,()=>{SmoothScrolling.For(AlbumList)?.Cancel();LayoutAlbums(albumWidth);saveTimer.Stop();saveTimer.Start();},ChangeTheme,()=>{ApplyFooterGlass();saveTimer.Stop();saveTimer.Start();},()=>{refreshThemePickerMaterial?.Invoke();saveTimer.Stop();saveTimer.Start();}){Owner=miniPlayer?.IsVisible==true?miniPlayer:this};
  appearanceWindow.Closed+=(_,_)=>{appearanceWindow=null;SavePreferences();};appearanceWindow.PresentModeless();
 }
 string? appliedHeaderLogoStyle;
 void ApplyHeaderLogoVisibility()
 {
  var visibility=preferences.ShowHeaderLogo?Visibility.Visible:Visibility.Collapsed;
  bool styleChanged=visibility==Visibility.Visible && appliedHeaderLogoStyle!=preferences.HeaderLogoStyle;
  if(DairProLogoHost.Visibility==visibility&&!styleChanged)return;
  if(styleChanged){
   bool plain=preferences.HeaderLogoStyle=="plain";
   DairProPlainLogo.Visibility=plain?Visibility.Visible:Visibility.Collapsed;
   DairProHeaderLogo.Visibility=plain?Visibility.Collapsed:Visibility.Visible;
   DairProHeaderLogo.Source=plain?null:HeaderWordmarks.Get(preferences.HeaderLogoStyle);
   DairProLogoHost.OpacityMask=null;DairProLogoReflection.OpacityMask=null;
   appliedHeaderLogoStyle=preferences.HeaderLogoStyle;DairProLogoReflection.Stop();
  }
  DairProLogoHost.Visibility=visibility;MainBrandName.Visibility=Visibility.Collapsed;
  if(!preferences.ShowHeaderLogo||preferences.HeaderLogoStyle=="plain")DairProLogoReflection.Stop();
  TitleBarRow.Height=new GridLength(51);
  ApplyResponsiveLayout(RootSurface.ActualWidth>0?RootSurface.ActualWidth:Width);
 }
 void AppearanceChanged(){ApplyTheme(false);backdropResize.Stop();backdropResize.Start();saveTimer.Stop();saveTimer.Start();}
 void RefreshScrollAccent()
 {
  var tint=preferences.Theme is "album" or "deep" || Appearance.IsLivingPalette(preferences.Theme)||Appearance.IsAmbientPalette(preferences.Theme)
   ? CoverImage.Source is BitmapSource cover? DeepTint(cover):Colors.Transparent : Colors.Transparent;
  var resources=Application.Current.Resources;
  void Set(string key,Brush fallback,int light,double weight){
   var brush=SystemParameters.HighContrast?fallback:new SolidColorBrush(HaloSurface.Mix(tint.A==0?Color.FromRgb(153,164,179):tint,light,tint.A==0?.30:weight));
   if(resources[key] is SolidColorBrush old&&brush is SolidColorBrush newer&&old.Color==newer.Color)return;
   if(brush.CanFreeze)brush.Freeze();resources[key]=brush;
  }
  Set("ScrollThumb",SystemColors.WindowTextBrush,115,.36);
  Set("ScrollThumbHover",SystemColors.WindowTextBrush,186,.34);
  Set("ScrollThumbActive",SystemColors.HighlightBrush,223,.29);
 }

 BitmapSource? idlePaletteCover;
 string? idlePaletteTheme;
 bool idlePaletteHighContrast;
 void RefreshIdleArtworkPalette()
 {
  string theme=preferences.Theme;
  bool contrast=SystemParameters.HighContrast;
  bool fromArt=theme=="album"||theme=="deep"||Appearance.IsAmbientPalette(theme)||Appearance.IsLivingPalette(theme);
  var cover=fromArt?CoverImage.Source as BitmapSource:null;
  if(idlePaletteTheme==theme && ReferenceEquals(idlePaletteCover,cover) && idlePaletteHighContrast==contrast)return;
  idlePaletteTheme=theme;idlePaletteCover=cover;idlePaletteHighContrast=contrast;
  Color tint=cover is not null?DeepTint(cover):theme switch
  {
   "glass"=>Color.FromRgb(20,21,22),
   "aurora"=>Color.FromRgb(31,53,64),
   "deep"=>DeepTint(null),
   "live" or "live-pulse"=>Color.FromRgb(36,43,51),
   "cinema" or "cinema-pulse"=>Color.FromRgb(35,42,58),
   _=>Color.FromRgb(23,25,29)
  };
  var background=contrast?SystemColors.WindowBrush:IdleArtwork.CreateBase(tint);
  Application.Current.Resources[IdleArtwork.BackgroundKey]=background;
  Application.Current.Resources[IdleArtwork.MainBackgroundKey]=!contrast&&theme=="glass"?IdleArtwork.GlassBase:background;
 }
 void ApplyTheme(bool immediateBackdrop=true)
 {
  Appearance.Normalize(preferences);UpdateMainFrame();ApplyHeaderLogoVisibility();RefreshGlassWaterMotion();MainBrandName.Configure(0,false);AlbumRowMotion=InterfaceMotion.Enabled(preferences);if(!InterfaceMotion.Enabled(preferences) || !preferences.AnimateArtwork)DairProLogoReflection.Stop();RemoveChangeVinyl();ResetTrackHovers();UpdateMainDividers();ApplyFooterGlass();SetWaveMotion(false);
  bool glass=preferences.Theme=="glass" && !SystemParameters.HighContrast;
  bool album=preferences.Theme=="album" && !SystemParameters.HighContrast;
  bool native=ApplyMainWindowBackdrop();UpdateMainFrame();
  Resources["MainPanel"]=new SolidColorBrush((album || (preferences.Theme=="deep"||Appearance.IsLivingPalette(preferences.Theme)||Appearance.IsAmbientPalette(preferences.Theme)) && !SystemParameters.HighContrast)?Color.FromArgb(26,8,8,8):glass && native?Color.FromArgb(25,8,8,8):Color.FromRgb(30,33,38));
  AlbumBackground.Visibility=album?Visibility.Visible:Visibility.Collapsed;
  Application.Current.Resources["Accent"]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(preferences.AccentColor));
  RefreshScrollAccent();RefreshGlassLogoPalette();RefreshIdleArtworkPalette();
  ThemeButton.ToolTip=Localizer.Phrase("Тема · ","Theme · ")+Appearance.Label(preferences.Theme)+Localizer.Phrase("\nЛевая кнопка — следующая тема · правая — выбор темы","\nLeft click — next theme · right click — choose theme");
  if(immediateBackdrop)RefreshBackdrop();else DialogAppearanceChanged?.Invoke();SetPlayIcon();miniPlayer?.ApplyTheme(preferences);
 }
}
