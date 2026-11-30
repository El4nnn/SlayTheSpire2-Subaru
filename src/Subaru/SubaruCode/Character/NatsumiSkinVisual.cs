using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Combat;
using Godot;

namespace Subaru.SubaruCode.Character;

public partial class NatsumiSkinVisual : Sprite2D
{
    public const string PortraitPath = "res://Subaru/images/skins/natsumi_idle.png";
    private const string SettingsPath = "user://subaru_skin.cfg";
    private const string Section = "appearance";
    private const string Key = "natsumi";

    private const string FramePath = "res://Subaru/images/skins/natsumi_battle";
    private const int ActionKeyFrames = 8;
    private const int ActionFrames = ActionKeyFrames * 2 - 1;

    /// <summary>
    /// 整体动画倍速（2026-11-30 用户定：动作 1.5 倍）。
    /// 例外：<c>fall</c> 的时长由「黑幕前剩余时间」决定；<c>idle</c> 按用户要求保持原速 1.60s 循环。
    /// </summary>
    public const double ActionSpeed = 1.5;
    private static readonly double[] AttackTiming = { .20, .24, .32, .14, .14, .26, .30, .20 };
    private readonly System.Collections.Generic.Dictionary<string, Texture2D[]> _clips = new();
    private string _clip = "idle";
    private double _elapsed;
    private int _frame;
    private bool _rewinding;
    private double _fallDuration = .76;

    private static readonly ConfigFile Settings = LoadSettings();

    public static bool Enabled => Settings.GetValue(Section, Key, false).AsBool();

    private static ConfigFile LoadSettings()
    {
        var settings = new ConfigFile();
        settings.Load(SettingsPath);
        return settings;
    }

    public static void SetEnabled(bool enabled)
    {
        Settings.SetValue(Section, Key, enabled);
        var error = Settings.Save(SettingsPath);
        if (error != Error.Ok)
            GD.PushWarning($"[Subaru] Could not save skin selection: {error}");
    }

    public override void _Ready()
    {
        if (!Enabled || GetParent().GetNodeOrNull<CanvasItem>("Visuals") is not { } original)
            return;

        if (!LoadClip("idle", 16) || !LoadClip("attack", ActionFrames) || !LoadClip("cast", ActionFrames)
            || !LoadClip("hurt", ActionFrames) || !LoadClip("fall", ActionFrames) || !LoadClip("revive", ActionFrames))
        {
            GD.PushWarning("[Subaru] Natsumi battle animation incomplete; using portrait");
            Texture = GD.Load<Texture2D>(PortraitPath);
            if (Texture == null)
                return;
        }
        else
        {
            Position = new Vector2(0, -139);
            Scale = new Vector2(.65f, .65f);
            Play("idle");
        }

        // Spine draws through child canvas items, so the render alpha must be inherited.
        var color = original.Modulate;
        original.Modulate = new Color(color.R, color.G, color.B, 0f);
        Visible = true;
    }

    private bool LoadClip(string clip, int count)
    {
        var frames = new Texture2D[count];
        for (var i = 0; i < count; i++)
        {
            var texture = GD.Load<Texture2D>($"{FramePath}/{clip}/{i + 1:00}.png");
            if (texture == null)
            {
                _clips.Clear();
                return false;
            }
            frames[i] = texture;
        }
        _clips.Add(clip, frames);
        return true;
    }

    internal static NatsumiSkinVisual Find(NCreature creature)
    {
        return (creature.Visuals as Node)?.FindChild("NatsumiSkin", true, false) as NatsumiSkinVisual;
    }

    private const double BaseReviveDuration = .8;

    internal static double ReviveDuration => BaseReviveDuration / ActionSpeed;

    internal bool BeginRewind(double fallDuration)
    {
        if (!_clips.ContainsKey("fall"))
            return false;

        _rewinding = true;
        _fallDuration = System.Math.Max(fallDuration, .001);
        Play("fall");
        return true;
    }

    internal void Revive() => Play("revive");

    internal void EndRewind()
    {
        _rewinding = false;
        Play("idle");
    }

    private void Play(string clip)
    {
        if (!_clips.TryGetValue(clip, out var frames))
            return;

        _clip = clip;
        _elapsed = 0;
        _frame = 0;
        Texture = frames[0];
    }

    public override void _Process(double delta)
    {
        if (!_clips.TryGetValue(_clip, out var frames))
            return;

        _elapsed += delta;
        while (true)
        {
            var lastFrame = _frame + 1 == frames.Length;
            var duration = _clip switch
            {
                "attack" => AttackTiming[_frame / 2],
                "fall" => _fallDuration / ActionKeyFrames,
                "revive" => BaseReviveDuration / ActionKeyFrames,
                _ => .1,
            };
            if (_clip != "idle" && !lastFrame)
                duration *= .5;
            // 倒地绑黑幕剩余时间、待机按用户要求保持原速（1.60s 循环），都不参与整体加速
            if (_clip != "fall" && _clip != "idle")
                duration /= ActionSpeed;
            if (_elapsed < duration)
                return;

            _elapsed -= duration;
            if (lastFrame)
            {
                if (_clip == "fall" || (_clip == "revive" && _rewinding))
                    return;
                if (_clip != "idle")
                {
                    Play("idle");
                    return;
                }
                _frame = 0;
            }
            else
            {
                _frame++;
            }
            Texture = frames[_frame];
        }
    }

    [HarmonyPatch(typeof(NCreature), nameof(NCreature.SetAnimationTrigger))]
    internal static class TriggerPatch
    {
        private static void Postfix(NCreature __instance, string __0)
        {
            if (!Enabled || Find(__instance) is not { } skin || skin._rewinding)
                return;

            switch (__0)
            {
                case "Attack": skin.Play("attack"); break;
                case "Cast": skin.Play("cast"); break;
                case "Hit": skin.Play("hurt"); break;
                case "Die":
                    skin._fallDuration = .76;
                    skin.Play("fall");
                    break;
            }
        }
    }
}
