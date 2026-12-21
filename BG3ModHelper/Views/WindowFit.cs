using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace BG3ModHelper.Views;

/// <summary>
/// Keeps a dialog inside the work area of the monitor it is on.
/// SystemParameters.WorkArea only describes the primary monitor, and CenterOwner can push a
/// tall window past the top or bottom edge. This caps the window's height to its own monitor
/// (so a ScrollViewer inside takes over) and moves it back on-screen. The cap is re-applied
/// when the window is dragged to another monitor or its DPI changes, and the window is nudged
/// back on-screen when a drag ends.
/// </summary>
public static class WindowFit
{
    private const uint   MONITOR_DEFAULTTONEAREST = 2;
    private const int    WM_EXITSIZEMOVE          = 0x0232;
    private const double EdgeMargin               = 10;
    private const double MinCap                   = 200;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int  cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO mi);

    /// <summary>Call once after InitializeComponent; fits the window when shown and when moved.</summary>
    public static void Attach(Window window) => _ = new Fitter(window);

    /// <summary>Per-window state: which monitor it is on and whether it was shrunk to fit.</summary>
    private sealed class Fitter
    {
        private readonly Window        _window;
        private readonly SizeToContent _originalSizeToContent;
        private IntPtr          _monitor;
        private bool            _shrunk;   // true when a fixed Height was forced to fit the monitor
        private HwndSource?     _source;
        private HwndSourceHook? _hook;

        public Fitter(Window window)
        {
            _window                = window;
            _originalSizeToContent = window.SizeToContent;

            window.SourceInitialized += OnSourceInitialized;
            window.Loaded            += OnLoaded;
            window.LocationChanged   += OnLocationChanged;
            window.DpiChanged        += OnDpiChanged;
            window.Closed            += OnClosed;
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            _monitor = GetMonitor();
            Fit();

            // A drag or resize just finished: make sure the window is fully on-screen.
            _source = PresentationSource.FromVisual(_window) as HwndSource;
            _hook   = (IntPtr _, int msg, IntPtr _, IntPtr _, ref bool _) =>
            {
                if (msg == WM_EXITSIZEMOVE) KeepOnScreen();
                return IntPtr.Zero;
            };
            _source?.AddHook(_hook);
        }

        private void OnLoaded(object? sender, RoutedEventArgs e)
        {
            Fit();
            KeepOnScreen();
        }

        // Fires continuously while dragging — only act when the window crosses onto another
        // monitor, so the scrollbar appears right away instead of after the next resize.
        private void OnLocationChanged(object? sender, EventArgs e)
        {
            var monitor = GetMonitor();
            if (monitor == IntPtr.Zero || monitor == _monitor) return;
            _monitor = monitor;
            Fit();
        }

        // Monitors with different scaling change the DIP size of the work area.
        private void OnDpiChanged(object? sender, DpiChangedEventArgs e) => Fit();

        private void OnClosed(object? sender, EventArgs e)
        {
            _window.SourceInitialized -= OnSourceInitialized;
            _window.Loaded            -= OnLoaded;
            _window.LocationChanged   -= OnLocationChanged;
            _window.DpiChanged        -= OnDpiChanged;
            _window.Closed            -= OnClosed;
            if (_source != null && _hook != null) _source.RemoveHook(_hook);
        }

        private IntPtr GetMonitor()
        {
            var hwnd = new WindowInteropHelper(_window).Handle;
            return hwnd == IntPtr.Zero ? IntPtr.Zero : MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        }

        private Rect GetWorkAreaDip()
        {
            var hwnd   = new WindowInteropHelper(_window).Handle;
            var source = PresentationSource.FromVisual(_window);
            var mi     = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (hwnd == IntPtr.Zero ||
                source?.CompositionTarget == null ||
                !GetMonitorInfo(MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST), ref mi))
                return SystemParameters.WorkArea;

            // Monitor info is in physical pixels — convert to this window's device-independent units.
            var toDip       = source.CompositionTarget.TransformFromDevice;
            var topLeft     = toDip.Transform(new Point(mi.rcWork.Left,  mi.rcWork.Top));
            var bottomRight = toDip.Transform(new Point(mi.rcWork.Right, mi.rcWork.Bottom));
            return new Rect(topLeft, bottomRight);
        }

        /// <summary>
        /// Caps the window to the current monitor. Too tall → fixed height, so the inner
        /// ScrollViewer gets the smaller viewport and shows its scrollbar. Moved to a taller
        /// monitor after being shrunk → content-sized again so it can grow back.
        /// </summary>
        private void Fit()
        {
            var cap = Math.Max(MinCap, GetWorkAreaDip().Height - 2 * EdgeMargin);
            _window.MaxHeight = cap;

            if (_window.ActualHeight > cap + 0.5)
            {
                _window.SizeToContent = SizeToContent.Manual;
                _window.Height        = cap;
                _shrunk               = true;
            }
            else if (_shrunk && _originalSizeToContent != SizeToContent.Manual)
            {
                _window.SizeToContent = _originalSizeToContent;
                _shrunk               = false;
            }
        }

        private void KeepOnScreen()
        {
            var work = GetWorkAreaDip();

            if (_window.Top + _window.ActualHeight > work.Bottom - EdgeMargin)
                _window.Top = work.Bottom - EdgeMargin - _window.ActualHeight;
            if (_window.Top < work.Top + EdgeMargin)
                _window.Top = work.Top + EdgeMargin;
            if (_window.Left + _window.ActualWidth > work.Right)
                _window.Left = Math.Max(work.Left, work.Right - _window.ActualWidth);
            if (_window.Left < work.Left)
                _window.Left = work.Left;
        }
    }
}
