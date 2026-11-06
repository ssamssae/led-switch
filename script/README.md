# led-off — 윈도 PC 부품 불빛을 켤 때마다 끄는 스크립트 (OpenRGB)

그래픽카드·메인보드·램 같은 PC 부품의 RGB 불빛을 끕니다. 로그온할 때와 절전에서 깰 때마다 다시 끕니다.
불빛을 끄는 일은 무료 공개 프로그램 [OpenRGB](https://openrgb.org)가 합니다. 이 스크립트는 장치마다 맞는 명령을 골라 OpenRGB에 보내고, 윈도 작업 스케줄러에 등록합니다.

## 하는 일

1. OpenRGB에 장치 목록과 장치마다 쓸 수 있는 모드를 묻습니다.
2. PC 부품(메인보드·램·그래픽카드·쿨러·LED 띠·저장장치·케이스)마다 끄는 명령을 고릅니다.
   - 「Off」 모드가 있으면 Off.
   - MSI 그래픽카드(OpenRGB의 첫 MSI GPU 방식)는 Off를 골라도 카드에 아무것도 가지 않습니다([OpenRGB #4260](https://gitlab.com/CalcProgrammer1/OpenRGB/-/work_items/4260), 2024-08 신고, 2026-11 기준 미수정). 그래서 Direct·검정(000000)·밝기 0을 보냅니다.
   - Off가 없으면 Direct 또는 Static·검정.
   - 셋 다 없으면 건너뛰고 기록만 남깁니다.
3. 고른 명령을 OpenRGB 한 번 실행으로 보냅니다.

키보드·마우스·헤드셋·방 조명은 바꾸지 않습니다. 이것까지 끄려면 `-AllDevices`를 붙입니다.

## 필요한 것

- 윈도 10 또는 11, Windows PowerShell 5.1(윈도에 기본으로 있음)
- OpenRGB(따로 설치. 설치판·압축판 둘 다 됩니다). 1.0rc3에서 시험했습니다.
- 램·일부 메인보드 조명: 관리자 권한과 OpenRGB가 안내하는 PawnIO 드라이버. 관리자 권한 없이 돌리면 OpenRGB가 `Permission Denied, PawnIO initialization aborted`를 남기고 그 장치를 못 봅니다. 그래픽카드와 USB로 붙는 메인보드 조명은 관리자 권한 없이도 됩니다.

## 쓰는 법

PowerShell에서 `led-off.ps1`을 받은 폴더로 이동한 뒤:

```powershell
# 1) 무엇을 할지만 보기 (아무것도 안 바꿈)
powershell -ExecutionPolicy Bypass -File .\led-off.ps1 -DryRun

# 2) 지금 끄고, 로그온·절전 해제 때마다 끄도록 등록
powershell -ExecutionPolicy Bypass -File .\led-off.ps1 -Install

# OpenRGB.exe 를 못 찾으면 위치를 알려 줍니다
powershell -ExecutionPolicy Bypass -File .\led-off.ps1 -Install -OpenRGBPath "C:\Tools\OpenRGB\OpenRGB.exe"

# 3) 지우기 (작업과 %LOCALAPPDATA%\LedOff 삭제. 불빛은 지금 상태 그대로)
powershell -ExecutionPolicy Bypass -File .\led-off.ps1 -Uninstall
```

- 램까지 끄려면 2)를 관리자 PowerShell에서 실행합니다. 그러면 작업이 높은 권한으로 등록됩니다.
- 등록되는 작업: 작업 스케줄러 「LED Off (OpenRGB)」. 로그온 30초 뒤, 절전에서 깬 뒤 15초 뒤 실행.
- 기록: `%LOCALAPPDATA%\LedOff\led-off.log`
- OpenRGB 설정·프로필은 바꾸지 않습니다. 드라이버를 설치하지 않습니다.

## 시험 결과

| 부품 | OpenRGB가 보여 준 모드 | 스크립트가 보낸 명령 | 결과 |
|---|---|---|---|
| GALAX GeForce RTX 2070 SUPER EX Gamer Black | Direct·Breathing·Rainbow·Cycle Breathing (Off 없음) | Direct·000000 | 명령 성공(2026-11-05 10:23 설치, 10:24 작업 실행, 오류 0). 같은 날 눈으로 꺼짐 확인 |
| MSI MPG X570 GAMING EDGE WIFI (MS-7C37) | Direct·Static 외 20가지 (Off 없음) | Direct·000000 | 위와 같음 |
| MSI GeForce RTX 3060 Ti Gaming X LHR | Off 있음(작동 안 함, #4260) | Direct·000000·밝기 0 | 같은 명령을 손으로 보내 꺼짐 확인(2026-11-05 03:48). 같은 명령을 OpenRGB 1.1 로 보내 눈으로 꺼짐 확인(2026-11-05 23:22). 스크립트 자동 실행은 미시험 |

- 시험 PC: 윈도 + OpenRGB 1.0rc3(빌드 2026-06-28, 커밋 6fbcf62d), 관리자 권한 없이 설치.
- 재부팅 뒤·절전에서 깬 뒤 다시 꺼지는지는 아직 시험하지 않았습니다.

## 만들면서 알게 된 OpenRGB 함정

- **없는 모드를 주면 첫 번째 모드로 바뀝니다.** `--mode off`를 Off가 없는 장치에 보내면 `Error: Mode 'off' not available for device …`를 찍고도 종료 코드는 0이고, 장치는 첫 번째 모드로 바뀝니다(1.0rc3에서 GALAX 카드로 재현). 첫 모드가 Direct면 기본 색이 검정이라 꺼진 것처럼 보이지만, 다른 장치는 켜진 효과로 바뀔 수 있습니다. 그래서 이 스크립트는 장치가 목록에 올린 모드만 보냅니다.
- **윈도판은 출력을 콘솔 화면에 직접 씁니다.** OpenRGB는 부모 프로세스의 콘솔에 붙어 `CONOUT$`로 씁니다. 그래서 `> 파일`이나 파이프로 받으면 비어 있습니다. 이 스크립트는 콘솔 없는 cmd를 사이에 두고 출력을 받습니다.
- **GALAX v1 카드는 현재 모드를 한 칸 밀려 읽습니다.** Direct로 바꾼 뒤 목록에는 Breathing으로 나옵니다. 코드가 모드 값(1~4)을 목록 순번(0~3)처럼 씁니다.
- **1.0rc3에는 `--list-detailed`가 없습니다.** `--list-devices`가 모드까지 보여 줍니다. 이 스크립트는 둘 다 시도합니다.

## 못 하는 것

- 윈도가 켜지기 전(전원 버튼부터 로그온 30초 뒤까지)과 PC가 꺼져 있을 때의 불빛은 건드리지 못합니다. 꺼진 뒤에도 불이 남으면 바이오스의 대기 전원 설정(ErP 등)을 보세요.
- 전원·디스크 표시등처럼 케이스 선으로 바로 켜지는 작은 불빛은 OpenRGB가 다루는 장치가 아닙니다.
- OpenRGB가 지원하지 않는 부품은 끌 수 없습니다.
- 제조사 조명 프로그램과 같이 켜 두면 서로 덮어쓸 수 있습니다.
- MSI 그래픽카드를 MSI Center(Mystic Light)에서 「끄기」로 해 두었으면, OpenRGB로는 다시 켜지지 않습니다(2026-11-05, MSI GeForce RTX 3060 Ti Gaming X LHR·OpenRGB 1.1에서 확인). 다시 켜려면 MSI Center에서 한 번 켜 주세요. 그 뒤로는 OpenRGB로 끄고 켤 수 있습니다.

## 라이선스

이 스크립트는 MIT 라이선스입니다. OpenRGB는 별도 프로그램(GPL-2.0-or-later)이며 이 저장소에 들어 있지 않습니다. OpenRGB 개발자와 관계없는 개인 스크립트입니다.

---

## English

`led-off.ps1` turns off the RGB lighting of PC parts (motherboard, RAM, GPU, cooler, LED strip, storage, case) with [OpenRGB](https://openrgb.org), now and at every log on and wake from sleep. Keyboards, mice, headsets and room lights are left alone unless you add `-AllDevices`.

- It lists devices and modes with OpenRGB, picks one "off" command per part, and sends them in one OpenRGB call.
- MSI GPUs on OpenRGB's first MSI GPU controller ignore "Off" ([OpenRGB #4260](https://gitlab.com/CalcProgrammer1/OpenRGB/-/work_items/4260)). The script sends Direct + 000000 + brightness 0 to them instead.
- It never sends a mode that a device does not list. OpenRGB 1.0rc3 prints `Error: Mode '...' not available`, exits with code 0, and switches the device to its first mode.
- OpenRGB for Windows writes to its parent's console (`AttachConsole` + `CONOUT$`), so redirects capture nothing. The script starts OpenRGB from a console-less cmd.exe to read the output.
- `-Install` registers the scheduled task "LED Off (OpenRGB)" (30 s after log on, 15 s after wake). Run it as administrator if your RAM or motherboard needs SMBus access. `-Uninstall` removes it. `-DryRun` changes nothing.
- If MSI Center (Mystic Light) has set an MSI graphics card to Off, OpenRGB cannot turn it back on (seen on 2026-11-05 with an MSI GeForce RTX 3060 Ti Gaming X LHR and OpenRGB 1.1). Turn it on once in MSI Center; after that, OpenRGB can turn it off and on.
- Tested with OpenRGB 1.0rc3 on Windows. MIT license. Not affiliated with OpenRGB.
