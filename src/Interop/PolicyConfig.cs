using System;
using System.Runtime.InteropServices;

namespace AudioProtheses.Interop
{
    // Interface non documentee mais stable (utilisee par les outils de changement de sortie).
    // Les methodes inutilisees prennent des IntPtr : seul l'ordre de la table virtuelle compte.
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPolicyConfig
    {
        void GetMixFormat(IntPtr deviceId, out IntPtr format);
        void GetDeviceFormat(IntPtr deviceId, int defaultFormat, out IntPtr format);
        void ResetDeviceFormat(IntPtr deviceId);
        void SetDeviceFormat(IntPtr deviceId, IntPtr endpointFormat, IntPtr mixFormat);
        void GetProcessingPeriod(IntPtr deviceId, int defaultPeriod, out IntPtr defaultValue, out IntPtr minimumValue);
        void SetProcessingPeriod(IntPtr deviceId, IntPtr period);
        void GetShareMode(IntPtr deviceId, out IntPtr mode);
        void SetShareMode(IntPtr deviceId, IntPtr mode);
        void GetPropertyValue(IntPtr deviceId, IntPtr key, out IntPtr value);
        void SetPropertyValue(IntPtr deviceId, IntPtr key, IntPtr value);
        void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        void SetEndpointVisibility(IntPtr deviceId, int visible);
    }

    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    internal class PolicyConfigClient { }
}
