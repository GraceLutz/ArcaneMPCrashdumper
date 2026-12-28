using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ArcaneCrashOlvaso
{
    /// <summary>
    /// Lets files be dropped anywhere on a window. AllowDrop is not used: Windows blocks it when this program runs as
    /// administrator and Explorer does not. The older WM_DROPFILES can be let through in that case.
    /// </summary>
    internal sealed class FileDrop : IMessageFilter
    {
        private const int WM_COPYGLOBALDATA = 0x0049; // undocumented, carries the file names between processes
        private const int WM_COPYDATA = 0x004A;
        private const int WM_DROPFILES = 0x0233;
        private const uint MSGFLT_ALLOW = 1;
        private const uint AskCount = 0xFFFFFFFF;

        private readonly Action<string[]> dropped;

        private FileDrop(Action<string[]> dropped)
        {
            this.dropped = dropped;
        }

        /// <summary>Call this after all controls were added and before the window is shown.</summary>
        public static void Enable(Control window, Action<string[]> dropped)
        {
            Accept(window);
            Application.AddMessageFilter(new FileDrop(dropped));
        }

        private static void Accept(Control control)
        {
            control.HandleCreated += (s, e) =>
            {
                foreach (uint message in new uint[] { WM_DROPFILES, WM_COPYDATA, WM_COPYGLOBALDATA })
                    ChangeWindowMessageFilterEx(control.Handle, message, MSGFLT_ALLOW, IntPtr.Zero);
                DragAcceptFiles(control.Handle, true);
            };
            foreach (Control child in control.Controls) Accept(child);
        }

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != WM_DROPFILES) return false;
            var paths = new string[DragQueryFile(m.WParam, AskCount, null, 0)];
            for (uint i = 0; i < paths.Length; i++)
            {
                var path = new StringBuilder((int)DragQueryFile(m.WParam, i, null, 0) + 1);
                DragQueryFile(m.WParam, i, path, (uint)path.Capacity);
                paths[i] = path.ToString();
            }
            DragFinish(m.WParam);
            if (paths.Length > 0) dropped(paths);
            return true;
        }

        [DllImport("user32.dll")]
        private static extern bool ChangeWindowMessageFilterEx(IntPtr window, uint message, uint action, IntPtr status);

        [DllImport("shell32.dll")]
        private static extern void DragAcceptFiles(IntPtr window, bool accept);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint DragQueryFile(IntPtr drop, uint index, StringBuilder path, uint size);

        [DllImport("shell32.dll")]
        private static extern void DragFinish(IntPtr drop);
    }
}
