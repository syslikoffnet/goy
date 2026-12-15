using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// CI helper: the main scene is generated in a separate pre-build step
/// (see unity-ci.yml). This hook only validates that the scene exists and
/// keeps the build settings in sync — generation itself must NOT run here,
/// inside the build session.
/// </summary>
public static class CIAutoSetup
{
    private const string MainScenePath = "Assets/Scenes/BattlegroundX_Main.unity";

    [InitializeOnLoadMethod]
    private static void EnsureBuildScenesInBatchMode()
    {
        if (!Application.isBatchMode)
            return;

        if (!File.Exists(MainScenePath))
            Debug.LogError("[CI] Scene file missing (run the scene generation step first): " + MainScenePath);

        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(MainScenePath, true)
        };
    }
}
