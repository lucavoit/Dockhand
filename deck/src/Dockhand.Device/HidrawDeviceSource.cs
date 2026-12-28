using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Dockhand.Device;

/// <summary>
/// USB access on Linux through the kernel's hidraw files. HidSharp needs udev's messages to notice a
/// deck being plugged in, and those don't reach a Flatpak; the files do. Finding a deck needs no
/// permission, so one that may not be opened yet can be told apart from none.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class HidrawDeviceSource : IHidDeviceSource, IDisposable
{
    private const uint VendorUsage = ((uint)DeviceModel.UsagePage << 16) | DeviceModel.Usage;

    private readonly string _sys, _dev;
    private readonly FileSystemWatcher? _watcher;
    private readonly Timer _settled;

    public HidrawDeviceSource() : this("/sys/class/hidraw", "/dev") { }

    /// <summary>For tests: other folders.</summary>
    internal HidrawDeviceSource(string sys, string dev)
    {
        (_sys, _dev) = (sys, dev);
        _settled = new Timer(_ => Changed?.Invoke(this, EventArgs.Empty));
        try
        {
            // Attributes: udev hands the file to the user a moment after the kernel made it.
            _watcher = new FileSystemWatcher(dev, "hidraw*") { NotifyFilter = NotifyFilters.FileName | NotifyFilters.Attributes };
            _watcher.Created += OnFile;
            _watcher.Deleted += OnFile;
            _watcher.Changed += OnFile;
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException)
        {
            _watcher?.Dispose(); // no inotify left: a deck that is there at the start still works
            _watcher = null;
        }
    }

    public event EventHandler? Changed;

    private void OnFile(object sender, FileSystemEventArgs e) => _settled.Change(150, Timeout.Infinite);

    /// <summary>Every interface of a known or likely deck, also the ones that aren't used, for "Dockhand detect".</summary>
    public IReadOnlyList<(ushort Vendor, ushort Product, string Name, string Path, bool IsDeck)> List()
    {
        var result = new List<(ushort, ushort, string, string, bool)>();
        if (!Directory.Exists(_sys))
            return result;
        foreach (var entry in Directory.EnumerateDirectories(_sys).Order(StringComparer.Ordinal))
        {
            try
            {
                var facts = File.ReadLines(Path.Combine(entry, "device", "uevent")).Select(l => l.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);
                // Bus, vendor and product: 0003:00000300:00003002
                if (!facts.TryGetValue("HID_ID", out var id) || id.Split(':') is not [_, var vendor, var product])
                    continue;
                var usages = HidReportDescriptor.Parse(ReadSys(Path.Combine(entry, "device", "report_descriptor"))).Usages;
                result.Add(((ushort)uint.Parse(vendor, NumberStyles.HexNumber, CultureInfo.InvariantCulture), (ushort)uint.Parse(product, NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                    facts.GetValueOrDefault("HID_NAME", "?"), Path.Combine(_dev, Path.GetFileName(entry)), usages.Contains(VendorUsage)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or OverflowException)
            {
                // unplugged while looking
            }
        }
        return result;
    }

    public IReadOnlyList<HidCandidate> Enumerate() =>
        [.. from d in List()
            where d.IsDeck
            let model = DeviceModels.Find(d.Vendor, d.Product)
            where model is not null
            select new HidCandidate(model, d.Path, Serial(d.Path))];

    /// <summary>The kernel says 4096 bytes for its files, whatever is in them, and File.ReadAllBytes fails when there are fewer.</summary>
    internal static byte[] ReadSys(string path)
    {
        using var file = File.OpenRead(path);
        using var content = new MemoryStream();
        file.CopyTo(content);
        return content.ToArray();
    }

    private string? Serial(string path)
    {
        try
        {
            return File.ReadLines(Path.Combine(_sys, Path.GetFileName(path), "device", "uevent"))
                .FirstOrDefault(l => l.StartsWith("HID_UNIQ=", StringComparison.Ordinal))?[9..] is { Length: > 0 } serial ? serial : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    public IHidStream Open(HidCandidate candidate)
    {
        var descriptor = HidReportDescriptor.Parse(ReadSys(Path.Combine(_sys, Path.GetFileName(candidate.Path), "device", "report_descriptor")));
        SafeFileHandle handle;
        try
        {
            handle = File.OpenHandle(candidate.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None); // locked: a second Dockhand fails fast
        }
        catch (UnauthorizedAccessException)
        {
            throw new DeckAccessException(LinuxAccess.Help);
        }
        return new Stream(handle, descriptor.MaxOutputLength);
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _settled.Dispose();
    }

    /// <summary>Reads wait for the deck and for <see cref="Dispose"/>, which a plain read of the file would not notice.</summary>
    internal sealed class Stream : IHidStream
    {
        private readonly SafeFileHandle _file;
        private readonly SafeFileHandle _closing;
        private readonly int _maxOutputLength;
        private int _disposed;

        public Stream(SafeFileHandle file, int maxOutputLength)
        {
            (_file, _maxOutputLength) = (file, maxOutputLength);
            var closing = eventfd(0, 0x80000 /* EFD_CLOEXEC */);
            if (closing < 0)
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            _closing = new SafeFileHandle(closing, ownsHandle: true);
        }

        public unsafe void Write(byte[] report)
        {
            // The deck wants exactly the length its descriptor names (report ID included).
            if (_maxOutputLength > 0 && report.Length != _maxOutputLength)
                Array.Resize(ref report, _maxOutputLength);
            fixed (byte* data = report)
            {
                if (write(_file, data, report.Length) < 0)
                    throw new IOException("The deck didn't take the data: " + Marshal.GetLastPInvokeErrorMessage());
            }
        }

        public unsafe int Read(byte[] buffer)
        {
            bool fileHeld = false, closingHeld = false;
            try
            {
                _file.DangerousAddRef(ref fileHeld);
                _closing.DangerousAddRef(ref closingHeld);
                var waits = stackalloc PollFd[2];
                while (true)
                {
                    waits[0] = new PollFd { File = (int)_file.DangerousGetHandle(), Events = PollIn };
                    waits[1] = new PollFd { File = (int)_closing.DangerousGetHandle(), Events = PollIn };
                    if (poll(waits, 2, -1) < 0)
                    {
                        if (Marshal.GetLastPInvokeError() == Interrupted)
                            continue;
                        throw new IOException("Waiting for the deck failed: " + Marshal.GetLastPInvokeErrorMessage());
                    }
                    ObjectDisposedException.ThrowIf(waits[1].Happened != 0 || Volatile.Read(ref _disposed) != 0, this);
                    fixed (byte* data = buffer)
                    {
                        var length = read(_file, data, buffer.Length);
                        if (length > 0)
                            return (int)length;
                        if (length < 0 && Marshal.GetLastPInvokeError() == Interrupted)
                            continue;
                        throw new IOException(length == 0 ? "The deck is gone." : "The deck is gone: " + Marshal.GetLastPInvokeErrorMessage());
                    }
                }
            }
            finally
            {
                if (fileHeld)
                    _file.DangerousRelease();
                if (closingHeld)
                    _closing.DangerousRelease();
            }
        }

        public unsafe void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;
            ulong one = 1;
            _ = write(_closing, (byte*)&one, sizeof(ulong)); // wakes the reader; the files close when it has left
            _file.Dispose();
            _closing.Dispose();
        }

        private const short PollIn = 1;
        private const int Interrupted = 4;

        [StructLayout(LayoutKind.Sequential)]
        private struct PollFd
        {
            public int File;
            public short Events, Happened;
        }

        [DllImport("libc", SetLastError = true)] private static extern int eventfd(uint value, int flags);
        [DllImport("libc", SetLastError = true)] private static extern unsafe int poll(PollFd* files, ulong count, int timeout);
        [DllImport("libc", SetLastError = true)] private static extern unsafe nint read(SafeFileHandle file, byte* buffer, nint count);
        [DllImport("libc", SetLastError = true)] private static extern unsafe nint write(SafeFileHandle file, byte* buffer, nint count);
    }
}
