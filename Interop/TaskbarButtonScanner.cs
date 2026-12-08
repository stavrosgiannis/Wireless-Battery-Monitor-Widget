using System.Runtime.InteropServices;

namespace Wireless_Battery_Monitor_Widget.Interop;

/// <summary>
/// Reads the screen rectangles of every button on a taskbar (Start, Search, Task View, Widgets, Copilot,
/// pinned and running apps, tray icons, overflow chevron, clock, Show desktop) through UI Automation.
/// The COM interfaces are called through their vtables, so it works without built-in COM interop,
/// which trimming turns off. Use from a background (MTA) thread, one scan at a time: cross-process
/// UI Automation calls into Explorer must not block the UI thread.
/// </summary>
internal sealed unsafe class TaskbarButtonScanner : IDisposable
{
    private static readonly Guid CLSID_CUIAutomation = new("ff48dba4-60ef-4201-aa87-54103eef594e");
    private static readonly Guid IID_IUIAutomation = new("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee");

    private const int TreeScope_Descendants = 4;
    private const int UIA_BoundingRectanglePropertyId = 30001;
    private const int UIA_ControlTypePropertyId = 30003;
    private const int UIA_ButtonControlTypeId = 50000;
    private const uint CLSCTX_INPROC_SERVER = 1;
    private const uint COINIT_MULTITHREADED = 0;

    // vtable slots; IUnknown takes 0..2 (UIAutomationClient.h declaration order)
    private const int IUnknown_Release = 2;
    private const int IUIAutomation_ElementFromHandle = 6;
    private const int IUIAutomation_CreateCacheRequest = 20;
    private const int IUIAutomation_CreateTrueCondition = 21;
    private const int IUIAutomationCacheRequest_AddProperty = 3;
    private const int IUIAutomationElement_FindAllBuildCache = 8;
    private const int IUIAutomationElement_get_CachedControlType = 53;
    private const int IUIAutomationElement_get_CachedBoundingRectangle = 75;
    private const int IUIAutomationElementArray_get_Length = 3;
    private const int IUIAutomationElementArray_GetElement = 4;

    private nint _automation;
    private nint _cacheRequest;
    private nint _trueCondition;

    /// <exception cref="COMException">UI Automation is not available.</exception>
    public TaskbarButtonScanner()
    {
        EnsureMta();
        try
        {
            Check(CoCreateInstance(CLSID_CUIAutomation, 0, CLSCTX_INPROC_SERVER, IID_IUIAutomation, out _automation));
            nint request, condition;
            Check(Call(_automation, IUIAutomation_CreateCacheRequest, &request));
            _cacheRequest = request;
            Check(((delegate* unmanaged[Stdcall]<nint, int, int>)Slot(_cacheRequest, IUIAutomationCacheRequest_AddProperty))(
                _cacheRequest, UIA_BoundingRectanglePropertyId));
            Check(((delegate* unmanaged[Stdcall]<nint, int, int>)Slot(_cacheRequest, IUIAutomationCacheRequest_AddProperty))(
                _cacheRequest, UIA_ControlTypePropertyId));
            Check(Call(_automation, IUIAutomation_CreateTrueCondition, &condition));
            _trueCondition = condition;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Screen rectangles (physical pixels) of the buttons inside <paramref name="taskbar"/>.</summary>
    /// <exception cref="COMException">The taskbar could not be read (e.g. Explorer restarted).</exception>
    public List<Native.RECT> ScanButtons(nint taskbar)
    {
        ObjectDisposedException.ThrowIf(_automation == 0, this);
        EnsureMta();
        nint element = 0, found = 0;
        try
        {
            Check(((delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)Slot(_automation, IUIAutomation_ElementFromHandle))(
                _automation, taskbar, &element));
            Check(((delegate* unmanaged[Stdcall]<nint, int, nint, nint, nint*, int>)Slot(element, IUIAutomationElement_FindAllBuildCache))(
                element, TreeScope_Descendants, _trueCondition, _cacheRequest, &found));

            var buttons = new List<Native.RECT>();
            if (found == 0) return buttons;
            int length;
            Check(((delegate* unmanaged[Stdcall]<nint, int*, int>)Slot(found, IUIAutomationElementArray_get_Length))(found, &length));
            for (int i = 0; i < length; i++)
            {
                nint item;
                if (((delegate* unmanaged[Stdcall]<nint, int, nint*, int>)Slot(found, IUIAutomationElementArray_GetElement))(found, i, &item) < 0
                    || item == 0)
                    continue;
                try
                {
                    int controlType;
                    Native.RECT rect;
                    if (((delegate* unmanaged[Stdcall]<nint, int*, int>)Slot(item, IUIAutomationElement_get_CachedControlType))(item, &controlType) >= 0
                        && controlType == UIA_ButtonControlTypeId
                        && ((delegate* unmanaged[Stdcall]<nint, Native.RECT*, int>)Slot(item, IUIAutomationElement_get_CachedBoundingRectangle))(item, &rect) >= 0
                        && rect.Width > 0 && rect.Height > 0)
                        buttons.Add(rect);
                }
                finally
                {
                    Release(item);
                }
            }
            return buttons;
        }
        finally
        {
            Release(found);
            Release(element);
        }
    }

    public void Dispose()
    {
        Release(_trueCondition);
        Release(_cacheRequest);
        Release(_automation);
        _trueCondition = _cacheRequest = _automation = 0;
    }

    private static nint Slot(nint comObject, int index) => (*(nint**)comObject)[index];

    private static int Call(nint comObject, int index, nint* result) =>
        ((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(comObject, index))(comObject, result);

    private static void Release(nint comObject)
    {
        if (comObject != 0) ((delegate* unmanaged[Stdcall]<nint, uint>)Slot(comObject, IUnknown_Release))(comObject);
    }

    private static void Check(int hr)
    {
        if (hr < 0) throw new COMException("UI Automation call failed", hr);
    }

    [ThreadStatic] private static bool s_isMta;

    /// <summary>
    /// Joins the calling thread to the MTA, once per thread and for its lifetime (thread pool threads are
    /// MTA threads anyway), so the UI Automation objects stay usable from every pool thread.
    /// </summary>
    private static void EnsureMta()
    {
        if (s_isMta) return;
        s_isMta = CoInitializeEx(0, COINIT_MULTITHREADED) >= 0;
    }

    [DllImport("ole32.dll")]
    private static extern int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint instance);

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(nint reserved, uint coInit);
}
