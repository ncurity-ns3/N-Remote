# Xshell HLS/SCS 원본 분석

- 분석일: 2026-12-21
- 원본 수정: 없음
- 원본 위치: `/workspace/references/xshell/`
- 업로드 원본: `/cursor/stores/bc-ca9bbfcf-22c6-4fb6-bc05-ed9b1d277cc6/uploads/`
- 결과: 파일 구조와 규칙 분석 PASS. 스크린샷 색 대조는 부분 확인. 전체 팔레트·인덱스 대응은 PASS가 아니다.

원본 가져오기와 개선 프로필은 분리한다. 아래 의심 규칙은 기록만 하고 원본을 고치지 않는다.

## 1. 공통 형식

다섯 파일 모두 UTF-16 LE BOM(`FF FE`)과 INI 구조이다.

| 파일 | 크기 | SHA-256 |
| --- | --- | --- |
| Ejes.hls | 6922 | 16d040070ec8ebb7f9128b49afce97973d1c4b68b02898fae16e20954d1cb289 |
| New Highlight Set (Sample).hls | 2398 | 629aadba4e022bba5979f174698626ecf33a747d4ec28449418d5b308eb7d0a9 |
| SJSONG_Black 1.scs | 676 | b824ea57e8afc9e24106d7f8aca6b820b61af471cc05262dc3ce265389d6c9f9 |
| White on Black.scs | 676 | 638dc54ac826d75ac1a9a67b63f7ac62e2457a6e53b784bc9b562fb17d97d7bc |
| XTerm.scs | 676 | f5d7ec8abd5be5e546ae0a90a956709fd212a21f0141da153496cfe1d09f169a |

HLS Keyword 섹션 필드: Keyword, Description, Enable, UseRegex, CaseSens, TermBackColor, TextColorIndex, BackColorIndex, Bold, Italic, Underline, Strikeout.

`Colors`는 Keyword 섹션이 아니라 `[Colors]`에 있다. `Version`과 `Count`는 `[info]`에 있다.

## 2. 사용자 메모 대조

| 메모 | 원본 확인 |
| --- | --- |
| UTF-16 LE BOM, INI | 일치 |
| HLS Version=1.1 | 일치 |
| Ejes.hls 키워드 18개 | 일치. Keyword_0 .. Keyword_17, Count=18 |
| Sample 키워드 5개 | 일치. Keyword_0 .. Keyword_4, Count=5 |
| Ejes는 [info]/[Colors] 뒤에 Keyword가 있다 | 일치. `[info]` 다음에 Keyword_10..17이 있다. `[info]`는 마지막이 아니다 |
| Sample은 [info]가 마지막 | Sample은 Keyword 0-4, Colors, info 순이다. 파일마다 순서가 다르다 |
| 앞뒤 공백 보존 | 일치. 예: ` Up `, ` Down `, ` UP`, ` RED.` |
| SCS [Color Scheme] 19키 | 세 파일 모두 일치 |
| 기본 테마 SJSONG_Black 1.scs | 파일 내용은 확인. 제품 기본값 적용은 이후 단계 |

## 3. Ejes.hls

섹션 순서:

`Keyword_0` .. `Keyword_7`, `Colors`, `Keyword_8`, `Keyword_9`, `info`, `Keyword_10` .. `Keyword_17`

팔레트 `[Colors]`:

`000000,0000C0,00C000,00C0C0,C00000,C000C0,C0C000,C0C0C0,555555,5555FF,55FF55,55FFFF,FF5555,FF55FF,FFFF55,FFFFFF`

모든 규칙 Enable=1, CaseSens=0, TermBackColor=1.

| 번호 | Keyword | 설명 | Regex | Bold | Text | Back |
| --- | --- | --- | --- | --- | --- | --- |
| 0 | `[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3}.[0-9]{1,3}` | IP_Address | 1 | 0 | 292 | 281 |
| 1 | ` Up ` | Up | 0 | 1 | 295 | 281 |
| 2 | ` Down ` | Down | 0 | 1 | 282 | 281 |
| 3 | `Active` | Active | 0 | 1 | 295 | 292 |
| 4 | `Standby` | Standby | 0 | 1 | 292 | 292 |
| 5 | ` Red ` | Red | 0 | 1 | 282 | 292 |
| 6 | ` Green ` | green | 0 | 1 | 283 | 292 |
| 7 | ` Blue ` | Blue | 0 | 0 | 285 | 292 |
| 8 | `Delete` | Delte | 0 | 1 | 282 | 292 |
| 9 | `Create` | 빈 값 | 0 | 1 | 296 | 292 |
| 10 | ` UP` | ` UP` | 0 | 1 | 295 | 292 |
| 11 | ` DOWN` | DOWN | 0 | 1 | 282 | 292 |
| 12 | ` RED.` | 빈 값 | 0 | 1 | 282 | 292 |
| 13 | ` up.` | 빈 값 | 0 | 1 | 295 | 292 |
| 14 | ` green.` | 빈 값 | 0 | 1 | 295 | 292 |
| 15 | ` down.` | 빈 값 | 0 | 1 | 282 | 292 |
| 16 | `Disabled` | 빈 값 | 0 | 1 | 282 | 292 |
| 17 | `enable` | 빈 값 | 0 | 1 | 295 | 292 |

원본 규칙을 부분 문자열/정규식 그대로 적용했을 때:

- `Inactive`에서 `active`가 Keyword_3에 걸린다. CaseSens=0이라 `Active`가 `Inactive` 안의 `active`와 맞는다.
- `enabled`에서 `enable`이 Keyword_17에 걸린다.
- `10.0.0x1`이 Keyword_0에 걸린다. 마지막 구분자가 `\.`가 아니라 `.`이다.
- ` Green `은 앞뒤 공백이 있어야 맞는다. `color Green`은 원본 규칙으로 강조되지 않았다.

이 동작은 Ejes Original에 보존한다. F5 BIG-IP Enhanced 같은 개선 프로필에서만 경계 검사와 정규식 개선을 검토한다. 원본 가져오기 때 자동 수정하지 않는다.

`Delete`의 Description `Delte`도 원본 그대로 둔다.

## 4. New Highlight Set (Sample).hls

섹션 순서: Keyword_0 .. Keyword_4, Colors, info. 이 파일은 `[info]`가 마지막이다.

팔레트:

`000000,00E4FF,000040,0080FF,400000,C08080,8080FF,C0C0C0,555555,5555FF,55FF55,55FFFF,FF5555,FF55FF,FFFF55,FFFFFF`

| 번호 | Keyword | 설명 | TermBackColor | Text | Back | 기타 |
| --- | --- | --- | --- | --- | --- | --- |
| 0 | `\d{3}-\d{3,4}-\d{4}` | Phone number | 0 | 281 | 282 | Bold=1 |
| 1 | `([0-9]{1,3})\.([0-9]{1,3})\.([0-9]{1,3})\.([0-9]{1,3})` | IP adress | 0 | 283 | 284 | Italic=1 |
| 2 | `[_a-z0-9-]+(.[_a-z0-9-]+)*@[a-z0-9-]+(.[a-z0-9-]+)*` | Email address | 0 | 285 | 286 | Underline=1 |
| 3 | `\d` | Only number | 1 | 287 | 281 | Strikeout=1 |
| 4 | `\s` | Space | 0 | 281 | 288 | |

의심 규칙, 자동 수정하지 않음:

- Description `IP adress` 철자
- Keyword_2 이메일의 `.`가 이스케이프되지 않음
- Keyword_3 `\d`는 숫자 하나하나를 강조
- Keyword_4 `\s`는 공백을 강조

## 5. SCS

세 파일 모두 키 19개, 값은 6자리 16진수이다.

### SJSONG_Black 1.scs

- text=00ff00
- text(bold)=ffff00
- background=000000
- black=36342e, black(bold)=535755
- red=a56434, red(bold)=cf9e72
- green=008000, green(bold)=1cc470
- yellow=999606, yellow(bold)=e2e234
- blue=8d8d8d, blue(bold)=2511d9
- magenta=7b5175, magenta(bold)=a97ead
- cyan=00a2c4, cyan(bold)=50ebfc
- white=cfd8d3, white(bold)=eceeee

### White on Black.scs

- text, text(bold), black, red, green, yellow, blue, magenta, cyan, white 및 각 bold = ffffff
- background=000000

이름과 달리 ANSI black을 포함한 전경 키가 모두 `ffffff`이다. 원본 값을 바꾸지 않는다.

### XTerm.scs

- text=e5e5e5, text(bold)=ffffff, background=000000
- black=000000, black(bold)=555555
- red=bb0000, red(bold)=ff5555
- green=006400, green(bold)=55ff55
- yellow=c8af00, yellow(bold)=fff555
- blue=1e90f5, blue(bold)=50beff
- magenta=bb00bb, magenta(bold)=ff55ff
- cyan=00cdcd, cyan(bold)=55ffff
- white=ebebeb, white(bold)=ffffff

## 6. 색 해석

- HLS 색 인덱스는 0-15가 아니라 281-296, 292 같은 값이다.
- 스크린샷 픽셀은 아래 8절에만 기록한다. 원본 파일은 수정하지 않았다.
- `SJSONG_Black 1` 편집 대화상자의 색 견본은 원본 16진 문자열을 RGB로 읽은 값과 같다. 같은 문자열을 BGR로 읽으면 `red=a56434`는 `3464a5`가 되어야 하는데, 견본 픽셀은 `a56434`이다.
- 하이라이트 미리보기와 실제 터미널의 일부 글자색은 Ejes 팔레트 문자열을 RGB로 읽은 값과 같다. 다만 화면의 키워드 집합과 여러 행의 색은 Ejes.hls의 TextColorIndex와 맞지 않는다. 인덱스 281을 팔레트 0번으로 보는 대응은 확정하지 않는다.
- 색 구성표 선택 대화상자 미리보기의 Bold 글자와 둘째 ANSI 줄은, 편집 대화상자 견본과 다른 픽셀이었다. 각 화면에서 확인한 값만 기록한다.
- TermBackColor=1은 Ejes 전 규칙과 Sample Keyword_3에 있다. Xshell 매뉴얼의 Term Color는 배경을 바꾸지 않고 글자색만 바꾸는 옵션이다. 미리보기의 Highlight 배경은 검정으로 보였고, 선택 행만 파란 선택 배경이었다. 제품 렌더러의 TermBackColor 의미는 이 관찰만으로 확정하지 않는다.

## 7. 가져오기 원칙

- 원본 파일은 읽기만 한다.
- Ejes Original은 원본 키워드, 공백, 대소문자 무시, 정규식을 그대로 가진다.
- 개선 프로필은 별도 저장한다.
- `Inactive` 안의 `Active`, `enabled` 안의 `enable` 오탐은 개선 프로필에서 막는다.
- 기본 터미널 테마 후보는 `SJSONG_Black 1.scs` 원본 값이다.

## 8. 스크린샷 색 대조

대조일: 2026-12-21. 원본 HLS/SCS와 업로드 파일의 SHA-256은 이전과 같다. 픽셀은 스크린샷에서 직접 읽었다. 화면 설명과 픽셀이 다르면 픽셀을 기록한다.

스크린샷:

- `/cursor/stores/bc-ca9bbfcf-22c6-4fb6-bc05-ed9b1d277cc6/internal/phase-0/screenshots/xshell-highlight-preview.png` 562x461
- `/cursor/stores/bc-ca9bbfcf-22c6-4fb6-bc05-ed9b1d277cc6/internal/phase-0/screenshots/xshell-live-terminal.png` 1278x1033
- `/cursor/stores/bc-ca9bbfcf-22c6-4fb6-bc05-ed9b1d277cc6/internal/phase-0/screenshots/xshell-sjong-black-scheme.png` 438x434
- `/cursor/stores/bc-ca9bbfcf-22c6-4fb6-bc05-ed9b1d277cc6/internal/phase-0/screenshots/xshell-sjong-black-editor.png` 1026x757

### 8.1 하이라이트 미리보기

대화상자 제목은 `키워드`이다. 목록은 19행이다. Ejes.hls는 18개이고 `Offline`이 없다. 화면 집합은 Ejes.hls와 같지 않다.

표시된 키워드는 `Up`, `Down`, `UP`, `RED.`처럼 원본의 일부 앞뒤 공백이 화면에 보이지 않는다. 설명 `IP_Address`, `Delte`, 빈 설명은 원본과 같다. 미리보기 글자는 모두 `Highlight`이다.

선택되지 않은 행의 미리보기 배경은 검정이다. 첫 행은 파란 선택 배경이다.

| 화면 행 | 미리보기에서 확인한 정확한 픽셀 | Ejes TextColorIndex를 281부터 RGB 팔레트로 읽은 값 | 그 대응과 같은가 |
| --- | --- | --- | --- |
| IP 정규식 | 선택 행. 정확한 `55ffff`는 없음 | `55ffff` | 선택 배경 때문에 이 행만으로는 확인하지 못함 |
| Up | `55ffff` | `ffff55` | 다름 |
| Down | `c00000` | `c00000` | 같음 |
| Active | `55ffff` | `ffff55` | 다름 |
| Standby | `ffff55` | `55ffff` | 다름 |
| Offline | `c00000` | Ejes에 없음 | 해당 없음 |
| Red | `c00000` | `c00000` | 같음 |
| Green | `00c000` | `00c000` | 같음 |
| Blue | `0000c0` | `0000c0` | 같음 |
| Delete | `c00000` | `c00000` | 같음 |
| Create | `ffffff` | `ffffff` | 같음 |
| UP | `55ffff` | `ffff55` | 다름 |
| DOWN | `c00000` | `c00000` | 같음 |
| RED. | `c00000` | `c00000` | 같음 |
| up. | `55ffff` | `ffff55` | 다름 |
| green. | `55ffff` | `ffff55` | 다름 |
| down. | `c00000` | `c00000` | 같음 |
| Disabled | `c00000` | `c00000` | 같음 |
| enable | `55ffff` | `ffff55` | 다름 |

이 표는 화면 색을 기록한 것이다. 다른 인덱스 공식을 맞춰 넣지 않는다.

### 8.2 실제 터미널

`xshell-live-terminal.png`과 편집 대화상자 뒤의 터미널은 같은 종류의 화면을 보여 준다. 제목과 탭에 `myvm.com:22`가 보인다. 이 호스트에는 연결하지 않았다.

확인한 픽셀:

- 터미널 배경 `000000`
- 일반 본문 `00ff00`
- 저작권 줄 `ffff00`
- `192.168.42.5`, `192.168.18.134` `ffff55`
- 프롬프트의 `Active` `55ffff`
- 같은 프롬프트의 `In Sync` `00ff00`

`00ff00`과 `ffff00`은 `SJSONG_Black 1.scs`의 `text=00ff00`, `text(bold)=ffff00`을 RGB로 읽은 값과 같다. `ffff55`와 `55ffff`는 Ejes 팔레트의 `FFFF55`, `55FFFF`를 RGB로 읽은 값과 같다.

Ejes에서 IP는 TextColorIndex 292, Active는 295이다. 281부터 RGB 팔레트로 읽으면 IP는 `55ffff`, Active는 `ffff55`가 된다. 이 터미널 화면의 IP는 `ffff55`, Active는 `55ffff`이다. 그 대응과 다르다. 이 화면만으로 적용 중인 하이라이트 파일 이름을 확인하지는 못했다.

### 8.3 색 구성표 선택 대화상자

`xshell-sjong-black-scheme.png`에서 선택된 이름은 `SJSONG Black 1`이다. 파일 이름은 `SJSONG_Black 1.scs`이다. 목록에는 `White on Black`, `XTerm`도 보인다.

미리보기 배경은 `000000`이다. `Normal`, `Bold`, `Underline`, `Blink` 글자에서 정확한 `00ff00`이 확인되었다. 이 스크린샷 전체에서 `ffff00` 픽셀은 0개이다. 이 대화상자의 Bold 글자 픽셀은 `00ff00`이다.

`Reversed`는 배경 `00ff00`, 글자 `000000`이다. `Cursor` 블록은 `ffffff`이다.

첫째 ANSI 글자 줄에서 정확한 픽셀:

- black `36342e`
- red `a56434`
- green `008000`
- yellow `999606`
- blue `8d8d8d`
- magenta `7b5175`
- cyan `00a2c4`
- white `cfd8d3`

이 여덟 값은 `SJSONG_Black 1.scs`의 일반 ANSI 키를 RGB로 읽은 값과 같다.

둘째 ANSI 글자 줄에서 가장 밝은 픽셀도 위 일반 값과 같았다. 이 스크린샷에서 `535755`, `cf9e72`, `1cc470`, `e2e234`, `2511d9`, `a97ead`, `50ebfc`, `eceeee`, `ffff00`은 정확한 픽셀로 없었다. 이 대화상자만으로 bold ANSI 키 일치를 기록하지 않는다.

### 8.4 SJSONG_Black 1 편집 대화상자

`xshell-sjong-black-editor.png`의 앞 창 제목은 `SJSONG_Black 1 편집`이다. 뒤에 `색 구성표 선택` 창과 터미널이 보인다. 뒤 창의 미리보기는 대부분 가려져 있다. 가려진 부분의 색은 기록하지 않는다.

편집 창 견본의 정확한 픽셀:

- 일반 텍스트 `00ff00`
- 굵은 텍스트 `ffff00`
- 배경 `000000`

ANSI 컬러 첫째 줄 견본:

- `36342e`, `a56434`, `008000`, `999606`, `8d8d8d`, `7b5175`, `00a2c4`, `cfd8d3`

ANSI 컬러 둘째 줄 견본:

- `535755`, `cf9e72`, `1cc470`, `e2e234`, `2511d9`, `a97ead`, `50ebfc`, `eceeee`

이 19개 값은 `SJSONG_Black 1.scs`의 19키를 RGB로 읽은 값과 같다.

뒤 터미널에서 확인한 픽셀:

- 배경 `000000`
- 일반 세션 글자 `00ff00`
- 저작권 줄 `ffff00`
- IP `192.168.42.5`, `192.168.18.134` `ffff55`
- `Active` `55ffff`
- `In Sync` `00ff00`

`Active` 픽셀은 `55ffff`이고, 본문 픽셀은 `00ff00`이다.

프롬프트 줄 `[C:\~]$`에는 `00ff00`이 우세하고, `1cc470` 픽셀이 31개 있었다. 그 줄의 대표 색은 `00ff00`으로 기록한다.

### 8.5 대조 판정

- 원본 파일 분석: PASS. 원본 수정 없음.
- `SJSONG_Black 1` 편집 견본과 SCS 19키의 RGB 일치: 이 스크린샷에서 확인.
- 색 구성표 선택 미리보기의 일반 ANSI 글자와 SCS 일반 키 RGB 일치: 확인.
- 색 구성표 선택 미리보기의 Bold 글자·bold ANSI: 편집 견본과 같은 정확한 픽셀이 없음. 그 화면 기준으로는 미확인.
- 화면 하이라이트 집합이 Ejes.hls와 같다는 판정: FAIL. 미리보기에 `Offline`이 있고 행이 19개이다.
- Ejes TextColorIndex와 화면 글자색의 전체 대응: 확인되지 않음. 일부 행만 281 기준 RGB 팔레트와 같고, IP·Active를 포함한 여러 색은 다르다.
- Xshell 전체 팔레트 일치: PASS로 표시하지 않는다.
