using Siege.Presentation.Settings;
using Siege.Presentation.MapSelect;

namespace Siege.Core.Tests.Settings;

/// <summary>
/// 规格：openspec/specs/map-selection —— Requirement: 设置页（home-settings 裁决 8 / 9）：设置文件的文本格式（往返、容错、夹紧）、缺省值、命令行优先于保存值。
/// 期望文本在测试内手写，不调用被测的写出来造期望。
/// </summary>
/// <remarks>
/// 变异验证（home-settings 实跑）：
/// S1 <c>Serialize</c> 漏写 <c>carry_on</c> 一行 → 「设置文件往返」红 1（期望文本逐字 + 往返 CarryOn=false 回成 true）；
/// S2 <c>Parse</c> 坏值不回缺省而是记成 false（<c>ParseBool(value) ?? false</c>）→ 「坏值回缺省_未知键忽略」红 1；
/// S3 音量 init 不夹紧 → 「音量越界夹紧」4 个用例全红；
/// D1 <c>CarryOn</c> 缺省改为关 → 「缺省设置」「坏值回缺省_未知键忽略」「命令行优先于保存值」红 3；
/// S4 <c>CarryEffective</c> 里 <c>launch.ProfileGiven || settings.CarryOn</c> 的 <c>||</c> 改 <c>&amp;&amp;</c> → 「命令行优先于保存值」红 1。
/// </remarks>
public class 设置页Tests
{
    [Fact]
    public void 缺省设置()
    {
        // 首次启动：音效开、音量 100%、窗口，带入带出与新手保护局数均为缺省关闭 / 0。
        GameSettings d = GameSettings.Default;
        Assert.True(d.SoundOn);
        Assert.Equal(100, d.VolumePercent);
        Assert.False(d.Fullscreen);
        Assert.False(d.CarryOn);
        Assert.Equal(0, d.CompletedMatches);
        Assert.Equal(d, SettingsText.Parse(null));
        Assert.Equal(d, SettingsText.Parse(string.Empty));
    }

    [Fact]
    public void 设置文件往返()
    {
        // 四项全取非缺省值，写出的文本逐字核对（手写期望），再读回相等。
        var s = new GameSettings { SoundOn = false, VolumePercent = 37, Fullscreen = true, CarryOn = false };
        string text = SettingsText.Serialize(s);
        string body = string.Join("\n", text.Split('\n').Where(l => !l.StartsWith('#')));
        Assert.Equal("sound_on=false\nvolume_percent=37\nfullscreen=true\ncarry_on=false\ncarry_preference_explicit=false\n", body);
        Assert.Equal(s, SettingsText.Parse(text));
        Assert.Equal(GameSettings.Default, SettingsText.Parse(SettingsText.Serialize(GameSettings.Default)));
    }

    [Fact]
    public void 新手带入保护只覆盖无档案的前三局()
    {
        GameSettings fresh = GameSettings.Default;
        Assert.True(fresh.IsNewPlayerCarryProtection(profileExists: false));
        Assert.False(fresh.IsNewPlayerCarryProtection(profileExists: true));
        Assert.False((fresh with { CompletedMatches = 2 }).IsNewPlayerCarryProtection(profileExists: true));
        Assert.True((fresh with { CompletedMatches = 2 }).IsNewPlayerCarryProtection(profileExists: false));
        Assert.False((fresh with { CompletedMatches = 3 }).IsNewPlayerCarryProtection(profileExists: false));
        Assert.False(fresh.CarryEnabledByDefault(profileExists: false));
        Assert.False((fresh with { CompletedMatches = 2 }).CarryEnabledByDefault(profileExists: false));
        Assert.True((fresh with { CompletedMatches = 3 }).CarryEnabledByDefault(profileExists: false));
        Assert.True(fresh.CarryEnabledByDefault(profileExists: true)); // 旧档案玩家不进入保护期
        Assert.False((fresh with { CarryPreferenceExplicit = true, CarryOn = false }).CarryEnabledByDefault(profileExists: true));
        Assert.Contains("信物不会丢失", HomePanelText.CarryProtectionNote(true), StringComparison.Ordinal);
        Assert.Empty(HomePanelText.CarryProtectionNote(false));

        GameSettings persisted = SettingsText.Parse(SettingsText.Serialize(fresh with { CompletedMatches = 2, CarryOn = true, CarryPreferenceExplicit = true }));
        Assert.Equal(2, persisted.CompletedMatches);
        Assert.True(persisted.CarryOn); // 手动开启仍然有效
        Assert.True(persisted.CarryPreferenceExplicit); // 手动开启偏好会持久保存
        Assert.True(SettingsText.Parse("carry_on=true\n").CarryPreferenceExplicit); // 旧版设置中的值按显式偏好迁移
    }

    [Fact]
    public void 坏值回缺省_未知键忽略()
    {
        // 每项坏值单独回缺省，不连累其它项；未知键、注释、没有等号的行、空行都跳过；同键以最后一次为准；CRLF 也认。
        const string text = "; 手改过的文件\r\nsound_on=yes\r\nvolume_percent=abc\r\nfullscreen=TRUE\r\ncarry_on=false\r\ntheme=dark\r\n乱写一行\r\n\r\nfullscreen = true \r\n";
        GameSettings s = SettingsText.Parse(text);
        Assert.True(s.SoundOn);            // yes 不认 → 缺省开
        Assert.Equal(100, s.VolumePercent); // abc → 缺省 100
        Assert.True(s.Fullscreen);         // TRUE 不分大小写；带空格的同键覆盖
        Assert.False(s.CarryOn);           // 好值照读
        Assert.False(SettingsText.Parse("carry_on=0").CarryOn);   // 0 不是布尔写法 → 缺省关
    }

    [Theory]
    [InlineData("volume_percent=150", 100)]
    [InlineData("volume_percent=-5", 0)]
    [InlineData("volume_percent=0", 0)]
    [InlineData("volume_percent=99999999999", 100)]   // 超出 int → 解析不了 → 缺省
    public void 音量越界夹紧(string line, int expected)
    {
        Assert.Equal(expected, SettingsText.Parse(line).VolumePercent);
        Assert.Equal(0, (GameSettings.Default with { VolumePercent = -1 }).VolumePercent);
        Assert.Equal(100, (GameSettings.Default with { VolumePercent = 101 }).VolumePercent);
    }

    [Fact]
    public void 命令行优先于保存值()
    {
        GameSettings off = GameSettings.Default with { SoundOn = false, CarryOn = false };
        GameSettings on = GameSettings.Default with { CarryOn = true, CarryPreferenceExplicit = true };

        // --mute：不论设置都不发声，音效开关锁定并说明；设置值本身不变。
        Assert.False(SettingsPage.SoundEffective(on, new LaunchOverrides(Mute: true, NoCarry: false, ProfileGiven: false)));
        Assert.True(SettingsPage.SoundEffective(on, LaunchOverrides.None));
        Assert.False(SettingsPage.SoundEffective(off, LaunchOverrides.None));

        // --no-carry：不论设置都关；--profile=：不论设置都开；都没给：跟设置。
        Assert.False(SettingsPage.CarryEffective(on, new LaunchOverrides(false, NoCarry: true, ProfileGiven: false)));
        Assert.True(SettingsPage.CarryEffective(off, new LaunchOverrides(false, NoCarry: false, ProfileGiven: true)));
        Assert.False(SettingsPage.CarryEffective(off, LaunchOverrides.None));
        Assert.True(SettingsPage.CarryEffective(on, LaunchOverrides.None));

        SettingsView muted = SettingsPage.View(on, new LaunchOverrides(true, false, true), "C:/s.cfg", "C:/p.json", "0.12.0", "Easy|Standard|Hard|Expert");
        Assert.False(muted.SoundOn);
        Assert.True(muted.SoundLocked);
        Assert.Contains("--mute", muted.SoundNote, StringComparison.Ordinal);
        Assert.True(muted.CarryOn);
        Assert.True(muted.CarryLocked);
        Assert.Contains("--profile=", muted.CarryNote, StringComparison.Ordinal);
        Assert.Equal("版本 0.12.0", muted.Version);

        SettingsView free = SettingsPage.View(off, LaunchOverrides.None, null, null, "0.12.0", "Easy|Standard|Hard|Expert");
        Assert.False(free.SoundLocked);
        Assert.False(free.CarryLocked);
        Assert.False(free.CarryOn);
        Assert.Contains("下一次点「开始」", free.CarryNote, StringComparison.Ordinal);
        Assert.Contains("只改内存", free.StorageNote, StringComparison.Ordinal);   // 没有设置文件（自动化 / 预览模式）
        Assert.Contains("不读写档案", free.ProfileLocation, StringComparison.Ordinal);
    }
}
