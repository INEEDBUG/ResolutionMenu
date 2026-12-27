using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ResolutionMenu
{
    internal static class UiTests
    {
        internal static void Run()
        {
            string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-" + Guid.NewGuid().ToString("N"));
            string path = @"Software\Classes\ResolutionMenuTests_" + Guid.NewGuid().ToString("N");
            try {
                using (var root = Registry.CurrentUser.CreateSubKey(path, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryOptions.Volatile)) {
                    var store = new MenuStore(root);
                    var copy = new InstalledCopy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ResolutionMenu.exe"), folder);
                    var current = new Mode("fixture",1920,1080,144);
                    var gaming = new Mode("fixture",1568,1080,144);
                    var modes = new List<Mode> {current, new Mode("fixture",1680,1050,144), new Mode("fixture",1600,1024,144),
                        new Mode("fixture",1600,900,144),gaming,new Mode("fixture",1440,1080,144),new Mode("fixture",1366,768,144),
                        new Mode("fixture",1360,768,144),new Mode("fixture",1280,1024,144),new Mode("fixture",1280,960,144)};
                    var page = new Settings(store, copy);
                    page.Load();
                    Assert(!File.Exists(copy.Target) && !((Button)page.Window.FindName("Reset")).IsEnabled,"Startup must not install or reset anything");
                    Assert(((Button)page.Window.FindName("Restart")).IsEnabled, "Manual restart must be available without menu installation");
                    var classic = (CheckBox)page.Window.FindName("Classic");
                    Assert(classic.IsChecked == false, "No automatic opt-in");
                    Render(page, 794, 579, "live");
                    var liveDaily = (ComboBox)page.Window.FindName("Daily");
                    var toggle = (System.Windows.Controls.Primitives.ToggleButton)liveDaily.Template.FindName("DailyToggle", liveDaily);
                    Assert(toggle != null && liveDaily.Template.FindName("PART_Popup", liveDaily) != null, "Daily picker template");
                    var liveMode = Display.Current();
                    if (liveDaily.Items.Count > 1) liveDaily.SelectedIndex = (liveDaily.SelectedIndex + 1) % liveDaily.Items.Count;
                    ((Button)page.Window.FindName("UseCurrent")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert(page.SelectedDaily != null && page.SelectedDaily.Device == liveMode.Device &&
                        page.SelectedDaily.Hz == liveMode.Hz && Program.Key(page.SelectedDaily) == Program.Key(liveMode),
                        "Use current must select the live resolution and refresh rate");
                    Assert(!File.Exists(copy.Target) && store.Read().Length == 0, "Use current must not install or save");
                    page.Render(current, modes, new string[0], null);
                    var items = (StackPanel)page.Window.FindName("Modes");
                    var menu = (StackPanel)page.Window.FindName("Preview");
                    Assert(page.Selected().SequenceEqual(new[]{"1920x1080","1568x1080"}) && menu.Children.Count==2,"Game pair");
                    var daily = (ComboBox)page.Window.FindName("Daily");
                    Assert(page.SelectedDaily == current && daily.Items.Count == modes.Count, "Daily defaults to current primary");
                    daily.SelectedIndex = 1;
                    Assert(page.SelectedDaily == modes[1] && menu.Children.Count == 2 && page.Selected().Length == 2,
                        "Daily may be independent of menu presets");
                    var lowHz = new Mode("fixture",1920,1080,60);
                    var rates = new List<Mode>(modes) { lowHz };
                    page.Render(current,modes,new string[0],null,rates,lowHz);
                    Assert(page.SelectedDaily == lowHz, "Preserve selected refresh rate");
                    page.Render(current,modes,new string[0],null,modes,lowHz);
                    Assert(page.SelectedDaily == null && !((Button)page.Window.FindName("Save")).IsEnabled,
                        "Do not silently replace unavailable daily mode");
                    page.Render(current,modes,new string[0],null,modes,current);
                    Assert(page.SelectedDaily == current, "Use current mode");
                    classic.IsChecked=true;
                    Render(page, 794, 579, "sample");
                    foreach (CheckBox row in items.Children) row.IsChecked=false;
                    Assert(!((Button)page.Window.FindName("Save")).IsEnabled && page.Selected().Length==0,"Block empty save");
                    foreach (CheckBox row in items.Children) row.IsChecked=true;
                    Assert(menu.Children.Count==modes.Count,"Preview sync");
                    Render(page, 620, 365, "compact");
                    copy.Save(store, new[]{"1920x1080","1568x1080"}, current, classic.IsChecked==true, gaming);
                    var reloaded=new Settings(new MenuStore(root),copy);
                    reloaded.Load();
                    Assert(((CheckBox)reloaded.Window.FindName("Classic")).IsChecked==true,"Classic menu stays checked");
                    reloaded.Render(current,modes,store.Read(),null);
                    Assert(reloaded.SelectedDaily == gaming && store.Original.Width == current.Width, "Daily must round-trip independently");
                    var routed = Program.ResolveTarget(new[]{"--restore"}, store, store.Read());
                    Assert(Program.Key(routed) == "1568x1080" && routed.Hz == gaming.Hz && store.Original.Width == 1920,
                        "Home verb must use the daily mode instead of the uninstall baseline");
                    copy.Save(store, store.Read(), gaming, true, current);
                    reloaded.Load();
                    reloaded.Render(current,modes,store.Read(),null);
                    Assert(reloaded.SelectedDaily == current && store.Original.Width == current.Width, "Updated daily in UI");
                    Render(reloaded,794,579,"configured");
                    reloaded.Window.Close();
                    Assert(File.Exists(copy.Target),"Managed copy missing");
                    try {
                        ShellTest.Check(root, store.Read());
                        var all = Display.Available().Select(Program.Key).Take(MenuStore.Limit).ToArray();
                        var excess = Enumerable.Range(1,15).Select(i => (800 + i) + "x600").ToArray();
                        bool rejected=false;
                        try { store.Save(copy.Target, excess, current); }
                        catch (ArgumentException) { rejected=true; }
                        Assert(rejected && store.Read().Length==2,"Oversize must not truncate existing settings");
                        copy.Save(store, all, current);
                        ShellTest.Check(root, all);
                        copy.Save(store, new[]{"1920x1080","1568x1080"}, gaming);
                    }
                    catch { copy.Remove(store); throw; }
                    var again = new MenuStore(root);
                    string[] saved = again.Read();
                    Assert(again.Original.Hz==144 && again.Original.Width==1920,"Original was lost");
                    copy.Save(again, new[]{"1568x1080"}, gaming, true);
                    page.Render(gaming,modes,store.Read(),null);
                    Assert(page.Selected().SequenceEqual(new[]{"1568x1080"}) && store.Original.Width==1920,"Reread after change");
                    Assert(((Button)page.Window.FindName("Reset")).IsEnabled,"Restore button");
                    copy.Remove(store);
                    Assert(!Directory.Exists(folder) && again.Read().Length==0,"Uninstall left registration or copy");
                    page.Window.Close();
                }
            } finally { Registry.CurrentUser.DeleteSubKeyTree(path,false); }
            Console.WriteLine("PASS WPF detection, simulated ASUS pair, selection, menu preview, persistence and managed file removal");
        }
        static void Assert(bool ok, string message) { if(!ok) throw new Exception(message); }
        static void Render(Settings page, int width, int height, string name)
        {
            var element=(FrameworkElement)page.Window.Content;
            ((System.Windows.Controls.Panel)element).Background=page.Window.Background;
            element.Measure(new Size(width,height));
            element.Arrange(new Rect(0,0,width,height));
            element.UpdateLayout();
            var bitmap = new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            bitmap.Render(element);
            var enc=new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bitmap));
            using(var output=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name+".png"))) enc.Save(output);
        }
    }
}
