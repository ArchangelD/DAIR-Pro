using System.IO;
using System.Windows;
using System.Windows.Threading;
namespace DAIRPro;

public partial class MainWindow
{
    internal static async Task VerifyDairProBrandAsync(string directory)
    {
        static void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
        Library.Save(new Preferences { LogoAnimation = 0, Theme = "graphite", Mode = "WASAPI Shared", Device = "fixture", HeaderLogoStyle = "ice", ShowHeaderLogo = false });
        var window = new MainWindow(new AudioPlayer(), _ => [new("fixture", "Test")]) { ShowInTaskbar = false, ShowActivated = false };
        try
        {
            window.Show();
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            var mark = window.MainBrandName;
            Require(window.Title == "D’AIR Pro" && !mark.IsPlaying && !mark.IsAnimationVisible, "Brand or Off setting failed.");
            Require(!window.preferences.ShowHeaderLogo && window.DairProLogoHost.Visibility == Visibility.Collapsed, "Explicit saved hidden logo is retained.");
            window.Width=1140;window.Height=790;window.UpdateLayout();window.ApplyResponsiveLayout(window.RootSurface.ActualWidth);window.UpdateLayout();
            window.UpdateFooterInsets();window.UpdateLayout();
            var coverTop=window.CoverFrame.TranslatePoint(new Point(),window.MainContents).Y;
            Require(Math.Abs(coverTop-30)<1,"Late footer layout must preserve the normal-window cover alignment at 30 DIPs.");
            Require(window.RootSurface.InputHitTest(window.CoverFrame.TranslatePoint(new Point(window.CoverFrame.ActualWidth/2,4),window.RootSurface)) is System.Windows.DependencyObject hit && (hit==window.CoverFrame || window.CoverFrame.IsAncestorOf(hit)), "Cover remains clickable above the ordinary title bar boundary.");
            var hiddenWidth=window.CoverFrame.ActualWidth;
            var hiddenGap=window.LibraryPanel.TranslatePoint(new Point(),window.RootSurface).X-window.CoverFrame.TranslatePoint(new Point(window.CoverFrame.ActualWidth,0),window.RootSurface).X;
            window.preferences.ShowHeaderLogo=true;window.ApplyTheme();window.UpdateLayout();
            Require(window.DairProLogoHost.Visibility == Visibility.Visible && window.DairProHeaderLogo.ActualWidth >= 110 && ReferenceEquals(window.DairProHeaderLogo.Source,AiryWordmark.Source) && AiryWordmark.Pixels.PixelWidth==1100 && window.DairProLogoHost.OpacityMask is null && window.DairProLogoReflection.OpacityMask is System.Windows.Media.ImageBrush, "Setting shows the full-resolution header logo.");
            Require(Math.Abs(hiddenWidth-window.CoverFrame.ActualWidth)<.11, "The cover geometry is unchanged by the optional header wordmark.");
            Require(hiddenGap >= 40, "Collection retains a visible gap next to the enlarged cover.");
            window.SavePreferences();Require(Library.Load().ShowHeaderLogo, "Logo visibility setting persists.");
            Require(mark.Opacity == 0 && !mark.IsPlaying, "Old animated wordmark remains hidden.");
            window.preferences.LogoAnimation=2;window.ApplyTheme();
            await Task.Delay(150);Require(mark.Opacity == 0 && !mark.IsPlaying, "Saved animation preferences cannot show the removed wordmark.");
            if (SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast)
            {
                var track = new Track { Path = Path.Combine(directory, "first.wav") };
                window.ShowTrackLogoReflection(track);
                Require(!window.DairProLogoReflection.Active, "Legacy track-change sweep must remain disabled.");
                await Task.Delay(2200);
                Require(!window.DairProLogoReflection.Active, "Legacy reflection remains disabled after the old sweep duration.");
                window.ShowTrackLogoReflection(track);
                Require(!window.DairProLogoReflection.Active, "The same track must not retrigger the reflection.");
                window.preferences.InterfaceAnimations = false;
                window.ShowTrackLogoReflection(new Track { Path = Path.Combine(directory, "second.wav") });
                Require(!window.DairProLogoReflection.Active, "Disabled animations must prevent reflection.");
            }
            window.preferences.ShowHeaderLogo=false;window.ApplyTheme();window.SavePreferences();
            Require(window.DairProLogoHost.Visibility == Visibility.Collapsed && !Library.Load().ShowHeaderLogo, "Logo can be hidden again and remains hidden after saving.");
            File.WriteAllText(Path.Combine(directory, "DAIRPro-vinyl-check.txt"), "PASS");
        }
        finally { window.Close(); window.DisposePlayer(); }
    }
}
