# NCURITY Terminal 시험 계획

- 문서 버전: Phase 0
- 작성일: 2026-12-21
- 결과 값: PASS, FAIL, NOT TESTED, BLOCKED
- 실행하지 않은 항목은 PASS로 쓰지 않는다.
- 고객 장비와 운영 장비에는 연결하지 않는다.

## 1. Phase 0 필수 검증

| ID | 항목 | 방법 | 이번 환경 |
| --- | --- | --- | --- |
| P0-01 | SSH 셸 연결 | 로컬 sshd, PTY, 명령 실행 | Linux에서 실행 가능 |
| P0-02 | 같은 SSH 연결의 SFTP | Shell을 연 뒤 SFTP를 열고 TCP 연결 수 측정 | Linux에서 실행 가능 |
| P0-03 | 다중 SSH 채널 | 한 연결에서 셸 2개와 exec | Linux에서 실행 가능 |
| P0-04 | SCP | 업로드/다운로드 | Linux에서 실행 가능 |
| P0-05 | 실시간 하이라이트 | 합성 규칙, 원본 불변, 오탐, ANSI, 분할 수신 | 엔진 스파이크만 가능 |
| P0-06 | HLS/SCS 파서 | 원본 5종 분석 | 원본 제공 후 파일 분석 가능. 실제 Xshell 색 출력 대조는 Windows/Xshell 필요 |
| P0-07 | 대량 로그 성능 | 대량 출력 측정 | 엔진 처리량만 가능. UI 성능은 Windows |
| P0-08 | 한국어 IME와 복사/붙여넣기 | Windows IME, 클립보드 | Linux에서 BLOCKED. UTF-8 왕복만 가능 |
| P0-09 | 탭 분할/도킹 중 연결 유지 | WPF에서 분할 후 셸 유지 | WPF는 BLOCKED. SFTP 종료 후 셸 유지는 실행 가능 |
| P0-10 | 임베디드 RDP 안정성 | Windows RDP | BLOCKED |
| P0-11 | 폐쇄망 배포 | 오프라인 설치 | 설치 패키지 없음. NOT TESTED |
| P0-12 | 상업적 사용/재배포 라이선스 | 패키지 라이선스 확인 | 문서 확인 가능. 출시 SBOM은 NOT TESTED |

SSH 라이브러리 합격 조건: 한 번 인증한 전송에서 Shell과 SFTP를 동시에 열고, SFTP를 위해 평문 비밀번호를 다시 쓰지 않는다.

## 2. SFTP 동작

| ID | 항목 | 기대 |
| --- | --- | --- |
| SFTP-01 | 기존 SSH 세션에서 SFTP 열기 | 두 번째 로그인 없음 |
| SFTP-02 | 툴바/탭 메뉴/단축키/분할에서 열기 | 모두 동작 |
| SFTP-03 | SFTP 닫기 | SSH 셸 유지 |
| SFTP-04 | 파일 드래그 | **파일이 이동해야 한다** |
| SFTP-05 | 같은 원격 디렉터리 이동 | rename 후 원본 없음, 대상 존재 |
| SFTP-06 | 로컬↔원격 드래그 이동 | 전송 성공 후에만 원본 삭제 |
| SFTP-07 | 전송 실패 | 원본 유지 |

## 3. 하이라이트와 테마

원본 파일 분석은 수행했다. 스크린샷 색 대조는 `XSHELL_ANALYSIS.md` 8절에 있다. 편집 견본의 SCS RGB 값은 확인했고, Ejes 인덱스 전체 대응과 전체 팔레트 일치는 PASS가 아니다.

| ID | 항목 | 기대 |
| --- | --- | --- |
| HL-01 | Ejes.hls 등 원본 5종 분석 | 원본 수정 없음, 규칙 날조 없음 |
| HL-02 | UTF-16 LE BOM, INI, 전체 스캔, 키워드 번호 정렬 | 파일과 일치 |
| HL-03 | 공백/대소문자/문장부호/이스케이프 보존 | 원본 값 유지 |
| HL-04 | 의심 정규식 자동 수정 금지 | 원본 가져오기와 개선 프로필 분리 |
| HL-05 | 색 인덱스 RGB/BGR | 팔레트와 실제 출력으로 확인 |
| HL-06 | SCS 19키 | 원본과 일치 |
| HL-07 | Active/Inactive, Available/Unavailable 오탐 방지 | 부분 문자열 오탐 없음 |
| HL-08 | 원본 데이터/복사/로그 불변 | 하이라이트는 표시만 변경 |
| HL-09 | ANSI, 커서 이동, 줄 덮어쓰기, wrap, 분할 수신 | 표시와 원본 로그 분리 |
| HL-10 | 정규식 시간 제한 | 폭주 패턴이 UI를 멈추지 않음 |
| HL-11 | 증분 처리 | 청크마다 전체 스크롤백 재검색 없음 |
| HL-12 | UI 테마와 터미널 테마 독립 | 서로 덮어쓰지 않음 |

## 4. SSH / 터미널

| ID | 항목 |
| --- | --- |
| SSH-01 | 비밀번호, 공개키, keyboard-interactive, MFA/OTP, agent |
| SSH-02 | jump host, proxy, 포워딩 |
| SSH-03 | 호스트 키 변경 시 연결 차단 |
| SSH-04 | UTF-8, CP949/EUC-KR |
| SSH-05 | xterm/VT, ANSI 16/256/truecolor |
| SSH-06 | 검색, 로깅 |
| SSH-07 | F5 BIG-IP Advanced Shell, tmsh, bash, vi/vim, top, less, tail -f, tcpdump, 네트워크 CLI |
| SSH-08 | 시작 시 자동 연결 없음 |
| SSH-09 | OSC 원격 클립보드 기본 거부 |
| SSH-10 | 원격 링크 자동 열기 금지 |

실제 F5/고객 장비 시험은 사용자 허가와 시험 장비가 있을 때만 한다. 그 전에는 NOT TESTED이다.

## 5. Serial / RDP / 세션 / UI

| ID | 항목 |
| --- | --- |
| SER-01 | 19200/9600/115200 |
| SER-02 | COM 장치 이름 검색 |
| SER-03 | USB 분리 내성 |
| RDP-01 | mstsc.exe 실행 |
| RDP-02 | 명령줄/평문 RDP 파일에 자격 증명 없음 |
| RDP-03 | 임베디드 RDP 안정성 |
| UI-01 | 고객 폴더, 검색, 즐겨찾기, 가져오기/내보내기 |
| UI-02 | 자격 증명 격리, 개인정보 보호 모드 |
| UI-03 | 탭, 분할, undock, 연결 유지 |
| UI-04 | 브로드캐스트 고객 격리 |
| UI-05 | 빠른 명령 기본값 읽기 전용 |
| UI-06 | 단축키가 터미널 제어 문자를 가로채지 않음 |
| UI-07 | 한국어 UI 기본, 영어 전환 |
| UI-08 | 한국어 IME, 한국어 복사/붙여넣기 |
| UI-09 | 모든 출시 컨트롤이 실제로 동작 |

## 6. 보안, 성능, 설치

| ID | 항목 |
| --- | --- |
| SEC-01 | 평문 비밀값 없음 |
| SEC-02 | DPAPI / Credential Manager |
| SEC-03 | 텔레메트리 없음, 외부 로그 전송 없음 |
| SEC-04 | 관리자 권한 없이 실행 |
| PERF-01 | 대량 로그 출력 성능 측정 |
| PERF-02 | 다중 탭 성능 측정 |
| INS-01 | 폐쇄망 설치 |
| INS-02 | 서명 MSI 또는 MSIX |
| INS-03 | SBOM과 라이선스 고지 |
| INS-04 | SmartScreen 대응을 위해 Windows 보안을 끄지 않음 |

성능 항목은 측정값이 있을 때만 PASS/FAIL을 준다.

## 7. Phase 0 실행 환경 제한

이번 작업 환경:

- Linux x64 클라우드 작업자
- Windows 자체 호스팅 장비 없음
- Xshell `.hls` / `.scs` 원본은 `/workspace/references/xshell/`에 복사본이 있다. 업로드 원본은 수정하지 않았다.
- 로컬 시험 서버만 사용: `127.0.0.1:2222`

따라서 WPF, IME, WebView2, mstsc, COM, DPAPI, 설치 관리자는 이번 계획에서 실행 불가로 표시한다.
