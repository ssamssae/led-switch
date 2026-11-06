namespace LEDSwitch.OpenRgb;

public static class SdkPackets
{
    public const uint RequestControllerCount = 0, RequestControllerData = 1,
        RequestProtocolVersion = 40, SetClientName = 50, DeviceListUpdated = 100,
        UpdateLeds = 1050, UpdateMode = 1101;
}
