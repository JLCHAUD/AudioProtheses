using System;
using System.Runtime.InteropServices;

namespace AudioProtheses.Interop
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct PROCESS_POWER_THROTTLING_STATE
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    internal static class Native
    {
        [DllImport("winmm.dll")] internal static extern int timeBeginPeriod(int ms);
        [DllImport("winmm.dll")] internal static extern int timeEndPeriod(int ms);

        [DllImport("avrt.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr AvSetMmThreadCharacteristics(string task, ref int index);

        [DllImport("avrt.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool AvRevertMmThreadCharacteristics(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetProcessInformation(IntPtr process, int infoClass, ref PROCESS_POWER_THROTTLING_STATE state, int size);

        [DllImport("kernel32.dll")]
        internal static extern IntPtr GetCurrentProcess();

        [DllImport("ole32.dll")]
        internal static extern int PropVariantClear(ref PropVariant pv);
    }
}
