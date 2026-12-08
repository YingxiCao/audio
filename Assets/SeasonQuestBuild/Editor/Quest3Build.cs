using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;

public static class Quest3Build
{
    [MenuItem("Tools/Group Work/Validate Quest 3 Settings")]
    public static void ValidateSettings()
    {
        var android = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
        if (android == null || !android.InitManagerOnStart || android.Manager == null ||
            !android.Manager.activeLoaders.OfType<OpenXRLoader>().Any())
            throw new BuildFailedException("Android must initialize the OpenXR loader on startup.");

        var xr = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        var quest = xr != null ? xr.GetFeature<MetaQuestFeature>() : null;
        if (quest == null || !quest.enabled ||
            xr.GetFeature<MetaQuestTouchPlusControllerProfile>()?.enabled != true ||
            xr.GetFeature<OculusTouchControllerProfile>()?.enabled != true)
            throw new BuildFailedException("Enable Meta Quest Support, Touch Plus, and Oculus Touch in Android OpenXR settings.");

        using (var serialized = new SerializedObject(quest))
        {
            var devices = serialized.FindProperty("targetDevices");
            bool quest3Enabled = devices != null && Enumerable.Range(0, devices.arraySize)
                .Select(devices.GetArrayElementAtIndex)
                .Any(device => device.FindPropertyRelative("manifestName").stringValue == "eureka" &&
                               device.FindPropertyRelative("enabled").boolValue);
            if (!quest3Enabled)
                throw new BuildFailedException("Select Quest 3 under Android OpenXR > Meta Quest Support > Target Devices.");
        }

        if (PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android) != ScriptingImplementation.IL2CPP ||
            PlayerSettings.Android.targetArchitectures != AndroidArchitecture.ARM64)
            throw new BuildFailedException("Quest 3 requires an ARM64 IL2CPP player.");

        var scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).ToArray();
        if (scenes.Length == 0 || scenes.Any(scene => AssetDatabase.LoadAssetAtPath<SceneAsset>(scene.path) == null))
            throw new BuildFailedException("A build scene is missing.");

        Debug.Log("Quest 3 settings validated. Enabled scenes: " + string.Join(" -> ", scenes.Select(scene => scene.path)));
    }

    [MenuItem("Tools/Group Work/Build Quest 3 APK")]
    public static void BuildApk()
    {
        ValidateSettings();
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
            throw new BuildFailedException("Install Android Build Support, Android SDK & NDK Tools, and OpenJDK for this Unity editor in Unity Hub.");
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            throw new BuildFailedException("Switch to Android in File > Build Profiles, or launch Unity with -buildTarget Android.");

        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-questApk");
        if (index == args.Length - 1)
            throw new BuildFailedException("Supply a file path after -questApk.");

        string output = index >= 0 ? args[index + 1] : "Builds/Quest3/GroupWork.apk";
        string path = Path.GetFullPath(output);
        if (!string.Equals(Path.GetExtension(path), ".apk", StringComparison.OrdinalIgnoreCase))
            throw new BuildFailedException("The output filename must end in .apk.");
        Directory.CreateDirectory(Path.GetDirectoryName(path));

        bool previousBundle = EditorUserBuildSettings.buildAppBundle;
        bool previousExport = EditorUserBuildSettings.exportAsGoogleAndroidProject;
        try
        {
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
                locationPathName = path,
                targetGroup = BuildTargetGroup.Android,
                target = BuildTarget.Android,
                options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("Quest 3 APK build " + report.summary.result + " with " + report.summary.totalErrors + " errors.");
            Debug.Log("Built Quest 3 APK: " + report.summary.outputPath);
        }
        finally
        {
            EditorUserBuildSettings.buildAppBundle = previousBundle;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = previousExport;
        }
    }
}
