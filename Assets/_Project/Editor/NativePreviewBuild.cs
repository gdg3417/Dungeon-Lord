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
/// The real name is refused there: such a program would play in the folder of the player.
/// With -gameOutput [empty folder] <see cref="BuildGame"/> builds the real game for the player: its own name and save, a release
/// build, nothing of the preview. It only builds. No test and no tool starts that program.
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
        string save = normal < 0 ? settings?.SaveFileName : NormalSave();
        if (settings == null || name == null || !NativePlay.IsAllowed(name, Path.Combine(directory, save)))
            throw new InvalidOperationException(NativePlay.NotAllowedReason);
        Build(directory, name, save, normal < 0 ? Symbol : string.Empty);
    }

    public static void BuildGame()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-gameOutput");
        if (index < 0 || index == args.Length - 1) throw new ArgumentException("-gameOutput");
        DevelopmentBuildUtility.ValidateProjectIdentity(PlayerSettings.companyName, NativePlay.NormalProduct,
            PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Standalone));
        Build(Path.GetFullPath(args[index + 1]), NativePlay.NormalProduct, NormalSave(), string.Empty);
    }

    [MenuItem("Dungeon Lord/Build/Windows 64-bit Game (release)")]
    public static void BuildGameMenu()
    {
        string directory = EditorUtility.OpenFolderPanel("Empty folder for the game", string.Empty, string.Empty);
        if (!string.IsNullOrEmpty(directory)) Build(Path.GetFullPath(directory), NativePlay.NormalProduct, NormalSave(), string.Empty);
    }

    private static string NormalSave() => JsonUtility.FromJson<DungeonBuilder.M0.BuildConfig>(
        File.ReadAllText("Assets/_Project/Data/Bootstrap/build_config.json")).save.nativeFileName;

    private static void Build(string directory, string name, string save, string define)
    {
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
                options = BuildOptions.None, extraScriptingDefines = define.Length == 0 ? new string[0] : new[] { define }
            });
            File.WriteAllText(Path.Combine(directory, "build-report.json"), JsonUtility.ToJson(new Report {
                Product = name, SaveFile = save, Program = program,
                Result = build.summary.result.ToString(), Editor = Application.unityVersion, Define = define,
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
