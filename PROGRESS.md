# NCURITY Terminal 진행 기록

- 단계: Phase 1. Linux 골격 이후 Windows WPF 셸과 로컬 SSH 터미널을 이 PC에서 실행
- 일자: 2026-12-21
- 작업 환경: Linux x64, .NET SDK 10.0.405. 이후 Windows 11 ARM64에서 같은 커밋을 검증
- 대상 저장소: N-Remote
- 원격 Push: 하지 않음
- PR: 열지 않음
- 배포: 하지 않음
- 연결 대상: 로컬 시험 서버 `127.0.0.1:2222` 만 사용

## 1. 산출물

- `REQUIREMENTS.md`
- `ARCHITECTURE.md`
- `DEVELOPMENT_PLAN.md`
- `TEST_PLAN.md`
- `PROGRESS.md`
- `spikes/phase0/` 실행 스파이크
- `NcurityTerminal.sln` 및 `src/`, `tests/` Phase 1 Linux 골격

SFTP 요구사항 기록: **SFTP에서 파일을 드래그하면 파일이 이동되어야 한다.** `REQUIREMENTS.md` 5절과 `TEST_PLAN.md` SFTP-04에 넣었다.

## 2. Phase 0 검증 결과

| ID | 항목 | 결과 | 근거 |
| --- | --- | --- | --- |
| P0-01 | SSH 연결 | PASS | OpenSSH, SSH.NET, Tmds.Ssh, Paramiko가 로컬 서버에 연결. Tmds.Ssh PTY 셸 `TMDS_PTY_OK` |
| P0-02 | 같은 연결의 SFTP | PASS | Tmds.Ssh: 셸+SFTP 동안 클라이언트 소켓 1 유지. SSH.NET 공개 API는 소켓 1→2로 FAIL |
| P0-03 | 다중 SSH 채널 | PASS | Tmds.Ssh 한 소켓에서 셸 2개와 exec. SSH.NET도 한 SshClient에서 다중 채널 성공 |
| P0-04 | SCP | PASS | SSH.NET ScpClient 송수신 성공. Tmds.Ssh는 같은 연결 exec 채널의 SCP 송수신 성공 |
| P0-05 | 실시간 하이라이트 | PASS | 합성 규칙 엔진 스파이크. 원본 규칙 분석은 P0-06. 제품 UI 렌더링은 NOT TESTED |
| P0-06 | HLS/SCS 원본 분석 | PASS | 원본 5종을 수정하지 않고 분석. 스크린샷 색 대조는 부분 확인. 전체 팔레트 일치는 PASS가 아님 |
| P0-07 | 대량 로그 성능 | NOT TESTED | UI/터미널 실측 없음. 엔진 합성 측정만 수행: 4,188,890자, 269ms |
| P0-08 | 한국어 IME/복사/붙여넣기 | BLOCKED | Windows IME/클립보드 없음. UTF-8 한글 exec 왕복만 PASS |
| P0-09 | 탭 분할/도킹 중 연결 유지 | BLOCKED | WPF 없음. SFTP 종료 후 SSH 셸 유지는 PASS |
| P0-10 | 임베디드 RDP | BLOCKED | Windows/mstsc 없음 |
| P0-11 | 폐쇄망 배포 | NOT TESTED | 설치 패키지 없음. 스파이크는 localhost만 사용 |
| P0-12 | 상업 라이선스 | PASS | Tmds.Ssh MIT, BouncyCastle MIT, SSH.NET MIT 확인. 출시 SBOM은 별도 |

라이브러리 필수 조건 판정:

- Tmds.Ssh 0.90.1: PASS. 제품 SSH/SFTP 라이브러리로 채택
- SSH.NET 2026.0.1 공개 API: FAIL. 두 번째 TCP 연결과 비밀번호 재입력 때문에 제외

## 3. 세부 실행 결과

### 3.1 로컬 서버

- OpenSSH 로컬 서버를 `127.0.0.1:2222`에만 바인딩
- 비밀번호 로그인 PASS
- 공개키 로그인 PASS
- SFTP/SCP OpenSSH 스모크 PASS
- 고객/운영 호스트 연결 없음

### 3.2 Tmds.Ssh 0.90.1

- 연결 PASS
- 인증 후 소켓 1 PASS
- exec PASS
- UTF-8 한글 exec PASS
- PTY 할당/셸 PASS
- 기존 클라이언트에서 SFTP 열기 PASS
- Shell+SFTP 동일 전송 PASS
- 업로드/다운로드 PASS
- rename 이동 PASS: 원본 삭제, 대상 길이 24
- 다중 채널 PASS
- SFTP 종료 후 셸 유지 PASS
- 같은 전송 SCP PASS

### 3.3 SSH.NET 2026.0.1

- 연결, exec, PTY, 한글 exec PASS
- 공개 SftpClient 연결 PASS
- 동일 전송 재사용 FAIL: 셸 소켓 1, SFTP 후 소켓 2, 비밀번호 재사용
- SCP PASS. 다만 ScpClient도 추가 연결을 염
- 다중 채널 PASS
- SFTP 종료 후 셸 유지 PASS. 이 경우 SFTP는 별도 연결이었음

### 3.4 하이라이트 합성 스파이크

PASS:

- Inactive 안의 Active 오탐 없음
- Unavailable 안의 Available 오탐 없음
- 앞뒤 공백 키워드 보존
- 대소문자 구분
- 정규식 IPv4
- ANSI가 있어도 원본 불변
- 분할 수신 후 조립
- 줄 덮어쓰기, wrap, 커서 이동
- 잘못된 정규식 자동 수정 없음
- 정규식 시간 제한
- 증분 스캔, 전체 스크롤백 재검색 없음
- 복사/로그용 원본 문자열 유지

이 결과는 합성 규칙에 대한 엔진 검증이다. Ejes 원본 키워드 분석은 `XSHELL_ANALYSIS.md`에 있다. 원본 `Active`는 `Inactive` 안의 `active`에 걸린다.

### 3.5 파서

합성 픽스처 PASS:

- UTF-16 LE BOM
- `[info]`가 중간에 있어도 전체 스캔
- Keyword 번호 정렬
- 값 앞 공백 보존
- SCS 19키

원본 파일 분석 PASS:

- Ejes.hls: UTF-16 LE BOM, Version=1.1, 키워드 18개, `[info]` 뒤에 Keyword_10..17
- Sample: 키워드 5개, 이 파일은 `[info]`가 마지막
- SCS 3종: 각각 키 19개
- 원본 `Active`/`enable` 부분 문자열 동작과 이스케이프되지 않은 `.` 정규식을 기록. 자동 수정하지 않음

스크린샷 대조 결과: `XSHELL_ANALYSIS.md` 8절.

- `SJSONG_Black 1` 편집 견본 19키는 원본 SCS를 RGB로 읽은 값과 같음
- 색 구성표 선택 미리보기의 일반 ANSI 글자도 같은 RGB 값
- 그 선택 미리보기의 Bold 글자는 `00ff00`이고, bold ANSI 키의 정확한 픽셀은 그 스크린샷에 없음
- 하이라이트 미리보기는 19행이고 `Offline`이 있음. Ejes.hls 18개와 다름. 이 집합 일치는 FAIL
- 터미널의 IP는 `ffff55`, `Active`는 `55ffff`. 본문 녹색은 `00ff00`
- Ejes TextColorIndex 전체 대응과 Xshell 전체 팔레트 일치는 확인되지 않음

## 4. Phase 1 Linux 실행 결과

솔루션: `NcurityTerminal.sln`, 제품 버전 0.1.0.

- `Ncurity.Terminal.Core`: 세션 모델, Ejes 원본 가져오기
- `Ncurity.Terminal.Storage`: SQLite. 비밀번호 열 없음
- `Ncurity.Terminal.Ssh`: Tmds.Ssh 0.90.1 PTY 셸
- `Ncurity.Terminal.Cli`: 콘솔 검증 진입점. 시작 시 자동 연결 없음
- `Ncurity.Terminal.Tests`: Linux 실행 시험

동작하지 않는 WPF 화면은 만들지 않았다.

| ID | 항목 | 결과 | 근거 |
| --- | --- | --- | --- |
| P1-01 | 솔루션 구조 0.1.0 | PASS | `dotnet build NcurityTerminal.sln -c Release` 경고 0, 오류 0 |
| P1-02 | 세션 모델과 SQLite 저장 | PASS | 세션 2건 저장/조회. 열 목록에 password 없음 |
| P1-03 | Ejes.hls 원본 가져오기 | PASS | 18규칙, ` Up ` 공백, IP 정규식, `Delte` 설명 보존. 원본 SHA-256 불변. SQLite 왕복 |
| P1-04 | 공개키 SSH PTY 셸 | PASS | `127.0.0.1:2222`, 표식과 `한글셸확인` 수신. 지문 `QkmObvnk5MtaLjPRI7RIofAX2Avb6X+0+YbwXag1U5A` |
| P1-05 | 비밀번호 SSH PTY 셸 | PASS | 같은 로컬 서버. 비밀번호는 연결 중에만 사용하고 DB에 저장하지 않음 |
| P1-06 | 시작 시 자동 연결 없음 | PASS | 저장소 조회 전후 로컬 SSH 소켓 0 |
| P1-07 | 호스트 키 변경 차단 | PASS | 저장된 지문이 다르면 `HostKeyChangedException`으로 연결 거부 |
| P1-08 | 고객 호스트 거부 | PASS | `myvm.com:22` 연결 시도를 시험 정책이 거부. 실제 연결 없음 |
| P1-09 | WPF / 한국어 UI | BLOCKED | Linux 작업자에 WPF 없음 |
| P1-10 | 한국어 IME | BLOCKED | Windows IME 없음. 셸 UTF-8 한글 왕복만 PASS |
| P1-11 | WebView2 터미널 렌더링 | BLOCKED | Linux에서 WebView2 없음 |
| P1-12 | RDP | BLOCKED | mstsc 없음 |
| P1-13 | COM / Serial | BLOCKED | Windows COM 없음 |
| P1-14 | DPAPI / Credential Manager | BLOCKED | Windows 자격 증명 저장소 없음 |
| P1-15 | CP949/EUC-KR | NOT TESTED | 이번 셸 시험은 UTF-8만 수행 |
| P1-16 | 제품 SFTP 경로 | NOT TESTED | Phase 1 Linux 범위에 넣지 않음. Phase 0 스파이크 결과는 유지 |

시험 로그: `/workspace/artifacts/phase1/phase1-tests.txt`

## 5. Windows / 제품 기능 중 미실행

아래는 모두 NOT TESTED 또는 BLOCKED이며 PASS가 아니다.

BLOCKED:

- WPF UI, 탭 분할, 도킹, undock
- 한국어 IME, Windows 클립보드 복사/붙여넣기
- WebView2 / xterm.js 실렌더링
- mstsc / 임베디드 RDP
- COM 포트, USB 분리
- DPAPI / Credential Manager

NOT TESTED:

- keyboard-interactive, MFA/OTP, agent, jump host, proxy, 포워딩
- CP949/EUC-KR
- F5/tmsh/vi/top 등 실제 장비 CLI
- SFTP 드래그 UI. 요구사항은 기록했고, rename 이동 수단만 확인
- 세션 관리자 UI, 설치 관리자, 서명, SBOM. SQLite 세션 저장은 P1-02에서 PASS
- 폐쇄망 설치 패키지
- 제품 UI에서의 대량 로그 성능
- 호스트 키 변경 차단의 제품 UI 경로. Linux 연결 경로의 차단은 P1-07에서 PASS
- Ejes TextColorIndex와 화면 글자색의 전체 대응. 스크린샷 부분 대조는 `XSHELL_ANALYSIS.md` 8절

## 6. 아키텍처 결정

Phase 0 결과로 SSH/SFTP 라이브러리는 Tmds.Ssh 0.90.1 (MIT)로 정한다. SCP는 같은 연결의 exec 채널에서 처리한다. 평문 비밀번호를 SFTP 재연결용으로 보관하지 않는다.

WPF, 터미널 엔진, RDP, Serial, DPAPI는 Windows 검증 전까지 후보로 유지한다.

## 7. 다음 입력

1. Windows 10/11 x64 검증 환경
2. 하이라이트 인덱스 대응을 확정할 추가 Xshell 화면. 현재 스크린샷 대조는 부분 확인
3. 사용자 Push/배포 동의. 현재는 로컬 작업만 수행

## 8. Windows PC 검증 (Ejes-Book4-Edge)

- 일자: 2026-12-21
- PC: EJES-BOOK4-EDGE, 사용자 `C:\Users\ejes3`
- OS: Microsoft Windows 11 Home, 10.0.26300, ARM 64-bit
- 체크아웃: `C:\Users\ejes3\N-Remote`
- 커밋: `06bad553171d8d987bf52d069e87cfe42a9aefad`
- Push / PR / 배포: 하지 않음
- RDP 비밀번호: 사용하지 않음
- 고객/운영 호스트 연결: 없음

WPF UI는 아직 빌드되지 않았다. 동작하지 않는 화면은 만들지 않았다.

| ID | 항목 | 결과 | 근거 |
| --- | --- | --- | --- |
| W-01 | Windows 확인과 OS 버전 | PASS | Windows 11 Home 10.0.26300 ARM64 |
| W-02 | 지정 커밋 체크아웃 | PASS | HEAD `06bad553171d8d987bf52d069e87cfe42a9aefad` |
| W-03 | 솔루션 빌드 | PASS | `dotnet build NcurityTerminal.sln -c Release` 경고 0, 오류 0 |
| W-04 | WPF UI 존재와 시작 | BLOCKED | 이 커밋에 WPF 프로젝트/`*.xaml` 없음. 시작하지 못함 |
| W-05 | 한국어 IME | NOT TESTED | 실제 터미널 UI 없음 |
| W-06 | 한국어 복사/붙여넣기 | NOT TESTED | 실제 터미널 UI 없음 |
| W-07 | DPAPI / Credential Manager | NOT TESTED | `src/`에 해당 코드 없음 |
| W-08 | 로컬 SSH 셸 | PASS | CLI `shell-probe` `SHELL_PROBE_OK`. 서버 `127.0.0.1:2222` 만 사용 |

상세: 프로젝트 저장소 `internal/windows/windows-verify-report.md`

## 9. Windows WPF 셸 (Ejes-Book4-Edge)

- 일자: 2026-12-21
- 브랜치: `cursor/phase-1-wpf-e787` (로컬, Push 없음)
- 산출: `src/Ncurity.Terminal.App` WPF + WebView2 + 로컬 xterm.js
- 연결: `127.0.0.1:2222` 만 사용
- 시작 시 자동 연결 없음
- SQLite에 비밀번호 열 없음

| ID | 항목 | 결과 | 근거 |
| --- | --- | --- | --- |
| WPF-01 | 솔루션 빌드 | PASS | `NcurityTerminal.sln` Release 경고 0, 오류 0 |
| WPF-02 | 창 시작 | PASS | `NcurityTerminal.exe` 창 제목 `NCURITY Terminal` |
| WPF-03 | 한국어 UI / 어두운 테마 | PASS | 세션, 연결, 연결 끊기. 터미널 배경 `000000`, 글자 `00ff00` |
| WPF-04 | SQLite 세션 목록 | PASS | `로컬 시험 ncuritytest@127.0.0.1:2222` |
| WPF-05 | 시작 시 자동 연결 없음 | PASS | 시작 직후 2222 소켓 0, `connected.txt` 없음 |
| WPF-06 | SQLite 비밀번호 미저장 | PASS | sessions 열에 password/secret 없음 |
| WPF-07 | 로컬 SSH 터미널 출력 | PASS | 연결 후 터미널에 `NCURITY_WPF_READY` 표시 |
| WPF-08 | 한국어 IME | NOT TESTED | 터미널에 키 입력을 넣지 못함. `terminal-input.txt` 없음 |
| WPF-09 | 한국어 복사/붙여넣기 | NOT TESTED | 클립보드 설정과 붙여넣기 키 주입이 실패 |
| WPF-10 | DPAPI / Credential Manager | NOT TESTED | 이번 셸은 공개키 경로만 사용. DPAPI 코드 없음 |

스크린샷: 프로젝트 저장소 `media/wpf-ssh-output.png`

## 10. 앱 크롬 테마

- 앱 크롬과 SSH 터미널 테마를 분리했다.
- SJSONG Black 1은 터미널에만 적용한다. 배경 `000000`, 글자 `00ff00`.
- 앱 크롬은 Windows `AppsUseLightTheme`를 따른다. 밝은 화면과 어두운 화면을 모두 제공한다.
- 현재 시스템 설정은 밝은 테마이다. 창은 밝은 크롬으로 열어 두었다.

## 11. 창 크기, 세션 창, 메뉴

- 일자: 2026-12-21
- 브랜치: `cursor/phase-1-wpf-e787` (로컬, Push 없음)
- 요구사항은 줄이지 않았다. 아직 동작하지 않는 SFTP, RDP, Serial, 분할, 브로드캐스트 버튼은 넣지 않았다.

| ID | 항목 | 결과 | 근거 |
| --- | --- | --- | --- |
| UI-01 | 창 크기 조절, 최대화, 최소화 | PASS | `ResizeMode=CanResize`. 1770x1140에서 1290x780으로 변경. 최대화·최소화 확인 |
| UI-02 | 세션 창 접기/펼치기 | PASS | 도구 모음과 보기 메뉴. 접으면 세션 목록이 사라지고 펼치면 다시 나타남 |
| UI-03 | 세션 창 드래그 크기 | PASS | 분할 막대를 끌어 목록 너비 365에서 480으로 변경 |
| UI-04 | 메뉴 파일 편집 보기 연결 도구 설정 도움말 | PASS | 일곱 메뉴가 창에 있음. 파일-끝내기, 편집-복사/붙여넣기/모두 선택, 보기-세션 창, 연결-연결/연결 끊기, 도움말-정보 |
| UI-05 | 도구 모음 연결/연결 끊기 | PASS | 로컬 `127.0.0.1:2222` 연결 후 `NCURITY_WPF_READY` |
| UI-06 | 도구·설정 메뉴 항목 | PASS | 이후 12절에서 새 세션, 세션 편집, 설정 창을 넣고 실행함 |
| UI-07 | 한국어 IME / 복사 붙여넣기 | NOT TESTED | 편집 메뉴는 연결했으나 이번에도 입력·클립보드 실측 없음 |
| UI-08 | SFTP, RDP, Serial, 분할, 브로드캐스트 | NOT TESTED | 요구사항은 유지. 동작이 없어 버튼과 메뉴 항목을 넣지 않음 |

스크린샷: 프로젝트 저장소 `media/wpf-menus-session-pane.png`. 창은 열어 두었다.

## 12. 도구, 설정, 세션 편집

- 일자: 2026-12-21
- 브랜치: `cursor/phase-1-wpf-e787` (로컬, Push 없음)
- 요구사항은 줄이지 않았다. SFTP, RDP, Serial, 분할, 브로드캐스트 버튼은 넣지 않았다.

| ID | 항목 | 결과 | 근거 |
| --- | --- | --- | --- |
| UI-09 | 설정 창 외관 | PASS | 설정 메뉴가 설정 창을 연다. 앱 크롬은 Windows 밝게, 터미널은 SJSONG Black 1 |
| UI-10 | 새 세션 저장 | PASS | 도구-새 세션으로 `로컬 시험 2`를 SQLite에 저장 |
| UI-11 | 세션 편집 | PASS | 같은 세션 이름을 `로컬 시험 편집`으로 수정 |
| UI-12 | SQLite 비밀번호 미저장 | PASS | sessions 열에 password/secret 없음 |
| UI-13 | 도움말 정보 | PASS | 정보 창에 `NCURITY Terminal`, 버전 `0.1.0` |
| UI-14 | 편집한 세션으로 로컬 SSH | PASS | 연결 후 터미널에 `NCURITY_WPF_READY` |
| UI-15 | 한국어 IME / 복사 붙여넣기 | NOT TESTED | 이번에도 입력·클립보드 실측 없음 |
| UI-16 | SFTP, RDP, Serial, 분할, 브로드캐스트 | NOT TESTED | 요구사항은 유지. 동작이 없어 버튼을 넣지 않음 |

스크린샷: `media/wpf-settings-appearance.png`, `media/wpf-tools-settings-menus.png`. 창은 열어 두었다.

## 13. 세션 이름, 호스트 저장, 밀도 있는 창

- 일자: 2026-12-21
- 브랜치: `cursor/phase-1-wpf-e787` (로컬, Push 없음)
- 요구사항은 줄이지 않았다. SFTP, RDP, Serial 버튼은 넣지 않았다.
- `192.168.42.5`에는 연결하지 않았다.

| ID | 항목 | 결과 | 근거 |
| --- | --- | --- | --- |
| UI-17 | 새 세션 이름 빈칸 | PASS | 새 세션 창의 이름·호스트·사용자가 비어 있음 |
| UI-18 | 편집 시 저장된 이름만 표시 | PASS | `로컬 시험` 속성 창 이름이 `로컬 시험` |
| UI-19 | 사용자 입력 호스트 저장 | PASS | `저장 확인` 세션에 `192.168.42.5:22` 저장. 저장 후 자동 연결 없음 |
| UI-20 | 폴더 세션 트리 | PASS | `시험`, `현장` 폴더 아래 세션 표시 |
| UI-21 | 아이콘 도구 모음 | PASS | 세션 창, 새 세션, 세션 속성, 연결, 연결 끊기, 설정. 한국어 툴팁 |
| UI-22 | 로컬 SSH 연결 | PASS | `로컬 시험`만 `127.0.0.1:2222`에 연결. `NCURITY_WPF_READY` |
| UI-23 | 한국어 IME / 복사 붙여넣기 | NOT TESTED | 이번에도 입력·클립보드 실측 없음 |
| UI-24 | SFTP, RDP, Serial, 분할, 브로드캐스트 | NOT TESTED | 요구사항은 유지. 동작이 없어 버튼을 넣지 않음 |

스크린샷: `media/wpf-new-session-empty.png`, `media/wpf-session-properties.png`, `media/wpf-dense-session-tree.png`. 창은 열어 두었다.

## 14. 탐색 창과 터미널 색 맞춤

- 일자: 2026-12-21
- 브랜치: `cursor/phase-1-wpf-e787` (로컬, Push 없음)
- 요구사항은 줄이지 않았다. `192.168.42.5`에는 연결하지 않았다.
- 기본 화면은 어두운 탐색 창과 어두운 터미널을 같은 패널 계열로 맞춘다.
- SJSONG Black은 보기 메뉴와 설정에서 고를 수 있다. 밝은 앱의 강제 기본값이 아니다.

| ID | 항목 | 결과 | 근거 |
| --- | --- | --- | --- |
| UI-25 | 어두운 탐색 창과 터미널 색 맞춤 | PASS | 탐색 창 `#14191E`, 터미널 `#161A1F`, 도구 모음 `#171C21`. 스크린샷에서 셸이 앱과 같은 어두운 패널로 보임 |
| UI-26 | SJSONG Black 선택 가능 | PASS | 보기-터미널 테마와 설정 창에 SJSONG Black 항목이 있음 |
| UI-27 | 로컬 SSH 연결과 입력 | PASS | `로컬 시험`만 `127.0.0.1:2222`에 연결. `echo Active 127.0.0.1` 결과가 터미널에 표시됨 |
| UI-28 | 밝은 테마 전환 | NOT TESTED | 이번 확인은 어두운 색 맞춤 화면만 촬영함 |
| UI-29 | SFTP 드래그 이동 | NOT TESTED | SFTP 창 열기는 이전 실행에서 확인. 이번 화면에서는 드래그 이동을 다시 재지 않음 |
| UI-30 | 한국어 IME / 복사 붙여넣기 | NOT TESTED | 이번에도 IME와 클립보드 실측 없음 |

스크린샷: 프로젝트 저장소 `media/wpf-dark-nav-terminal.png`. 창은 열어 두었다.

## 15. NCURITY 테마, 폴더, 인증, 시작 명령, 브로드캐스트

- 일자: 2026-12-21
- 브랜치: `cursor/phase-1-wpf-e787` (로컬, Push 없음)
- 요구사항은 줄이지 않았다. `192.168.42.5`에는 연결하지 않았다.
- 연결 검증은 로컬 `127.0.0.1:2222`만 사용했다.
- 창은 열어 두었다. pid `37924`, 제목 `NCURITY Terminal`.

| ID | 항목 | 결과 | 근거 |
| --- | --- | --- | --- |
| UI-31 | 밝은 NCURITY 크롬과 터미널 맞춤 | PASS | 시스템 밝은 테마에서 탐색 창·터미널 `247,249,250`, 도구 모음 `255,255,255` |
| UI-32 | 어두운 NCURITY 크롬과 터미널 맞춤 | PASS | 탐색 창 `20,25,30`, 터미널 `22,26,31` |
| UI-33 | SJSONG Black 선택 가능 | PASS | 보기-터미널 테마에 SJSONG Black 항목이 있음. 이번 기본값은 앱과 맞춤 |
| UI-34 | 폴더 만들기, 이름 바꾸기, 세션 이동 | PASS | `현장` 생성, `시험`을 `시험실`로 변경, `로컬 시험 2`를 `현장`으로 이동. 이후 `시험`으로 되돌림 |
| UI-35 | Keyboard Interactive 후 비밀번호 | PASS | 로컬 서버가 KI 질의를 보냈고 `keyboard-interactive auth ok`. 세션 인증 `KeyboardInteractiveThenPassword` |
| UI-36 | 비밀번호 인증 | PASS | `로컬 비밀번호` 연결 후 `password auth ok`. SQLite에 password 열 없음 |
| UI-37 | 공개키 인증 | PASS | `로컬 시험` 공개키 연결. Phase 1 `ssh-shell-publickey` PASS |
| UI-38 | 시작 화면 ssh / sftp | PASS | `ssh ncuritytest@127.0.0.1 -p 2222` 연결. `sftp ...`는 같은 SSH에서 SFTP 창을 염 |
| UI-39 | 시작 시 자동 연결 없음 | PASS | 재시작 후 `auto-connect=false`, 앱 소켓 없음 |
| UI-40 | 브로드캐스트 기본 꺼짐, 대상 확인 후 전송 | PASS | 켜기 전 대상 막대 없음. 확인 창에 두 세션을 보여 준 뒤 `BROADCAST_OK`가 두 세션에 표시됨 |
| UI-41 | SFTP 드래그 이동 | NOT TESTED | SFTP 창은 열렸으나 이번 드래그 이동은 다시 재지 않음 |
| UI-42 | 한국어 IME / 복사 붙여넣기 | NOT TESTED | 이번에도 IME와 클립보드 실측 없음 |
| UI-43 | MFA 장치, agent, jump, proxy, 포워딩, Serial, RDP, 분할, 설치 관리자 | NOT TESTED | 요구사항은 유지. 동작하지 않는 버튼은 넣지 않음 |

스크린샷: `media/wpf-ncurity-light-final.png`, `media/wpf-ncurity-dark.png`, `media/wpf-folder-rename.png`, `media/wpf-folder-move.png`, `media/wpf-broadcast-targets.png`, `media/wpf-broadcast-confirm.png`, `media/wpf-broadcast-sent.png`, `media/wpf-start-ssh.png`, `media/wpf-ki-connected.png`, `media/wpf-start-sftp.png`.

## 16. NCURITY 화면 정리, SFTP 이동, 한국어 IME

- 일자: 2026-12-21
- 브랜치: `cursor/phase-1-wpf-e787` (로컬, Push 없음)
- 사용자 데스크톱은 건드리지 않았다. 마우스, 키 입력, 창 앞으로 가져오기, 새 창 실행을 하지 않았다.
- 이미 열려 있던 창은 그대로 두었다. pid `39620`, 제목 `NCURITY Terminal`. 이 창은 다시 그리기 전 화면이다.
- 연결 검증은 로컬 `127.0.0.1:2222`만 사용했다. `192.168.42.5`에는 연결하지 않았다.

| ID | 항목 | 결과 | 근거 |
| --- | --- | --- | --- |
| UI-44 | NCURITY 화면 정리 코드 | PASS | 선 아이콘, 파란 강조, 시작 명령 칸, 어두운 셸 패널. Release 빌드 오류 0 |
| UI-45 | 새 화면 스크린샷 | NOT TESTED | 창을 앞으로 가져오거나 다시 실행하지 않음 |
| UI-46 | SFTP를 현재 SSH에서 열고 파일 이동 | PASS | 같은 SSH에서 SFTP를 연 뒤 로컬→원격, 원격→로컬, 원격 이름 바꾸기. 원본은 대상이 생긴 뒤에만 삭제. 이후 셸 `SFTP_SHELL_STILL_OPEN` |
| UI-47 | SFTP 드래그로 이동 | NOT TESTED | 드래그는 마우스 조작이 필요해 이번 데스크톱 제한에서 재지 않음 |
| UI-48 | 한국어 IME | NOT TESTED | 키 입력이 필요해 이번 실측 없음. 터미널은 xterm helper textarea와 composition 이벤트를 유지 |
| UI-49 | 한국어 복사/붙여넣기 | NOT TESTED | 클립보드 실측 없음. 도구 메뉴에 터미널 복사/붙여넣기/모두 선택을 연결함 |
| UI-50 | Serial, RDP 버튼 | PASS | 동작하지 않는 Serial/RDP 버튼은 넣지 않음 |

## 17. Serial, RDP, 하이라이트 프로필 관리

- 일자: 2026-12-21
- 브랜치: `cursor/phase-1-wpf-e787` (로컬, Push 없음)
- 사용자 데스크톱은 건드리지 않았다. 마우스, 키 입력, 창 앞으로 가져오기, 새 창 실행을 하지 않았다.
- 이번 확인 시작 때 `NcurityTerminal` 프로세스는 없었다. 창을 다시 실행하지 않았다.
- 연결 검증은 로컬 `127.0.0.1:2222`만 사용했다. `192.168.42.5`에는 연결하지 않았다.
- 빌드 출력: `C:\Users\ejes3\ncurity-windows-lab\build-serial-rdp`

| ID | 항목 | 결과 | 근거 |
| --- | --- | --- | --- |
| UI-51 | Serial/RDP/하이라이트 코드와 빌드 | PASS | Release 빌드 오류 0, 경고 0 |
| SER-01 | 속도 9600/19200/115200 | PASS | 세션 속도와 시작 명령이 세 값만 받음 |
| SER-02 | COM 장치 이름 검색 | PASS | `SerialPortCatalog`가 COM 이름과 PnP 캡션을 조회. 이번 PC COM 개수 0 |
| SER-03 | USB 분리 내성 | NOT TESTED | COM 포트가 없어 실제 연결과 분리를 하지 않음. 수신 오류는 세션만 닫고 앱은 유지하도록 코드에 넣음 |
| SER-04 | 실제 Serial 콘솔 입출력 | NOT TESTED | COM 포트 없음. 없는 `COM255` 열기는 `FileNotFoundException`으로 잡힘 |
| RDP-01 | mstsc.exe 실행 | NOT TESTED | `mstsc.exe`는 있음. 데스크톱에 창이 뜨므로 실행하지 않음 |
| RDP-02 | 명령줄/평문 RDP 파일에 자격 증명 없음 | PASS | 인자는 `/v:host` 또는 `/v:host:port`. password/`/p:` 없음. RDP 파일을 만들지 않음 |
| RDP-03 | 임베디드 RDP | NOT TESTED | 1차는 mstsc. ActiveX는 이후 검토 |
| HL-01 | 원본 가져오기, 규칙 날조 없음 | PASS | Ejes 18개, Sample 5개. 원본 SHA 유지. F5/Network/Linux 규칙은 만들지 않음 |
| HL-04 | 원본과 개선 프로필 분리 | PASS | 원본 `Active`는 리터럴 유지. 개선 프로필만 단어 경계 정규식 |
| HL-07 | Inactive 오탐 | PASS | 원본은 `Inactive`에서 `Active`를 맞춤. 개선 프로필은 맞추지 않음. Highlight Off는 구간 0 |
| UI-52 | Serial/RDP/하이라이트 화면 조작 | NOT TESTED | 창을 실행하거나 클릭하지 않음 |
| UI-53 | SFTP 드래그, 한국어 IME/복사 붙여넣기 | NOT TESTED | 마우스와 키 입력을 하지 않음 |
| UI-54 | MFA, agent, jump, proxy, 포워딩, 분할, 설치 관리자 | NOT TESTED | 요구사항은 유지 |
