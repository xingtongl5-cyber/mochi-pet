using System;
using System.Runtime.InteropServices;

// Reads Windows default playback output peak level via Core Audio WASAPI.
// Never opens a microphone or records audio samples.
sealed class AudioMeter : IDisposable
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom
    {
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        int Activate(ref Guid iid, int clsCtx, IntPtr activationParams,
                     [MarshalAs(UnmanagedType.IUnknown)] out object interfacePointer);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioMeterInformation
    {
        int GetPeakValue(out float peak);
    }

    IMMDeviceEnumerator enumerator;
    IMMDevice device;
    IAudioMeterInformation meter;
    bool failed;

    void EnsureInit()
    {
        if (meter != null || failed)
            return;
        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            if (enumerator.GetDefaultAudioEndpoint(0, 1, out device) != 0 || device == null)
            {
                failed = true;
                return;
            }
            Guid iid = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");
            object obj;
            if (device.Activate(ref iid, 23, IntPtr.Zero, out obj) != 0 || obj == null)
            {
                failed = true;
                return;
            }
            meter = (IAudioMeterInformation)obj;
        }
        catch
        {
            failed = true;
            Dispose();
        }
    }

    public float Peak()
    {
        EnsureInit();
        if (meter == null)
            return 0f;
        try
        {
            float value;
            return meter.GetPeakValue(out value) == 0 ? value : 0f;
        }
        catch
        {
            Dispose();
            return 0f;
        }
    }

    public void Dispose()
    {
        if (meter != null)
        {
            try
            {
                Marshal.ReleaseComObject(meter);
            }
            catch
            {
            }
            meter = null;
        }
        if (device != null)
        {
            try
            {
                Marshal.ReleaseComObject(device);
            }
            catch
            {
            }
            device = null;
        }
        if (enumerator != null)
        {
            try
            {
                Marshal.ReleaseComObject(enumerator);
            }
            catch
            {
            }
            enumerator = null;
        }
    }
}
