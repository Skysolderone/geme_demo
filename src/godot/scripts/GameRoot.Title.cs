using Godot;
using Siege.Presentation.Camera;
using Siege.Presentation.MapSelect;
using Siege.Presentation.Settings;
using Siege.Presentation.Visibility;

namespace Siege.Godot;

/// <summary>
/// 主场景的主标题落地页与玩法图鉴页控制：
/// 有人值守首次直接进入时先展示独立主标题落地页与动态 3D 卡通地形背景；点「开始新局」进入现行选图页；
/// 「玩法图鉴」与「设置页」在主标题、选图页与对局菜单均可随时打开。
/// </summary>
public sealed partial class GameRoot
{
    private bool _titleOpen;
    private bool _shotTitle;
    private bool _shotCodex;
    private float _titleOrbitAngle;

    /// <summary>读 <c>--shot-title</c> / <c>--shot-codex</c>（在 <c>EnsureRecognized</c> 之前调用）。</summary>
    private void ReadTitleArgs(LaunchArgs args)
    {
        _shotTitle = args.Flag("shot-title");
        _shotCodex = args.Flag("shot-codex");
    }

    /// <summary>校验主标题与图鉴截图参数组合。</summary>
    private void CheckTitleArgs(bool mapSelect)
    {
        if (_shotTitle && (!mapSelect || _screenshotFrame < 0))
        {
            throw new System.FormatException("--shot-title 须与 --map-select 和 --screenshot= 同用。");
        }

        if (_shotCodex && _screenshotFrame < 0)
        {
            throw new System.FormatException("--shot-codex 须与 --screenshot= 同用。");
        }
    }

    private void ConnectTitleAndCodex()
    {
        _hud.TitleNewGamePressed += OnTitleNewGame;
        _hud.TitleTutorialPressed += StartTutorialFromTitle;
        _hud.MapSelectBackToTitlePressed += OnBackToTitle;
        _hud.TitleCodexPressed += OpenCodex;
        _hud.CodexPressed += OpenCodex;
        _hud.MenuCodexPressed += OpenCodex;
        _hud.CodexClosePressed += CloseCodex;
        _hud.TitleSettingsPressed += OpenSettings;
        _hud.TitleQuitPressed += () => GetTree().Quit();
    }

    /// <summary>主标题页专用：以完整浮空岛地形（无棋子、无占位、无出生区高亮）搭建风景背景并切到近景构图。</summary>
    private void BuildTitleBackdrop()
    {
        _board.Build(MapPreviewInfo.TitleBackdrop(DefaultBoardView.From(_session.World.Public)), _session.ZoneOwners);
        _titleOrbitAngle = 0f;
        SyncAspect();
        float titleDistance = Mathf.Clamp(20f, _board.Rig.Nearest, _board.Rig.Farthest);
        _board.Rig.Set(new CameraPose(_board.Rig.Bounds.CenterX - 2.0f, _board.Rig.Bounds.CenterZ, titleDistance));
        ApplyCamera("主标题巡航");
    }

    private void OnTitleNewGame()
    {
        MarkTutorialSeen(); // 直接开始新局即跳过首启引导。
        _titleOpen = false;
        _hud.HideTitle();
        _board.Build(MapPreviewInfo.Backdrop(_session.World.Board()), _session.ZoneOwners);
        _board.Rig.Home(_board.Rig.Bounds.CenterX, _board.Rig.Bounds.CenterZ);
        ApplyCamera("进入选图");
        _dirty = true;
    }

    private void MarkTutorialSeen()
    {
        if (_settingsStore is not null && !_settings.TutorialSeen)
        {
            ChangeSettings(_settings with { TutorialSeen = true });
        }
    }

    private void OnBackToTitle()
    {
        if (!Selecting)
        {
            return;
        }

        _titleOpen = true;
        _hud.SetMapSelectVisible(false);
        BuildTitleBackdrop();
        _dirty = true;
    }

    private void OpenCodex()
    {
        _hud.ShowCodex(_simulMode || _simul is not null ? 1 : 0);
        _dirty = true;
    }

    private void CloseCodex()
    {
        _hud.HideCodex();
        _dirty = true;
    }

    private void ShowTitleAndCodexShots()
    {
        if (_shotCodex)
        {
            OpenCodex();
        }
    }

    /// <summary>主标题页停留时的 3D 卡通地形背景漫游。</summary>
    private void StepTitleBackdrop(double delta)
    {
        SyncAspect();
        if (!_shotTitle && delta > 0d)
        {
            _titleOrbitAngle += (float)delta * 0.14f;
            float panX = Mathf.Cos(_titleOrbitAngle) * 0.10f;
            float panZ = Mathf.Sin(_titleOrbitAngle * 0.65f) * 0.08f;
            _board.Rig.Pan(panX, panZ, (float)delta);
        }

        ApplyCamera("主标题巡航");
        if (_board.Streaming && _board.UpdateStreaming())
        {
            _dirty = true;
        }

        if (_dirty)
        {
            _dirty = false;
            RefreshViews();
        }
    }
}
