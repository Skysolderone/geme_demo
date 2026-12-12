using Godot;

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
        _hud.MapSelectBackToTitlePressed += OnBackToTitle;
        _hud.TitleCodexPressed += OpenCodex;
        _hud.CodexPressed += OpenCodex;
        _hud.MenuCodexPressed += OpenCodex;
        _hud.CodexClosePressed += CloseCodex;
        _hud.TitleSettingsPressed += OpenSettings;
        _hud.TitleQuitPressed += () => GetTree().Quit();
    }

    private void OnTitleNewGame()
    {
        _titleOpen = false;
        _hud.HideTitle();
        _board.Rig.Home(_board.Rig.Bounds.CenterX, _board.Rig.Bounds.CenterZ);
        ApplyCamera("进入选图");
        _dirty = true;
    }

    private void OnBackToTitle()
    {
        if (!Selecting)
        {
            return;
        }

        _titleOpen = true;
        _hud.SetMapSelectVisible(false);
        _dirty = true;
    }

    private void OpenCodex()
    {
        _hud.ShowCodex(simulMode: _simulMode || _simul is not null || _select?.Mode == Siege.Presentation.MapSelect.GameMode.Simul);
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
        if (_board.Streaming)
        {
            if (!_shotTitle && delta > 0d)
            {
                _titleOrbitAngle += (float)delta * 0.14f;
                float panX = Mathf.Cos(_titleOrbitAngle) * 0.14f;
                float panZ = Mathf.Sin(_titleOrbitAngle * 0.65f) * 0.09f;
                _board.Rig.Pan(panX, panZ, (float)delta);
            }

            ApplyCamera("主标题巡航");
            if (_board.UpdateStreaming())
            {
                _dirty = true;
            }
        }
        else
        {
            if (!_board.Rig.FitsOneScreen && !_board.Rig.IsOverview)
            {
                _board.Rig.ToggleOverview();
            }

            ApplyCamera("主标题预览");
        }

        if (_dirty)
        {
            _dirty = false;
            RefreshViews();
        }
    }
}
