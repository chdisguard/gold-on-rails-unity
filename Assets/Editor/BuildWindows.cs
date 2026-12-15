using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using GoldOnRails;
public static class BuildWindows {
    const string ScenePath="Assets/Scenes/GoldOnRails.unity";
    [MenuItem("Gold on Rails/Prepare Scene")]
    public static void Scene(){
        Directory.CreateDirectory("Assets/Scenes");
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        new GameObject("Gold on Rails").AddComponent<RailsGame>();
        EditorSceneManager.SaveScene(scene,ScenePath);
        EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(ScenePath,true)};
    }
    [MenuItem("Gold on Rails/Build Windows x64")]
    public static void Build(){
        Scene();
        PlayerSettings.productName="Gold on Rails";
        PlayerSettings.companyName="chdisguard";
        PlayerSettings.bundleVersion="0.1.0";
        PlayerSettings.defaultScreenWidth=1280;
        PlayerSettings.defaultScreenHeight=720;
        PlayerSettings.fullScreenMode=FullScreenMode.Windowed;
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone,BuildTarget.StandaloneWindows64);
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone,ScriptingImplementation.Mono2x);
        PlayerSettings.SetManagedStrippingLevel(UnityEditor.Build.NamedBuildTarget.Standalone,ManagedStrippingLevel.Disabled);
        var report=BuildPipeline.BuildPlayer(new[]{ScenePath},"Build/Windows/GoldOnRails.exe",BuildTarget.StandaloneWindows64,BuildOptions.None);
        if(report.summary.result!=BuildResult.Succeeded)throw new Exception("Windows build: "+report.summary.result);
        Debug.Log("WINDOWS_BUILD_OK: "+report.summary.totalSize);
    }
}
