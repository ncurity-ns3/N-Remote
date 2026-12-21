# NCURITY Terminal 아키텍처

- 문서 버전: Phase 0
- 제품 버전: 0.1.0
- 작성일: 2026-12-21
- 결정 근거: Linux 작업 환경에서 로컬 시험 SSH/SFTP 서버(`127.0.0.1:2222`)로 실행한 스파이크

이 문서는 Phase 0에서 실제로 확인한 결과로 라이브러리와 연결 구조를 고른다. Windows 전용 UI/IME/RDP/Serial/DPAPI는 아직 검증하지 못했다.

## 1. 결정 요약

| 영역 | Phase 0 결정 | 근거 |
| --- | --- | --- |
| 런타임 | C# / .NET 10 LTS 유지 | SDK 10.0.405로 스파이크 실행 |
| UI | WPF + MVVM 유지, 미검증 | Linux 작업자에 WPF 없음 |
| SSH/SFTP | **Tmds.Ssh 0.90.1 (MIT)** 채택 | 한 번의 인증으로 Shell과 SFTP를 같은 TCP 전송에서 동시에 사용 |
| SSH.NET 2026.0.1 | 제품 SSH/SFTP 경로에서 제외 | 공개 API의 SftpClient가 두 번째 TCP 연결과 자격 증명 재입력을 요구 |
| SCP | Tmds.Ssh 위의 SCP 클라이언트. 같은 연결의 exec 채널 사용 | Tmds.Ssh는 SCP를 기본 제공하지 않음. 스파이크에서 같은 전송으로 SCP 송수신 성공 |
| 터미널 | xterm.js + WebView2 후보 유지, 미검증 | TextBox/RichTextBox 금지. Linux에서 WebView2 불가 |
| 하이라이트 | 원본 버퍼와 분리된 오버레이 | 합성 규칙 스파이크에서 원본 불변 확인. Xshell 원본 규칙은 분석 완료 |
| 저장소 | SQLite 유지 | Phase 1 Linux에서 세션·원본 하이라이트·알려진 호스트 저장을 확인 |
| 자격 증명 | Windows Credential Manager / DPAPI 유지 | Linux에서 BLOCKED |
| RDP | mstsc.exe 우선 유지 | Linux에서 BLOCKED |
| Serial | System.IO.Ports 유지 | Linux에서 BLOCKED |
| 설치 | 서명 MSI 또는 MSIX | 미착수 |

SSH 암호와 인증은 직접 구현하지 않는다. Tmds.Ssh와 그 의존성 BouncyCastle.Cryptography 2.7.0은 모두 MIT이다.

## 2. 필수 조건: 한 연결에서 Shell + SFTP

요구사항: 하나의 인증된 SSH 전송이 Shell 채널과 SFTP 서브시스템 채널을 동시에 열 수 있어야 한다. SFTP를 다시 열려고 평문 비밀번호를 보관하면 안 된다.

### 2.1 Tmds.Ssh 0.90.1 — 통과

로컬 서버에서 측정한 클라이언트 소켓 수:

- 인증 전: 0
- `ConnectAsync` 후: 1
- PTY 셸을 연 뒤: 1
- 같은 `SshClient`에서 `OpenSftpClientAsync` 후: 1
- SFTP를 닫은 뒤에도 셸 명령 `TMDS_AFTER_SFTP_CLOSE` 성공, 소켓 1 유지

공개 API:

- `SshClient.ExecuteShellAsync`
- `SshClient.OpenSftpClientAsync`
- `SftpClient.RenameAsync` — 같은 파일시스템 드래그 이동의 프로토콜 수단

SFTP를 열 때 비밀번호를 다시 넣지 않았다.

### 2.2 SSH.NET 2026.0.1 — 필수 조건 실패

- `SshClient.Connect` 후 소켓 1, PTY 셸 성공
- 공개 `SftpClient.Connect` 후 소켓 2
- `SftpClient` 생성자가 비밀번호를 다시 받음
- `ScpClient.Connect` 후 소켓 3

SSH, 다중 채널, SCP 자체는 동작했다. 그러나 Shell과 SFTP를 한 인증 전송에서 재사용하지 못하므로 제품 라이브러리로 선택하지 않는다. 내부 `Session`은 assembly 가시성이라 리플렉션으로 우회하지 않는다.

### 2.3 참고 구현

Paramiko 5.1.0은 한 Transport에서 셸과 SFTP를 함께 열었다. 프로토콜적으로 요구가 가능하다는 참고 증거일 뿐이며, Python/LGPL이므로 제품 라이브러리가 아니다.

## 3. 연결 구조

```
SessionRuntime
  └─ AuthenticatedSshConnection   // Tmds.Ssh SshClient, 자격 증명은 연결 중에만 사용
        ├─ ShellChannel           // PTY, xterm
        ├─ ExtraShellOrExec       // 필요 시 추가 채널
        ├─ SftpChannel            // OpenSftpClientAsync, 두 번째 로그인 없음
        └─ ScpExecChannel         // scp -f / scp -t, 같은 연결
```

규칙:

- SFTP/SCP는 이미 인증된 `SshClient`에서만 연다.
- 비밀번호, 키 암호, OTP 응답을 SFTP 재연결용으로 디스크나 장기 메모리에 남기지 않는다.
- SFTP 창을 닫아도 Shell 채널과 SSH 전송은 유지한다.
- 호스트 키 변경은 연결을 차단한다. Phase 0 스파이크는 로컬 시험 서버에서만 호스트 키를 수락했다. 제품 기본값은 알려진 호스트 검사이다.
- `AutoReconnect`는 끈 상태를 기본으로 하고, 시작 시 자동 연결을 하지 않는다.

## 4. SFTP 드래그 이동

사용자 요구: **SFTP에서 파일을 드래그하면 파일이 이동되어야 한다.**

- 같은 원격 파일시스템: `RenameAsync`로 이동한다. Phase 0에서 원본이 사라지고 대상만 남는 것을 확인했다.
- 로컬 ↔ 원격: 대상에 전송이 끝난 뒤에만 원본을 삭제한다. 전송 실패 시 원본을 지우지 않는다.
- 드래그의 기본 동작은 이동이다. 복사하려면 사용자가 복사 동작을 명시해야 한다.
- Windows 탐색기/WPF 드래그 UI는 이번 환경에서 실행하지 못했다.

## 5. 터미널과 하이라이트

- 터미널 에뮬레이션은 xterm.js + WebView2 또는 검증된 네이티브 엔진을 사용한다.
- 하이라이트는 화면 표시용 오버레이다. 원본 수신 바이트, 복사 텍스트, 로그 파일은 바꾸지 않는다.
- 매칭 전에 ANSI CSI/OSC를 건너뛰되 원본 인덱스로 되돌린다.
- 키워드가 글자/숫자로 시작하고 끝나면 인접 글자/숫자를 경계로 보아 `Inactive` 안의 `Active`, `Unavailable` 안의 `Available` 오탐을 막는다.
- 정규식은 제한 시간 안에 끝낸다. 잘못된 정규식은 가져오기 때 고치지 않는다.
- 새 청크는 증분 처리하고 전체 스크롤백을 매번 다시 읽지 않는다.
- UI 테마와 터미널 색 테마는 분리한다.
- 기본 터미널 테마 후보는 원본 `SJSONG_Black 1.scs`이다. 편집 대화상자 견본은 그 19키를 RGB로 표시했다. 상세는 `XSHELL_ANALYSIS.md` 8절.
- Ejes Original은 `/workspace/references/xshell/Ejes.hls` 원본 규칙을 그대로 가져온다.

Phase 0 하이라이트 스파이크는 합성 규칙으로 엔진을 확인했고, 원본 키워드는 `XSHELL_ANALYSIS.md`에서 분석했다.

## 6. HLS / SCS 가져오기

파서가 지켜야 할 처리 원칙. 원본 파일 내용은 `XSHELL_ANALYSIS.md`에 기록했다.

- UTF-16 LE BOM과 INI를 읽는다.
- 파일 전체를 스캔한다. `[info]`가 마지막이라고 가정하지 않는다.
- Keyword 섹션은 번호로 정렬한다.
- 값의 앞뒤 공백을 보존한다.
- 원본 가져오기 결과와 개선 프로필을 다른 저장소에 둔다.
- SCS 문자열은 `SJSONG_Black 1` 편집 견본에서 RGB로 표시되었다. HLS TextColorIndex의 전체 화면 대응은 아직 확정하지 않는다. 상세는 `XSHELL_ANALYSIS.md` 8절.

## 7. Windows 전용 구성 요소

다음은 아키텍처 후보로 유지하지만 Phase 0 Linux 환경에서는 검증하지 않았다.

- WPF 탭, 분할, 도킹, 분리
- 한국어 IME, 클립보드 복사/붙여넣기
- WebView2 / xterm.js 실렌더링
- mstsc.exe 및 이후 임베디드 RDP
- COM 포트 검색과 USB 분리
- DPAPI / Credential Manager
- 관리자 권한 없는 설치, 폐쇄망 설치 패키지

## 8. 라이선스

| 구성 요소 | 라이선스 | 상업적 사용/재배포 | Phase 0 상태 |
| --- | --- | --- | --- |
| Tmds.Ssh 0.90.1 | MIT | 고지 조건으로 가능 | 채택, 로컬 스파이크 통과 |
| BouncyCastle.Cryptography 2.7.0 | MIT | 고지 조건으로 가능 | Tmds.Ssh 의존성 |
| SSH.NET 2026.0.1 | MIT | 가능하나 필수 연결 조건 실패 | 제품 경로 제외 |
| .NET 10 | Microsoft 배포 조건 | 런타임 고지 필요 | SDK로 스파이크 실행 |
| xterm.js | MIT 후보 | 고지 필요 | 미포함, NOT TESTED |
| WebView2 | Microsoft 재배포 조건 | 런타임 고지 필요 | Windows 검증 필요 |
| SQLite | Public Domain | 가능 | 미포함 |

출시 전에 SBOM과 고지 파일을 만든다. Paramiko(LGPL)는 제품에 넣지 않는다.

## 9. 보안 기본값

- 평문 비밀값 저장 금지
- 호스트 키 변경 시 연결 차단
- 시작 시 자동 연결 금지
- OSC 원격 클립보드 기본 거부
- 원격 링크 자동 열기 금지
- 구조화 로그는 로컬에만 둔다
- 텔레메트리 없음

## 10. 아직 잠그지 않은 항목

- Tmds.Ssh 0.90.1은 0.x 버전이다. Windows 통합, keyboard-interactive/MFA, jump host, 장시간 세션은 이후 단계에서 다시 측정한다.
- 터미널 엔진 최종 선택은 WebView2 실측 후에 확정한다.
- 원본 HLS/SCS 파일 분석은 끝났다. 색 인덱스와 RGB/BGR은 실제 Xshell 출력 대조 전까지 렌더러 기본값으로 잠그지 않는다.
