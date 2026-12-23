#if UNITY_EDITOR || DUNGEON_LORD_NATIVE_PREVIEW
using UnityEngine;

namespace DungeonBuilder.M0
{
    /// <summary>Ends the preview one frame after it was asked to close. A click on the window's X arrives while Windows
    /// still handles that click. When Unity quits at that moment, its last message is lost: the window goes away, but the
    /// program waits forever. Seen in Preview 1 with Unity 6000.3.2f1, after everything had been saved.</summary>
    internal sealed class NativePreviewQuit : MonoBehaviour
    {
        private static bool asked, now;
        private static int code;

#if !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Begin()
        {
            Application.wantsToQuit += Allow;
            DontDestroyOnLoad(new GameObject(nameof(NativePreviewQuit), typeof(NativePreviewQuit)));
        }
#endif

        /// <summary>Ends the program with a result, for the speed check.</summary>
        internal static void End(int result) { code = result; Application.Quit(result); }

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
            now = true;
            Application.Quit(code);
        }
    }
}
#endif
