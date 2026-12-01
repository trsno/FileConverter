// <copyright file="MainWindow.xaml.cs" company="AAllard">License: http://www.gnu.org/licenses/gpl.html GPL version 3.</copyright>

namespace FileConverter.Views
{
    using System;
    using System.Runtime.InteropServices;
    using System.Windows;
    using System.Windows.Interop;
    using System.Windows.Threading;

    using Wpf.Ui.Controls;

    /// <summary>
    /// Compact conversion window, docked in the bottom right corner of the work area of the monitor where the
    /// conversion was started (the monitor under the mouse, where Explorer's menu was).
    /// Its height follows the number of jobs, up to half of that work area; the list scrolls beyond that.
    /// </summary>
    public partial class MainWindow : FluentWindow
    {
        private const double MarginDip = 12;

        private IntPtr monitor;
        private bool isPositioning;

        public MainWindow()
        {
            this.InitializeComponent();

            this.SourceInitialized += this.MainWindow_SourceInitialized;
            // SizeChanged is raised before the native window has its new size: re-anchor once layout is done.
            this.SizeChanged += (sender, args) => this.Dispatcher.BeginInvoke(new Action(this.DockToCorner), DispatcherPriority.Loaded);
            this.DpiChanged += (sender, args) => this.Dispatcher.BeginInvoke(new Action(this.DockToCorner), DispatcherPriority.Loaded);
        }

        private void MainWindow_SourceInitialized(object sender, EventArgs e)
        {
            this.monitor = FindTargetMonitor();
            this.DockToCorner();
        }

        /// <summary>
        /// The monitor under the mouse cursor. FILECONVERTER_WINDOW_POINT="x,y" (physical pixels) overrides it, for tests.
        /// </summary>
        private static IntPtr FindTargetMonitor()
        {
            POINT point;
            string overridePoint = Environment.GetEnvironmentVariable("FILECONVERTER_WINDOW_POINT");
            string[] parts = overridePoint?.Split(',');
            if (parts?.Length == 2 && int.TryParse(parts[0], out int x) && int.TryParse(parts[1], out int y))
            {
                point = new POINT { X = x, Y = y };
            }
            else if (!GetCursorPos(out point))
            {
                point = default;
            }

            return MonitorFromPoint(point, MonitorDefaultToNearest);
        }

        private void DockToCorner()
        {
            if (this.isPositioning || this.monitor == IntPtr.Zero)
            {
                return;
            }

            IntPtr handle = new WindowInteropHelper(this).Handle;
            var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
            if (handle == IntPtr.Zero || !GetMonitorInfo(this.monitor, ref info) || !GetWindowRect(handle, out RECT window))
            {
                return;
            }

            if (GetDpiForMonitor(this.monitor, 0, out uint dpiX, out uint dpiY) != 0 || dpiY == 0)
            {
                dpiY = 96;
            }

            double scale = dpiY / 96.0;
            RECT work = info.Work;
            int margin = (int)Math.Round(MarginDip * scale);

            this.isPositioning = true;
            try
            {
                // Half of the work area, in the window's DIPs (the window is on that monitor, so it uses its DPI).
                double maxHeight = Math.Floor((work.Bottom - work.Top) / 2.0 / scale);
                if (Math.Abs(this.MaxHeight - maxHeight) > 0.5)
                {
                    this.MaxHeight = maxHeight;
                }

                int width = window.Right - window.Left;
                int height = window.Bottom - window.Top;
                int left = work.Right - width - margin;
                int top = work.Bottom - height - margin;
                if (left != window.Left || top != window.Top)
                {
                    SetWindowPos(handle, IntPtr.Zero, left, top, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
                }
            }
            finally
            {
                this.isPositioning = false;
            }
        }

        private const uint MonitorDefaultToNearest = 2;
        private const uint SwpNoSize = 0x0001;
        private const uint SwpNoZOrder = 0x0004;
        private const uint SwpNoActivate = 0x0010;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int Size;
            public RECT Monitor;
            public RECT Work;
            public uint Flags;
        }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT point);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(POINT point, uint flags);

        [DllImport("user32.dll")]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out RECT rect);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);
    }
}
