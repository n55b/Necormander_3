using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;

public static class PixelBenchmarkBuild
{
    public static void Run() => Build(BuildOptions.None,"Builds/PixelBench/PixelBench.exe");
    // 개발 빌드는 'GC Allocated In Frame'·프로파일러 마커가 살아 있는 계수 전용 판이다.
    // 배포 판 시간 비교를 덮지 않도록 다른 폴더에 쓴다(-DevelopmentBench가 부른다).
    public static void RunDevelopment() => Build(BuildOptions.Development,"Builds/PixelBenchDev/PixelBench.exe");
    private static void Build(BuildOptions flags,string location)
    {
        if (PlayerSettings.companyName!="NecromanderVerification")
            throw new InvalidOperationException("Build the benchmark in an isolated verification workspace.");
        bool previous=PlayerSettings.enableFrameTimingStats;
        try
        {
            PlayerSettings.enableFrameTimingStats=true;
            var timer = AssetImporter.GetAtPath("Assets/Plugins/x86_64/PixelGpuTimer.dll") as PluginImporter;
            if (timer != null && !timer.isPreloaded) { timer.isPreloaded=true; timer.SaveAndReimport(); }
            var options=new BuildPlayerOptions { scenes=EditorBuildSettings.scenes.Where(s=>s.enabled).Select(s=>s.path).ToArray(),
                locationPathName=location,target=BuildTarget.StandaloneWindows64,
                options=flags,extraScriptingDefines=System.IO.File.Exists("Assets/Plugins/x86_64/PixelGpuTimer.dll") ? new[]{"NECRO_RENDER_BENCH","PIXEL_GPU_TIMER"} : new[]{"NECRO_RENDER_BENCH"} };
            var report=BuildPipeline.BuildPlayer(options);
            if(report.summary.result!=BuildResult.Succeeded) throw new InvalidOperationException("Pixel benchmark build failed.");
        }
        finally { PlayerSettings.enableFrameTimingStats=previous; }
    }
}
