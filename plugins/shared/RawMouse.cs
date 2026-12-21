// Shared by the official plugins: the mouse as the hardware reports it (raw input), without Windows pointer speed
// or acceleration, the same way games read it. Only while a page asks for it, and only inside Quillion's window.
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Quillion.Kit
{
    public sealed class RawMouse : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct RID { public ushort Page, Usage; public uint Flags; public IntPtr Target; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RID[] d, uint n, uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint cmd, byte[] data, ref uint size, uint header);
        const int WM_INPUT = 0x00FF; const uint RID_INPUT = 0x10000003, RIDEV_REMOVE = 0x1;

        HwndSource src;
        /// Each report of the mouse: how far it moved (counts) and the button flags (1 = left down, 2 = left up).
        public event Action<int, int, int> Moved;

        public RawMouse(Window w)
        {
            src = (HwndSource)PresentationSource.FromVisual(w);
            if (src == null) throw new InvalidOperationException("No window.");
            var d = new[] { new RID { Page = 1, Usage = 2, Flags = 0, Target = src.Handle } };
            if (!RegisterRawInputDevices(d, 1, (uint)Marshal.SizeOf(typeof(RID)))) throw new InvalidOperationException("Windows did not give the raw mouse.");
            src.AddHook(Hook);
        }

        IntPtr Hook(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg != WM_INPUT) return IntPtr.Zero;
            uint head = (uint)(IntPtr.Size == 8 ? 24 : 16), size = 0;
            GetRawInputData(l, RID_INPUT, null, ref size, head);
            if (size == 0 || size > 256) return IntPtr.Zero;
            var b = new byte[size];
            if (GetRawInputData(l, RID_INPUT, b, ref size, head) != size) return IntPtr.Zero;
            if (BitConverter.ToInt32(b, 0) != 0) return IntPtr.Zero; // 0 = mouse
            int o = (int)head; ushort flags = BitConverter.ToUInt16(b, o);
            if ((flags & 1) != 0) return IntPtr.Zero;                // absolute (tablets, remote desktop): not a mouse to measure
            int buttons = BitConverter.ToUInt16(b, o + 4), dx = BitConverter.ToInt32(b, o + 12), dy = BitConverter.ToInt32(b, o + 16);
            var m = Moved; if (m != null) m(dx, dy, buttons);
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            if (src == null) return;
            try { src.RemoveHook(Hook); } catch { }
            try { RegisterRawInputDevices(new[] { new RID { Page = 1, Usage = 2, Flags = RIDEV_REMOVE, Target = IntPtr.Zero } }, 1, (uint)Marshal.SizeOf(typeof(RID))); } catch { }
            src = null;
        }

        /// Reports per second, rounded to what mice use (125, 250, 500, 1000 ... Hz). counts = reports in each 100 ms with movement.
        public static int Rate(System.Collections.Generic.List<int> counts)
        {
            var busy = new System.Collections.Generic.List<int>(); foreach (var c in counts) if (c >= 5) busy.Add(c);
            if (busy.Count < 5) return 0;
            busy.Sort(); double hz = busy[(int)(busy.Count * 0.75)] * 10.0;
            int best = 0; double near = double.MaxValue;
            foreach (var s in new[] { 125, 250, 500, 1000, 2000, 4000, 8000 }) { double d = Math.Abs(Math.Log(hz / s)); if (d < near) { near = d; best = s; } }
            return near < Math.Log(1.3) ? best : (int)Math.Round(hz);
        }
    }
}
