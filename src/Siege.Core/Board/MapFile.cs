using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Siege.Core.Board;

/// <summary>
/// 地图数据的文件格式（JSON）。坐标一律用围棋记法，使手工编辑的地图文件可被人直接读写。
/// </summary>
/// <remarks>
/// 地形、障碍与出生区由地图固定，因此它们必须能脱离代码维护（relic-redesign 起地图不含信物格；relic-sites 起大图带信物遗址清单——位置与档位，不是信物）。
/// 往返读写 MUST 无信息丢失——丢失的那一项通常是豁免理由或预算档位，而它们恰恰只在校验失败时才被注意到。
/// 规格：openspec/changes/add-board-core/specs/map-definition —— Requirement: 地图为设计师固定的静态数据
/// </remarks>
public static class MapFile
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        // 设计师手写的键名大小写不必与 DTO 一致；未知字段（如 _comment）保持宽容，不启用 Disallow。
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>序列化为 JSON。</summary>
    public static string ToJson(MapData map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var dto = new MapDto
        {
            Id = map.Id,
            Width = map.Width,
            Height = map.Height,
            MaxPlayers = map.MaxPlayers,
            // retire-legacy-maps 4.1（L7）：规格档恒写出（原"标准档不写出"随标准档删除）；链接图的导出文件本就写着 Link，逐字节不变。
            Profile = map.Profile.ToString(),
            // big-map D1：档位只在大图写出；小图（缺省）不写，小图的导出文件与引入档位之前逐字节相同。
            Tier = map.Tier == MapTier.Small ? null : map.Tier.ToString(),
            // 空清单不写出：既有地图的导出文件与引入棋盘清单之前逐字节相同（board-map D2）。
            Boards = map.Boards.IsDefaultOrEmpty
                ? null
                : [.. map.Boards.Select(b => new BoardDto { Origin = b.Origin.ToNotation(), Width = b.Width, Height = b.Height, Kind = b.Kind, Theme = b.Theme?.ToString() })],
            // 版本号为 0（初始地图与全部非链接档）不写出：既有地图的导出文件逐字节不变（board-link-mode 1.1）。
            MapVersion = map.MapVersion == 0 ? null : map.MapVersion,
            // relic-sites 裁决 6：遗址清单只在非空（大图）时写出；小图为空不写，小图的导出文件与引入遗址之前逐字节相同。
            RelicSites = map.RelicSites.IsDefaultOrEmpty
                ? null
                : [.. map.RelicSites.Select(s => new RelicSiteDto { Cell = s.Cell.ToNotation(), Tier = s.Tier.ToString() })],
            Obstacles = Sorted(map.Obstacles),
            BirthZones = [.. map.BirthZones.Select(Sorted)],
            ChokePoints = Sorted(map.ChokePoints),
            CentralEntrance = map.CentralEntrance.ToNotation(),
            DistanceTolerance = map.DistanceTolerance,
            ToleranceRelaxReason = map.ToleranceRelaxReason,
            MinTwoEyeArea = map.MinTwoEyeArea,
            PocketExemptions = map.PocketExemptions
                .Order()
                .ToDictionary(
                    c => c.ToNotation(),
                    c => map.PocketExemptionReasons.TryGetValue(c, out string? r) ? r : string.Empty),
            Heights = Rows(map, c => (char)('0' + map.HeightAt(c))),
            // terrain-bonus 段 B（J3）：虚空（障碍格）在地表行写专用码 V，与可落子的岩石 K 等地表区分；读入时要求 V 格集合与 Obstacles 一致。
            Surfaces = Rows(map, c => map.Obstacles.Contains(c) ? VoidCode : SurfaceCode(map.SurfaceAt(c))),
            Bridges = Sorted(map.TerrainData.Bridges),
            Fences = [.. map.TerrainData.Fences.OrderBy(f => f.A).ThenBy(f => f.B).Select(f => f.ToString())],
        };

        return JsonSerializer.Serialize(dto, Options);
    }

    /// <summary>
    /// 地图数据的内容摘要（map-generator D5）：导出文本（行尾统一成 <c>\n</c>，与平台无关）按 UTF-8 取 SHA-256，大写十六进制。
    /// 写入对局日志首部；回放按标识重建地图后先比它——生成器改版、内置图被改而标识没改，都会在这里响亮失败。
    /// 它是内容的指纹，不参与任何规则计算，也不是随机源。
    /// </summary>
    public static string Digest(MapData map)
    {
        string text = ToJson(map).Replace("\r\n", "\n", StringComparison.Ordinal);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));
    }

    /// <summary>从 JSON 反序列化。</summary>
    public static MapData FromJson(string json)
    {
        MapDto dto = JsonSerializer.Deserialize<MapDto>(json, Options)
                     ?? throw new FormatException("地图文件为空或不是合法 JSON。");

        RejectRetiredFields(dto);

        List<List<string>> zones = Required(dto.BirthZones, "BirthZones");
        Dictionary<string, string> exemptions = Required(dto.PocketExemptions, "PocketExemptions");
        MapProfile profile = ParseProfile(dto.Profile);
        MapTier tier = ParseTier(dto.Tier);
        if (dto.RelicSites is { Count: > 0 })
        {
            throw new FormatException("地图文件含已移除的 RelicSites（信物遗址）：大图档与信物遗址已随紧凑地图重设计移除。");
        }

        return new MapData
        {
            Id = Required(dto.Id, "Id"),
            Width = dto.Width,
            Height = dto.Height,
            MaxPlayers = dto.MaxPlayers,
            Profile = profile,
            Tier = tier,
            Boards = ParseBoards(dto.Boards, profile, tier),
            MapVersion = ParseMapVersion(dto.MapVersion),
            RelicSites = ParseRelicSites(dto.RelicSites),
            Obstacles = ParseObstacles(dto),
            BirthZones = [.. zones.Select((z, i) => Parse(Required(z, $"BirthZones[{i}]")))],
            ChokePoints = Parse(Required(dto.ChokePoints, "ChokePoints")),
            CentralEntrance = Coord.Parse(dto.CentralEntrance),
            DistanceTolerance = dto.DistanceTolerance,
            ToleranceRelaxReason = dto.ToleranceRelaxReason,
            MinTwoEyeArea = dto.MinTwoEyeArea,
            PocketExemptions = exemptions.Keys.Select(Coord.Parse).ToImmutableHashSet(),
            PocketExemptionReasons = exemptions.ToImmutableDictionary(
                kv => Coord.Parse(kv.Key), kv => kv.Value),
            TerrainData = ParseTerrain(dto),
        };
    }

    /// <summary>
    /// 规格档（retire-legacy-maps 4.1，裁决 L7）：字段必填，只接受 Link（或其数值 3）。字段缺失、或写的是已移除的
    /// Standard / Frontier / Board（或其数值 0 / 1 / 2）时拒绝并说明已移除；其余未定义的取值（字符串或数字）同样响亮失败。
    /// </summary>
    private static MapProfile ParseProfile(string? raw)
    {
        if (raw is null)
        {
            throw new FormatException(
                "地图文件缺少规格档字段 Profile：现在只接受 Link（链接档）；标准档、边疆档与棋盘档已移除（retire-legacy-maps），缺该字段的旧地图文件不再能加载。");
        }

        string text = raw.Trim();
        if (RemovedProfiles.FirstOrDefault(r => string.Equals(r.Name, text, StringComparison.OrdinalIgnoreCase) || r.Number == text) is { Name: not null } removed)
        {
            throw new FormatException(
                $"地图文件的规格档 Profile 为 {text}：{removed.Name} 已移除（retire-legacy-maps），现在只接受 Link（链接档）。");
        }

        return Enum.TryParse(text, ignoreCase: true, out MapProfile value) && Enum.IsDefined(value)
            ? value
            : throw new FormatException($"地图文件的 Profile 为 {text}：规格档只能是 Link（链接）。");
    }

    /// <summary>已移除的规格档（retire-legacy-maps）：名字与原数值。</summary>
    private static readonly (string Name, string Number)[] RemovedProfiles =
    [
        ("Standard", "0"),
        ("Frontier", "1"),
        ("Board", "2"),
    ];

    /// <summary>地图版本号缺省为 0（旧地图文件没有该字段）；负数只可能是手改出来的，响亮失败。</summary>
    private static int ParseMapVersion(int? version)
    {
        int value = version ?? 0;
        return value >= 0
            ? value
            : throw new FormatException($"地图文件的 MapVersion 为 {value}：地图版本号不得为负（open-map 起恒为 0）。");
    }

    /// <summary>
    /// 棋盘清单缺省为空（旧地图文件没有该字段）。这里只管"读得成一块矩形"：类别是已定义的取值、宽高为正，以及主题字段（link-map-terrain D2）——
    /// 链接档的棋盘（出生棋盘与公共棋盘，seat-gap-25 E2）MUST 带主题，主题只认枚举名（大小写不敏感，不认数字），缺失或无法识别都指名该棋盘拒绝加载，不取缺省主题。
    /// 边长区间、棋盘内无障碍、出生棋盘与出生区对应、主题两两不同等属于静态校验，不在文件格式里判。
    /// </summary>
    private static ImmutableArray<BoardPlate> ParseBoards(List<BoardDto>? boards, MapProfile profile, MapTier tier)
    {
        if (boards is null)
        {
            return [];
        }

        ImmutableArray<BoardPlate>.Builder plates = ImmutableArray.CreateBuilder<BoardPlate>(boards.Count);
        int birth = 0;
        for (int i = 0; i < boards.Count; i++)
        {
            BoardDto dto = Required(boards[i], $"Boards[{i}]");
            if (!Enum.IsDefined(dto.Kind))
            {
                throw new FormatException($"地图文件的 Boards[{i}] 的 Kind 为 {(int)dto.Kind}：棋盘类别只能是 Birth（出生）/ Public（公共）。");
            }

            if (dto.Width < 1 || dto.Height < 1)
            {
                throw new FormatException($"地图文件的 Boards[{i}] 为 {dto.Width}×{dto.Height}：棋盘的宽与高必须为正。");
            }

            plates.Add(new BoardPlate(Coord.Parse(Required(dto.Origin, $"Boards[{i}].Origin")), dto.Width, dto.Height, dto.Kind, ParseTheme(dto, i, ref birth, profile, tier)));
        }

        return plates.MoveToImmutable();
    }

    /// <summary>
    /// 信物遗址清单（relic-sites 裁决 6）：省略即空。这里只管"读得成一格 + 一个档位"：坐标是围棋记法、档位只认枚举名 <c>Rare</c> / <c>Common</c>（大小写不敏感，不认数字）；
    /// 数量、距离、位置与"小图必须为空"属于静态校验（<see cref="MapValidator"/>），不在文件格式里判。
    /// </summary>
    private static ImmutableArray<RelicSite> ParseRelicSites(List<RelicSiteDto>? sites)
    {
        if (sites is null)
        {
            return [];
        }

        ImmutableArray<RelicSite>.Builder parsed = ImmutableArray.CreateBuilder<RelicSite>(sites.Count);
        for (int i = 0; i < sites.Count; i++)
        {
            RelicSiteDto dto = Required(sites[i], $"RelicSites[{i}]");
            string tierText = Required(dto.Tier, $"RelicSites[{i}].Tier").Trim();
            PieceRelics.RelicTier tier = Enum.GetValues<PieceRelics.RelicTier>().Select(t => (PieceRelics.RelicTier?)t).FirstOrDefault(t => string.Equals(t.ToString(), tierText, StringComparison.OrdinalIgnoreCase))
                ?? throw new FormatException($"地图文件的 RelicSites[{i}] 的档位 Tier 为 \"{dto.Tier}\"：信物遗址的档位只能是 Rare（稀有）/ Common（普通）。");
            parsed.Add(new RelicSite(Coord.Parse(Required(dto.Cell, $"RelicSites[{i}].Cell")), tier));
        }

        return parsed.MoveToImmutable();
    }

    /// <summary>
    /// 档位字段（big-map D1；compact-map-redesign 起移除大图档）：缺省（省略）或 <c>Small</c> 为紧凑浮空岛；<c>Large</c>（含数字 1）直接拒绝加载。
    /// </summary>
    private static MapTier ParseTier(string? raw)
    {
        if (raw is null)
        {
            return MapTier.Small;
        }

        string text = raw.Trim();
        if (string.Equals(text, nameof(MapTier.Large), StringComparison.OrdinalIgnoreCase) || text == "1")
        {
            throw new FormatException($"地图文件的档位 Tier 为 \"{raw}\"：大图档已随紧凑地图重设计移除，旧大图地图文件不再能加载。");
        }

        return Enum.TryParse(text, ignoreCase: true, out MapTier value) && value == MapTier.Small
            ? value
            : throw new FormatException($"地图文件的档位 Tier 为 \"{raw}\"：大小图两档已取消，旧档位不再受支持。");
    }

    /// <summary>棋盘清单第 <paramref name="index"/> 项的主题；<paramref name="birth"/> 是到这一项为止的出生棋盘计数（出生棋盘编号 = 计数 − 1，用于报文）。</summary>
    private static BoardTheme? ParseTheme(BoardDto dto, int index, ref int birth, MapProfile profile, MapTier tier)
    {
        string where = dto.Kind == BoardPlateKind.Birth ? $"Boards[{index}]（出生棋盘 {BirthZoneLabel.Number(birth++)}）" : $"Boards[{index}]（公共棋盘）";
        // seat-gap-25 E2：链接档的公共棋盘（中立平台）同样必须带主题，原"只有出生棋盘带主题"放宽；链接档是唯一规格档，非链接档的口径已无对象。
        // big-map D4：大图的出生棋盘是锁定时物化的 13×13 低地平台，不带主题（缺省 null），只有中立平台仍须带主题。
        if (dto.Theme is null)
        {
            return profile == MapProfile.Link && !(tier == MapTier.Large && dto.Kind == BoardPlateKind.Birth)
                ? throw new FormatException($"地图文件的 {where} 缺少主题字段 Theme：链接档的棋盘（出生座位与中立平台）必须带主题（{LegalThemes}），不取缺省主题。")
                : null;
        }

        string text = dto.Theme.Trim();
        return Enum.GetValues<BoardTheme>().Select(t => (BoardTheme?)t).FirstOrDefault(t => string.Equals(t.ToString(), text, StringComparison.OrdinalIgnoreCase))
            ?? throw new FormatException($"地图文件的 {where} 的主题 Theme 为 \"{dto.Theme}\"：无法识别，主题只能是 {LegalThemes}。");
    }

    /// <summary>错误信息里的合法主题清单（枚举名与中文名），由 <see cref="BoardTheme"/> 与 <see cref="BoardThemeNames.DisplayName"/> 推出，不另写一份。</summary>
    private static string LegalThemes =>
        string.Join(" / ", Enum.GetValues<BoardTheme>().Select(t => $"{t}（{t.DisplayName()}）"));

    /// <summary>
    /// 地形字段全部可省略（旧 v2 文件按全平地读入）；写出时按行字符串自上而下（最高行号在前，与看图方向一致）。
    /// 桥与栅栏的合法性由 <see cref="TerrainData"/> 构造期校验，这里把它的 <see cref="ArgumentException"/> 换成指名字段的 <see cref="FormatException"/>。
    /// </summary>
    private static TerrainData ParseTerrain(MapDto dto)
    {
        List<string> heightRows = Required(dto.Heights, "Heights");
        List<string> surfaceRows = Required(dto.Surfaces, "Surfaces");
        List<string> bridges = Required(dto.Bridges, "Bridges");
        List<string> fences = Required(dto.Fences, "Fences");

        ImmutableDictionary<Coord, int>.Builder heights = ImmutableDictionary.CreateBuilder<Coord, int>();
        foreach ((Coord c, char code) in Cells(dto, heightRows, "Heights"))
        {
            if (code is < '0' or > (char)('0' + TerrainData.MaxHeight))
            {
                throw new FormatException($"地图文件的 Heights 在 {c.ToNotation()} 处为 '{code}'：高度只能是 0–{TerrainData.MaxHeight}。");
            }

            if (code != '0')
            {
                heights[c] = code - '0';
            }
        }

        ImmutableDictionary<Coord, Surface>.Builder surfaces = ImmutableDictionary.CreateBuilder<Coord, Surface>();
        foreach ((Coord c, char code) in Cells(dto, surfaceRows, "Surfaces"))
        {
            if (IsVoidCode(code))
            {
                continue;   // 虚空不是地表：与 Obstacles 的一致性由 ParseObstacles 校验
            }

            Surface surface = SurfaceFromCode(code)
                ?? throw new FormatException($"地图文件的 Surfaces 在 {c.ToNotation()} 处为 '{code}'：地表只能是 {LegalSurfaceCodes}。");
            if (surface != Surface.Grass)
            {
                surfaces[c] = surface;
            }
        }

        ImmutableHashSet<FenceEdge>.Builder fenceSet = ImmutableHashSet.CreateBuilder<FenceEdge>();
        foreach (string text in fences)
        {
            string[] ends = Required(text, "Fences[]").Split('-');
            if (ends.Length != 2)
            {
                throw new FormatException($"地图文件的 Fences 项 \"{text}\" 不是 \"F6-G6\" 形式。");
            }

            fenceSet.Add(new FenceEdge(Coord.Parse(ends[0]), Coord.Parse(ends[1])));
        }

        try
        {
            return new TerrainData(heights.ToImmutable(), surfaces.ToImmutable(), Parse(bridges), fenceSet.ToImmutable());
        }
        catch (ArgumentException ex)
        {
            throw new FormatException($"地图文件的地形数据不合法：{ex.Message}", ex);
        }
    }

    /// <summary>
    /// 障碍（虚空）格（terrain-bonus 段 B，J3）：以 Obstacles 字段为准。地表行里只要出现一个 <see cref="VoidCode"/>，就要求"V 格集合 == Obstacles"，
    /// 不一致即 <see cref="FormatException"/> 并点名不一致的格；一个 V 都没有的旧文件（虚空格写的是 G 等普通码）兼容读入。写出一律用 V。
    /// </summary>
    private static ImmutableHashSet<Coord> ParseObstacles(MapDto dto)
    {
        ImmutableHashSet<Coord> obstacles = Parse(Required(dto.Obstacles, "Obstacles"));
        ImmutableHashSet<Coord> voids = [.. Cells(dto, Required(dto.Surfaces, "Surfaces"), "Surfaces").Where(cell => IsVoidCode(cell.Code)).Select(cell => cell.Coord)];
        if (voids.IsEmpty || voids.SetEquals(obstacles))
        {
            return obstacles;
        }

        Coord[] voidOnly = [.. voids.Except(obstacles).Order()];
        Coord[] obstacleOnly = [.. obstacles.Except(voids).Order()];
        static string List(Coord[] cells) => cells.Length == 0
            ? "无"
            : string.Join(" ", cells.Take(MismatchListLimit).Select(c => c.ToNotation())) + (cells.Length > MismatchListLimit ? $" 等 {cells.Length} 格" : $"（{cells.Length} 格）");
        throw new FormatException(
            $"地图文件的 Surfaces 里虚空码 {VoidCode}（虚空）的格与 Obstacles 不一致：写了 {VoidCode} 但不在 Obstacles 里的格 {List(voidOnly)}；在 Obstacles 里但没写 {VoidCode} 的格 {List(obstacleOnly)}。");
    }

    /// <summary>不一致报文里每一侧最多点名的格数。</summary>
    private const int MismatchListLimit = 20;

    /// <summary>按行字符串（自上而下）逐格枚举；行数或行长与外接尺寸不符即报出字段名。空列表表示缺省。</summary>
    private static IEnumerable<(Coord Coord, char Code)> Cells(MapDto dto, List<string> rows, string field)
    {
        if (rows.Count == 0)
        {
            yield break;
        }

        if (rows.Count != dto.Height)
        {
            throw new FormatException($"地图文件的 {field} 有 {rows.Count} 行，与外接高度 {dto.Height} 不符。");
        }

        for (int i = 0; i < rows.Count; i++)
        {
            string row = Required(rows[i], $"{field}[{i}]");
            if (row.Length != dto.Width)
            {
                throw new FormatException($"地图文件的 {field} 第 {i + 1} 行长度 {row.Length} 与外接宽度 {dto.Width} 不符。");
            }

            int y = dto.Height - 1 - i;
            for (int x = 0; x < row.Length; x++)
            {
                yield return (new Coord(x, y), row[x]);
            }
        }
    }

    private static List<string> Rows(MapData map, Func<Coord, char> code)
    {
        var rows = new List<string>(map.Height);
        for (int y = map.Height - 1; y >= 0; y--)
        {
            var chars = new char[map.Width];
            for (int x = 0; x < map.Width; x++)
            {
                chars[x] = code(new Coord(x, y));
            }

            rows.Add(new string(chars));
        }

        return rows;
    }

    /// <summary>地表 ↔ 单字符码的唯一映射（与 <see cref="SurfaceFromCode"/> 同在一处）。</summary>
    private static char SurfaceCode(Surface surface) => surface switch
    {
        Surface.Grass => 'G',
        Surface.Road => 'R',
        Surface.Forest => 'F',
        Surface.DeepWater => 'W',
        Surface.Desert => 'D',
        Surface.Marsh => 'M',
        Surface.Crag => 'P',
        Surface.Shallows => 'S',
        Surface.Rock => 'K',
        _ => throw new ArgumentOutOfRangeException(nameof(surface), surface, "未知地表。"),
    };

    /// <summary>
    /// 虚空（障碍格）在地表行里的专用码（terrain-bonus 段 B，J3）。虚空不是地表（不进 <see cref="Surface"/> 枚举），只是文件层的码：与 <see cref="SurfaceCode"/> 的任何码都不同，
    /// 读入大小写不敏感（与地表码同一习惯）。
    /// </summary>
    public const char VoidCode = 'V';

    /// <summary>虚空码的显示名。</summary>
    public const string VoidDisplayName = "虚空";

    private static bool IsVoidCode(char code) => char.ToUpperInvariant(code) == VoidCode;

    /// <summary>错误信息里的合法码清单，由 <see cref="SurfaceCode"/> 与 <see cref="SurfaceNames.DisplayName"/> 推出，不另写一份；末尾附虚空码。</summary>
    private static string LegalSurfaceCodes =>
        string.Join(" / ", Enum.GetValues<Surface>().Select(s => $"{SurfaceCode(s)}（{s.DisplayName()}）").Append($"{VoidCode}（{VoidDisplayName}）"));

    private static Surface? SurfaceFromCode(char code) => char.ToUpperInvariant(code) switch
    {
        'G' => Surface.Grass,
        'R' => Surface.Road,
        'F' => Surface.Forest,
        'W' => Surface.DeepWater,
        'D' => Surface.Desert,
        'M' => Surface.Marsh,
        'P' => Surface.Crag,
        'S' => Surface.Shallows,
        'K' => Surface.Rock,
        _ => null,
    };

    /// <summary>
    /// 显式写成 <c>null</c> 的字段会让反序列化产出一个坏 <see cref="MapData"/>，
    /// 报出的却是 <c>ArgumentNullException: Parameter 'source'</c>——看不出是哪个字段。
    /// 这里把它换成指名道姓的 <see cref="FormatException"/>。
    /// </summary>
    private static T Required<T>(T? value, string field)
        where T : class =>
        value ?? throw new FormatException($"地图文件的 {field} 字段为 null：缺省请直接省略该字段，不要写 null。");

    /// <summary>
    /// 已废弃字段：读到就拒绝加载并点名说明，MUST NOT 静默忽略（restore-go-core-rules D6）。
    /// 键比对大小写不敏感，与 <see cref="Options"/> 的 <c>PropertyNameCaseInsensitive</c> 同口径。
    /// </summary>
    /// <remarks>规格：openspec/changes/restore-go-core-rules/specs/map-definition —— Scenario: 含据点字段的旧地图被拒绝</remarks>
    private static void RejectRetiredFields(MapDto dto)
    {
        foreach ((string field, string reason) in RetiredFields)
        {
            if (dto.Unknown.Keys.Any(k => string.Equals(k, field, StringComparison.OrdinalIgnoreCase)))
            {
                throw new FormatException($"地图文件含已废弃的 {field} 字段：{reason}请从地图文件中删去该字段。");
            }
        }
    }

    /// <summary>已废弃字段 → 废弃说明。</summary>
    private static readonly (string Field, string Reason)[] RetiredFields =
    [
        ("Sites", "据点已在 restore-go-core-rules 整体移除，地图数据不再含据点。"),
        ("RelicCells", "静态信物格已在 relic-redesign 整体移除，信物改由对局中途刷新，地图数据不再含信物格。"),
    ];

    private static List<string> Sorted(IEnumerable<Coord> coords) =>
        [.. coords.Order().Select(c => c.ToNotation())];

    private static ImmutableHashSet<Coord> Parse(IEnumerable<string> notations) =>
        notations.Select(Coord.Parse).ToImmutableHashSet();

    /// <summary>规格档字段的原文读取：字符串原样、数字取其十进制文本；写出为字符串。</summary>
    private sealed class ProfileTextConverter : JsonConverter<string?>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType switch
        {
            JsonTokenType.String => reader.GetString(),
            JsonTokenType.Number => System.Text.Encoding.UTF8.GetString(reader.ValueSpan),
            JsonTokenType.Null => null,
            _ => throw new FormatException($"地图文件的 Profile 不是字符串或数字（{reader.TokenType}）：规格档只能是 Link（链接）。"),
        };

        public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options) => writer.WriteStringValue(value);
    }

    private sealed class MapDto
    {
        public string Id { get; set; } = string.Empty;

        public int Width { get; set; }

        public int Height { get; set; }

        public int MaxPlayers { get; set; }

        /// <summary>
        /// 规格档（retire-legacy-maps 4.1：只剩 Link，恒写出）。按原文读成字符串（字符串或数字都收），由 <see cref="ParseProfile"/> 判定，
        /// 使"缺失 / 已移除 / 未定义"都以 <see cref="FormatException"/> 报出、说明原因，而不是反序列化器的笼统异常。
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        [JsonConverter(typeof(ProfileTextConverter))]
        public string? Profile { get; set; }

        /// <summary>尺寸档（big-map D1）。省略即小图；小图写出时也省略，大图写 <c>Large</c>。</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Tier { get; set; }

        /// <summary>棋盘清单（board-map）。省略即空清单；空清单写出时也省略。</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<BoardDto>? Boards { get; set; }

        /// <summary>地图版本号（board-link-mode）。省略即 0；0 写出时也省略。</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? MapVersion { get; set; }

        /// <summary>信物遗址清单（relic-sites）。省略即空；空清单写出时也省略（小图）。</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<RelicSiteDto>? RelicSites { get; set; }

        public List<string> Obstacles { get; set; } = [];

        public List<List<string>> BirthZones { get; set; } = [];

        public List<string> ChokePoints { get; set; } = [];

        public string CentralEntrance { get; set; } = string.Empty;

        public int DistanceTolerance { get; set; } = 1;

        public string? ToleranceRelaxReason { get; set; }

        public int MinTwoEyeArea { get; set; } = 8;

        /// <summary>必死口袋豁免：格 → 理由。每条豁免都必须写明理由，否则校验不通过。</summary>
        public Dictionary<string, string> PocketExemptions { get; set; } = [];

        /// <summary>每格高度，按行字符串自上而下（第一行是最高行号），字符 0/1/2。省略即全 0。</summary>
        public List<string> Heights { get; set; } = [];

        /// <summary>每格地表，按行字符串自上而下，字符 G 草地 / R 土路 / F 林地 / W 深水。省略即全草地。</summary>
        public List<string> Surfaces { get; set; } = [];

        /// <summary>预置桥所在的深水格。</summary>
        public List<string> Bridges { get; set; } = [];

        /// <summary>栅栏边，形如 <c>F6-G6</c>。</summary>
        public List<string> Fences { get; set; } = [];

        /// <summary>
        /// DTO 未声明的字段（如设计师写的 <c>_comment</c>）。保持宽容是既有约定；
        /// 已废弃字段在 <see cref="RejectRetiredFields"/> 里逐个点名拒绝，MUST NOT 静默忽略。
        /// </summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement> Unknown { get; set; } = [];
    }

    /// <summary>棋盘清单的一项：左下角坐标（围棋记法）、宽、高、类别与主题（link-map-terrain D2，只有出生棋盘带；省略即无主题，无主题时写出也省略）。</summary>
    private sealed class BoardDto
    {
        public string Origin { get; set; } = string.Empty;

        public int Width { get; set; }

        public int Height { get; set; }

        public BoardPlateKind Kind { get; set; }

        /// <summary>主题的枚举名。按原文读成字符串（字符串或数字都收），由 <see cref="ParseTheme"/> 判定，使无法识别的取值指名该棋盘报出，而不是反序列化器的笼统异常。</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        [JsonConverter(typeof(ThemeTextConverter))]
        public string? Theme { get; set; }
    }

    /// <summary>信物遗址清单的一项（relic-sites 裁决 6）：格（围棋记法）与档位的枚举名（<c>Rare</c> / <c>Common</c>）。</summary>
    private sealed class RelicSiteDto
    {
        public string Cell { get; set; } = string.Empty;

        /// <summary>档位的枚举名。按原文读成字符串（字符串或数字都收），由 <see cref="ParseRelicSites"/> 判定，使无法识别的取值指名该项报出。</summary>
        [JsonConverter(typeof(RelicTierTextConverter))]
        public string? Tier { get; set; }
    }

    /// <summary>信物遗址档位字段的原文读取：字符串原样、数字取其十进制文本（随后被拒）；写出为字符串。</summary>
    private sealed class RelicTierTextConverter : JsonConverter<string?>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType switch
        {
            JsonTokenType.String => reader.GetString(),
            JsonTokenType.Number => System.Text.Encoding.UTF8.GetString(reader.ValueSpan),
            JsonTokenType.Null => null,
            _ => throw new FormatException($"地图文件的信物遗址档位 Tier 不是字符串（{reader.TokenType}）：档位只能是 Rare（稀有）/ Common（普通）。"),
        };

        public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options) => writer.WriteStringValue(value);
    }

    /// <summary>主题字段的原文读取：字符串原样、数字取其十进制文本（随后被拒）；写出为字符串。</summary>
    private sealed class ThemeTextConverter : JsonConverter<string?>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType switch
        {
            JsonTokenType.String => reader.GetString(),
            JsonTokenType.Number => System.Text.Encoding.UTF8.GetString(reader.ValueSpan),
            JsonTokenType.Null => null,
            _ => throw new FormatException($"地图文件的棋盘主题 Theme 不是字符串（{reader.TokenType}）：主题只能是 {LegalThemes}。"),
        };

        public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options) => writer.WriteStringValue(value);
    }
}
