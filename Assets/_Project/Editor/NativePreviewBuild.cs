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
        if (settings == null || !NativePlay.IsAllowed(settings.ProductName, Path.Combine(directory, settings.SaveFileName)))
            throw new InvalidOperationException(NativePlay.NotAllowedReason);
        if (Directory.Exists(directory) && Directory.GetFileSystemEntries(directory).Length != 0)
            throw new InvalidOperationException("native.preview.output_not_empty");
        Directory.CreateDirectory(directory);

        DevelopmentBuildUtility.ValidateEditModeTestsEditorGuarded();
        DevelopmentBuildUtility.ValidateBuildSupport(BuildTarget.StandaloneWindows64);
        DevelopmentBuildUtility.EnsureActiveBuildTarget(BuildTarget.StandaloneWindows64);
        string[] scenes = DevelopmentBuildUtility.GetEnabledScenePathsFromEditorBuildSettings();
        DevelopmentBuildUtility.ValidateBootstrapOnlySceneAllowlist(scenes);
        string product = PlayerSettings.productName, program = settings.ProductName + ".exe";
        try
        {
            PlayerSettings.productName = settings.ProductName;
            var build = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = scenes, locationPathName = Path.Combine(directory, program), target = BuildTarget.StandaloneWindows64,
                // Not a development build: only that opens a network port, and Windows then asks about the network.
                options = BuildOptions.None, extraScriptingDefines = new[] { Symbol }
            });
            File.WriteAllText(Path.Combine(directory, "build-report.json"), JsonUtility.ToJson(new Report {
                Product = settings.ProductName, SaveFile = settings.SaveFileName, Program = program,
                Result = build.summary.result.ToString(), Editor = Application.unityVersion, Define = Symbol,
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
