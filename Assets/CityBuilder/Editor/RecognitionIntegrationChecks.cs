using System;
using System.IO;
using UnityEditor;

namespace CityBuilder.Editor
{
    public static class RecognitionIntegrationChecks
    {
        public static void Batch()
        {
            BuildingCatalogGenerator.Generate();
            Run();
            CityBuilderChecks.Run();
            CityRecognitionChecks.Run();
            CityTutorialChecks.Run();
            CityRecognitionChecks.CompileAndroid();
            File.WriteAllText("Docs/Validation/IntegrationComplete.txt",DateTime.UtcNow.ToString("O")+"\nAll selected checks passed; no device/camera validation.");
        }
        public static void ValidateAndPlay() { Batch(); RecognitionPlaySmoke.Start(); }
        [MenuItem("Tools/City Builder/Recognition/Run Companion Integration Checks")]
        public static void Run()
        {
            Update20261130Checks.Run();
        }
    }
}
