using FiveDo.Input;

namespace FiveDo.Tests.Input;

public sealed class InputProfileTests
{
    [Fact]
    public void GamepadThresholds_DefaultToTheMapperDefaults()
    {
        InputProfile profile = InputProfile.CreateDefault();

        Assert.Equal(GamepadMapper.DefaultDeadZone, profile.GamepadDeadZone);
        Assert.Equal(GamepadMapper.DefaultTriggerThreshold, profile.GamepadTriggerThreshold);
        Assert.Equal(GamepadMapper.DefaultStickCurve, profile.GamepadStickCurve);
    }

    [Fact]
    public void Normalize_ClampsAndRepairsGamepadThresholds()
    {
        var profile = InputProfile.CreateDefault();
        profile.GamepadDeadZone = 2f;
        profile.GamepadTriggerThreshold = -1f;
        profile.GamepadStickCurve = 3f;

        profile.Normalize();

        Assert.Equal(1f, profile.GamepadDeadZone);
        Assert.Equal(0f, profile.GamepadTriggerThreshold);
        Assert.Equal(GamepadMapper.MaxStickCurve, profile.GamepadStickCurve);

        profile.GamepadDeadZone = float.NaN;
        profile.GamepadTriggerThreshold = float.PositiveInfinity;
        profile.GamepadStickCurve = 0.1f;
        profile.Normalize();

        Assert.Equal(GamepadMapper.DefaultDeadZone, profile.GamepadDeadZone);
        Assert.Equal(GamepadMapper.DefaultTriggerThreshold, profile.GamepadTriggerThreshold);
        Assert.Equal(GamepadMapper.MinStickCurve, profile.GamepadStickCurve);

        profile.GamepadStickCurve = float.NaN;
        profile.Normalize();

        Assert.Equal(GamepadMapper.DefaultStickCurve, profile.GamepadStickCurve);
    }

    [Fact]
    public void GamepadRumble_IsOptInAndClones()
    {
        InputProfile profile = InputProfile.CreateDefault();
        Assert.False(profile.GamepadRumbleEnabled);

        profile.GamepadRumbleEnabled = true;
        InputProfile clone = profile.Clone();
        clone.GamepadRumbleEnabled = false;

        Assert.True(profile.GamepadRumbleEnabled);
        Assert.False(clone.GamepadRumbleEnabled);
    }

    [Fact]
    public void Clone_CopiesGamepadThresholds()
    {
        var profile = InputProfile.CreateDefault();
        profile.GamepadDeadZone = 0.25f;
        profile.GamepadTriggerThreshold = 0.75f;
        profile.GamepadStickCurve = 1.4f;

        InputProfile clone = profile.Clone();
        clone.GamepadDeadZone = 0.1f;
        clone.GamepadTriggerThreshold = 0.9f;
        clone.GamepadStickCurve = 0.7f;

        Assert.Equal(0.25f, profile.GamepadDeadZone);
        Assert.Equal(0.75f, profile.GamepadTriggerThreshold);
        Assert.Equal(1.4f, profile.GamepadStickCurve);
        Assert.Equal(0.1f, clone.GamepadDeadZone);
        Assert.Equal(0.9f, clone.GamepadTriggerThreshold);
        Assert.Equal(0.7f, clone.GamepadStickCurve);
    }

}
