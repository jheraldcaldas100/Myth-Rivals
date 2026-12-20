using System;
using System.IO;
using MythRivals.Game;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MythRivals.EditorTools
{
    /// <summary>Copia data/griega.json al proyecto antes de jugar o compilar: el balance se edita en un solo sitio.</summary>
    [InitializeOnLoad]
    public sealed class DataSync : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;
        private const string Target = "Assets/Resources/griega.json";

        static DataSync()
        {
            EditorApplication.delayCall += Sync;
            EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.ExitingEditMode) Sync(); };
        }

        public void OnPreprocessBuild(BuildReport report) => Sync();

        public static void Sync()
        {
            string source = Path.GetFullPath("../../data/griega.json");
            if (!File.Exists(source)) throw new FileNotFoundException("No se encuentra " + source);
            string text = File.ReadAllText(source);
            if (File.Exists(Target) && File.ReadAllText(Target) == text) return;
            Directory.CreateDirectory(Path.GetDirectoryName(Target));
            File.WriteAllText(Target, text);
            AssetDatabase.ImportAsset(Target);
        }
    }

    public static class ProjectTools
    {
        private const string Scene = "Assets/Scenes/Juego.unity";

        /// <summary>Deja listo un clon nuevo: ajustes, escena y datos.</summary>
        [MenuItem("Myth Rivals/Preparar proyecto")]
        public static void Setup()
        {
            PlayerSettings.productName = "Myth Rivals";
            PlayerSettings.companyName = "Myth Rivals";
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.defaultWebScreenWidth = 540;
            PlayerSettings.defaultWebScreenHeight = 960;
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true; // funciona en cualquier servidor estático
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.template = "PROJECT:MythRivals";

            Directory.CreateDirectory("Assets/Scenes");
            var s = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" };
            cam.GetComponent<Camera>().orthographic = true;
            cam.transform.position = new Vector3(0, 0, -10);
            new GameObject("Juego", typeof(GameController));
            EditorSceneManager.SaveScene(s, Scene);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) };
            DataSync.Sync();
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Myth Rivals/Compilar versión web")]
        public static void BuildWeb()
        {
            var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { Scene }, target = BuildTarget.WebGL, locationPathName = Path.GetFullPath("../../builds/web"),
            });
            Debug.Log($"Versión web: {r.summary.result}, {r.summary.totalSize / 1048576} MB, {r.summary.totalTime}");
            if (r.summary.result != BuildResult.Succeeded) throw new Exception("Falló la compilación web");
        }
    }
}
