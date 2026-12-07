#if UNITY_EDITOR || LEVEL_WORKSHOP
// git 프로세스 실행은 제작실(영구 삭제)과 DATA 굽기만 쓴다. 배포판에는 컴파일하지 않는다.
using System.Diagnostics;
using System.IO;

// Git 명령 하나를 체크아웃에서 실행한다. 새 콘텐츠의 영구 삭제(ProjectContentVariants)와 DATA 굽기(ProjectDataBake)가
// "아직 커밋한 적 없는 폴더인가"를 확인할 때 쓴다. 옛 ProjectGitReview(Git 충돌 화면)는 Legacy/Workshop에 보관했고 이 함수만 남겼다.
internal static class ProjectGit
{
    // 자동 점검의 측정 줄('그리기 · <화면>', '삭제된 새 아이템 상세 git runs')이 읽는 실행 횟수. 동작에는 쓰지 않는다.
    internal static int Runs;
    internal static string Run(string arguments,string checkout=null)
    {
        Runs++;
        var start=new ProcessStartInfo("git","--literal-pathspecs "+arguments) {WorkingDirectory=checkout ?? ProjectDataConnection.Checkout,
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=System.Text.Encoding.UTF8,StandardErrorEncoding=System.Text.Encoding.UTF8};
        using var git=Process.Start(start);
        var errors=git.StandardError.ReadToEndAsync();
        string result=git.StandardOutput.ReadToEnd();
        git.WaitForExit();
        if(git.ExitCode!=0) throw new IOException(errors.GetAwaiter().GetResult());
        return result;
    }
}
#endif
