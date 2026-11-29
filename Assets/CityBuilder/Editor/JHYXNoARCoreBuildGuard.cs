using System.IO;
using easyar;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace CityBuilder.Editor
{
    // Fail before building if a later import reintroduces either ARCore distribution route.
    public sealed class JHYXNoARCoreBuildGuard : IPreprocessBuildWithReport
    {
        public int callbackOrder => -1000;
        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform == BuildTarget.Android) CheckConfiguration();
        }

        public static void CheckConfiguration()
        {
            var settings = AssetDatabase.LoadAssetAtPath<EasyARSettings>("Assets/XR/Settings/EasyAR Settings.asset");
            if (!settings || settings.ARCoreSDK != EasyARSettings.ARCoreType.External)
                throw new BuildFailedException("ARCore is prohibited: EasyAR ARCoreSDK must remain External.");
            foreach (var file in new[] { "Packages/manifest.json", "Packages/packages-lock.json" })
                if (File.Exists(file) && File.ReadAllText(file).Contains("com.unity.xr.arcore"))
                    throw new BuildFailedException("ARCore is prohibited: remove com.unity.xr.arcore from " + file);
        }
    }
}
