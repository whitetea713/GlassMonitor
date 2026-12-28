using System;
using System.Runtime.InteropServices;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using System.Numerics;

namespace GlassMonitor
{
    internal class Backdrop : IDisposable
    {
        [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface DesktopInterop
        {
            void CreateDesktopWindowTarget(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool top, out IntPtr target);
            void EnsureOnThread(uint tid);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Options
        {
            public int size, thread, apartment;
        }

        [DllImport("CoreMessaging.dll")]
        static extern int CreateDispatcherQueueController(Options o, out IntPtr q);
        [DllImport("dwmapi")]
        static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
        static IntPtr queue;
        Compositor c;
        DesktopWindowTarget target;
        SpriteVisual sprite;
        public void Dispose()
        {
            // The dispatcher queue is shared by all layers on this UI thread.
            Release(target);
            Release(sprite);
            Release(c);
            target = null;
            sprite = null;
            c = null;
        }

        static void Release(IDisposable resource)
        {
            if (resource == null) return;
            try { resource.Dispose(); }
            catch (Exception e) { System.Diagnostics.Trace.WriteLine(e.Message); }
        }

        public void Resize(float width, float height, float radius)
        {
            sprite.Size = new Vector2(width, height);
            var geo = c.CreateRoundedRectangleGeometry();
            geo.Size = sprite.Size;
            geo.CornerRadius = new Vector2(radius, radius);
            sprite.Clip = c.CreateGeometricClip(geo);
        }

        public void Fade(float value)
        {
            sprite.Opacity = value;
        }

        public Backdrop(IntPtr hwnd, float width, float height, float radius)
        {
            if (queue == IntPtr.Zero)
                Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new Options { size = 12, thread = 2, apartment = 2 }, out queue));
            int yes = 1;
            Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(hwnd, 17, ref yes, 4));
            c = new Compositor();
            IntPtr ptr;
            ((DesktopInterop)(object)c).CreateDesktopWindowTarget(hwnd, false, out ptr);
            try { target = (DesktopWindowTarget)Marshal.GetObjectForIUnknown(ptr); }
            finally { Marshal.Release(ptr); }
            sprite = c.CreateSpriteVisual();
            sprite.Size = new Vector2(width, height);
            var geo = c.CreateRoundedRectangleGeometry();
            geo.Size = sprite.Size;
            geo.CornerRadius = new Vector2(radius, radius);
            sprite.Clip = c.CreateGeometricClip(geo);
            sprite.Brush = c.CreateHostBackdropBrush();
            target.Root = sprite;
        }
    }
}
