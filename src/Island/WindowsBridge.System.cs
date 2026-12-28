using System.Runtime.InteropServices;

namespace Island;

internal sealed partial class WindowsBridge
{
    // Read only. Volume level changes do not generate a notification.
    async Task SystemLoop(CancellationToken token)
    {
        using var audio = new MuteReader();
        bool? wasMuted = null;
        Power? previous = null;
        int step = 0;
        try
        {
            while (!token.IsCancellationRequested)
            {
                if (step % 2 == 0 && GetSystemPowerStatus(out var current))
                {
                    if (previous is Power last && PowerNotice(last, current) is string text)
                        Post(() => SystemNotice?.Invoke(text));
                    previous = current;
                }
                bool? muted = audio.Read(step % 6 == 0, out bool deviceChanged);
                if (!deviceChanged && muted.HasValue && wasMuted.HasValue && muted != wasMuted)
                {
                    var message = muted.Value ? "已静音" : "已取消静音";
                    Post(() => SystemNotice?.Invoke(message));
                }
                wasMuted = muted;
                step++;
                await Task.Delay(450, token);
            }
        }
        catch (OperationCanceledException) { }
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetSystemPowerStatus(out Power status);

    [StructLayout(LayoutKind.Sequential)]
    internal struct Power
    {
        public byte Plugged, Flags, Percent, Saver;
        public uint Seconds, MaxSeconds;
        public readonly bool Battery => Flags != 255 && (Flags & 128) == 0 && Percent <= 100;
    }

    internal static string? PowerNotice(Power before, Power after)
    {
        if (after.Plugged > 1 || before.Plugged > 1) return null;
        if (before.Plugged != after.Plugged)
        {
            var label = after.Plugged == 1 ? "已接通电源" : "已断开电源";
            return after.Battery ? $"{label} · {after.Percent}%" : label;
        }
        if (!before.Battery || !after.Battery) return null;
        if (after.Plugged == 1 && after.Percent == 100 && before.Percent < 100) return "电池已充满";
        if (after.Plugged == 0 && ((after.Percent <= 20 && before.Percent > 20) ||
            (after.Percent <= 10 && before.Percent > 10))) return $"电量低 · {after.Percent}%";
        return null;
    }

    // COM work stays on the MTA. Re-resolve the default endpoint after device
    // changes and silently take a fresh baseline before reporting transitions.
    internal sealed class MuteReader : IDisposable
    {
        IDevices? _devices;
        IVolume? _endpoint;
        string? _id;

        public bool? Read(bool refresh, out bool deviceChanged)
        {
            deviceChanged = false;
            try
            {
                if (refresh)
                {
                    _devices ??= (IDevices)new DeviceEnumerator();
                    _devices.GetDefaultAudioEndpoint(0, 1, out var device); // render / multimedia
                    try
                    {
                        device.GetId(out var id);
                        if (_endpoint == null || _id != id)
                        {
                            deviceChanged = true;
                            if (_endpoint != null) Marshal.ReleaseComObject(_endpoint);
                            _endpoint = null;
                            var iid = typeof(IVolume).GUID;
                            device.Activate(ref iid, 23, IntPtr.Zero, out var endpoint);
                            _endpoint = (IVolume)endpoint;
                            _id = id;
                        }
                    }
                    finally { Marshal.ReleaseComObject(device); }
                }
                if (_endpoint == null) return null;
                _endpoint.GetMute(out bool muted);
                return muted;
            }
            catch
            {
                Dispose();
                return null;
            }
        }

        public void Dispose()
        {
            if (_endpoint != null) Marshal.ReleaseComObject(_endpoint);
            if (_devices != null) Marshal.ReleaseComObject(_devices);
            _endpoint = null;
            _devices = null;
            _id = null;
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        internal class DeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IDevices
        {
            void EnumAudioEndpoints(int flow, int mask, out IDeviceCollection devices);
            void GetDefaultAudioEndpoint(int flow, int role, out IDevice result);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IDeviceCollection
        {
            void GetCount(out int count);
            void Item(int index, out IDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IDevice
        {
            void Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
            void OpenPropertyStore(int mode, out IntPtr result);
            void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IVolume
        {
            void RegisterControlChangeNotify(IntPtr callback);
            void UnregisterControlChangeNotify(IntPtr callback);
            void GetChannelCount(out uint count);
            void SetMasterVolumeLevel(float level, IntPtr context);
            void SetMasterVolumeLevelScalar(float level, IntPtr context);
            void GetMasterVolumeLevel(out float level);
            void GetMasterVolumeLevelScalar(out float level);
            void SetChannelVolumeLevel(uint channel, float level, IntPtr context);
            void SetChannelVolumeLevelScalar(uint channel, float level, IntPtr context);
            void GetChannelVolumeLevel(uint channel, out float level);
            void GetChannelVolumeLevelScalar(uint channel, out float level);
            void SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, IntPtr context);
            void GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
        }
    }
}
