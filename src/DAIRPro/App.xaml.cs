using System.IO;
using System.Windows;
namespace DAIRPro;
public partial class App : Application
{
 public static string VersionLabel => "v" + (typeof(App).Assembly.GetName().Version?.ToString(3) ?? "0.0.0");
 // Existing installed profile directory is deliberately unchanged across brand migrations.

 public static string DataDirectory { get; private set; } = BuildFlavor.DefaultDataDirectory();
 SingleInstance? instance;
 public static bool DiagnosticTracing {get;private set;}
 protected override async void OnStartup(StartupEventArgs e)
 {
  base.OnStartup(e);
  if(e.Args.Any(a=>a is "--lyrics-test" or "--lrc-exchange-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
   if(e.Args.Contains("--footer-blur-217-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
   if(e.Args.Contains("--footer-glass-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--interface-motion-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--loudness-reference-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--chromaprint-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--file-browser-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--browser-snap-drag-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--theme-picker-test") || e.Args.Contains("--theme-transition-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--volume-input-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--localization-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--asio-reuse-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--equalizer-numeric-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--read-ahead-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--multichannel-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--library-workspace-test") || e.Args.Contains("--library-diagnostics-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--main-contrast-test") || e.Args.Any(a=>a is "--dair-pro-brand-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--artwork-transition-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--audio-path-minimal-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--library-selection-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--preset-management-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--convenience-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--gallery-frames-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--browsing-viewport-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--playback-soak-seconds"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--scroll-monitors-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--smooth-scrolling-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--stability-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--fullscreen-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--history-presentation-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--reliability-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--library-enhancements-test") || e.Args.Contains("--library-benchmark-root"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--playback-flow-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--library-presentation-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--library-index-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--dialog-theme-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--library-automation-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--playback-ui-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Any(a=>a is "--embedded-artwork-test" or "--artwork-containers-test" or "--artwork-online-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--output-recovery-smoke"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--output-recovery-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--folder-library-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--album-path-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--audio-precision-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--collection-experience-test") || e.Args.Contains("--thumbnail-probe"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--optimization-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--transport-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--library-scale-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--collection-tools-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--preset-catalog-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--preset-preview-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--library-utilities-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--seek-latency-test") || e.Args.Contains("--wasapi-buffer-test") || e.Args.Contains("--zh3-exclusive-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  if(e.Args.Contains("--profile-switch-test") || e.Args.Contains("--listening-features-test") || e.Args.Contains("--playback-options-test") || e.Args.Contains("--chrome-test") || e.Args.Contains("--bounds-test") || e.Args.Contains("--preset-test") || e.Args.Contains("--collection-test") || e.Args.Contains("--studio-test") || e.Args.Contains("--presentation-test"))ShutdownMode=ShutdownMode.OnExplicitShutdown;
  DiagnosticTracing=e.Args.Contains("--smoke-audio");
  for (int i=0;i<e.Args.Length-1;i++) if(e.Args[i]=="--data-dir") DataDirectory=Path.GetFullPath(e.Args[i+1]);
  try{BuildFlavor.ClaimProfile(DataDirectory,BuildFlavor.Id);}catch(Exception ex){if(!e.Args.Any(a=>a.EndsWith("-test",StringComparison.Ordinal)))MessageBox.Show(ex.Message,"D’AIR Pro",MessageBoxButton.OK,MessageBoxImage.Error);Shutdown(1);return;}
#if DAIRPRO_UPDATE_DIAGNOSTICS
  if(e.Args.Contains("--signed-update-v2-test")||e.Args.Contains("--signed-real-package-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{if(e.Args.Contains("--signed-update-v2-test"))await SignedUpdateV2Tests.Run(DataDirectory);else{int i=Array.IndexOf(e.Args,"--archive");if(i<0||i+1>=e.Args.Length)throw new ArgumentException("Archive required");await SignedUpdateV2Tests.VerifyRealArchive(DataDirectory,e.Args[i+1]);}Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
#endif
  if(e.Args.Contains("--fullscreen-motion-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyFullscreenMotionAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
  if(e.Args.Contains("--neutral-profiles-test")||e.Args.Contains("--existing-profile-defaults-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{if(e.Args.Contains("--neutral-profiles-test"))await DAIRPro.MainWindow.VerifyNeutralProfilesAsync(DataDirectory);else DAIRPro.MainWindow.VerifyExistingProfileUnchanged(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
  if(e.Args.Contains("--history-album-navigation-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyHistoryAlbumNavigationAsync(DataDirectory,e.Args.First(s=>File.Exists(s)&&Library.IsSupported(s)));Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
  if(e.Args.Contains("--release-update-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyReleaseUpdatesAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
  if(e.Args.Contains("--build-flavor-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await BuildFlavorTests.Run(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
#if DAIRPRO_PRIVATE
  if(e.Args.Contains("--private-merit-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await MeritWaveTests.Run(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
#endif
  if(e.Args.Contains("--phone-sync-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{PhoneSyncTests.Run(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
  if(e.Args.Contains("--wave-decoder-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await WaveAnalysisDecoderTests.Run(DataDirectory,e.Args);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
#if !DAIRPRO_UNOFFICIAL && !DAIRPRO_PRIVATE
  if(e.Args.Contains("--vibe-parity-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await VibeWaveValidation.Parity(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
#if DAIRPRO_COMPARISON_DIAGNOSTICS
  if(e.Args.Contains("--vibe-compare")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await VibeWaveValidation.Compare(DataDirectory,e.Args);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
#endif
#endif
 if(e.Args.Contains("--voice-263-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{int i=Array.IndexOf(e.Args,"--voice-fixtures");if(i<0||i+1>=e.Args.Length)throw new ArgumentException("Voice fixture directory required");await DAIRPro.MainWindow.VerifyVoice263Async(DataDirectory,e.Args[i+1]);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
if(e.Args.Contains("--air-veil-262-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyAirVeil262Async(DataDirectory,e.Args.Contains("--preview-veil"));Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
 if(e.Args.Contains("--footer-seam-259-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyFooterSeam259Async(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
  if(e.Args.Contains("--footer-render-quality-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyFooterRenderQualityAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
  if(e.Args.Contains("--hover-split-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyHoverAndSplitAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--eq-opening-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyEqOpeningAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
    if(e.Args.Contains("--slider-comet-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await SliderCometTests.Run(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
  if(e.Args.Contains("--navigation-223-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyNavigation223Async(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
if(e.Args.Contains("--idle-cover-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyIdleCoverAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
if(e.Args.Contains("--supereq-222-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await SuperEq222Tests.Run(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
  DispatcherUnhandledException += (_,args) => { Log(args.Exception); MessageBox.Show(args.Exception.Message,"D’AIR Pro",MessageBoxButton.OK,MessageBoxImage.Error); args.Handled=true; };
  try
  {
   if(e.Args.Contains("--perf-193-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyPerf193Async(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--lan-ui-194-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await LanUi194Tests.Run(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--home-network-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await HomeNetworkTests.Run(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--coverflow-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyCoverflowAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--lyrics-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await LyricsTests.RunAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--lrc-exchange-test")){try{await LrcExchangeTests.Run(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--studio-corners-214-test")||e.Args.Contains("--studio-composition-215-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyStudioCorners214Async(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--window-material-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyWindowMaterialAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--cover-providers-test")||e.Args.Contains("--cover-provider-live-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await ArtworkProviderTests.Run(DataDirectory,e.Args.Contains("--cover-provider-live-test"));Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--window-rounding-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyWindowRoundingAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--missing-artwork-filter-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyMissingArtworkFilterAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
    if(e.Args.Contains("--album-artwork-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyAlbumArtworkAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--hifi-settings-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyHiFiSettingsAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--mini-palette-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyMiniPaletteAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--header-styles-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyHeaderStylesAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--logo-transition-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyLogoTransitionAsync(DataDirectory,e.Args.Contains("--expect-legacy-sweep"));Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--airflow-197-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyAirflow197Async(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--airy-195-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyAiry195Async(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--glass-tint-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyGlassTintAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--glass-water-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyGlassWaterAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--ice-logo-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyIceWordmarkAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--cover-breathing-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyCoverBreathingAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--unified-popups-221-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyUnifiedPopups221Async(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
    if(e.Args.Contains("--picker-blur-220-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyThemePickerBlur220Async(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--footer-edge-219-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyFooterEdge219Async(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--footer-blur-217-test")){ShutdownMode=ShutdownMode.OnExplicitShutdown;try{await DAIRPro.MainWindow.VerifyFooterBlur217Async(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--footer-glass-test")){try{await DAIRPro.MainWindow.VerifyFooterGlassAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--interface-motion-test")){try{await DAIRPro.MainWindow.VerifyInterfaceMotionAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--loudness-reference-test")){try{LoudnessReferenceTests.Run(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--chromaprint-test")){try{await ChromaprintTests.Run(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--browser-snap-drag-test")){try{await BrowserSnapDragTests.RunAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--file-browser-test")){try{await DAIRPro.MainWindow.VerifyFileBrowserAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--theme-picker-test")){try{await DAIRPro.MainWindow.VerifyThemePickerAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--theme-transition-test")){try{await DAIRPro.MainWindow.VerifyThemeTransitionAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--volume-input-test")){try{await DAIRPro.MainWindow.VerifyVolumeInputAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Any(a=>a is "--dair-pro-brand-test")){try{await DAIRPro.MainWindow.VerifyDairProBrandAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--localization-test")){try{await DAIRPro.MainWindow.VerifyLocalizationAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--asio-reuse-test")){try{await AsioReuseTests.RunAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--equalizer-numeric-test")){try{await EqualizerWindow.VerifyNumericInputAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--read-ahead-test")){try{await ReadAheadTests.RunAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--multichannel-test")){try{await MultichannelTests.RunAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--library-workspace-test") || e.Args.Contains("--library-diagnostics-test")){try{await DAIRPro.MainWindow.VerifyLibraryWorkspaceAsync(DataDirectory,e.Args.Contains("--library-diagnostics-test"));Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--perimeter-216-test")){try{await DAIRPro.MainWindow.VerifyPerimeter216Async(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--main-contrast-test")){try{await DAIRPro.MainWindow.VerifyMainContrastAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--artwork-transition-test")){try{await DAIRPro.MainWindow.VerifyArtworkTransitionsAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--audio-path-minimal-test")){try{await DAIRPro.MainWindow.VerifyMinimalAudioPathAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--library-selection-test")){try{await DAIRPro.MainWindow.VerifyLibrarySelectionAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--preset-management-test")){try{await EqualizerWindow.VerifyPresetManagementAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--convenience-test")){try{await DAIRPro.MainWindow.VerifyConvenienceAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--gallery-frames-test")){try{await DAIRPro.MainWindow.ProbeGalleryFramesAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--browsing-viewport-test")){try{await DAIRPro.MainWindow.VerifyBrowsingViewportAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   int soak=Array.IndexOf(e.Args,"--playback-soak-seconds");
   if(soak>=0){try{await AudioPlayer.VerifyPlaybackSoakAsync(DataDirectory,int.Parse(e.Args[soak+1]));Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--scroll-monitors-test")){try{await DAIRPro.MainWindow.VerifyMonitorScrollingAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--smooth-scrolling-test")){try{await DAIRPro.MainWindow.VerifySmoothScrollingAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--stability-test")){try{await DAIRPro.MainWindow.VerifyStabilityAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--fullscreen-test")){try{await DAIRPro.MainWindow.VerifyFullscreenAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--history-presentation-test")){try{await DAIRPro.MainWindow.VerifyHistoryPresentationAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--reliability-test")){try{await DAIRPro.MainWindow.VerifyReliabilityAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   int benchmark=Array.IndexOf(e.Args,"--library-benchmark-root");
   if(benchmark>=0){try{await DAIRPro.MainWindow.BenchmarkLibraryAsync(DataDirectory,e.Args[benchmark+1]);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--library-enhancements-test")){try{await DAIRPro.MainWindow.VerifyLibraryEnhancementsAsync(DataDirectory);Shutdown(0);}catch(Exception ex){Log(ex);Shutdown(1);}return;}
   if(e.Args.Contains("--playback-flow-test")){await DAIRPro.MainWindow.VerifyPlaybackFlowAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--library-presentation-test")){await DAIRPro.MainWindow.VerifyLibraryPresentationAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--library-index-test")){await DAIRPro.MainWindow.VerifyLibraryIndexAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--dialog-theme-test")){await DAIRPro.MainWindow.VerifyDialogThemesAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--library-automation-test")){await DAIRPro.MainWindow.VerifyLibraryAutomationAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--playback-ui-test")){await DAIRPro.MainWindow.VerifyPlaybackUiAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--embedded-artwork-test")){await EmbeddedArtworkTests.RunAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--artwork-containers-test")){await EmbeddedArtworkTests.ContainersAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--artwork-online-test")){await EmbeddedArtworkTests.OnlineAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--output-recovery-smoke")){await AudioPlayer.VerifyAsioRecoverySmokeAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--output-recovery-test")){await OutputRecoveryTests.RunAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--folder-library-test")){await DAIRPro.MainWindow.VerifyFolderLibraryAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--album-path-test")){await DAIRPro.MainWindow.VerifyAlbumPathAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--audio-precision-test")){await AudioPrecisionTests.RunAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--collection-experience-test")){await CollectionExperienceTests.RunAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--thumbnail-probe")){CollectionExperienceTests.ThumbnailProbe(DataDirectory,e.Args.First(s=>File.Exists(s) && Library.IsSupported(s)));Shutdown(0);return;}
   if(e.Args.Contains("--optimization-test")){await OptimizationTests.RunAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--transport-test")){await TransportTests.RunAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--library-scale-test")){await DAIRPro.MainWindow.VerifyLibraryScaleAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--collection-tools-test")){await DAIRPro.MainWindow.VerifyCollectionToolsAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--preset-catalog-test")){PresetCatalogWindow.VerifyCatalog(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--preset-preview-test")){await DAIRPro.MainWindow.VerifyPresetPreviewAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--library-utilities-test")){await DAIRPro.MainWindow.VerifyLibraryUtilitiesAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--seek-latency-test")){await DAIRPro.MainWindow.VerifySeekLatencyAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--zh3-exclusive-test")){WasapiBufferTests.VerifyZh3(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--wasapi-buffer-test")){WasapiBufferTests.Verify(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--profile-switch-test")){await DAIRPro.MainWindow.VerifyProfileSwitchAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--listening-features-test")){await DAIRPro.MainWindow.VerifyListeningFeaturesAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--playback-options-test")){await DAIRPro.MainWindow.VerifyPlaybackOptionsAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--presentation-test")){await DAIRPro.MainWindow.VerifyPresentationAsync(DataDirectory,e.Args.Where(File.Exists).Where(Library.IsSupported));Shutdown(0);return;}
   if(e.Args.Contains("--gapless-smoke")){await DAIRPro.MainWindow.VerifyGaplessHardwareAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--studio-test")){await DAIRPro.MainWindow.VerifyStudioAsync(DataDirectory,e.Args.Where(File.Exists).Where(Library.IsSupported));Shutdown(0);return;}
   if(e.Args.Contains("--collection-test")){await DAIRPro.MainWindow.VerifyCollectionAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--self-test")) { await SelfTest.RunAsync(DataDirectory,e.Args.Contains("--flac-only"),e.Args.Contains("--stereo-only")); Shutdown(0); return; }
   if(e.Args.Contains("--probe-audio")) { await Diagnostics.ProbeAsync(DataDirectory); Shutdown(0); return; }
   if(e.Args.Contains("--smoke-audio")) { await Diagnostics.SmokeAsync(DataDirectory); Shutdown(0); return; }
   if(e.Args.Contains("--seek-test")) { await DAIRPro.MainWindow.VerifyEarlySeekAsync(DataDirectory); Shutdown(0); return; }
   if(e.Args.Contains("--seek-restart-test")){await SeekRestartTests.RunAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--wasapi-seek-smoke")){await SeekRestartTests.SmokeWasapiAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--artwork-test")) { await ArtworkTests.RunAsync(DataDirectory,e.Args.First(s=>File.Exists(s) && Library.IsSupported(s))); Shutdown(0); return; }
   if(e.Args.Contains("--shell-test")){await DAIRPro.MainWindow.VerifyShellOpenAsync(DataDirectory,e.Args.Where(File.Exists).Where(Library.IsSupported));Shutdown(0);return;}
   if(e.Args.Contains("--preset-test")){EqualizerWindow.VerifyPresetSelection(DataDirectory);Shutdown(0);return;}
   var diagnostics=e.Args.Any(s=>s is "--chrome-test" or "--bounds-test" or "--ui-test" or "--responsive-test" or "--preview");
   var files=e.Args.Where(File.Exists).Where(Library.IsSupported).Select(Path.GetFullPath).ToArray();
   var ready=new TaskCompletionSource<MainWindow>(TaskCreationOptions.RunContinuationsAsynchronously);
   if(!diagnostics)
   {
    instance=new SingleInstance(DataDirectory,async paths=>{var target=await ready.Task;await Dispatcher.InvokeAsync(()=>target.OpenExplorerFilesAsync(paths,false)).Task.Unwrap();});
    if(!instance.IsPrimary){await instance.ForwardAsync(files);instance.Dispose();instance=null;Shutdown(0);return;}
   }
   if(!diagnostics)CacheMaintenance.Schedule(true);
   var window=new MainWindow(); if(BuildFlavor.Id!="public")window.Title+=" · "+BuildFlavor.DisplayName; MainWindow=window;
   if(e.Args.Contains("--responsive-test")){await window.VerifyResponsiveLayoutAsync(DataDirectory,files);Shutdown(0);return;}
   if(e.Args.Contains("--chrome-test")){await window.VerifyWindowChromeAsync(DataDirectory);Shutdown(0);return;}
   if(e.Args.Contains("--bounds-test")){await window.VerifyWindowBoundsAsync(DataDirectory,files);Shutdown(0);return;}
   if(e.Args.Contains("--ui-test")){await window.VerifyUiAsync(e.Args.Where(File.Exists).Where(Library.IsSupported),DataDirectory);window.DisposePlayer();Shutdown(0);return;}
   var preview=Array.IndexOf(e.Args,"--preview");
   if(preview>=0 && preview+1<e.Args.Length)
   {
    await window.InitializeLibraryAsync(e.Args.Where(File.Exists).Where(Library.IsSupported));
    window.RenderPreview(Path.GetFullPath(e.Args[preview+1]));await window.WaitVisibleThumbnailsAsync();window.RenderPreview(Path.GetFullPath(e.Args[preview+1])); window.DisposePlayer(); Shutdown(0); return;
   }
   window.Show();
   await window.InitializeLibraryAsync([],files.Length==0);
   if(files.Length>0)await window.OpenExplorerFilesAsync(files,false);
   ready.TrySetResult(window);
  }
  catch(Exception ex) { Log(ex); if(!e.Args.Any(s=>s is "--playback-flow-test" or "--library-presentation-test" or "--library-index-test" or "--dialog-theme-test" or "--library-automation-test" or "--playback-ui-test" or "--embedded-artwork-test" or "--artwork-containers-test" or "--artwork-online-test" or "--output-recovery-test" or "--output-recovery-smoke" or "--folder-library-test" or "--album-path-test" or "--audio-precision-test" or "--collection-experience-test" or "--thumbnail-probe" or "--optimization-test" or "--transport-test" or "--library-scale-test" or "--collection-tools-test" or "--preset-preview-test" or "--preset-catalog-test" or "--library-utilities-test" or "--seek-latency-test" or "--wasapi-buffer-test" or "--zh3-exclusive-test" or "--self-test" or "--probe-audio" or "--smoke-audio" or "--ui-test" or "--responsive-test" or "--preview" or "--chrome-test" or "--seek-test" or "--seek-restart-test" or "--wasapi-seek-smoke" or "--bounds-test" or "--artwork-test" or "--shell-test" or "--preset-test" or "--collection-test" or "--gapless-smoke" or "--studio-test" or "--presentation-test" or "--playback-options-test" or "--listening-features-test" or "--profile-switch-test")) MessageBox.Show(ex.Message,"D’AIR Pro",MessageBoxButton.OK,MessageBoxImage.Error); Shutdown(1); }
 }
 protected override void OnExit(ExitEventArgs e){instance?.Dispose();base.OnExit(e);}
 public static void Log(Exception ex) { try { File.AppendAllText(Path.Combine(DataDirectory,"errors.log"),$"{DateTime.Now:O}\n{ex}\n\n"); } catch { } }
 public static void Trace(string message){if(DiagnosticTracing)File.AppendAllText(Path.Combine(DataDirectory,"trace.log"),$"{DateTime.Now:O} {message}\n");}
}
