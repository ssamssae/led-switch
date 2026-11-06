using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using LEDSwitch.Core;

namespace LEDSwitch.UI;

public sealed class Strings
{
    private static readonly Dictionary<string, (string Korean, string English)> Entries = new()
    {
        ["app.name"] = ("LED 스위치", "LED Switch"),
        ["startup.installFailed"] = ("설치를 마치지 못했어요. 잠시 뒤 다시 실행해 주세요.", "Couldn't finish installing. Please try running this again in a moment."),
        ["uninstall.failed"] = ("프로그램을 지우지 못했어요. 잠시 뒤 다시 시도해 주세요.", "Couldn't remove the program. Please try again in a moment."),
        ["admin.unavailable"] = ("이 버전에서는 관리자 권한 단계를 사용할 수 없어요.", "The administrator step is not available in this version."),
        ["scan.title"] = ("이 PC의 불빛 부품을 찾고 있어요", "Looking for lighting parts in this PC"),
        ["scan.subtitle"] = ("처음 한 번만 찾아요. 찾은 부품은 다음부터 바로 보여요.", "This happens only once. Next time, your parts show up right away."),
        ["scan.found"] = ("찾음", "Found"),
        ["scan.searching"] = ("찾는 중…", "Searching…"),
        ["scan.mbLine"] = ("메인보드 · 연결된 팬·LED 띠 포함", "Motherboard · includes connected fans and LED strips"),
        ["admin.hint"] = ("램 불빛은 관리자 권한이 있어야 보여요.", "RAM lighting needs administrator rights."),
        ["admin.button"] = ("관리자 권한으로 다시 찾기", "Search again as administrator"),
        ["status.on"] = ("지금 켜짐", "On now"),
        ["status.off"] = ("지금 꺼짐", "Off now"),
        ["status.offPartial"] = ("지금 꺼짐 · {0}개는 끄지 못함", "Off now · {0} couldn't turn off"),
        ["status.connecting"] = ("불빛 장치에 연결하는 중…", "Connecting to lighting devices…"),
        ["status.connectFailed"] = ("불빛 장치에 연결하지 못했어요. 잠시 뒤 다시 시도해 주세요.", "Couldn't connect to the lighting devices. Please try again in a moment."),
        ["status.noDevices"] = ("불빛 부품을 찾지 못했어요", "No lighting parts found"),
        ["button.off"] = ("불 끄기", "Turn off"),
        ["button.on"] = ("불 켜기", "Turn on"),
        ["main.applyCount"] = ("부품 {0}개에 적용 · PC를 다시 켜도 그대로예요", "Applies to {0} parts · Stays this way after a restart"),
        ["main.look"] = ("색·효과", "Color & effect"),
        ["main.pickHint"] = ("고르면 바로 켜져요", "Pick one to turn on right away"),
        ["main.brightness"] = ("밝기", "Brightness"),
        ["effect.solid"] = ("단색", "Solid"),
        ["effect.breathing"] = ("숨쉬기", "Breathing"),
        ["effect.rainbow"] = ("무지개", "Rainbow"),
        ["effect.original"] = ("원래 효과", "Original"),
        ["color.0"] = ("흰색", "White"),
        ["color.1"] = ("빨강", "Red"),
        ["color.2"] = ("주황", "Orange"),
        ["color.3"] = ("노랑", "Yellow"),
        ["color.4"] = ("초록", "Green"),
        ["color.5"] = ("하늘", "Sky blue"),
        ["color.6"] = ("파랑", "Blue"),
        ["color.7"] = ("보라", "Purple"),
        ["parts.title"] = ("찾은 부품", "Parts found"),
        ["parts.rescan"] = ("다시 찾기", "Search again"),
        ["parts.included"] = ("포함", "Included"),
        ["parts.excluded"] = ("빼 둠", "Left out"),
        ["parts.mbNote"] = ("연결된 팬·LED 띠도 함께", "Also connected fans and LED strips"),
        ["parts.peripheralNote"] = ("주변기기라 처음엔 빼 둬요", "Left out at first because it's a peripheral"),
        ["parts.offFailed"] = ("끄지 못함 · {0}", "Couldn't turn off · {0}"),
        ["parts.onFailed"] = ("켜지 못함 · {0}", "Couldn't turn on · {0}"),
        ["reason.no-on-mode"] = ("켤 수 있는 모드가 없어요", "It has no mode that turns it on"),
        ["reason.no-solid-mode"] = ("단색으로 켤 수 있는 모드가 없어요", "It has no mode for a solid color"),
        ["reason.no-off-mode"] = ("끌 수 있는 모드가 없어요", "It has no mode that turns it off"),
        ["reason.missing"] = ("지금 보이지 않아요", "Not detected right now"),
        ["reason.verify-failed-on"] = ("켜졌는지 확인하지 못했어요", "Couldn't confirm it turned on"),
        ["reason.verify-failed"] = ("꺼졌는지 확인하지 못했어요", "Couldn't confirm it turned off"),
        ["reason.error"] = ("연결 오류", "Connection error"),
        ["note.effect-unsupported"] = ("{0}를 지원하지 않아 단색으로 켰어요", "{0} isn't supported, so it's on in Solid"),
        ["note.original-unknown-rainbow"] = ("원래 효과를 몰라 무지개로 켰어요", "Original effect unknown, so it's on in Rainbow"),
        ["note.original-unknown-white"] = ("원래 효과를 몰라 흰색으로 켰어요", "Original effect unknown, so it's on in White"),
        ["kind.0"] = ("메인보드", "Motherboard"),
        ["kind.1"] = ("램", "RAM"),
        ["kind.2"] = ("그래픽카드", "Graphics card"),
        ["kind.3"] = ("쿨러", "Cooler"),
        ["kind.4"] = ("LED 띠", "LED strip"),
        ["kind.5"] = ("키보드", "Keyboard"),
        ["kind.6"] = ("마우스", "Mouse"),
        ["kind.7"] = ("마우스패드", "Mouse pad"),
        ["kind.8"] = ("헤드셋", "Headset"),
        ["kind.9"] = ("헤드셋 거치대", "Headset stand"),
        ["kind.10"] = ("게임패드", "Gamepad"),
        ["kind.11"] = ("조명", "Light"),
        ["kind.12"] = ("스피커", "Speaker"),
        ["kind.13"] = ("가상 장치", "Virtual device"),
        ["kind.14"] = ("저장장치", "Storage"),
        ["kind.15"] = ("케이스", "Case"),
        ["kind.unknown"] = ("기타", "Other"),
        ["tray.header"] = ("LED 스위치 · {0}", "LED Switch · {0}"),
        ["tray.colors"] = ("색 고르기", "Pick a color"),
        ["tray.open"] = ("창 열기", "Open window"),
        ["tray.quit"] = ("끝내기", "Quit"),
        ["admin.confirm"] = ("램 불빛도 끄고, PC를 켠 뒤 로그인 화면에서도 불빛을 꺼 둬요. 윈도 허용 창이 한 번 떠요.", "Also turns off RAM lighting and keeps the lights off on the sign-in screen after the PC starts. Windows will ask for permission once."),
        ["admin.proceed"] = ("계속", "Continue"),
        ["admin.risk"] = ("켜 두는 동안 불빛 프로그램(OpenRGB)이 관리자 권한으로 계속 돌아요. 이 PC의 다른 프로그램도 불빛 장치를 바꿀 수 있어요.", "While it's on, the lighting engine (OpenRGB) keeps running with administrator rights. Other programs on this PC can also change your lighting devices."),
        ["admin.busy"] = ("관리자 권한 단계를 마치는 중이에요. 잠시 뒤 다시 눌러 주세요.", "The administrator step is still running. Please try again in a moment."),
        ["admin.failed"] = ("관리자 권한 단계를 마치지 못했어요. 지금처럼 램과 로그인 화면은 빼고 동작해요.", "Couldn't finish the administrator step. LED Switch keeps working without RAM and the sign-in screen."),
        ["admin.needPawnIo"] = ("램 불빛을 끄려면 PawnIO를 먼저 설치해야 해요. pawnio.eu 에서 설치한 뒤 다시 눌러 주세요.", "To turn off RAM lighting, install PawnIO from pawnio.eu first, then press this again."),
        ["legacy.removed"] = ("예전 「LED Off」 자동 실행을 찾아서 지웠어요. 이제 LED 스위치가 불빛을 관리해요.", "Found and removed the old \"LED Off\" auto-run. LED Switch now manages your lights."),
        ["uninstall.link"] = ("프로그램 지우기", "Remove program"),
        ["uninstall.confirm"] = ("자동 실행을 끄고 LED 스위치를 이 PC에서 지워요. 지금 불빛은 그대로 둬요.", "Turns off auto-run and removes LED Switch from this PC. The lights stay as they are now."),
        ["uninstall.confirmAdmin"] = ("관리자 권한 단계를 했으므로 윈도 허용 창이 한 번 떠요.", "Windows will ask for permission once because you did the administrator step."),
        ["uninstall.button"] = ("지우기", "Remove"),
        ["uninstall.done"] = ("LED 스위치를 지웠어요.", "LED Switch was removed."),
        ["startup.notUnzipped"] = ("압축을 먼저 풀어 주세요. 압축 파일 안에서는 실행할 수 없어요.", "Please unzip the download first. LED Switch can't run from inside the zip file."),
        ["common.continue"] = ("계속", "Continue"),
        ["common.cancel"] = ("취소", "Cancel"),
        ["common.ok"] = ("확인", "OK"),
    };
    private readonly CultureInfo culture;
    private Strings(CultureInfo culture) { this.culture = culture; IsKorean = culture.TwoLetterISOLanguageName == "ko"; }
    public static Strings For(CultureInfo ui) => new(ui);
    public bool IsKorean { get; }
    public static IReadOnlyList<string> AllKeys { get; } = Array.AsReadOnly(Entries.Keys.ToArray());
    public string this[string key] => IsKorean ? Entries[key].Korean : Entries[key].English;
    public string Format(string key, params object[] args) => string.Format(culture, this[key], args);
    public string Kind(DeviceKind kind) => this[(int)kind >= 0 && (int)kind <= 15 ? "kind." + (int)kind : "kind.unknown"];
    public string EffectName(Effect effect) => this["effect." + effect.ToString().ToLowerInvariant()];
}
