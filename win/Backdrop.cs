using System;
using System.Runtime.InteropServices;
using Windows.Graphics.Effects;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

// Fixed Direct2D effect graph. No Win2D runtime, bitmap capture or animation timer.
[ComVisible(true), Guid("2FC57384-A068-44D7-A331-30982FCF7177"),
 InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IEffectInterop
{
    void GetEffectId(out Guid id);
    void GetNamedPropertyMapping(IntPtr name, out uint index, out uint mapping);
    void GetPropertyCount(out uint count);
    void GetProperty(uint index, out IntPtr value);
    void GetSource(uint index, out IGraphicsEffectSource source);
    void GetSourceCount(out uint count);
}

[ComVisible(true), ClassInterface(ClassInterfaceType.None)]
public sealed class MaterialEffect : IGraphicsEffect, IGraphicsEffectSource, IEffectInterop
{
    readonly Guid id;
    readonly IGraphicsEffectSource input;
    readonly object[] values;
    public string Name { get; set; }
    public MaterialEffect(string type, IGraphicsEffectSource source, params object[] properties)
    {
        id = new Guid(type);
        input = source;
        values = properties;
        Name = "";
    }
    public void GetEffectId(out Guid value)
    {
        value = id;
    }
    public void GetNamedPropertyMapping(IntPtr name, out uint index, out uint mapping)
    {
        throw new ArgumentException();
    }
    public void GetPropertyCount(out uint count)
    {
        count = (uint)values.Length;
    }
    [ComImport, Guid("629BDBC8-D932-4FF4-96B9-8D96C5C1E858"),
     InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
    interface IValueFactory
    {
        void CreateEmpty(out IntPtr p);
        void CreateUInt8(byte value, out IntPtr p);
        void CreateInt16(short value, out IntPtr p);
        void CreateUInt16(ushort value, out IntPtr p);
        void CreateInt32(int value, out IntPtr p);
        void CreateUInt32(uint value, out IntPtr p);
        void CreateInt64(long value, out IntPtr p);
        void CreateUInt64(ulong value, out IntPtr p);
        void CreateSingle(float value, out IntPtr p);
    }
    public void GetProperty(uint index, out IntPtr value)
    {

        var f = (IValueFactory)System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeMarshal
                    .GetActivationFactory(typeof(Windows.Foundation.PropertyValue));
        if (values[index] is float)
            f.CreateSingle((float)values[index], out value);
        else
            f.CreateUInt32((uint)values[index], out value);
    }
    public void GetSource(uint index, out IGraphicsEffectSource source)
    {
        if (index != 0)
            throw new ArgumentException();
        source = input;
    }
    public void GetSourceCount(out uint count)
    {
        count = 1;
    }
}

sealed class Backdrop : IDisposable
{
    [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopInterop
    {
        void CreateDesktopWindowTarget(IntPtr window, [MarshalAs(UnmanagedType.Bool)] bool topmost,
                                       out DesktopWindowTarget target);
    }
    [StructLayout(LayoutKind.Sequential)]
    struct QueueOptions
    {
        public int size, thread, apartment;
    }
    [DllImport("CoreMessaging.dll", ExactSpelling = true)]
    static extern int CreateDispatcherQueueController(QueueOptions options,
                                                      out Windows.System.DispatcherQueueController result);
    static Windows.System.DispatcherQueueController queue;
    static Compositor compositor;
    static CompositionEffectFactory factory;
    DesktopWindowTarget target;
    CompositionBackdropBrush source;
    CompositionEffectBrush brush;
    SpriteVisual visual;
    public static Backdrop Create(IntPtr window)
    {
        if (compositor == null)
        {
            if (Windows.System.DispatcherQueue.GetForCurrentThread() == null)
            {
                var options = new QueueOptions { size = 12, thread = 2, apartment = 2 };
                Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(options, out queue));
            }
            compositor = new Compositor();
        }
        if (factory == null)
        {
            var input = new CompositionEffectSourceParameter("Behind");
            var blur = new MaterialEffect("1FEB6D69-2FE6-4AC9-8C58-1D7F93E7A6A5", input, 28f, 1u, 1u);
            var saturation = new MaterialEffect("5CB2D9CF-327D-459F-A0CE-40C0B2086BF7", blur, 1.8f);
            factory = compositor.CreateEffectFactory(saturation);
        }
        var result = new Backdrop();
        try
        {
            result.source = compositor.CreateHostBackdropBrush();
            result.brush = factory.CreateBrush();
            result.brush.SetSourceParameter("Behind", result.source);
            result.visual = compositor.CreateSpriteVisual();
            result.visual.RelativeSizeAdjustment = System.Numerics.Vector2.One;
            result.visual.Brush = result.brush;
            ((IDesktopInterop)(object)compositor).CreateDesktopWindowTarget(window, true, out result.target);
            result.target.Root = result.visual;
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }
    public void Dispose()
    {
        if (target != null)
        {
            target.Root = null;
            target.Dispose();
            target = null;
        }
        if (visual != null)
        {
            visual.Brush = null;
            visual.Dispose();
            visual = null;
        }
        if (brush != null)
        {
            brush.Dispose();
            brush = null;
        }
        if (source != null)
        {
            source.Dispose();
            source = null;
        }
    }
}
