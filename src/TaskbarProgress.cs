using System.Runtime.InteropServices;

namespace v1ab.src
{
    public enum TaskbarState
    {
        NoProgress = 0,
        Indeterminate = 1,
        Normal = 2,
        Error = 4,
        Paused = 8
    }

    public static class TaskbarProgress
    {
        [DllImport("kernel32.dll")]
        private static extern IntPtr GetConsoleWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

        private const uint _GA_ROOTOWNER = 3;

        [ComImport]
        [Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ITaskbarList3
        {
            // ITaskbarList
            [PreserveSig] void HrInit();
            [PreserveSig] void AddTab(IntPtr hwnd);
            [PreserveSig] void DeleteTab(IntPtr hwnd);
            [PreserveSig] void ActivateTab(IntPtr hwnd);
            [PreserveSig] void SetActiveAlt(IntPtr hwnd);

            // ITaskbarList2
            [PreserveSig] void MarkFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool fFullscreen);

            // ITaskbarList3
            [PreserveSig] void SetProgressValue(IntPtr hwnd, ulong ullCompleted, ulong ullTotal);
            [PreserveSig] void SetProgressState(IntPtr hwnd, TaskbarState tbpFlags);
        }

        [ComImport]
        [Guid("56fdf344-fd6d-11d0-958a-006097c9a090")]
        [ClassInterface(ClassInterfaceType.None)]
        private class TaskbarInstance {}

        private static ITaskbarList3? _taskbar;
        private static IntPtr _hwnd;
        private static readonly object _lock = new();

        static TaskbarProgress()
        {
            if (!OperatingSystem.IsWindows()) return;

            IntPtr consoleHwnd = GetConsoleWindow();

            if (consoleHwnd != IntPtr.Zero)
            {
                IntPtr rootHwnd = GetAncestor(consoleHwnd, _GA_ROOTOWNER);
                _hwnd = rootHwnd != IntPtr.Zero ? rootHwnd : consoleHwnd;
            }

            try
            {
                _taskbar = (ITaskbarList3)new TaskbarInstance();
                _taskbar.HrInit();
            }
            catch { _taskbar = null; }
        }

        public static void SetState(TaskbarState state)
        {
            if (_taskbar == null || _hwnd == IntPtr.Zero) return;

            lock (_lock)
                try { _taskbar.SetProgressState(_hwnd, state); } catch { }
        }

        public static void SetValue(double current, double max = 100.0)
        {
            if (_taskbar == null || _hwnd == IntPtr.Zero) return;

            lock ( _lock)
            {
                double clamped = Math.Clamp(current, 0, max);
                try
                {
                    _taskbar.SetProgressState(_hwnd, TaskbarState.Normal);
                    _taskbar.SetProgressValue(_hwnd, (ulong)clamped, (ulong)max);
                }
                catch { }
            }
        }

        public static void Reset()
        {
            SetState(TaskbarState.NoProgress);
        }
    }
}