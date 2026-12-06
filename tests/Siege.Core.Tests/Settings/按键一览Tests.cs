using System.Text.RegularExpressions;
using Siege.Presentation.Layers;
using Siege.Presentation.Settings;

namespace Siege.Core.Tests.Settings;

/// <summary>
/// 规格：openspec/specs/map-selection —— Requirement: 设置页，Scenario: 按键一览与输入动作一一对应（home-settings 裁决 8）。
/// <c>src/godot</c> 不在解决方案里（testing.md「不在解决方案里的工程对守门测试完全隐身」），只能扫 <c>InputBindings.cs</c> 源码：
/// 每个注册了的键鼠动作恰好出现在按键一览的一行里，信息层四个键的键位与注册表同序。Godot 侧另由 <c>--map-select --auto-demo</c> 按运行时 InputMap 再核对一遍。
/// </summary>
/// <remarks>
/// 变异验证（home-settings 实跑）：K1 删掉 KeyHelp 的「R」一行 → 本测试红；K2 InputBindings 新注册一个动作（源码里加 <c>Register(FooAction, …)</c> 与常量）而一览不加 → 本测试红；
/// K3 「F」一行的动作写成 <c>siege_camera_home</c>（重复）→ 本测试红。
/// </remarks>
public class 按键一览Tests
{
    private static readonly string Bindings = File.ReadAllText(Path.Combine(TestPaths.RepoRoot(), "src", "godot", "scripts", "InputBindings.cs"));

    [Fact]
    public void 按键一览与输入动作一一对应()
    {
        // 常量名 → 动作名；只认真正注册过的常量（Register(XxxAction, …)）。
        Dictionary<string, string> constants = Regex.Matches(Bindings, @"public const string (\w+Action) = ""(siege_\w+)"";")
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        HashSet<string> registered = [.. Regex.Matches(Bindings, @"Register\((\w+Action),").Select(m => constants[m.Groups[1].Value])];
        Assert.True(registered.Count >= 15, $"样本口径：只扫到 {registered.Count} 个注册动作。");

        // 信息层：键鼠动作按 siege_layer_<层>_kbm 拼出，键位表 (层, Key.KeyN, 手柄) 的顺序即一览里"1 / 2 / 3 / 4"的顺序。
        Assert.Contains("string kbm = $\"siege_layer_{layer}_kbm\";", Bindings, StringComparison.Ordinal);
        MatchCollection layers = Regex.Matches(Bindings, @"\(TacticalLayer\.(\w+), Key\.Key(\d), JoyButton\.\w+\)");
        Assert.Equal(4, layers.Count);
        string[] layerActions = [.. layers.Select(m => KeyHelp.LayerAction(Enum.Parse<TacticalLayer>(m.Groups[1].Value)))];
        registered.UnionWith(layerActions);

        List<string> listed = [.. KeyHelp.Rows.SelectMany(r => r.Actions)];
        Assert.Equal(listed.Count, listed.Distinct().Count());   // 一个动作只出现在一行
        Assert.Equal(registered.Order(StringComparer.Ordinal), listed.Order(StringComparer.Ordinal));

        KeyHelpRow layerRow = Assert.Single(KeyHelp.Rows, r => r.Actions.SequenceEqual(layerActions));
        Assert.Equal(string.Join(" / ", layers.Select(m => m.Groups[2].Value)), layerRow.Keys);

        // 每行的键不重复、作用不空；一览的行与文本行一一对应。
        Assert.Equal(KeyHelp.Rows.Length, KeyHelp.Rows.Select(r => r.Keys).Distinct().Count());
        Assert.All(KeyHelp.Rows, r => Assert.False(string.IsNullOrWhiteSpace(r.Effect)));
        Assert.Equal(KeyHelp.Rows.Length, KeyHelp.Lines.Length);
    }
}
