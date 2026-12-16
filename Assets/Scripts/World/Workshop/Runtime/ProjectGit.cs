#if UNITY_EDITOR || LEVEL_WORKSHOP
// git 프로세스 실행은 제작실(영구 삭제)과 DATA 굽기만 쓴다. 배포판에는 컴파일하지 않는다.
using System.Diagnostics;
using System.IO;

// Git 명령 하나를 체크아웃에서 실행한다. 새 콘텐츠의 영구 삭제(ProjectContentVariants)와 DATA 굽기(ProjectDataBake)가
// "아직 커밋한 적 없는 폴더인가"를 확인할 때 쓴다. 옛 ProjectGitReview(Git 충돌 화면)는 Legacy/Workshop에 보관했고 이 함수만 남겼다.
internal static class ProjectGit
{
    // 자동 점검('그리기 · <화면>' 측정 줄, 아이템 검사의 '삭제된 새 아이템 상세는 다시 그려도 git 0')이 읽는 실행 횟수. 동작에는 쓰지 않는다.
    internal static int Runs;
    // timeoutMs: 자격 증명 창·잠긴 index·네트워크 드라이브에서 git이 멈추면 제작실 화면(메인 스레드)이 같이 멈춘다.
    // 시간이 지나면 git을 끝내고 IOException을 던진다. 호출부(PurgeBlocker·GitBlocker)는 IOException을 막는 이유 문장으로 바꾼다.
    internal static string Run(string arguments,string checkout=null,int timeoutMs=10000)
    {
        Runs++;
        var start=new ProcessStartInfo("git","--literal-pathspecs "+arguments) {WorkingDirectory=checkout ?? ProjectDataConnection.Checkout,
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=System.Text.Encoding.UTF8,StandardErrorEncoding=System.Text.Encoding.UTF8};
        using var git=Process.Start(start);
        // 두 출력을 모두 비동기로 읽는다: 한쪽을 동기로 읽으면 그 읽기가 WaitForExit(timeout) 앞에서 끝없이 멈출 수 있다.
        var output=git.StandardOutput.ReadToEndAsync();
        var errors=git.StandardError.ReadToEndAsync();
        if(!git.WaitForExit(timeoutMs))
        {
            // Kill(true)(자식 프로세스까지)는 Unity의 .NET Standard 2.1에 없다. git 하나만 끝내고 남은 읽기는 기다리지 않고 버린다.
            try{ git.Kill(); } catch(System.InvalidOperationException){}   // 그 사이에 끝났으면 이미 없다
            throw new IOException("git "+arguments+" · "+timeoutMs/1000+"초 안에 끝나지 않았습니다.");
        }
        if(git.ExitCode!=0) throw new IOException(errors.GetAwaiter().GetResult());
        return output.GetAwaiter().GetResult();   // 프로세스가 끝났으므로 남은 출력은 파이프가 닫히는 대로 돌아온다
    }
}
#endif
