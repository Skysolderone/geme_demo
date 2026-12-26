namespace Siege.Presentation.Settings;

/// <summary>主标题是否突出新手引导的纯逻辑判定。</summary>
public static class TutorialOnboarding
{
    /// <summary>仅在有人值守且玩家尚未看过引导时突出入口。</summary>
    public static bool ShouldEmphasize(bool attended, bool tutorialSeen) => attended && !tutorialSeen;
}
