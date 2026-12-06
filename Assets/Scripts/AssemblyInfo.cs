// 에디터 검사(Assembly-CSharp-Editor)가 런타임의 internal 훅을 리플렉션 대신 컴파일 타임에 참조하게 한다.
// 이름이 바뀌면 스위트의 원인 모를 NRE 대신 컴파일 오류로 드러난다. 배포판 API는 public만 쓴다.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Assembly-CSharp-Editor")]
