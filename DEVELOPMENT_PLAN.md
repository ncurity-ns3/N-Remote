# NCURITY Terminal 개발 계획

- 문서 버전: Phase 0
- 제품 버전 시작: 0.1.0
- 작성일: 2026-12-21
- 원칙: 요구사항을 줄이지 않는다. 예쁜 껍데기만 있는 화면을 먼저 만들지 않는다. 실제 연결이 되는 경로를 우선한다.

## Phase 0 — 검증과 기준 문서

목표: 스택을 감으로 고정하지 않고, 실행 가능한 검증으로 연결 구조를 고른다.

완료 조건:

- `REQUIREMENTS.md`, `ARCHITECTURE.md`, `DEVELOPMENT_PLAN.md`, `TEST_PLAN.md`, `PROGRESS.md` 작성
- 로컬 시험 서버에서 SSH 연결
- 같은 SSH 연결에서 SFTP 채널
- 실시간 하이라이트 스파이크
- HLS/SCS 파서 스파이크
- 연결을 유지한 채 SFTP를 닫는 경로
- 한국어 입력/복사 가능 범위 기록
- Xshell 원본 5종 분석. 원본은 수정하지 않는다

이번 실행에서 Linux로 가능한 항목은 수행했다. Windows 전용 항목은 이후 Windows 작업자에서 다시 연다.

## Phase 1 — Windows 골격과 실제 SSH 셸

- .NET 10 WPF 솔루션, MVVM, 한국어 기본 UI
- Tmds.Ssh로 세션 연결, 호스트 키 검사, 시작 시 자동 연결 없음
- xterm.js + WebView2 또는 대체 엔진으로 실제 PTY 셸
- UTF-8 및 CP949/EUC-KR
- 로컬 구조화 로그
- DPAPI/Credential Manager에 자격 증명 저장
- 관리자 권한 없이 실행

이 단계의 완료 기준은 실제 SSH 셸이 동작하는 것이다.

2026-12-21 Linux 범위에서 솔루션, 세션 SQLite, Ejes 원본 가져오기, 로컬 Tmds.Ssh PTY 셸을 실행했다. WPF, IME, RDP, COM, DPAPI는 BLOCKED로 남아 있다. 상세는 `PROGRESS.md` 4절.

## Phase 2 — 같은 세션의 SFTP/SCP

- 툴바, 탭 메뉴, 단축키, 분할 보기에서 두 번째 로그인 없이 SFTP 열기
- SFTP를 닫아도 SSH 셸 유지
- **드래그하면 파일이 이동**
- 같은 파일시스템 rename 이동, 교차 파일시스템 전송 후 원본 삭제
- SCP 송수신, 경로 이스케이프
- 전송 실패 시 원본 보존

## Phase 3 — 하이라이트와 테마

원본 5종은 2026-12-21에 제공되어 분석을 마쳤다. 원본은 수정하지 않았다.

- HLS/SCS 가져오기, 원본 프로필과 개선 프로필 분리
- 기본 테마 후보는 SJSONG_Black 1.scs 원본 값이다. 편집 견본의 RGB 표시는 확인했다. 하이라이트 인덱스 대응이 확정되기 전에는 테마를 잠그지 않는다
- 기본 프로필: Ejes Original, F5 BIG-IP Enhanced, Network Standard, Linux Standard, Highlight Off
- 오탐 방지, 정규식 시간 제한, 증분 하이라이트
- UI 테마와 터미널 테마 분리

Ejes Original은 원본 규칙을 보존한다. `Inactive`/`enabled` 오탐 방지는 개선 프로필에서 한다.

## Phase 4 — 세션 관리와 보안 기본값

- 고객 폴더, 검색, 즐겨찾기, 가져오기/내보내기
- 자격 증명 격리, 개인정보 보호 모드
- keyboard-interactive, MFA/OTP, agent, jump host, proxy, 포워딩
- 호스트 키 변경 차단
- OSC 클립보드 기본 거부, 원격 링크 자동 열기 금지
- 빠른 명령 기본값은 읽기 전용

## Phase 5 — 탭, 분할, 도킹, 브로드캐스트

- 탭/분할/분리 중 연결 유지
- 브로드캐스트 고객 격리
- 단축키가 터미널 제어 문자를 가로채지 않음
- 한국어 IME, 한국어 복사/붙여넣기 실측

## Phase 6 — Serial과 RDP

- COM 검색과 장치 이름, 기본 속도 19200/9600/115200
- USB 분리 내성
- mstsc.exe 실행, 명령줄/평문 RDP 파일에 자격 증명 금지
- 임베디드 RDP는 mstsc 경로가 안정된 뒤 검토

## Phase 7 — 성능, 설치, 공급망

- 대량 로그, 다중 탭, SFTP 성능을 측정
- 폐쇄망 설치
- 서명된 MSI 또는 MSIX
- SBOM과 라이선스 고지
- SmartScreen 대응을 위해 Windows 보안을 끄지 않음

## 작업 규칙

- 고객/운영 장비에 연결하지 않는다. 시험은 로컬 또는 명시된 시험 장비만 사용한다.
- 비밀값, 고객 데이터, 서명 키를 커밋하지 않는다.
- 사용자 동의 없이 Push하거나 배포하지 않는다.
- 실행하지 않은 검증을 PASS로 쓰지 않는다.
- 출시 컨트롤은 실제로 동작해야 한다.

## Phase 0 이후 바로 필요한 입력

1. Windows 10/11 x64 검증 환경
2. Xshell 실제 화면에서 색 인덱스와 RGB/BGR 대조
3. 코드 서명 방식은 사용자 결정 후 진행
4. 원격 Push는 사용자 동의 후 진행
