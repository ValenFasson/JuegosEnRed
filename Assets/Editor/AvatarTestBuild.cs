using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Build local separado, usando las escenas que ya estan habilitadas en el proyecto.
public static class AvatarTestBuild
{
    [MenuItem("Tools/Prueba avatares/Crear juego para varios jugadores")]
    public static void Run()
    {
        string[] scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
        if (scenes.Length == 0) throw new InvalidOperationException("No hay escenas habilitadas para el build.");
        string folder = Path.Combine(Directory.GetCurrentDirectory(), "Builds", "PruebaAvatares-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(folder);
        string executable = Path.Combine(folder, "PruebaAvatares.exe");
        BuildReport report = BuildPipeline.BuildPlayer(scenes, executable, BuildTarget.StandaloneWindows64, BuildOptions.None);
        Debug.Log("Build de prueba: " + report.summary.result + " - " + executable);
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("No se pudo crear el juego de prueba. Revisar la consola de Unity.");
        if (!Application.isBatchMode) EditorUtility.RevealInFinder(executable);
    }
}
