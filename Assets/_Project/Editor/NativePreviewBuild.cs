#if UNITY_EDITOR
using System;
using System.IO;
using DungeonBuilder.M0.EditorTools;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Builds the native preview: a separate Windows program with its own product name and save file, so that Windows gives
/// it its own save folder. Run with -executeMethod NativePreviewBuild.Build -previewOutput [empty folder].
/// With -normalGameAs [product name] it builds the normal game, without anything of the preview, for a test under that name.
/// The real name is refused: such a program would play in the folder of the player.
/// </summary>
public static class NativePreviewBuild
{
    private const string Symbol = "DUNGEON_LORD_NATIVE_PREVIEW";

    [Serializable] private sealed class Report
    {
        public string Product, SaveFile, Program, Result, Editor, Define;
        public int Errors;
        public bool Development;
    }

    public static void Build()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-previewOutput");
        if (index < 0 || index == args.Length - 1) throw new ArgumentException("-previewOutput");
        string directory = Path.GetFullPath(args[index + 1]);
        var settings = NativePreviewSettings.Load(AssetDatabase.LoadAssetAtPath<TextAsset>(NativePreviewSettings.ProductionPath));
        int normal = Array.IndexOf(args, "-normalGameAs");
        string name = normal < 0 ? settings?.ProductName : normal < args.Length - 1 ? args[normal + 1] : null;
        string save = normal < 0 ? settings?.SaveFileName : JsonUtility.FromJson<DungeonBuilder.M0.BuildConfig>(
            File.ReadAllText("Assets/_Project/Data/Bootstrap/build_config.json")).save.nativeFileName;
        if (settings == null || name == null || !NativePlay.IsAllowed(name, Path.Combine(directory, save)))
            throw new InvalidOperationException(NativePlay.NotAllowedReason);
        if (Directory.Exists(directory) && Directory.GetFileSystemEntries(directory).Length != 0)
            throw new InvalidOperationException("native.preview.output_not_empty");
        Directory.CreateDirectory(directory);

        DevelopmentBuildUtility.ValidateEditModeTestsEditorGuarded();
        DevelopmentBuildUtility.ValidateBuildSupport(BuildTarget.StandaloneWindows64);
        DevelopmentBuildUtility.EnsureActiveBuildTarget(BuildTarget.StandaloneWindows64);
        string[] scenes = DevelopmentBuildUtility.GetEnabledScenePathsFromEditorBuildSettings();
        DevelopmentBuildUtility.ValidateBootstrapOnlySceneAllowlist(scenes);
        string product = PlayerSettings.productName, program = name + ".exe";
        try
        {
            PlayerSettings.productName = name;
            var build = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = scenes, locationPathName = Path.Combine(directory, program), target = BuildTarget.StandaloneWindows64,
                // Not a development build: only that opens a network port, and Windows then asks about the network.
                options = BuildOptions.None, extraScriptingDefines = normal < 0 ? new[] { Symbol } : new string[0]
            });
            File.WriteAllText(Path.Combine(directory, "build-report.json"), JsonUtility.ToJson(new Report {
                Product = name, SaveFile = save, Program = program,
                Result = build.summary.result.ToString(), Editor = Application.unityVersion, Define = normal < 0 ? Symbol : string.Empty,
                Errors = (int)build.summary.totalErrors, Development = (build.summary.options & BuildOptions.Development) != 0
            }, true));
            if (build.summary.result != BuildResult.Succeeded || build.summary.totalErrors != 0)
                throw new InvalidOperationException("native.preview.build_failed");
        }
        finally
        {
            PlayerSettings.productName = product;
            AssetDatabase.SaveAssets();
        }
    }
}
#endif
