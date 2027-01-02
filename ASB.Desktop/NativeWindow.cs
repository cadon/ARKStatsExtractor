using System;
using System.Runtime.InteropServices;
using ASB.Application;

namespace ASB.Desktop
{
    /// <summary>
    /// Functions of Windows that WPF doesn't provide.
    /// </summary>
    internal static class NativeWindow
    {
        private const int UseImmersiveDarkMode = 20;
        private const uint FlashTaskbarUntilForeground = 0x2 | 0xC;

        [StructLayout(LayoutKind.Sequential)]
        private struct FlashInfo
        {
            public uint Size;
            public IntPtr Window;
            public uint Flags;
            public uint Count;
            public uint Timeout;
        }

        public static void SetDarkTitleBar(IntPtr window, bool dark)
        {
            if (window == IntPtr.Zero) return;
            var value = dark ? 1 : 0;
            // older versions of Windows 10 return an error, the title bar stays light
            _ = DwmSetWindowAttribute(window, UseImmersiveDarkMode, ref value, sizeof(int));
        }

        public static void FlashTaskbar(IntPtr window)
        {
            if (window == IntPtr.Zero) return;
            var info = new FlashInfo { Size = (uint)Marshal.SizeOf<FlashInfo>(), Window = window, Flags = FlashTaskbarUntilForeground, Count = uint.MaxValue };
            FlashWindowEx(ref info);
        }

        #region Window of the game

        private const int ExtendedStyle = -20;
        private const int TransparentForMouse = 0x20;
        private const int NeverActive = 0x08000000;
        private const int HiddenFromTaskSwitcher = 0x80;
        private const int Restore = 9;
        private const uint KeepOrderWithoutActivation = 0x4 | 0x10;
        private const uint CopySource = 0x00CC0020;

        [StructLayout(LayoutKind.Sequential)]
        private struct Area
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapHeader
        {
            public int Size, Width, Height;
            public short Planes, BitCount;
            public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ColorsUsed, ColorsImportant;
        }

        public static void LetMouseThrough(IntPtr window) =>
            _ = SetWindowLong(window, ExtendedStyle, GetWindowLong(window, ExtendedStyle) | TransparentForMouse | NeverActive | HiddenFromTaskSwitcher);

        public static void Activate(IntPtr window)
        {
            if (IsIconic(window)) ShowWindow(window, Restore);
            SetForegroundWindow(window);
        }

        /// <param name="area">Pixels of the screen, independent of its scaling.</param>
        public static void Move(IntPtr window, System.Windows.Int32Rect area) => SetWindowPos(window, IntPtr.Zero, area.X, area.Y, area.Width, area.Height, KeepOrderWithoutActivation);

        /// <summary>
        /// Position without border and title bar.
        /// </summary>
        public static System.Windows.Int32Rect ClientAreaOf(IntPtr window)
        {
            var corner = default(System.Drawing.Point);
            if (IsIconic(window) || !GetClientRect(window, out var area) || !ClientToScreen(window, ref corner)) return default;
            return new System.Windows.Int32Rect(corner.X, corner.Y, Math.Max(0, area.Right), Math.Max(0, area.Bottom));
        }

        /// <returns>Null if the window is not visible.</returns>
        public static ScreenImage Capture(IntPtr window)
        {
            var area = ClientAreaOf(window);
            if (!area.HasArea) return null;
            var screen = GetDC(IntPtr.Zero);
            var memory = CreateCompatibleDC(screen);
            var bitmap = CreateCompatibleBitmap(screen, area.Width, area.Height);
            var before = SelectObject(memory, bitmap);
            try
            {
                if (!BitBlt(memory, 0, 0, area.Width, area.Height, screen, area.X, area.Y, CopySource)) return null;
                SelectObject(memory, before);
                // negative height: the first line is at the top
                var header = new BitmapHeader { Size = Marshal.SizeOf<BitmapHeader>(), Width = area.Width, Height = -area.Height, Planes = 1, BitCount = 32 };
                var pixels = new byte[area.Width * area.Height * 4];
                return GetDIBits(memory, bitmap, 0, (uint)area.Height, pixels, ref header, 0) == 0 ? null : new ScreenImage(area.Width, area.Height, pixels);
            }
            finally
            {
                SelectObject(memory, before);
                DeleteObject(bitmap);
                DeleteDC(memory);
                _ = ReleaseDC(IntPtr.Zero, screen);
            }
        }

        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out Area area);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window, ref System.Drawing.Point point);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window, int index, int value);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr context);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr context);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr context, int width, int height);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr context, IntPtr item);
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr target, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, uint operation);
        [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr context, IntPtr bitmap, uint start, uint lines, byte[] pixels, ref BitmapHeader header, uint usage);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr context);

        #endregion

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FlashWindowEx(ref FlashInfo info);
    }
}
