using System.Globalization;
using LEDSwitch.UI;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class StringsTests
{
    [Fact]
    public void Every_key_has_korean_and_english()
    {
        var ko = Strings.For(new CultureInfo("ko-KR")); var en = Strings.For(new CultureInfo("en-US"));
        Assert.Contains("kind.unknown", Strings.AllKeys); Assert.Contains("color.7", Strings.AllKeys);
        foreach (var key in Strings.AllKeys)
        { Assert.False(string.IsNullOrWhiteSpace(ko[key])); Assert.False(string.IsNullOrWhiteSpace(en[key])); }
    }
    [Fact]
    public void Korean_mockup_copy_is_exact()
    {
        var s = Strings.For(new CultureInfo("ko-KR"));
        Assert.Equal("이 PC의 불빛 부품을 찾고 있어요", s["scan.title"]);
        Assert.Equal("처음 한 번만 찾아요. 찾은 부품은 다음부터 바로 보여요.", s["scan.subtitle"]);
        Assert.Equal("부품 2개에 적용 · PC를 다시 켜도 그대로예요", s.Format("main.applyCount", 2));
        Assert.Equal("주변기기라 처음엔 빼 둬요", s["parts.peripheralNote"]);
        Assert.Equal("램 불빛은 관리자 권한이 있어야 보여요.", s["admin.hint"]);
        Assert.Equal("메인보드 · 연결된 팬·LED 띠 포함", s["scan.mbLine"]);
    }
    [Fact]
    public void English_when_ui_culture_is_not_korean()
    {
        Assert.Equal("Turn off", Strings.For(new CultureInfo("en-US"))["button.off"]);
        Assert.Equal("Turn off", Strings.For(new CultureInfo("ja-JP"))["button.off"]);
        Assert.True(Strings.For(new CultureInfo("ko-KR")).IsKorean);
        Assert.False(Strings.For(new CultureInfo("en-US")).IsKorean);
    }
}
