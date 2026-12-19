using NUnit.Framework;

/// <summary>
/// The taskbar's texts: DEVICE.EXE's value (the module's countdown, or how it ended) and the tray's
/// diegetic clock, which starts at 02:00 and moves with the time since the level loaded.
/// </summary>
public class TaskbarTextTests
{
    private const string Disarmed = "DISARMED";
    private const string Failed = "FAILED";

    [Test]
    public void DeviceValue_None_IsDashes() =>
        Assert.AreEqual("--:--", TaskbarText.DeviceValue("M1", DeviceReadoutState.None, 0f, Disarmed, Failed));

    [Test]
    public void DeviceValue_Running_FormatsMinutesSeconds() =>
        Assert.AreEqual("M1 14:35", TaskbarText.DeviceValue("M1", DeviceReadoutState.Running, 875.9f, Disarmed, Failed));

    [Test]
    public void DeviceValue_Running_ClampsNegative() =>
        Assert.AreEqual("M2 00:00", TaskbarText.DeviceValue("M2", DeviceReadoutState.Running, -3f, Disarmed, Failed));

    [Test]
    public void DeviceValue_Disarmed_UsesWord() =>
        Assert.AreEqual("M1 DISARMED", TaskbarText.DeviceValue("M1", DeviceReadoutState.Disarmed, 120f, Disarmed, Failed));

    [Test]
    public void DeviceValue_Failed_UsesWord() =>
        Assert.AreEqual("M3 FAILED", TaskbarText.DeviceValue("M3", DeviceReadoutState.Failed, 0f, Disarmed, Failed));

    [Test]
    public void Clock_StartsAtTwoAm() =>
        Assert.AreEqual("02:00", TaskbarText.Clock(TaskbarText.ParseClock("02:00:00"), 0f));

    [Test]
    public void Clock_Advances() =>
        Assert.AreEqual("04:05", TaskbarText.Clock(TaskbarText.ParseClock("02:00"), 125f * 60f));

    [Test]
    public void Clock_WrapsMidnight() =>
        Assert.AreEqual("00:01", TaskbarText.Clock(TaskbarText.ParseClock("23:59"), 120f));

    [Test]
    public void ParseClock_Invalid_IsZero() => Assert.AreEqual(0f, TaskbarText.ParseClock("xx"));
}
