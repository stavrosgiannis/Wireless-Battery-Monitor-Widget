using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace Wireless_Battery_Monitor_Widget.Infrastructure.Hid;

/// <summary>
/// The present HID collections, straight from the configuration manager (cfgmgr32): listing them and reading a
/// collection's usage page / usage take well under a millisecond. <c>DeviceInformation.FindAllAsync</c> answers the
/// same question through the device query service for 7-9 ms of CPU each, and the 20 the readers ran at once at
/// start slowed each other down to over 100 ms each (measured 2026-12, see ARCHITECTURE.md, "Data flow").
/// </summary>
internal static unsafe partial class HidInterfaces
{
    /// <summary>GUID_DEVINTERFACE_HID: the interface class of every HID top-level collection.</summary>
    public static readonly Guid ClassGuid = new("4D1E55B2-F16F-11CF-88CB-001111000030");

    /// <summary>The property set of DEVPKEY_DeviceInterface_HID_UsagePage (2) and _UsageId (3).</summary>
    private static readonly Guid HidPropertySet = new("CBF38310-4A17-4310-A1EB-247F0B67593B");
    private const uint UsagePagePropertyId = 2;
    private const uint UsageIdPropertyId = 3;

    private const uint CR_SUCCESS = 0;
    private const uint CR_BUFFER_SMALL = 0x1A;
    private const uint CM_GET_DEVICE_INTERFACE_LIST_PRESENT = 0;
    private const uint DEVPROP_TYPE_UINT16 = 0x05;
    private const uint DEVPROP_TYPE_UINT32 = 0x07;

    /// <summary>
    /// Usage page / usage per interface path. A path names one collection of one device, so its usage never
    /// changes; kept so that a removal, when the property can no longer be read, is still matched by usage.
    /// </summary>
    private static readonly ConcurrentDictionary<string, (ushort UsagePage, ushort Usage)> Usages =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Interface paths of the present collections that match <paramref name="filter"/>: vendor and product ids on
    /// the path, usage page / usage from the interface's properties (as HidDevice.GetDeviceSelector selects them).
    /// </summary>
    /// <exception cref="InvalidOperationException">The configuration manager could not list the collections.</exception>
    public static IReadOnlyList<string> Find(HidDeviceFilter filter) =>
        [.. Present().Where(path => filter.Matches(path)
            && TryGetUsage(path, out var usage) && usage == (filter.UsagePage, filter.Usage))];

    /// <summary>Interface paths of every present (enabled) HID collection.</summary>
    /// <exception cref="InvalidOperationException">The configuration manager could not list the collections.</exception>
    public static IReadOnlyList<string> Present()
    {
        Guid hid = ClassGuid;
        uint result = CR_BUFFER_SMALL;
        // The list can grow between asking for its size and reading it (a collection arrived): ask again.
        for (int attempt = 0; attempt < 5 && result == CR_BUFFER_SMALL; attempt++)
        {
            result = CM_Get_Device_Interface_List_SizeW(out uint length, &hid, null, CM_GET_DEVICE_INTERFACE_LIST_PRESENT);
            if (result != CR_SUCCESS) break;
            var buffer = new char[length];
            fixed (char* chars = buffer)
                result = CM_Get_Device_Interface_ListW(&hid, null, chars, length, CM_GET_DEVICE_INTERFACE_LIST_PRESENT);
            if (result == CR_SUCCESS) return SplitMultiString(buffer);
        }
        throw new InvalidOperationException($"CM_Get_Device_Interface_List failed (CONFIGRET 0x{result:X})");
    }

    /// <summary>The usage page / usage of a collection; false when it can't be read (e.g. the collection is gone).</summary>
    public static bool TryGetUsage(string path, out (ushort UsagePage, ushort Usage) usage)
    {
        if (Usages.TryGetValue(path, out usage)) return true;
        if (ReadUInt16(path, UsagePagePropertyId) is not { } page || ReadUInt16(path, UsageIdPropertyId) is not { } id)
            return false;
        usage = (page, id);
        Usages[path] = usage;
        return true;
    }

    /// <summary>The usage of a collection that was seen before (found or arrived); null if it never was.</summary>
    public static (ushort UsagePage, ushort Usage)? KnownUsage(string path) =>
        Usages.TryGetValue(path, out var usage) ? usage : null;

    /// <summary>Splits a REG_MULTI_SZ style list (strings ended by NUL, the list by an empty string).</summary>
    internal static List<string> SplitMultiString(ReadOnlySpan<char> buffer)
    {
        var items = new List<string>();
        while (!buffer.IsEmpty)
        {
            int end = buffer.IndexOf('\0');
            if (end == 0) break; // the empty string that ends the list
            if (end < 0) end = buffer.Length;
            items.Add(new string(buffer[..end]));
            buffer = end < buffer.Length ? buffer[(end + 1)..] : [];
        }
        return items;
    }

    private static ushort? ReadUInt16(string path, uint propertyId)
    {
        var key = new DevPropKey { FormatId = HidPropertySet, PropertyId = propertyId };
        uint value = 0, size = sizeof(uint);
        if (CM_Get_Device_Interface_PropertyW(path, &key, out uint type, &value, ref size, 0) != CR_SUCCESS) return null;
        return type switch
        {
            DEVPROP_TYPE_UINT16 when size == sizeof(ushort) => (ushort)value,
            DEVPROP_TYPE_UINT32 when size == sizeof(uint) && value <= ushort.MaxValue => (ushort)value,
            _ => null,
        };
    }

    /// <summary>DEVPROPKEY.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct DevPropKey
    {
        public Guid FormatId;
        public uint PropertyId;
    }

    [LibraryImport("cfgmgr32.dll")]
    private static partial uint CM_Get_Device_Interface_List_SizeW(out uint length, Guid* classGuid, char* deviceId, uint flags);

    [LibraryImport("cfgmgr32.dll")]
    private static partial uint CM_Get_Device_Interface_ListW(Guid* classGuid, char* deviceId, char* buffer, uint length, uint flags);

    [LibraryImport("cfgmgr32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint CM_Get_Device_Interface_PropertyW(
        string deviceInterface, DevPropKey* key, out uint type, void* buffer, ref uint size, uint flags);
}
