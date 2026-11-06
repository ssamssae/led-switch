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
