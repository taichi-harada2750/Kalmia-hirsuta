using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// 展示用Windows Playerビルドを既存ビルドを保持した別出力先へ作成するEditorユーティリティです（Phase 3.2）。
/// </summary>
public static class KalmiaExhibitionBuild
{
    private const string DefaultOutputRelativePath = "Builds/Phase3_2/Kalmia-hirsuta.exe";

    [MenuItem("Tools/Kalmia/Build/Build Windows Exhibition Player (Phase 3.2)")]
    public static void BuildWindowsExhibitionMenu()
    {
        BuildWindowsPlayer(DefaultOutputRelativePath);
    }

    public static void BuildWindowsExhibitionBatch()
    {
        string outputPath = DefaultOutputRelativePath;
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "-buildOutput", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(args[i + 1]))
            {
                outputPath = args[i + 1];
                break;
            }
        }

        BuildWindowsPlayer(outputPath);
    }

    private static void BuildWindowsPlayer(string outputPath)
    {
        string[] enabledScenes = EditorBuildSettings.scenes
            .Where(s => s != null && s.enabled && !string.IsNullOrEmpty(s.path))
            .Select(s => s.path)
            .ToArray();

        if (enabledScenes.Length == 0)
            throw new InvalidOperationException("EditorBuildSettings に有効なシーンが登録されていません。");

        string fullOutputPath = Path.GetFullPath(outputPath);
        string outputDir = Path.GetDirectoryName(fullOutputPath);
        if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
            Directory.CreateDirectory(outputDir);

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = enabledScenes,
            locationPathName = fullOutputPath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };

        Debug.Log($"[KalmiaExhibitionBuild] Starting Windows64 build -> {fullOutputPath} (scenes: {string.Join(", ", enabledScenes)})");
        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        if (summary.result != BuildResult.Succeeded)
        {
            Debug.LogError($"[KalmiaExhibitionBuild] Build failed: {summary.result} (errors={summary.totalErrors}, warnings={summary.totalWarnings})");
            if (Application.isBatchMode)
                EditorApplication.Exit(1);
            return;
        }

        Debug.Log($"[KalmiaExhibitionBuild] Build succeeded: {fullOutputPath} ({summary.totalSize} bytes, {summary.totalTime.TotalSeconds:F1}s, warnings={summary.totalWarnings})");
    }
}
