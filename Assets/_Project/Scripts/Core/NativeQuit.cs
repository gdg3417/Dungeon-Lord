using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace DungeonBuilder.M0
{
    /// <summary>Ends the game one frame after it was asked to close. A click on the window's X arrives while Windows
    /// still handles that click. When Unity quits at that moment, its last message is lost: the window goes away, but the
    /// program waits forever. Seen in Preview 1 with Unity 6000.3.2f1, after everything had been saved.</summary>
    internal sealed class NativeQuit : MonoBehaviour
    {
        private static bool asked, now;
#if !UNITY_EDITOR
        private static bool begun;
#endif
        private static int code;

        /// <summary>From the first moment of the game, so that a start that fails also ends well. Never in the Editor.</summary>
        internal static void Begin()
        {
#if !UNITY_EDITOR
            if (begun) return;
            begun = true;
            Application.wantsToQuit += Allow;
            DontDestroyOnLoad(new GameObject(nameof(NativeQuit), typeof(NativeQuit)));
#endif
        }

        /// <summary>Ends the program with a result, for the speed check.</summary>
        internal static void End(int result) { code = result; Application.Quit(result); }

        /// <summary>Everything is saved and the program is ending. In 1 of 70 closings with the X, Unity still waited forever
        /// after its own scripts had ended. So Windows itself ends the program when it is still there after this time. The
        /// timer calls Windows directly, because no script runs any more at that point.</summary>
        internal static void EndWithin(double seconds)
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            const uint onlyOnce = 0x8, inTimerThread = 0x20;
            var end = GetProcAddress(GetModuleHandleW("kernel32.dll"), "TerminateProcess");
            if (end != IntPtr.Zero)
                CreateTimerQueueTimer(out _, IntPtr.Zero, end, GetCurrentProcess(), (uint)Math.Ceiling(seconds * 1000d), 0, onlyOnce | inTimerThread);
#endif
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        // A timer calls (parameter, true) and TerminateProcess takes (program, exit code). The exit code has no meaning here.
        [DllImport("kernel32", SetLastError = true)]
        private static extern bool CreateTimerQueueTimer(out IntPtr timer, IntPtr queue, IntPtr call, IntPtr parameter, uint due, uint period, uint flags);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandleW(string name);
        [DllImport("kernel32", CharSet = CharSet.Ansi)] private static extern IntPtr GetProcAddress(IntPtr module, string name);
        [DllImport("kernel32")] private static extern IntPtr GetCurrentProcess();
#endif

        private static bool Allow()
        {
            if (now) return true;
            asked = true;
            Application.runInBackground = true; // The next frame must also come when another window is in front.
            return false;
        }

        private void Update()
        {
            if (!asked || now) return;
            // Until the last save is done, the window stays and says so.
            var root = GameRoot.Instance;
            if (root != null && !root.NativeMayEnd()) return;
            now = true;
            Application.Quit(code);
        }
    }
}
