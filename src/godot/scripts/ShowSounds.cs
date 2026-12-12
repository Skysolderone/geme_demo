using System.Collections.Generic;
using System.Collections.Immutable;
using Godot;
using Siege.Presentation.Recruit;
using Siege.Presentation.Show;
using Siege.Presentation.Style;

namespace Siege.Godot;

/// <summary>
/// 结算演出的占位音效（show-sound-cues design.md D2 / D3）：启动时按下面一张参数表把七段短音<b>程序合成</b>成内存里的 16-bit 单声道 PCM
/// （44.1 kHz，不引入任何音频文件），挂一个 4 个 <see cref="AudioStreamPlayer"/> 的池；每帧由 <see cref="SoundCues.Between"/> 导出的提示按序号依次占用空闲播放器，
/// 同帧多于池容量的丢弃；提速期间音量 −9 dB。揭示、领地到账、军势到账三种按提示带的数值档位升调（tiered-number-show D7，见 <see cref="PitchScaleOf"/>），其余四种不变。
/// </summary>
/// <remarks>
/// <para><c>--mute</c> 与无人值守（零时长模式）下本节点<b>根本不创建</b>（GameRoot 里判定），因而不合成波形、场景树里没有任何音频节点。</para>
/// <para>占位音只为把节奏立起来：后期换正式素材时整张 <see cref="Table"/> 换成文件资源即可，播放规则不动。噪声用固定种子的线性同余伪随机，
/// 与规则随机流无关、每次启动逐样本相同。</para>
/// </remarks>
public partial class ShowSounds : Node
{
    /// <summary>播放器池大小（D3）。</summary>
    public const int PoolSize = 4;

    /// <summary>提速期间的音量（dB，D3）。</summary>
    public const float FastVolumeDb = -9f;

    /// <summary>采样率（Hz）。</summary>
    public const int MixRate = 44100;

    private enum Wave
    {
        Sine,
        Triangle,
        Noise,
    }

    /// <summary>一段占位音的合成参数：波形、起止频率（双音在中点切换）、时长、每秒衰减（越大越快；0 = 不衰减）、峰值。</summary>
    private readonly record struct Voice(SoundCueKind Cue, Wave Wave, double StartHz, double EndHz, int DurationMs, double DecayPerSecond, double Gain);

    /// <summary>D2 参数表（时长 60–250 ms 为设计值，横幅 400 ms）。</summary>
    private static readonly Voice[] Table =
    [
        new(SoundCueKind.Placement, Wave.Triangle, 880, 880, 60, 50, 0.45),     // 落子"嗒"：三角波 + 快速衰减
        new(SoundCueKind.Capture, Wave.Noise, 0, 0, 120, 25, 0.5),              // 提子"啪"：噪声 + 衰减
        new(SoundCueKind.Relic, Wave.Sine, 1320, 1760, 180, 8, 0.4),            // 信物"叮"：正弦双音 1320 → 1760
        new(SoundCueKind.Reveal, Wave.Triangle, 1175, 1175, 70, 42, 0.4),       // 揭示"嘀"：比落子高一个纯四度的三角波短音，清脆、一步一声
        new(SoundCueKind.Territory, Wave.Sine, 440, 440, 200, 12, 0.5),         // 领地到账"咣"：正弦 + 中等衰减
        new(SoundCueKind.Group, Wave.Sine, 330, 330, 250, 6, 0.8),              // 军势到账：更低、更慢衰减、音量更大
        new(SoundCueKind.Banner, Wave.Sine, 220, 220, 400, 4, 0.6),             // 横幅低音
    ];

    private readonly AudioStreamWav[] _streams = new AudioStreamWav[Table.Length];
    private readonly AudioStreamPlayer[] _players = new AudioStreamPlayer[PoolSize];
    private readonly Dictionary<RecruitRevealCue, AudioStreamWav> _recruitStreams = [];
    private readonly Dictionary<SimulShowCue, AudioStreamWav> _simulShowStreams = [];

    private static readonly (SimulShowCue Cue, Wave Wave, double StartHz, double EndHz, int DurationMs, double DecayPerSecond, double Gain)[] SimulShowVoiceSpecs =
    [
        (SimulShowCue.OrderShift, Wave.Triangle, 520, 680, 180, 12, 0.38),
        (SimulShowCue.PlaceUnit, Wave.Triangle, 780, 920, 75, 40, 0.42),
        (SimulShowCue.PlaceBuilding, Wave.Sine, 220, 140, 180, 16, 0.60),
        (SimulShowCue.ConflictOmen, Wave.Triangle, 980, 1240, 140, 22, 0.48),
        (SimulShowCue.ConflictZoomIn, Wave.Sine, 280, 440, 220, 10, 0.34),
        (SimulShowCue.PowerTick, Wave.Triangle, 880, 1046, 85, 32, 0.36),
        (SimulShowCue.DiceRoll, Wave.Noise, 0, 0, 140, 18, 0.38),
        (SimulShowCue.DiceWin, Wave.Sine, 987.77, 1318.5, 220, 9, 0.50),
        (SimulShowCue.ClashAttack, Wave.Noise, 0, 0, 110, 26, 0.52),
        (SimulShowCue.ClashKo, Wave.Sine, 260, 110, 210, 14, 0.55),
        (SimulShowCue.TerraformApply, Wave.Sine, 196, 392, 240, 9, 0.54),
        (SimulShowCue.FieldResonance, Wave.Sine, 659.25, 987.77, 230, 8, 0.46),
        (SimulShowCue.FieldCollapse, Wave.Noise, 0, 0, 180, 15, 0.50),
        (SimulShowCue.CaptureBoom, Wave.Noise, 0, 0, 170, 16, 0.58),
        (SimulShowCue.TerritoryLock, Wave.Sine, 587.33, 880, 200, 10, 0.42),
        (SimulShowCue.RelicGain, Wave.Sine, 1046.5, 1567.98, 220, 8, 0.45),
        (SimulShowCue.RelicLost, Wave.Sine, 523.25, 349.23, 220, 10, 0.42),
        (SimulShowCue.RelicPulse, Wave.Sine, 880, 1174.66, 150, 16, 0.46),
        (SimulShowCue.RelicMultPulse, Wave.Sine, 1046.5, 1760, 240, 8, 0.58),
        (SimulShowCue.SettlementOpen, Wave.Sine, 392, 523.25, 200, 11, 0.40),
        (SimulShowCue.ScoreRoll, Wave.Triangle, 660, 880, 110, 24, 0.38),
        (SimulShowCue.RankSwap, Wave.Sine, 783.99, 1046.5, 180, 12, 0.44),
        (SimulShowCue.RankingSync, Wave.Sine, 523.25, 783.99, 220, 10, 0.44),
    ];

    private static readonly (RecruitRevealCue Cue, Wave Wave, double StartHz, double EndHz, int DurationMs, double DecayPerSecond, double Gain)[] RecruitVoiceSpecs =
    [
        (RecruitRevealCue.BannerIn, Wave.Sine, 330, 523.25, 280, 7, 0.48),
        (RecruitRevealCue.BannerOut, Wave.Sine, 523.25, 392, 200, 10, 0.35),
        (RecruitRevealCue.CardFlip, Wave.Triangle, 660, 880, 95, 28, 0.38),
        (RecruitRevealCue.CardFlipHighRarity, Wave.Sine, 880, 1318.5, 220, 9, 0.52),
        (RecruitRevealCue.RevealAllStart, Wave.Triangle, 587.33, 987.77, 170, 14, 0.40),
    ];

    /// <summary>已合成的波形段数（启动日志用）。</summary>
    public int VoiceCount => Table.Length;

    /// <inheritdoc/>
    public override void _Ready()
    {
        for (int i = 0; i < Table.Length; i++)
        {
            _streams[i] = Synthesize(Table[i]);
        }

        foreach ((RecruitRevealCue cue, Wave wave, double startHz, double endHz, int ms, double decay, double gain) in RecruitVoiceSpecs)
        {
            _recruitStreams[cue] = SynthesizeSpec((uint)(0x5A17u + (int)cue), wave, startHz, endHz, ms, decay, gain);
        }

        foreach ((SimulShowCue cue, Wave wave, double startHz, double endHz, int ms, double decay, double gain) in SimulShowVoiceSpecs)
        {
            _simulShowStreams[cue] = SynthesizeSpec((uint)(0x7B31u + (int)cue), wave, startHz, endHz, ms, decay, gain);
        }

        for (int i = 0; i < PoolSize; i++)
        {
            var player = new AudioStreamPlayer { Name = $"Cue{i}" };
            _players[i] = player;
            AddChild(player);
        }
    }

    /// <summary>按序号依次占用空闲播放器播放本帧的提示；没有空闲播放器时丢弃其余（D3）。</summary>
    public void Play(ImmutableArray<SoundCue> cues, bool fast)
    {
        if (cues.IsDefaultOrEmpty)
        {
            return;
        }

        float volume = fast ? FastVolumeDb : 0f;
        foreach (SoundCue cue in cues)
        {
            int voice = IndexOf(cue.Kind);
            AudioStreamPlayer? free = System.Array.Find(_players, p => !p.Playing);
            if (free is null)
            {
                return;
            }

            free.Stream = _streams[voice];
            free.VolumeDb = volume;
            free.PitchScale = PitchScaleOf(cue);
            free.Play();
        }
    }

    /// <summary>
    /// 某个提示相对参数表原调升高的半音数（tiered-number-show D7）：揭示、领地到账、军势到账按提示带的档位取样式表的"音高"，其余种类恒为 0。
    /// 档位由 Presentation 给出，这里不取档。
    /// </summary>
    public static int SemitonesOf(SoundCue cue) =>
        cue.Kind is SoundCueKind.Reveal or SoundCueKind.Territory or SoundCueKind.Group ? NumberTierStyle.For(cue.Tier).PitchSemitones : 0;

    /// <summary>播放器的音高倍率 = 2^(半音 / 12)：五档升 12 个半音即高一个八度（时长随之减半）。</summary>
    public static float PitchScaleOf(SoundCue cue) => Mathf.Pow(2f, SemitonesOf(cue) / 12f);

    private static int IndexOf(SoundCueKind cue)
    {
        for (int i = 0; i < Table.Length; i++)
        {
            if (Table[i].Cue == cue)
            {
                return i;
            }
        }

        throw new System.ArgumentOutOfRangeException(nameof(cue), cue, "参数表里没有这种提示。");
    }

    /// <summary>播放新玩法盲盒征召音效提示（不影响经典模式 <see cref="Table"/> 与 <see cref="VoiceCount"/>）。</summary>
    public void PlayRecruitCues(ImmutableArray<RecruitRevealCue> cues)
    {
        if (cues.IsDefaultOrEmpty)
        {
            return;
        }

        foreach (RecruitRevealCue cue in cues)
        {
            if (_recruitStreams.TryGetValue(cue, out AudioStreamWav? stream))
            {
                PlayStream(stream, 0f, 1f);
            }
        }
    }

    /// <summary>播放新玩法两段六阶段回合结算演出音效提示（不影响经典模式 <see cref="Table"/> 与 <see cref="VoiceCount"/>）。</summary>
    public void PlaySimulCues(ImmutableArray<SimulShowCue> cues)
    {
        if (cues.IsDefaultOrEmpty)
        {
            return;
        }

        foreach (SimulShowCue cue in cues)
        {
            if (_simulShowStreams.TryGetValue(cue, out AudioStreamWav? stream))
            {
                PlayStream(stream, 0f, 1f);
            }
        }
    }

    /// <summary>设置页声音测试用：播一声清脆的提示音。</summary>
    public void PlayTestCue() => PlayStream(_streams[IndexOf(SoundCueKind.Relic)], 0f, 1f);

    private void PlayStream(AudioStreamWav stream, float volumeDb, float pitchScale)
    {
        AudioStreamPlayer? free = System.Array.Find(_players, p => !p.Playing);
        if (free is null)
        {
            return;
        }

        free.Stream = stream;
        free.VolumeDb = volumeDb;
        free.PitchScale = pitchScale;
        free.Play();
    }

    private static AudioStreamWav Synthesize(Voice voice) =>
        SynthesizeSpec(0x9E3779B9u ^ (uint)voice.Cue, voice.Wave, voice.StartHz, voice.EndHz, voice.DurationMs, voice.DecayPerSecond, voice.Gain);

    /// <summary>把一条参数合成成 16-bit 单声道 PCM：5 ms 起音避免爆音，随后按指数衰减；双音在时长中点切换频率。</summary>
    private static AudioStreamWav SynthesizeSpec(uint noiseSeed, Wave wave, double startHz, double endHz, int durationMs, double decayPerSecond, double gain)
    {
        int samples = MixRate * durationMs / 1000;
        int attack = MixRate * 5 / 1000;
        var data = new byte[samples * 2];
        uint noise = noiseSeed;   // 固定种子：每次启动逐样本相同
        double phase = 0d;
        for (int i = 0; i < samples; i++)
        {
            double t = (double)i / MixRate;
            double hz = i * 2 < samples ? startHz : endHz;
            phase += hz / MixRate;
            phase -= System.Math.Floor(phase);
            double raw = wave switch
            {
                Wave.Sine => System.Math.Sin(phase * System.Math.Tau),
                Wave.Triangle => (4d * System.Math.Abs(phase - 0.5d)) - 1d,
                _ => NextNoise(ref noise),
            };

            double envelope = System.Math.Exp(-decayPerSecond * t);
            if (i < attack)
            {
                envelope *= (double)i / attack;
            }

            // 末尾 5 ms 线性收尾，衰减慢的段也不会在切断处爆音。
            int tail = samples - i;
            if (tail < attack)
            {
                envelope *= (double)tail / attack;
            }

            short sample = (short)System.Math.Round(System.Math.Clamp(raw * envelope * gain, -1d, 1d) * short.MaxValue);
            data[i * 2] = (byte)(sample & 0xFF);
            data[(i * 2) + 1] = (byte)((sample >> 8) & 0xFF);
        }

        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = MixRate,
            Stereo = false,
            LoopMode = AudioStreamWav.LoopModeEnum.Disabled,
            Data = data,
        };
    }

    /// <summary>线性同余伪随机 → [−1, 1)：确定性、不消费规则随机流。</summary>
    private static double NextNoise(ref uint state)
    {
        state = (state * 1664525u) + 1013904223u;
        return ((state >> 8) / (double)(1u << 24) * 2d) - 1d;
    }
}
