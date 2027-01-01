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
        CompositionRoundedRectangleGeometry shape;
        public void Dispose()
        {
            // The dispatcher queue is shared by all layers on this UI thread.
            Release(target);
            Release(sprite);
            Release(shape);
            shape = null;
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
            shape.Size = sprite.Size;
            shape.CornerRadius = new Vector2(radius, radius);
        }

        // During in-place page changes only the bottom edge moves.
        public void SetHeight(float height)
        {
            var size = sprite.Size;
            if (size.Y == height) return;
            size.Y = height;
            sprite.Size = shape.Size = size;
        }

        public void Fade(float value)
        {
            sprite.Opacity = value;
        }

        public void Place(float x, float y, float centerX, float centerY)
        {
            sprite.Offset = new Vector3(x, y, 0);
            sprite.CenterPoint = new Vector3(centerX - x, centerY - y, 0);
        }

        public void Transform(float scale, float opacity)
        {
            sprite.Scale = new Vector3(scale, scale, 1);
            sprite.Opacity = opacity;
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
            shape = c.CreateRoundedRectangleGeometry();
            shape.Size = sprite.Size;
            shape.CornerRadius = new Vector2(radius, radius);
            sprite.Clip = c.CreateGeometricClip(shape);
            sprite.Brush = c.CreateHostBackdropBrush();
            target.Root = sprite;
        }
    }
}
