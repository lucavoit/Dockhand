using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Dockhand.Core.Linux;
using Tmds.DBus.Protocol;

namespace Dockhand.Actions.Desktop;

/// <summary>
/// Volume and mute of the default speakers and microphone through libpulse, which every desktop has: PipeWire
/// answers it as well. One connection stays open and hears about changes, so reading costs nothing.
/// </summary>
[SupportedOSPlatform("linux")]
internal sealed unsafe partial class LinuxAudio
{
    public static LinuxAudio Default { get; } = new(null);

    private const string DefaultSink = "@DEFAULT_SINK@", DefaultSource = "@DEFAULT_SOURCE@";
    private const uint Full = 0x10000;
    private const int AnswerMs = 700, AgainMs = 3000;

    private readonly string? _server;
    private readonly Lock _gate = new();
    private readonly Lock _state = new();
    private nint _loop, _context;
    private GCHandle _self;
    private long _failedAt = -AgainMs;
    private volatile bool _missing;

    // Written on libpulse's thread.
    private ManualResetEventSlim _known = new();
    private volatile bool _up;
    private int _sent; // on that thread or while it is held
    private bool? _sinkMuted, _sourceMuted;
    private Volume _volume;

    /// <summary>Tests use a server of their own.</summary>
    internal LinuxAudio(string? server) => _server = server;

    public bool? IsMuted(AudioDevice device)
    {
        if (!Connect())
            return null;
        lock (_state)
            return device == AudioDevice.Microphone ? _sourceMuted : _sinkMuted;
    }

    /// <summary>Sets mute and returns the new state, or null if there is no such device.</summary>
    public bool? SetMuted(AudioDevice device, bool muted)
    {
        if (IsMuted(device) is null)
            return null;
        lock (_state)
            _ = device == AudioDevice.Microphone ? _sourceMuted = muted : _sinkMuted = muted;
        Send((context, me) => device == AudioDevice.Microphone
            ? pa_context_set_source_mute_by_name(context, DefaultSource, muted ? 1 : 0, &OnSent, me)
            : pa_context_set_sink_mute_by_name(context, DefaultSink, muted ? 1 : 0, &OnSent, me));
        if (device == AudioDevice.Speakers)
            ShowOnScreen();
        return muted;
    }

    /// <summary>How loud the speakers are, 0 to 1 and more if they are set louder than full. Null without speakers.</summary>
    public float? Level()
    {
        if (IsMuted(AudioDevice.Speakers) is null)
            return null;
        lock (_state)
            return _volume.Loudest / (float)Full;
    }

    /// <summary>Louder or quieter by a share of full volume; louder also switches the sound on, as on Windows. False without speakers.</summary>
    public bool Change(float by)
    {
        if (IsMuted(AudioDevice.Speakers) is not { } muted)
            return false;
        Volume next;
        lock (_state)
        {
            var changed = _volume;
            // Dockhand never goes over full volume, but leaves it where someone else set it higher.
            var level = Math.Clamp(Math.Round(changed.Loudest + by * (double)Full), 0, Math.Max(Full, by > 0 ? changed.Loudest : 0));
            pa_cvolume_scale(&changed, (uint)level); // keeps left and right as they are to each other
            _volume = next = changed;
        }
        Send((context, me) =>
        {
            var volume = next;
            return pa_context_set_sink_volume_by_name(context, DefaultSink, &volume, &OnSent, me);
        });
        if (by > 0 && muted)
            SetMuted(AudioDevice.Speakers, false);
        else
            ShowOnScreen();
        return true;
    }

    // ---- what KDE shows ----

    private void ShowOnScreen()
    {
        int percent;
        lock (_state)
            percent = _sinkMuted == true ? 0 : (int)Math.Round(_volume.Loudest * 100.0 / Full);
        if (_server is null)
            _ = VolumeBar.ShowAsync(percent);
    }

    // ---- connection ----

    private bool Connect()
    {
        lock (_gate)
        {
            if (_up)
                return true;
            // Without a sound server a key asks more than once a second; don't try each time.
            if (_missing || Environment.TickCount64 - _failedAt < AgainMs)
                return false;
            try
            {
                Close();
                Open();
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                _missing = true;
                return false;
            }
            _known.Wait(AnswerMs);
            if (!_up)
                _failedAt = Environment.TickCount64;
            return _up;
        }
    }

    private void Open()
    {
        _known = new ManualResetEventSlim();
        _sent = 0;
        if (!_self.IsAllocated)
            _self = GCHandle.Alloc(this);
        var me = GCHandle.ToIntPtr(_self);
        _loop = pa_threaded_mainloop_new();
        _context = pa_context_new(pa_threaded_mainloop_get_api(_loop), "Dockhand");
        pa_context_set_state_callback(_context, &OnState, me);
        pa_context_set_subscribe_callback(_context, &OnChange, me);
        if (pa_context_connect(_context, _server, 1 /* don't start a server */, 0) < 0 || pa_threaded_mainloop_start(_loop) < 0)
            _known.Set();
    }

    private void Close()
    {
        if (_loop == 0)
            return;
        pa_threaded_mainloop_lock(_loop);
        pa_context_disconnect(_context);
        pa_context_unref(_context);
        pa_threaded_mainloop_unlock(_loop);
        pa_threaded_mainloop_stop(_loop);
        pa_threaded_mainloop_free(_loop);
        _loop = _context = 0;
    }

    /// <summary>What was asked for counts from now on; what the server says counts again once it has done it all.</summary>
    private void Send(Func<nint, nint, nint> ask)
    {
        lock (_gate)
        {
            if (_loop == 0)
                return;
            pa_threaded_mainloop_lock(_loop);
            var operation = ask(_context, GCHandle.ToIntPtr(_self));
            if (operation != 0)
                _sent++;
            Done(operation);
            pa_threaded_mainloop_unlock(_loop);
        }
    }

    [UnmanagedCallersOnly]
    private static void OnSent(nint context, int success, nint data)
    {
        var me = Me(data);
        if (--me._sent == 0)
            me.Read(context);
    }

    private static void Done(nint operation)
    {
        if (operation != 0)
            pa_operation_unref(operation);
    }

    // ---- libpulse's thread ----

    private static LinuxAudio Me(nint data) => (LinuxAudio)GCHandle.FromIntPtr(data).Target!;

    [UnmanagedCallersOnly]
    private static void OnState(nint context, nint data)
    {
        var me = Me(data);
        switch (pa_context_get_state(context))
        {
            case 4: // ready
                Done(pa_context_subscribe(context, 0x1 | 0x2 | 0x80 /* speakers, microphones, which one is the default */, 0, 0));
                me.Read(context);
                break;
            case 5 or 6: // failed, ended
                me._up = false;
                me._known.Set();
                break;
        }
    }

    [UnmanagedCallersOnly]
    private static void OnChange(nint context, int what, uint index, nint data) => Me(data).Read(context);

    private void Read(nint context)
    {
        var me = GCHandle.ToIntPtr(_self);
        Done(pa_context_get_sink_info_by_name(context, DefaultSink, &OnSink, me));
        Done(pa_context_get_source_info_by_name(context, DefaultSource, &OnSource, me));
    }

    /// <summary>Called with the device and then once more with <paramref name="end"/> 1, or only with -1 if there is none.</summary>
    [UnmanagedCallersOnly]
    private static void OnSink(nint context, Device* device, int end, nint data)
    {
        var me = Me(data);
        lock (me._state)
        {
            if (end < 0)
                me._sinkMuted = null;
            else if (end == 0 && me._sent == 0)
                (me._sinkMuted, me._volume) = (device->Mute != 0, device->Volume);
        }
    }

    [UnmanagedCallersOnly]
    private static void OnSource(nint context, Device* device, int end, nint data)
    {
        var me = Me(data);
        lock (me._state)
        {
            if (end < 0)
                me._sourceMuted = null;
            else if (end == 0 && me._sent == 0)
                me._sourceMuted = device->Monitor == uint.MaxValue ? device->Mute != 0 : null; // without a microphone it is the speakers' own sound
        }
        if (end == 0)
            return;
        me._up = true; // asked last, so both are known now
        me._known.Set();
    }

    // ---- libpulse ----

    [StructLayout(LayoutKind.Sequential)]
    private struct Volume
    {
        public byte Channels;
        public fixed uint Values[32];

        public uint Loudest
        {
            get
            {
                uint most = 0;
                for (var i = 0; i < Math.Min((int)Channels, 32); i++)
                    most = Math.Max(most, Values[i]);
                return most;
            }
        }
    }

    /// <summary>The start of pa_sink_info, which pa_source_info shares. For a source, <see cref="Monitor"/> is the sink it listens to, if any.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Device
    {
        public nint Name;
        public uint Index;
        public nint Description;
        public int Format;
        public uint Rate;
        public byte Channels;
        public Volume Map; // the channel map has the same shape
        public uint Owner;
        public Volume Volume;
        public int Mute;
        public uint Monitor;
    }

    private const string Lib = "libpulse.so.0";

    [LibraryImport(Lib)] private static partial nint pa_threaded_mainloop_new();
    [LibraryImport(Lib)] private static partial nint pa_threaded_mainloop_get_api(nint loop);
    [LibraryImport(Lib)] private static partial int pa_threaded_mainloop_start(nint loop);
    [LibraryImport(Lib)] private static partial void pa_threaded_mainloop_stop(nint loop);
    [LibraryImport(Lib)] private static partial void pa_threaded_mainloop_free(nint loop);
    [LibraryImport(Lib)] private static partial void pa_threaded_mainloop_lock(nint loop);
    [LibraryImport(Lib)] private static partial void pa_threaded_mainloop_unlock(nint loop);
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)] private static partial nint pa_context_new(nint api, string name);
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)] private static partial int pa_context_connect(nint context, string? server, int flags, nint spawn);
    [LibraryImport(Lib)] private static partial void pa_context_disconnect(nint context);
    [LibraryImport(Lib)] private static partial void pa_context_unref(nint context);
    [LibraryImport(Lib)] private static partial int pa_context_get_state(nint context);
    [LibraryImport(Lib)] private static partial void pa_context_set_state_callback(nint context, delegate* unmanaged<nint, nint, void> callback, nint data);
    [LibraryImport(Lib)] private static partial void pa_context_set_subscribe_callback(nint context, delegate* unmanaged<nint, int, uint, nint, void> callback, nint data);
    [LibraryImport(Lib)] private static partial nint pa_context_subscribe(nint context, int what, nint callback, nint data);
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)] private static partial nint pa_context_get_sink_info_by_name(nint context, string name, delegate* unmanaged<nint, Device*, int, nint, void> callback, nint data);
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)] private static partial nint pa_context_get_source_info_by_name(nint context, string name, delegate* unmanaged<nint, Device*, int, nint, void> callback, nint data);
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)] private static partial nint pa_context_set_sink_mute_by_name(nint context, string name, int mute, delegate* unmanaged<nint, int, nint, void> callback, nint data);
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)] private static partial nint pa_context_set_source_mute_by_name(nint context, string name, int mute, delegate* unmanaged<nint, int, nint, void> callback, nint data);
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)] private static partial nint pa_context_set_sink_volume_by_name(nint context, string name, Volume* volume, delegate* unmanaged<nint, int, nint, void> callback, nint data);
    [LibraryImport(Lib)] private static partial Volume* pa_cvolume_scale(Volume* volume, uint max);
    [LibraryImport(Lib)] private static partial void pa_operation_unref(nint operation);
}

/// <summary>The volume bar that KDE shows for the keyboard's volume keys.</summary>
internal static class VolumeBar
{
    private static readonly Lazy<Task<DBusConnection?>> Bus = new(() => LinuxBus.ConnectAsync());

    public static async Task ShowAsync(int percent)
    {
        try
        {
            if (await Bus.Value is { } bus)
                await bus.CallAsync("org.kde.plasmashell", "/org/kde/osdService", "org.kde.osdService", "volumeChanged", "i", (ref MessageWriter w) => w.WriteInt32(percent));
        }
        catch (Exception ex) when (ex is DBusExceptionBase or InvalidOperationException)
        {
            // Another desktop.
        }
    }
}
