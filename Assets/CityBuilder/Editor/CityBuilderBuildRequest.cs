using System;
using System.IO;
using UnityEditor;

namespace CityBuilder.Editor
{
    [InitializeOnLoad]
    internal static class CityBuilderBuildRequest
    {
        private const string RequestPath = "Library/CityBuilderBuild.request";
        private const string ResultPath = "Builds/Android/CityBuilder-16.result.txt";

        static CityBuilderBuildRequest()
        {
            EditorApplication.update += Process;
        }

        private static void Process()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || !File.Exists(RequestPath)) return;
            File.Delete(RequestPath);
            try
            {
                CityBuilderSetup.BuildAndroidApk();
                File.WriteAllText(ResultPath, "Succeeded");
            }
            catch (Exception exception)
            {
                File.WriteAllText(ResultPath, exception.ToString());
                UnityEngine.Debug.LogException(exception);
            }
        }
    }
}
