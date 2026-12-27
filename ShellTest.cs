using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace ResolutionMenu
{
    internal static class ShellTest
    {
        [StructLayout(LayoutKind.Sequential)]
        struct DefMenu
        {
            internal IntPtr Window, Callback, Pidl, Folder;
            internal uint Count;
            internal IntPtr Items, Association;
            internal uint KeyCount;
            internal IntPtr Keys;
        }
        [ComImport,Guid("000214f4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMenu
        {
            [PreserveSig] int QueryContextMenu(IntPtr menu,uint position,uint first,uint last,uint flags);
            [PreserveSig] int InvokeCommand(IntPtr info);
            [PreserveSig] int GetCommandString(UIntPtr id,uint type,IntPtr res,IntPtr name,uint max);
            [PreserveSig] int HandleMenuMsg(uint msg,IntPtr wp,IntPtr lp);
        }
        [DllImport("shell32.dll")] static extern int SHGetDesktopFolder(out IntPtr folder);
        [DllImport("shell32.dll")] static extern int SHCreateDefaultContextMenu(ref DefMenu info, ref Guid id, out IMenu obj);
        [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr m);
        [DllImport("user32.dll")] static extern int GetMenuItemCount(IntPtr m);
        [DllImport("user32.dll")] static extern IntPtr GetSubMenu(IntPtr m,int i);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetMenuString(IntPtr m,int index,StringBuilder s,int length,uint flags);

        static string Item(IntPtr m,int i)
        {
            var text = new StringBuilder(128);
            GetMenuString(m, i, text, text.Capacity, 0x400);
            return text.ToString().Replace("&", "");
        }
        // Let Windows parse a private, volatile class key. Never register with Explorer or invoke a verb.
        internal static void Check(RegistryKey root,string[] sizes)
        {
            var className=root.Name.Substring(@"HKEY_CURRENT_USER\Software\Classes\".Length) + @"\Software\Classes\DesktopBackground";
            // Supply the desktop folder itself as the target. No user file is selected.
            Probe(className, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), sizes);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern int SHParseDisplayName(string name,IntPtr bind,out IntPtr item,uint attributes,IntPtr outAttrs);
        static void Probe(string className,string desktop,string[] sizes) {
            using (var key = Registry.ClassesRoot.OpenSubKey(className)) {
                var d=new DefMenu();
                var id=typeof(IMenu).GUID;
                d.Keys=Marshal.AllocCoTaskMem(IntPtr.Size);
                d.KeyCount=1;
                var menu=CreatePopupMenu();
                IMenu obj=null;
                try {
                    Marshal.WriteIntPtr(d.Keys,key.Handle.DangerousGetHandle());
                    Marshal.ThrowExceptionForHR(SHGetDesktopFolder(out d.Folder));
                    IntPtr item;
                    Marshal.ThrowExceptionForHR(SHParseDisplayName(desktop, IntPtr.Zero, out item, 0, IntPtr.Zero));
                    d.Items=Marshal.AllocCoTaskMem(IntPtr.Size);
                    Marshal.WriteIntPtr(d.Items,item);
                    d.Count=1;
                    Marshal.ThrowExceptionForHR(SHCreateDefaultContextMenu(ref d,ref id,out obj));
                    Marshal.ThrowExceptionForHR(obj.QueryContextMenu(menu,0,1,0x7fff,0x1000));
                    var labels=new List<string>();
                    for(int i=0;i<GetMenuItemCount(menu);i++){

                        if(Item(menu,i)!="切换分辨率") continue;
                        var sub=GetSubMenu(menu,i);
                        if(GetMenuItemCount(sub)<=1) {
                            Marshal.ThrowExceptionForHR(obj.HandleMenuMsg(0x117, sub, new IntPtr(i)));
                            sub=GetSubMenu(menu,i);
                        }
                        for(int j=0;j<GetMenuItemCount(sub);j++) labels.Add(Item(sub,j));
                    }
                    var expected=sizes.Select(v=>v.Replace("x"," × ")).Concat(new[]{"恢复日常分辨率","管理分辨率…"});
                    if(!labels.Where(v=>v.Length!=0).SequenceEqual(expected))
                        throw new Exception("Native cascade mismatch, parents="+GetMenuItemCount(menu)+" children="+labels.Count+" labels="+string.Join("|",labels));
                    Console.WriteLine("PASS Windows Shell parsed the isolated desktop submenu with {0} resolutions and two actions",sizes.Length);
                } finally {
                    if(menu!=IntPtr.Zero) DestroyMenu(menu);
                    if(obj!=null) Marshal.FinalReleaseComObject(obj);
                    if(d.Folder!=IntPtr.Zero) Marshal.Release(d.Folder);
                    if(d.Items!=IntPtr.Zero){Marshal.FreeCoTaskMem(Marshal.ReadIntPtr(d.Items));Marshal.FreeCoTaskMem(d.Items);}
                    Marshal.FreeCoTaskMem(d.Keys);
                    GC.KeepAlive(key);
                }
            }
        }
    }
}