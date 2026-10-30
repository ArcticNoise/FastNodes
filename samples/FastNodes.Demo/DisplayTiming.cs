using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace FastNodes.Demo
{
    /// <summary>
    /// Read-only display diagnostics for the scenario: each monitor's mode and refresh rate, the monitor that holds the window,
    /// DWM composition timing, and thread cycle counters. Diagnosis only; nothing here changes how the editor renders.
    /// </summary>
    internal static class DisplayTiming
    {
        /// <summary>One line per monitor: device, bounds, refresh rate, bits, effective DPI, primary, and whether it holds the window.</summary>
        public static List<string> Monitors(IntPtr hwnd)
        {
            var lines = new List<string>();
            IntPtr windowMonitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
            int index = 0;
            MonitorEnumProc proc = (IntPtr monitor, IntPtr dc, ref NativeRect rect, IntPtr data) =>
            {
                var info = new MonitorInfoEx { Size = Marshal.SizeOf<MonitorInfoEx>() };
                if (!GetMonitorInfo(monitor, ref info)) { lines.Add(ScenarioReport.Line($"MONITOR #{index++} info unavailable")); return true; }
                var mode = new DevMode { dmSize = (ushort)Marshal.SizeOf<DevMode>() };
                bool hasMode = EnumDisplaySettings(info.Device, EnumCurrentSettings, ref mode);
                uint dpiX = 0, dpiY = 0;
                bool hasDpi = GetDpiForMonitor(monitor, 0, out dpiX, out dpiY) == 0;
                var b = info.Monitor;
                string hz = hasMode ? ScenarioReport.I(mode.dmDisplayFrequency) : "?";
                string res = hasMode ? ScenarioReport.Line($"{mode.dmPelsWidth}x{mode.dmPelsHeight}x{mode.dmBitsPerPel}") : "?";
                string dpi = hasDpi ? ScenarioReport.I(dpiX) : "?";
                string primary = (info.Flags & MonitorInfoPrimary) != 0 ? "yes" : "no";
                string window = monitor == windowMonitor ? "yes" : "no";
                lines.Add(ScenarioReport.Line(
                    $"MONITOR #{index++} device={info.Device} bounds={b.Left},{b.Top},{b.Right - b.Left}x{b.Bottom - b.Top} hz={hz} mode={res} dpi={dpi} primary={primary} window={window}"));
                return true;
            };
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, proc, IntPtr.Zero);
            GC.KeepAlive(proc);
            if (Dwm(out var t))
                lines.Add(ScenarioReport.Line(
                    $"DWM refresh={t.RateRefreshNum}/{t.RateRefreshDen} period={PeriodMs(t):F3}ms compose={t.RateComposeNum}/{t.RateComposeDen} struct={Marshal.SizeOf<DwmTimingInfo>()}B"));
            else lines.Add(ScenarioReport.Line($"DWM timing unavailable struct={Marshal.SizeOf<DwmTimingInfo>()}B"));
            return lines;
        }

        /// <summary>DWM composition timing for the desktop (hwnd must be null on Windows 8.1 and later).</summary>
        public static bool Dwm(out DwmTimingInfo info)
        {
            info = new DwmTimingInfo { Size = (uint)Marshal.SizeOf<DwmTimingInfo>() };
            try { return DwmGetCompositionTimingInfo(IntPtr.Zero, ref info) == 0; }
            catch (DllNotFoundException) { return false; }
            catch (EntryPointNotFoundException) { return false; }
        }

        public static double PeriodMs(in DwmTimingInfo t) => QpcToMs((long)t.QpcRefreshPeriod);

        public static double QpcToMs(long qpc) => qpc * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

        /// <summary>CPU cycles the calling thread has used. Exact, unlike GetThreadTimes, which counts in scheduler ticks.</summary>
        public static ulong ThreadCycles() => QueryThreadCycleTime(GetCurrentThread(), out ulong c) ? c : 0;

        public static ulong ProcessCycles() => QueryProcessCycleTime(GetCurrentProcess(), out ulong c) ? c : 0;

        /// <summary>DWM_TIMING_INFO, which dwmapi.h packs to 1 byte (292 bytes).</summary>
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct DwmTimingInfo
        {
            public uint Size;
            public uint RateRefreshNum, RateRefreshDen;
            public ulong QpcRefreshPeriod;
            public uint RateComposeNum, RateComposeDen;
            public ulong QpcVBlank;
            public ulong CRefresh;
            public uint CDXRefresh;
            public ulong QpcCompose;
            public ulong CFrame;
            public uint CDXPresent;
            public ulong CRefreshFrame;
            public ulong CFrameSubmitted;
            public uint CDXPresentSubmitted;
            public ulong CFrameConfirmed;
            public uint CDXPresentConfirmed;
            public ulong CRefreshConfirmed;
            public uint CDXRefreshConfirmed;
            public ulong CFramesLate;
            public uint CFramesOutstanding;
            public ulong CFrameDisplayed;
            public ulong QpcFrameDisplayed;
            public ulong CRefreshFrameDisplayed;
            public ulong CFrameComplete;
            public ulong QpcFrameComplete;
            public ulong CFramePending;
            public ulong QpcFramePending;
            public ulong CFramesDisplayed;
            public ulong CFramesComplete;
            public ulong CFramesPending;
            public ulong CFramesAvailable;
            public ulong CFramesDropped;
            public ulong CFramesMissed;
            public ulong CRefreshNextDisplayed;
            public ulong CRefreshNextPresented;
            public ulong CRefreshesDisplayed;
            public ulong CRefreshesPresented;
            public ulong CRefreshStarted;
            public ulong CPixelsReceived;
            public ulong CPixelsDrawn;
            public ulong CBuffersEmpty;
        }

        private const uint MonitorDefaultToNearest = 2;
        private const uint MonitorInfoPrimary = 1;
        private const int EnumCurrentSettings = -1;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MonitorInfoEx
        {
            public int Size;
            public NativeRect Monitor;
            public NativeRect Work;
            public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DevMode
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public ushort dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public uint dmFields;
            public int dmPositionX, dmPositionY;
            public uint dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public ushort dmLogPixels;
            public uint dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public uint dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr dc, ref NativeRect rect, IntPtr data);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorEnumProc proc, IntPtr data);

        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfoEx info);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplaySettingsW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumDisplaySettings(string device, int mode, ref DevMode devMode);

        [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

        [DllImport("dwmapi.dll")] private static extern int DwmGetCompositionTimingInfo(IntPtr hwnd, ref DwmTimingInfo info);

        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();

        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool QueryProcessCycleTime(IntPtr process, out ulong cycles);
    }
}
