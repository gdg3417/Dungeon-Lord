#if UNITY_EDITOR || DUNGEON_LORD_NATIVE_PREVIEW
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using UnityEngine;

namespace DungeonBuilder.M0
{
    /// <summary>
    /// The picture check of the native preview (native_preview.json, started with -pictureCheck). It opens its own save, zooms the
    /// map in both directions, before, during and after a visit, compares every symbol and picture on the screen with what must
    /// be there, writes the result beside its save and closes the program. It needs a graphics card, but no window.
    /// </summary>
    internal sealed class NativePreviewPictureCheck : MonoBehaviour
    {
        internal const string Argument = "-pictureCheck";

        [Serializable]
        internal sealed class Report
        {
            public string Result, Graphics;
            public int Compared, Hidden;
            public string[] Steps, Materials, Wrong;
        }

        private readonly List<string> steps = new List<string>(), wrong = new List<string>();
        private NativePreviewSettings.PictureCheckSettings settings;
        private ProductionDungeonController screen;
        private GameRoot root;
        private int compared, hidden;

        internal void Begin(GameRoot owner, NativePreviewSettings.PictureCheckSettings check)
        {
            root = owner; settings = check;
            StartCoroutine(Check());
        }

        private IEnumerator Check()
        {
            double end = Time.realtimeSinceStartupAsDouble + settings.Seconds;
            while ((screen = FindAnyObjectByType<ProductionDungeonController>())?.World == null || !screen.World.Figures.Any())
            {
                if (Time.realtimeSinceStartupAsDouble > end) { Finish("no dungeon"); yield break; }
                yield return null;
            }
            int Visitors() => screen.World.Figures.Count(figure => figure.ClassId != null);
            yield return Zoom("before");
            while (Visitors() == 0 && Time.realtimeSinceStartupAsDouble < end) yield return null;
            for (int i = 0; i < settings.TimesInVisit && Visitors() > 0; i++)
            {
                yield return Zoom("visit " + (i + 1));
                yield return new WaitForSecondsRealtime((float)settings.SecondsBetween);
            }
            bool seen = steps.Any(step => step.StartsWith("visit", StringComparison.Ordinal));
            while (Visitors() > 0 && Time.realtimeSinceStartupAsDouble < end) yield return null;
            bool left = Visitors() == 0;
            if (seen && left) yield return Zoom("after");
            Finish(wrong.Count > 0 ? "wrong pictures" : !seen ? "no visit" : !left ? "the visit did not end" : "Done");
        }

        private IEnumerator Zoom(string when)
        {
            foreach (var (pixels, symbols) in new[] { (settings.FarPixels, true), (settings.NearPixels, false), (settings.FarPixels, true), (settings.NearPixels, false) })
            {
                string name = when + (symbols ? " far" : " near");
                using (var check = screen.CheckPictures(pixels, symbols))
                {
                    var result = check.Compare(symbols);
                    compared += result.Compared; hidden += result.Hidden;
                    steps.Add(name + ": " + result.Compared + " compared, " + result.Hidden + " hidden, " + result.Wrong.Count + " wrong");
                    wrong.AddRange(result.Wrong.Select(text => name + ": " + text));
                    File.WriteAllBytes(Path.Combine(Folder, Path.GetFileNameWithoutExtension(settings.ReportFileName) + "." + steps.Count.ToString("00") + ".png"), check.Picture());
                }
                yield return null; yield return null;
            }
        }

        private string Folder => Path.GetDirectoryName(root.Native.SavePath);

        private void Finish(string result)
        {
            File.WriteAllText(Path.Combine(Folder, settings.ReportFileName), JsonUtility.ToJson(new Report {
                Result = result, Graphics = SystemInfo.graphicsDeviceVersion, Compared = compared, Hidden = hidden, Steps = steps.ToArray(), Wrong = wrong.ToArray(),
                Materials = screen == null ? Array.Empty<string>() : screen.World.GetComponentsInChildren<Renderer>(true)
                    .Select(item => item.name + ": " + item.sharedMaterial?.shader.name).Distinct().ToArray()
            }, true));
            NativeQuit.End(result == "Done" ? 0 : 1);
        }
    }
}
#endif
