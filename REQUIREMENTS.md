# NCURITY Terminal 요구사항

- 제품명: NCURITY Terminal
- 회사: NCURITY
- 문서 버전: Phase 0
- 제품 버전 시작: 0.1.0
- 작성일: 2026-12-21
- 상태: 요구사항은 축소하지 않는다. 실행하지 않은 검증은 성공으로 보지 않는다.

## 1. 제품 목표

Windows 10/11 x64에서 네트워크/보안 엔지니어가 매일 쓰는 Xshell(SSH/Serial), Xftp(SFTP), Windows 원격 데스크톱(RDP)을 하나의 제품으로 대체한다.

참고 제품은 Xshell, Xftp, Remote Desktop Manager이다. 이들 제품의 시각 디자인은 복사하지 않는다.

품질 기준은 고객사 현장의 실제 운영 사용이다. 데모, 목업, 프로토타입으로 출시하지 않는다.

## 2. 배포와 운영 제약

- 기본 UI 언어는 한국어이며 영어로 전환할 수 있어야 한다.
- 오프라인으로 동작해야 한다.
- 계정, 클라우드, 라이선스 서버, 세션/연결 개수 제한, 광고, Free/Trial 표시가 없어야 한다.
- 관리자 권한 없이 실행되어야 한다.
- 폐쇄망에서 동작해야 한다.
- 텔레메트리가 없어야 한다.
- 사용자 데이터나 로그를 외부로 보내면 안 된다.
- 출시되는 모든 컨트롤은 실제로 동작해야 한다.
- 제3자 라이선스 고지를 지켜야 한다.
- 비밀값, 고객 데이터, 서명 키를 저장소에 커밋하면 안 된다.
- 사용자 동의 없이 원격 저장소에 Push하거나 외부에 배포하면 안 된다.
- 실제 고객 장비나 운영 장비에 연결해 검증하면 안 된다.

## 3. 세션 관리

- 고객 폴더를 지원한다.
- 검색, 즐겨찾기, 가져오기/내보내기를 지원한다.
- 자격 증명을 세션/고객 단위로 격리한다.
- 개인정보 보호 모드를 제공한다.
- 시작 시 자동 연결을 하지 않는다.

## 4. SSH

지원해야 하는 인증과 연결:

- 비밀번호
- 공개키
- keyboard-interactive
- MFA/OTP
- SSH agent
- jump host
- proxy
- 포트 포워딩
- 호스트 키 검사. 호스트 키가 바뀌면 연결을 차단한다.

터미널과 문자:

- UTF-8 및 CP949/EUC-KR
- xterm/VT
- ANSI 16/256/truecolor
- 검색
- 로깅

다음 환경에서 동작해야 한다.

- F5 BIG-IP Advanced Shell
- tmsh
- bash
- vi/vim
- top
- less
- tail -f
- tcpdump
- 네트워크 장비 CLI

SSH 라이브러리 선택 조건:

- 하나의 인증된 SSH 전송 위에서 Shell 채널과 SFTP 서브시스템 채널을 동시에 열 수 있어야 한다.
- 이 조건을 만족하지 못하면 다른 라이브러리를 선택한다.
- SFTP를 다시 열기 위해 평문 비밀번호를 보관하면 안 된다.
- SSH 암호와 인증을 직접 구현하지 않는다.

## 5. SFTP / SCP

SFTP는 드래그 앤 드롭이 쉬워야 한다.

**사용자가 SFTP에서 파일을 드래그하면 그 파일은 이동되어야 한다.**

추가 요구:

- 기존 SSH 세션에서 두 번째 로그인 없이 SFTP를 열 수 있어야 한다.
- SFTP 열기 수단: 툴바, 탭 컨텍스트 메뉴, 단축키, 분할 보기.
- SFTP를 닫아도 SSH 셸 연결은 유지되어야 한다.
- SCP를 지원한다. SCP 경로 처리에서 명령 주입이 생기면 안 된다.

같은 파일시스템 안의 드래그 이동은 원격 rename으로 처리한다. 로컬-원격처럼 파일시스템이 다른 경우에는 전송이 끝난 뒤에만 원본을 지워 이동과 같은 결과를 만든다. 복사가 기본 동작이 되어서는 안 된다.

## 6. 실시간 터미널 하이라이트와 테마

이 기능은 최우선이다.

분석 대상 원본 파일(원본을 수정하지 않는다):

- `references/xshell/Ejes.hls`
- `references/xshell/New Highlight Set (Sample).hls`
- `references/xshell/SJSONG_Black 1.scs`
- `references/xshell/White on Black.scs`
- `references/xshell/XTerm.scs`

사용자 메모. 실제 파일이 오면 파일과 대조한다. 파일이 없으면 규칙을 지어내지 않는다.

- UTF-16 LE BOM, INI 구조
- HLS Version=1.1. Ejes.hls 키워드 18개. Sample 키워드 5개.
- 필드: Keyword, Description, Enable, UseRegex, CaseSens, TermBackColor, TextColorIndex, BackColorIndex, Bold, Italic, Underline, Strikeout, Colors, Count, Version
- Ejes.hls는 [info]와 [Colors] 뒤에 Keyword 섹션이 있다. [info]가 마지막이라고 가정하지 않는다. 파일 전체를 스캔하고 키워드 번호로 정렬한다.
- 앞뒤 공백, 대소문자, 문장부호, 특수문자, 이스케이프를 보존한다.
- 가져오기 중 의심스러운 정규식을 자동 수정하지 않는다. 원본 가져오기와 개선 프로필을 분리한다.
- RGB인지 BGR인지 가정하지 않는다. Xshell 색 인덱스를 팔레트와 실제 출력에 맞춰 매핑한다.
- SCS: [Color Scheme], 키 19개: text, text(bold), background, 그리고 black/red/green/yellow/blue/magenta/cyan/white 및 각각의 (bold).
- 기본 터미널 테마: SJSONG_Black 1.scs
- UI 테마와 터미널 색 테마는 독립이다.
- 기본 프로필: Ejes Original, F5 BIG-IP Enhanced, Network Standard, Linux Standard, Highlight Off
- Active 안의 Inactive, Available 안의 Unavailable 같은 오탐을 막는다.
- 하이라이트는 원본 터미널 데이터, 복사, 로그를 바꾸면 안 된다.
- ANSI, 커서 이동, 줄 덮어쓰기, 줄바꿈, 분할 수신에서도 동작해야 한다.
- 정규식 시간 제한이 있어야 한다.
- 청크가 올 때마다 전체 스크롤백을 다시 스캔하면 안 된다.

2026-12-21에 원본 5종이 제공되었다. 분석 결과는 `XSHELL_ANALYSIS.md`에 있다. 원본은 수정하지 않았다. Ejes Original은 원본 규칙을 그대로 보존하고, 오탐 방지와 정규식 개선은 별도 프로필에서만 한다.

## 7. Serial

- 기본 콘솔 속도: 19200 / 9600 / 115200
- COM 포트를 장치 이름과 함께 찾는다.
- USB를 뽑아도 세션이 비정상 종료로 무너지지 않아야 한다.

## 8. RDP

- 1차는 mstsc.exe를 사용한다.
- 이후 RDP ActiveX / 임베디드를 검토한다.
- 자격 증명을 명령줄이나 평문 RDP 파일에 넣으면 안 된다.

## 9. 창, 탭, 입력

- 탭, 분할, 분리(undock)
- 분할하거나 도킹을 바꿔도 연결이 끊기면 안 된다.
- 브로드캐스트는 고객 격리를 지켜야 한다.
- 빠른 명령의 기본값은 읽기 전용이다.
- 단축키가 터미널 제어 문자를 가로채면 안 된다.
- 한국어 IME와 한국어 복사/붙여넣기가 동작해야 한다.
- 터미널을 TextBox 또는 RichTextBox로 구현하지 않는다.

## 10. 보안

- 평문 비밀값을 두지 않는다.
- 자격 증명은 Windows Credential Manager / DPAPI를 사용한다.
- 호스트 키 변경 시 연결을 차단한다.
- 시작 시 자동 연결을 하지 않는다.
- 기본적으로 OSC 원격 클립보드를 허용하지 않는다.
- 원격 링크를 자동으로 열지 않는다.
- SmartScreen을 숨기려고 Windows 보안을 끄지 않는다.

## 11. 성능

성능 목표는 측정해야 하며 주장만으로 통과시키지 않는다. 실행하지 않은 시험은 NOT TESTED이다.

측정 대상 예:

- 대량 로그 출력 중 입력/스크롤 지연
- 하이라이트 처리량
- 여러 탭/분할 유지
- SFTP 전송

## 12. 설치와 공급망

- 서명된 MSI 또는 MSIX
- SBOM
- 구조화된 로컬 로그
- 폐쇄망 설치 가능

## 13. 제안 스택

Phase 0 검증 전에는 스택을 잠그지 않는다.

- C# / .NET 10 LTS, WPF, MVVM, Fluent 기반의 독자 디자인
- SQLite
- 검증된 SSH 및 SFTP/SCP 라이브러리
- 터미널: xterm.js + WebView2, 또는 검증된 네이티브 터미널 엔진
- RDP: mstsc.exe 우선
- Serial: System.IO.Ports
- 자격 증명: Windows Credential Manager / DPAPI
