# LED 스위치

PC 부품의 불빛을 끄고 켭니다. 인터넷에 연결하지 않습니다. 배포용 안내와 같은 글은 [packaging/README.txt](packaging/README.txt)입니다.

## 쓰는 법

1. 압축을 풉니다.
2. `LEDSwitch.exe`를 실행합니다.
3. 서명 전에는 Windows의 「PC 보호」 창에서 「추가 정보」를 누른 뒤 「실행」을 누릅니다.
4. 램 불빛과 로그인 화면은 「관리자 권한으로 다시 찾기」를 누릅니다.
   「관리자 권한으로 다시 찾기」는 램 불빛용 드라이버 PawnIO를 설치해요(같이 넣은 원본 설치 파일). LED 스위치를 지워도 PawnIO는 남아요. 지우려면 Windows 설정 › 앱에서 PawnIO를 지우세요.
5. 지우려면 메인 화면 아래 「프로그램 지우기」를 누릅니다.

## 알려진 한계

불빛 프로그램(OpenRGB)은 Microsoft Visual C++ 재배포 가능 패키지(x64)가 있어야 켜져요. 「불빛 장치에 연결하지 못했어요」가 계속 나오면 Microsoft 공식 설치 파일(https://aka.ms/vs/17/release/vc_redist.x64.exe)을 받아 설치한 뒤 LED 스위치를 다시 실행하세요.

MSI 그래픽카드를 MSI Center(Mystic Light)에서 「끄기」로 해 두었으면, OpenRGB로는 다시 켜지지 않습니다(2026-11-05, MSI GeForce RTX 3060 Ti Gaming X LHR·OpenRGB 1.1에서 확인). 다시 켜려면 MSI Center에서 한 번 켜 주세요. 그 뒤로는 OpenRGB로 끄고 켤 수 있습니다.

「관리자 권한으로 다시 찾기」를 한 뒤에는 불빛 프로그램(OpenRGB)이 관리자 권한으로 계속 돌아요. 이 PC의 다른 프로그램도 불빛 장치를 바꿀 수 있어요.

장치를 다른 USB 포트로 옮기면 옛 줄이 「지금 보이지 않아요」로 남아요. 그 줄은 「빼 둠」으로 두면 돼요.

MSI Center·Armoury Crate 같은 제조사 조명 프로그램과 같이 켜 두면 서로 덮어쓸 수 있어요.

## 1판 스크립트

2.0 이전의 스크립트는 [script/](script/)에 있습니다. 안내문은 [script/README.md](script/README.md)입니다.

# LED Switch

Turns PC-part lights off and on. It does not connect to the internet. The same notice shipped in the zip is [packaging/README.txt](packaging/README.txt).

## How to use

1. Unzip the folder.
2. Run `LEDSwitch.exe`.
3. Before the app is signed, Windows shows "Windows protected your PC." Choose More info, then Run anyway.
4. For RAM lights and the sign-in screen, press "Search again as administrator."
   "Search again as administrator" installs PawnIO, a driver for RAM lighting (the unmodified installer is included). Removing LED Switch leaves PawnIO installed. To remove it, uninstall PawnIO in Windows Settings › Apps.
5. To remove it, press "Remove program" at the bottom of the main screen.

## Known limits

The lighting engine (OpenRGB) needs the Microsoft Visual C++ Redistributable (x64). If "Couldn't connect to the lighting devices" keeps appearing, install it from Microsoft's official link (https://aka.ms/vs/17/release/vc_redist.x64.exe), then run LED Switch again.

If MSI Center (Mystic Light) has set an MSI graphics card to Off, OpenRGB cannot turn it back on (seen on 2026-11-05 with an MSI GeForce RTX 3060 Ti Gaming X LHR and OpenRGB 1.1). Turn it on once in MSI Center; after that, OpenRGB can turn it off and on.

After "Search again as administrator," the lighting engine (OpenRGB) keeps running with administrator rights. Other programs on this PC can also change your lighting devices.

If you move a device to another USB port, the old row stays as "Not detected right now." Set that row to "Left out."

If a vendor lighting program such as MSI Center or Armoury Crate is on at the same time, they can overwrite each other.

## Version 1 script

The script from before 2.0 is in [script/](script/). Its guide is [script/README.md](script/README.md).

## 맥

맥에 꽂은 USB 장치의 불빛을 끄고 켭니다. 인터넷에 연결하지 않습니다. macOS 13 이상이 필요하고, 애플 칩과 인텔 맥을 모두 지원합니다.

### 받는 법

1. [릴리스](https://github.com/ssamssae/led-switch/releases/latest)에서 `LEDSwitch-macos.dmg`를 받습니다.
2. 열어서 「LED 스위치」를 응용 프로그램 폴더로 옮기고 실행합니다. 애플 공증을 받은 앱입니다.

직접 만들려면 이 저장소를 받아 `mac/scripts/build-app.sh`를 실행합니다.

### 쓰는 법

1. 장치 목록에서 이름과 켜짐/꺼짐을 확인합니다. 저장한 상태가 없고 장치가 Direct·검정이면 「모름」으로 보입니다.
2. 「모두 끄기」를 누르면 목록의 불빛이 꺼지고, 끄기 전 효과를 기억합니다.
3. 「다시 켜기」를 누르면 기억한 효과로 돌아갑니다. 기억한 효과가 없으면 무지개나 흰색으로 켭니다.
4. 건드리고 싶지 않은 줄은 「빼 둠」으로 둡니다.
5. 「로그인할 때 다시 끄기」는 기본으로 꺼져 있습니다. 켜면 로그인할 때 이 앱이 다시 불빛을 끕니다.
6. 창을 닫으면 앱이 꺼지고, 이 앱이 띄운 불빛 프로그램도 같이 꺼집니다.

### 한계

OpenRGB가 지원하는 USB 마우스·키보드·받침만 바뀝니다. 맥북 키보드 조명과 애플 제품은 대상이 아닙니다. 관리자 권한이나 드라이버를 설치하지 않습니다. 이미 켜 둔 OpenRGB가 있으면 그 프로세스는 끄거나 다시 띄우지 않습니다. 제조사 조명 프로그램과 같이 켜 두면 서로 덮어쓸 수 있습니다.

## Mac

Turns lights on USB devices off and on. It does not connect to the internet. It needs macOS 13 or later and runs on both Apple silicon and Intel Macs.

### Get the app

1. Download `LEDSwitch-macos.dmg` from [Releases](https://github.com/ssamssae/led-switch/releases/latest).
2. Open it, drag "LED 스위치" to Applications, and run it. The app is notarized by Apple.

To build it yourself, clone this repository and run `mac/scripts/build-app.sh`.

### How to use

1. Check each device name and whether it is on or off. If nothing was saved and the device is Direct black, the row says "Unknown."
2. "Turn all off" turns the listed lights off and remembers the effect from before.
3. "Turn back on" restores that effect. If none was remembered, it uses a rainbow effect or white.
4. Set a row to "Left out" when that device should stay untouched.
5. "Turn off again at login" is off by default. When it is on, the app turns the lights off again at login.
6. Closing the window quits the app and the lighting program this app started.

### Limits

Only USB mice, keyboards, and stands that OpenRGB supports can change. MacBook keyboard backlight and Apple products are not supported. The app does not ask for an administrator password and does not install a driver. If OpenRGB is already open, this app does not stop or restart that process. A vendor lighting program that is open at the same time can overwrite these changes.
