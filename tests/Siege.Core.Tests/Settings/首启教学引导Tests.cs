using Siege.Presentation.Settings;

namespace Siege.Core.Tests.Settings;

/// <summary>首启教学提示仅面向有人值守的新玩家，并通过现有设置文本持久化。</summary>
public sealed class 首启教学引导Tests
{
    [Fact]
    public void 首次有人值守启动突出教学入口()
    {
        Assert.True(TutorialOnboarding.ShouldEmphasize(attended: true, tutorialSeen: false));
    }

    [Fact]
    public void 无人值守或已看过教学时不突出()
    {
        Assert.False(TutorialOnboarding.ShouldEmphasize(attended: false, tutorialSeen: false));
        Assert.False(TutorialOnboarding.ShouldEmphasize(attended: true, tutorialSeen: true));
        Assert.False(TutorialOnboarding.ShouldEmphasize(attended: false, tutorialSeen: true));
    }

    [Fact]
    public void 教学标记设置文本往返且旧设置默认为未看()
    {
        Assert.False(GameSettings.Default.TutorialSeen);

        GameSettings seen = SettingsText.Parse(SettingsText.Serialize(GameSettings.Default with { TutorialSeen = true }));

        Assert.True(seen.TutorialSeen);
        Assert.False(SettingsText.Parse("tutorial_seen=maybe").TutorialSeen);
        Assert.True((seen with { SoundOn = false }).ResetPreferences().TutorialSeen);
    }
}
