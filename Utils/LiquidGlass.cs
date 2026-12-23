using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ETBTool.Utils
{
    /// <summary>使用 DWM Acrylic 让窗口后方显示模糊的桌面壁纸（液态玻璃）。</summary>
    public static class LiquidGlass
    {
        private const int WcaAccentPolicy = 19;
        private const int AccentDisabled = 0;
        private const int AccentAcrylicBlurBehind = 4;

        [StructLayout(LayoutKind.Sequential)]
        private struct AccentPolicy
        {
            public int AccentState;
            public int AccentFlags;
            public int GradientColor;
            public int AnimationId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WindowCompositionAttributeData
        {
            public int Attribute;
            public IntPtr Data;
            public int SizeOfData;
        }

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);

        [DllImport("user32.dll")]
        private static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

        /// <summary>用窗口区域裁剪四个角，避免无边框窗口露出直角/白边。</summary>
        public static void SetRoundedRegion(Window window, int radius)
        {
            try
            {
                var handle = new WindowInteropHelper(window).Handle;
                if (handle == IntPtr.Zero) return;
                // 必须使用物理像素；ActualWidth 是 DIP，在高 DPI 下会把窗口裁成左上角一块
                if (!GetWindowRect(handle, out var rect)) return;
                int w = rect.Right - rect.Left;
                int h = rect.Bottom - rect.Top;
                if (w <= 0 || h <= 0) return;
                var region = CreateRoundRectRgn(0, 0, w + 1, h + 1, radius * 2, radius * 2);
                if (region != IntPtr.Zero) SetWindowRgn(handle, region, true);
            }
            catch { }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Margins { public int Left, Right, Top, Bottom; }

        /// <summary>经典 Windows Acrylic：ACCENT_ENABLE_ACRYLICBLURBEHIND，实时模糊窗口后方桌面。</summary>
        public static bool EnableAcrylic(Window window, bool dark) => EnableAcrylic(window, dark, 0.4);

        /// <summary>开启 Win11 原生 DWM Acrylic；tintOpacity 0~1 控制色调透明度。</summary>
        public static bool EnableAcrylic(Window window, bool dark, double tintOpacity)
        {
            try
            {
                var handle = new WindowInteropHelper(window).Handle;
                if (handle == IntPtr.Zero) return false;
                byte alpha = (byte)Math.Clamp((int)(0x80 * Math.Clamp(tintOpacity, 0.0, 1.0)), 1, 0x80);
                // ABGR：alpha 在高位；中性黑/白，不产生紫/黄色调
                int gradient = dark
                    ? (alpha << 24) | (0x22 << 16) | (0x22 << 8) | 0x22
                    : (alpha << 24) | (0xFF << 16) | (0xFF << 8) | 0xFF;
                var policy = new AccentPolicy
                {
                    AccentState = 4, // ACCENT_ENABLE_ACRYLICBLURBEHIND
                    AccentFlags = 2,
                    GradientColor = gradient,
                    AnimationId = 0
                };
                int size = Marshal.SizeOf<AccentPolicy>();
                var ptr = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(policy, ptr, false);
                    var data = new WindowCompositionAttributeData { Attribute = WcaAccentPolicy, Data = ptr, SizeOfData = size };
                    int result = SetWindowCompositionAttribute(handle, ref data);
                    return result != 0;
                }
                finally { Marshal.FreeHGlobal(ptr); }
            }
            catch { return false; }
        }

        public static void DisableAcrylic(Window window)
        {
            try
            {
                var handle = new WindowInteropHelper(window).Handle;
                if (handle == IntPtr.Zero) return;
                var policy = new AccentPolicy { AccentState = 0 };
                int size = Marshal.SizeOf<AccentPolicy>();
                var ptr = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(policy, ptr, false);
                    var data = new WindowCompositionAttributeData { Attribute = WcaAccentPolicy, Data = ptr, SizeOfData = size };
                    SetWindowCompositionAttribute(handle, ref data);
                }
                finally { Marshal.FreeHGlobal(ptr); }
            }
            catch { }
        }

        public static void DisableSystemBackdrop(Window window)
        {
            try
            {
                if (Environment.OSVersion.Version.Build < 22621) return;
                var handle = new WindowInteropHelper(window).Handle;
                if (handle == IntPtr.Zero) return;
                int none = 1;
                DwmSetWindowAttribute(handle, 38, ref none, sizeof(int));
                var margins = new Margins { Left = 0, Right = 0, Top = 0, Bottom = 0 };
                DwmExtendFrameIntoClientArea(handle, ref margins);
            }
            catch { }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

        /// <summary>Windows 11：启用系统实时背景（Mica/Acrylic），随桌面背景变化。</summary>
        public static bool TryEnableSystemBackdrop(Window window)
        {
            try
            {
                if (Environment.OSVersion.Version.Build < 22621) return false;
                var handle = new WindowInteropHelper(window).Handle;
                if (handle == IntPtr.Zero) return false;
                const int backdropType = 38;
                int acrylic = 3;
                if (DwmSetWindowAttribute(handle, backdropType, ref acrylic, sizeof(int)) != 0) return false;
                var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                return DwmExtendFrameIntoClientArea(handle, ref margins) == 0;
            }
            catch { return false; }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        /// <summary>Windows 11：把无边框窗口的四个角真正裁成圆角。</summary>
        public static void EnableRoundedCorners(Window window)
        {
            try
            {
                var handle = new WindowInteropHelper(window).Handle;
                if (handle == IntPtr.Zero) return;
                const int cornerPreference = 33;
                int round = 2;
                DwmSetWindowAttribute(handle, cornerPreference, ref round, sizeof(int));
            }
            catch { }
        }

        [DllImport("user32.dll")]
        private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

        private static int Abgr(int a, int r, int g, int b) => (a << 24) | (b << 16) | (g << 8) | r;

        public static void Apply(Window window, bool enabled, bool dark)
        {
            try
            {
                var handle = new WindowInteropHelper(window).Handle;
                if (handle == IntPtr.Zero) return;
                var policy = new AccentPolicy
                {
                    AccentState = enabled ? AccentAcrylicBlurBehind : AccentDisabled,
                    AccentFlags = 2,
                    GradientColor = enabled
                        ? (dark ? Abgr(0x99, 10, 10, 18) : Abgr(0x88, 255, 255, 255))
                        : 0
                };
                int size = Marshal.SizeOf<AccentPolicy>();
                var ptr = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(policy, ptr, false);
                    var data = new WindowCompositionAttributeData
                    {
                        Attribute = WcaAccentPolicy,
                        Data = ptr,
                        SizeOfData = size
                    };
                    SetWindowCompositionAttribute(handle, ref data);
                }
                finally { Marshal.FreeHGlobal(ptr); }
            }
            catch { }
        }
    }
}
