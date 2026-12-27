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
                    Render(page, 794, 571, "live");
                    page.Render(current, modes, new string[0], null);
                    var items = (StackPanel)page.Window.FindName("Modes");
                    var menu = (StackPanel)page.Window.FindName("Preview");
                    Assert(page.Selected().SequenceEqual(new[]{"1920x1080","1568x1080"}) && menu.Children.Count==2,"Game pair");
                    classic.IsChecked=true;
                    Render(page, 794, 571, "sample");
                    foreach (CheckBox row in items.Children) row.IsChecked=false;
                    Assert(!((Button)page.Window.FindName("Save")).IsEnabled && page.Selected().Length==0,"Block empty save");
                    foreach (CheckBox row in items.Children) row.IsChecked=true;
                    Assert(menu.Children.Count==modes.Count,"Preview sync");
                    Render(page, 620, 365, "compact");
                    copy.Save(store, new[]{"1920x1080","1568x1080"}, current, classic.IsChecked==true);
                    var reloaded=new Settings(new MenuStore(root),copy);
                    reloaded.Load();
                    Assert(((CheckBox)reloaded.Window.FindName("Classic")).IsChecked==true,"Classic menu stays checked");
                    reloaded.Render(current,modes,store.Read(),null);
                    Render(reloaded,794,571,"configured");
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