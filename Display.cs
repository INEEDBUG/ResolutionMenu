using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace ResolutionMenu
{
    internal sealed class Mode
    {
        public string Device { get; private set; }
        public int Width { get; private set; }
        public int Height { get; private set; }
        public int Hz { get; private set; }

        internal Display.DeviceMode? Snapshot { get; private set; }

        public Mode(string device, int width, int height, int hz)
        {
            Device = device;
            Width = width;
            Height = height;
            Hz = hz;
        }

        internal Mode(string device, Display.DeviceMode snapshot)
            : this(device, snapshot.Width, snapshot.Height, Display.RefreshRate(snapshot.Frequency))
        {
            Snapshot = snapshot;
        }
    }

    internal static class Display
    {
        private const uint AttachedToDesktop = 0x1;
        private const uint PrimaryDevice = 0x4;
        private const int CurrentSettings = -1;
        private const uint TestMode = 0x2;
        private const uint Interlaced = 0x2;
        private const uint WidthField = 0x80000;
        private const uint HeightField = 0x100000;
        private const uint FlagsField = 0x200000;
        private const uint FrequencyField = 0x400000;

        public static Mode Current()
        {
            string device = FindPrimaryDevice();
            return new Mode(device, ReadCurrent(device));
        }

        public static List<Mode> Available(List<Mode> dailyModes = null)
        {
            string device = FindPrimaryDevice();
            DeviceMode current = ReadCurrent(device);
            var available = new List<Mode> { new Mode(device, current) };
            int currentHz = RefreshRate(current.Frequency);

            var compatible = CompatibleModes(device, current).ToList();
            // Daily mode keeps its explicit rate. The chosen pair is tested again on save and restore.
            if (dailyModes != null) dailyModes.AddRange(compatible.Select(m => new Mode(device, m.Width, m.Height, RefreshRate(m.Frequency)))
                .Concat(available).GroupBy(m => new { m.Width, m.Height, m.Hz }).Select(g => g.First())
                .OrderByDescending(m => m.Width).ThenByDescending(m => m.Height).ThenByDescending(m => m.Hz));

            foreach (var resolution in compatible.GroupBy(mode => new { mode.Width, mode.Height }))
            {
                if (resolution.Key.Width == current.Width && resolution.Key.Height == current.Height)
                    continue;

                // Prefer the current refresh rate, then the closest explicit rate, with a higher rate winning ties.
                var candidates = resolution.OrderBy(mode => RefreshDistance(currentHz, RefreshRate(mode.Frequency)))
                    .ThenByDescending(mode => RefreshRate(mode.Frequency))
                    .ThenBy(mode => IsInterlaced(mode) != IsInterlaced(current));

                foreach (DeviceMode candidate in candidates)
                {
                    if (Change(device, candidate, TestMode) != 0)
                        continue;

                    available.Add(new Mode(device, candidate.Width, candidate.Height, RefreshRate(candidate.Frequency)));
                    break;
                }
            }

            return available.OrderByDescending(mode => mode.Width).ThenByDescending(mode => mode.Height).ToList();
        }

        public static void Validate(Mode target)
        {
            DeviceMode current;
            FindValidatedMode(target, out current);
        }

        public static void Apply(Mode target)
        {
            DeviceMode current;
            DeviceMode requested = FindValidatedMode(target, out current);
            if (!SameDevice(target.Device, FindPrimaryDevice()) ||
                !SameMode(current, ReadCurrent(target.Device)))
                throw new InvalidOperationException("主屏设置已变化，请重新选择分辨率。");

            if (SameMode(current, requested))
                return;

            CheckResult(Change(target.Device, requested, 0), "切换分辨率");

            if (!SameDevice(target.Device, FindPrimaryDevice()))
                throw new InvalidOperationException("切换后主屏设备已变化。");

            DeviceMode actual = ReadCurrent(target.Device);
            if (!SameMode(requested, actual) ||
                current.PositionX != actual.PositionX ||
                current.PositionY != actual.PositionY)
                throw new InvalidOperationException("切换后读回的主屏模式与预期不一致。");
        }

        private static DeviceMode FindValidatedMode(Mode target, out DeviceMode current)
        {
            if (target == null || target.Width <= 0 || target.Height <= 0 || target.Hz < 0)
                throw new ArgumentException("分辨率或刷新率无效。", "target");

            string device = FindPrimaryDevice();
            if (!SameDevice(target.Device, device))
                throw new InvalidOperationException("目标设备已不是当前主屏，请重新选择分辨率。");

            current = ReadCurrent(device);
            if (target.Snapshot.HasValue)
            {
                DeviceMode snapshot = target.Snapshot.Value;
                if (snapshot.BitsPerPixel != current.BitsPerPixel || snapshot.Orientation != current.Orientation)
                    throw new InvalidOperationException("主屏的色深或方向已变化，无法使用此前记录的模式。");

                CheckResult(Change(device, snapshot, TestMode), "验证记录的主屏模式");
                return snapshot;
            }

            int targetHz = RefreshRate(target.Hz);
            bool currentInterlaced = IsInterlaced(current);
            DeviceMode? matched = null;
            int result = -2;
            var candidates = CompatibleModes(device, current).Where(mode =>
                mode.Width == target.Width && mode.Height == target.Height && RefreshRate(mode.Frequency) == targetHz)
                .OrderBy(mode => IsInterlaced(mode) != currentInterlaced);
            foreach (DeviceMode candidate in candidates)
            {
                matched = candidate;
                result = Change(device, candidate, TestMode);
                if (result == 0)
                    return candidate;
            }

            if (!matched.HasValue)
                throw new InvalidOperationException("主屏当前未提供这个分辨率和刷新率。");

            CheckResult(result, "验证分辨率");
            throw new InvalidOperationException("未找到可用的主屏模式。");
        }

        private static IEnumerable<DeviceMode> CompatibleModes(string device, DeviceMode current)
        {
            var seen = new HashSet<Tuple<int, int, int, bool>>();
            for (int index = 0; ; index++)
            {
                DeviceMode mode = NewDeviceMode();
                // Zero flags select modes compatible with the active monitor and its current orientation.
                if (!EnumDisplaySettingsExW(device, index, ref mode, 0))
                    yield break;

                bool interlaced = IsInterlaced(mode);
                if (mode.Width > 0 && mode.Height > 0 && mode.BitsPerPixel == current.BitsPerPixel &&
                    mode.Orientation == current.Orientation && (IsInterlaced(current) || !interlaced) &&
                    seen.Add(Tuple.Create(mode.Width, mode.Height, RefreshRate(mode.Frequency), interlaced)))
                    yield return mode;
            }
        }

        private static DeviceMode ReadCurrent(string device)
        {
            DeviceMode mode = NewDeviceMode();
            if (!EnumDisplaySettingsExW(device, CurrentSettings, ref mode, 0) ||
                mode.Width <= 0 || mode.Height <= 0 || mode.BitsPerPixel <= 0)
                throw new InvalidOperationException("无法读取当前主屏的显示模式。");

            return mode;
        }

        private static string FindPrimaryDevice()
        {
            for (uint index = 0; ; index++)
            {
                var device = new DisplayDevice { Size = Marshal.SizeOf(typeof(DisplayDevice)) };
                if (!EnumDisplayDevicesW(null, index, ref device, 0))
                    throw new InvalidOperationException("找不到已连接到桌面的主屏显示设备。");

                const uint expected = PrimaryDevice | AttachedToDesktop;
                if ((device.StateFlags & expected) == expected && !string.IsNullOrEmpty(device.Name))
                    return device.Name;
            }
        }

        private static DeviceMode NewDeviceMode()
        {
            return new DeviceMode { Size = (ushort)Marshal.SizeOf(typeof(DeviceMode)) };
        }

        private static int Change(string device, DeviceMode mode, uint flags)
        {
            // Limit the request to the enumerated resolution, refresh rate and scan mode.
            // Position, orientation, color depth, scaling and registry settings are outside this request.
            mode.Fields = WidthField | HeightField | (mode.Fields & (FlagsField | FrequencyField));
            mode.DriverExtra = 0;
            return ChangeDisplaySettingsExW(device, ref mode, IntPtr.Zero, flags, IntPtr.Zero);
        }

        private static bool SameDevice(string first, string second)
        {
            return string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
        }

        private static bool SameMode(DeviceMode first, DeviceMode second)
        {
            return first.Width == second.Width && first.Height == second.Height &&
                   first.BitsPerPixel == second.BitsPerPixel && first.Orientation == second.Orientation &&
                   RefreshRate(first.Frequency) == RefreshRate(second.Frequency) &&
                   IsInterlaced(first) == IsInterlaced(second);
        }

        private static bool IsInterlaced(DeviceMode mode)
        {
            return (mode.Fields & FlagsField) != 0 && (mode.DisplayFlags & Interlaced) != 0;
        }

        internal static int RefreshRate(int frequency)
        {
            return frequency > 1 ? frequency : 0;
        }

        private static int RefreshDistance(int current, int candidate)
        {
            if (current == candidate)
                return 0;
            if (candidate == 0)
                return int.MaxValue;
            return current == 0 ? 1 : Math.Abs(current - candidate);
        }

        private static void CheckResult(int result, string operation)
        {
            switch (result)
            {
                case 0: return;
                case 1: throw new InvalidOperationException(operation + "需要重启系统。");
                case -1: throw new InvalidOperationException(operation + "时显示驱动返回失败。");
                case -2: throw new InvalidOperationException(operation + "时显示驱动报告该模式不受支持。");
                case -3: throw new InvalidOperationException(operation + "时系统报告无法保存显示设置。");
                case -4: throw new InvalidOperationException(operation + "时系统拒绝了操作标志。");
                case -5: throw new InvalidOperationException(operation + "时系统拒绝了显示模式参数。");
                case -6: throw new InvalidOperationException(operation + "受到当前双显示模式限制。");
                default: throw new InvalidOperationException(operation + "失败，系统返回代码 " + result + "。");
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DisplayDevice
        {
            public int Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Description;
            public uint StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Key;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct DeviceMode
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string Name;
            public ushort SpecVersion;
            public ushort DriverVersion;
            public ushort Size;
            public ushort DriverExtra;
            public uint Fields;
            public int PositionX;
            public int PositionY;
            public uint Orientation;
            public uint FixedOutput;
            public short Color;
            public short Duplex;
            public short YResolution;
            public short TTOption;
            public short Collate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string FormName;
            public ushort LogPixels;
            public int BitsPerPixel;
            public int Width;
            public int Height;
            public uint DisplayFlags;
            public int Frequency;
            public uint IcmMethod;
            public uint IcmIntent;
            public uint MediaType;
            public uint DitherType;
            public uint Reserved1;
            public uint Reserved2;
            public uint PanningWidth;
            public uint PanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumDisplayDevicesW(string device, uint index, ref DisplayDevice result, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumDisplaySettingsExW(string device, int index, ref DeviceMode mode, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int ChangeDisplaySettingsExW(string device, ref DeviceMode mode, IntPtr window, uint flags, IntPtr parameters);
    }
}
