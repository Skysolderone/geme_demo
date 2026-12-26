using Siege.Core.Board;
using Siege.Core.PieceRelics;
using Siege.Presentation.Settings;
using Siege.Presentation.Text;

namespace Siege.Core.Tests.Settings;

/// <summary>
/// 扩展设置项（垂直同步、预设窗口分辨率、镜头速度、边缘推屏）与玩法图鉴目录的往返与完整性测试。
/// </summary>
public class 扩展设置与图鉴Tests
{
    [Fact]
    public void 扩展设置默认值与缺省写出兼容()
    {
        GameSettings d = GameSettings.Default;
        Assert.True(d.Vsync);
        Assert.Equal(0, d.WindowWidth);
        Assert.Equal(0, d.WindowHeight);
        Assert.False(d.HasWindowSize);
        Assert.Equal(100, d.CameraSpeedPercent);
        Assert.True(d.EdgePan);

        // 修改设置时，额外写出带入偏好标记以区分默认关闭与手动关闭。
        var legacy = new GameSettings { SoundOn = false, VolumePercent = 37, Fullscreen = true, CarryOn = false };
        string body = string.Join("\n", SettingsText.Serialize(legacy).Split('\n').Where(l => !l.StartsWith('#')));
        Assert.Equal("sound_on=false\nvolume_percent=37\nfullscreen=true\ncarry_on=false\ncarry_preference_explicit=false\n", body);
    }

    [Fact]
    public void 扩展设置往返与夹紧容错()
    {
        var custom = new GameSettings
        {
            Vsync = false,
            WindowWidth = 1280,
            WindowHeight = 720,
            CameraSpeedPercent = 135,
            EdgePan = false,
        };
        Assert.True(custom.HasWindowSize);
        string text = SettingsText.Serialize(custom);
        GameSettings parsed = SettingsText.Parse(text);
        Assert.Equal(custom, parsed);

        // 越界与非法值容错
        Assert.Equal(50, (GameSettings.Default with { CameraSpeedPercent = 10 }).CameraSpeedPercent);
        Assert.Equal(200, (GameSettings.Default with { CameraSpeedPercent = 999 }).CameraSpeedPercent);
        GameSettings bad = SettingsText.Parse("vsync=maybe\nwindow_size=100x100\ncamera_speed_percent=oops\nedge_pan=1\n");
        Assert.True(bad.Vsync);
        Assert.False(bad.HasWindowSize);
        Assert.Equal(100, bad.CameraSpeedPercent);
        Assert.True(bad.EdgePan);

        // 恢复默认保留上次选局记录
        var withHistory = custom with { LastMode = Siege.Presentation.MapSelect.GameMode.Simul, LastPlayers = 3 };
        GameSettings reset = withHistory.ResetPreferences();
        Assert.True(reset.Vsync);
        Assert.Equal(100, reset.CameraSpeedPercent);
        Assert.False(reset.HasWindowSize);
        Assert.Equal(Siege.Presentation.MapSelect.GameMode.Simul, reset.LastMode);
        Assert.Equal(3, reset.LastPlayers);
    }

    [Fact]
    public void 玩法图鉴目录完整覆盖单位信物与地表()
    {
        Assert.Equal(3, CodexCatalog.CoreRules.Length);
        Assert.All(CodexCatalog.CoreRules, s =>
        {
            Assert.False(string.IsNullOrWhiteSpace(s.Title));
            Assert.False(string.IsNullOrWhiteSpace(s.Summary));
            Assert.NotEmpty(s.Bullets);
            Assert.DoesNotContain("经典", s.Title, StringComparison.Ordinal);
        });

        Assert.Equal(Enum.GetValues<PieceType>().Length, CodexCatalog.Units.Length);
        Assert.Equal(Enum.GetValues<RelicKind>().Length, CodexCatalog.Relics.Length);
        Assert.Single(CodexCatalog.Relics, r => r.IsRare);
        Assert.Equal(Enum.GetValues<Surface>().Length, CodexCatalog.Surfaces.Length);
        Assert.Equal(3, CodexCatalog.Heights.Length);
    }
}
