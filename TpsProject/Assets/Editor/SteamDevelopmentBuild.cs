using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

public sealed class SteamDevelopmentBuild : IPostprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPostprocessBuild(BuildReport report)
    {
        var build = report.summary;
        if ((build.options & BuildOptions.Development) == 0 ||
            (build.platform != BuildTarget.StandaloneWindows64 && build.platform != BuildTarget.StandaloneOSX) ||
            build.GetSubtarget<StandaloneBuildSubtarget>() == StandaloneBuildSubtarget.Server) return;

        const string file = "steam_appid.txt";
        string destination = Path.Combine(Path.GetDirectoryName(build.outputPath), file);
        if (File.Exists(destination) && File.ReadAllText(destination).Trim() != File.ReadAllText(file).Trim())
            throw new BuildFailedException("Conflicting Steam App ID in the build folder. Use a separate development folder.");
        if (!File.Exists(destination)) File.Copy(file, destination);
    }
}
