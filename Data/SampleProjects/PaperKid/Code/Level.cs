using System;
using System.Globalization;
using Diligent.Audio;
using Diligent.Behavior;
using Diligent.Engine.Audio;
using Diligent.Engine.Behavior;
using Diligent.Engine.GUI;
using Diligent.GUI;
using Diligent.Scenes;

/// Level: a block's rules and numbers, the countdown, the papers, the deliveries toward the quota.
/// The block's scene sets the numbers on this behaviour's properties, so each block carries its
/// own.
///
/// In a run the scene bus IS the run bus: a behaviour's "Delivered" (Subscriber) and "PaperThrown"
/// (Bike) reach this and the Game alike. This turns them into the level's outcome, "QuotaMet" or
/// "LevelFailed" with the reason (0 time, 1 papers), and tells the bike how many papers are left
/// ("PapersLeft"). It writes the HUD's time, papers and deliveries. "QuotaMet" carries the whole
/// seconds left, the Game's time bonus.
///
/// The block's traffic is set here too: on the first frame (every behaviour has started by then)
/// it tells the cars and pedestrians their speeds, and the pedestrians where the ring road runs.
/// A crash ("BikeCrashed", from the Bike) costs time.
///
/// The clock's tells: "Hurry up!" once at 15 s left, when the block's music also speeds up (the
/// arcade hurry up: its playback rate eased up, tempo and pitch together; the next block's track
/// starts at its own speed), a tick every second of the last 10 while the HUD's time blinks, and
/// "Time over!" when it runs out. All on scene time, so a pause stops them.
public sealed class Level : SceneBehavior
{
    /// Audio/HurryUp: the call at fifteen seconds.
    private static readonly Guid HurrySound = new Guid("24ef4a60-cadc-420c-b4f9-34f33a4704ec");

    /// Audio/Tick: one of the last ten seconds.
    private static readonly Guid TickSound = new Guid("84725db1-49a6-4a1e-a1cf-9fa9c661c66e");

    /// Audio/TimeOver: the clock run out.
    private static readonly Guid TimeOverSound = new Guid("a8607a39-6f2e-4d1e-acf8-02a718dd7f04");

    private const float HurryAt = 15.0f;

    /// 20% faster.
    private const float HurryMusicRate = 1.2f;

    /// Seconds to get there.
    private const float HurryMusicEase = 0.6f;

    private const float TicksFrom = 10.0f;

    private float m_timeLimit = 120.0f;

    private int m_quota = 4;

    private int m_papers = 8;

    private float m_paperGrace = 3.0f;

    private float m_trafficSpeed = 6.0f;

    private float m_pedestrianSpeed = 1.6f;

    private float m_crashPenalty = 5.0f;

    private float m_ring = 24.0f;

    private float m_timeLeft;

    private int m_papersLeft;

    private int m_delivered;

    private bool m_ended;

    /// Counting down once the last paper is thrown.
    private float m_graceLeft = -1.0f;

    private bool m_trafficSet;

    private bool m_hurried;

    /// The whole second last ticked.
    private int m_lastTick = -1;

    /// The clock dimmed by the blink.
    private bool m_dimmed;

    public Level()
    {
        Properties.Bind("timeLimit", () => m_timeLimit, v => m_timeLimit = v);
        Properties.Bind("quota", () => m_quota, v => m_quota = v);
        Properties.Bind("papers", () => m_papers, v => m_papers = v);
        Properties.Bind("paperGrace", () => m_paperGrace, v => m_paperGrace = v);
        Properties.Bind("trafficSpeed", () => m_trafficSpeed, v => m_trafficSpeed = v);
        Properties.Bind("pedestrianSpeed", () => m_pedestrianSpeed, v => m_pedestrianSpeed = v);
        Properties.Bind("crashPenalty", () => m_crashPenalty, v => m_crashPenalty = v);
        Properties.Bind("ring", () => m_ring, v => m_ring = v);

        Messages.Subscribe("BikeCrashed", _ => BikeCrashed());
        Messages.Subscribe("PaperThrown", _ => PaperThrown());
        Messages.Subscribe("Delivered", _ => Delivered());
    }

    private RunAudio? Audio => FindService<RunAudio>();

    private BehaviorSystem? Bus => Scene?.GetSystem<BehaviorSystem>();

    /// A HUD element: the top screen's first, then any (a HUD just replaced is still in the tree
    /// while it leaves, with the same ids, and would be found first).
    private Node? Hud(string id)
    {
        RunGui? gui = FindService<RunGui>();
        Screen? top = gui?.Screens?.Top;
        return top?.FindElement(id) ?? gui?.Find(id);
    }

    public override void OnStart()
    {
        m_timeLeft = m_timeLimit;
        m_papersLeft = m_papers;
        Bus?.Emit("PapersLeft", BehaviorValue.FromInt(m_papersLeft));
        UpdateHud();
    }

    public override void OnUpdate(float deltaTime)
    {
        if (!m_trafficSet)
        {
            m_trafficSet = true;
            Bus?.Emit("TrafficSpeed", BehaviorValue.FromFloat(m_trafficSpeed));
            Bus?.Emit("PedestrianSpeed", BehaviorValue.FromFloat(m_pedestrianSpeed));
            Bus?.Emit("BlockRing", BehaviorValue.FromFloat(m_ring));
        }

        if (m_ended)
        {
            return;
        }

        m_timeLeft -= deltaTime;
        if (m_timeLeft <= 0.0f)
        {
            m_timeLeft = 0.0f;
            _ = Audio?.PlayOneShot(TimeOverSound, AudioBus.Effects);
            End(false, 0);
            return;
        }

        ClockTells();

        if (m_graceLeft >= 0.0f)
        {
            m_graceLeft -= deltaTime;
            if (m_graceLeft < 0.0f)
            {
                End(false, 1);
                return;
            }
        }

        UpdateHud();
    }

    private void BikeCrashed()
    {
        if (m_ended)
        {
            return;
        }

        m_timeLeft -= m_crashPenalty;
        UpdateHud();
    }

    private void PaperThrown()
    {
        if (m_ended || (m_papersLeft <= 0))
        {
            return;
        }

        m_papersLeft -= 1;
        Bus?.Emit("PapersLeft", BehaviorValue.FromInt(m_papersLeft));
        if (m_papersLeft == 0)
        {
            m_graceLeft = m_paperGrace;
        }

        UpdateHud();
    }

    private void Delivered()
    {
        if (m_ended)
        {
            return;
        }

        m_delivered += 1;
        UpdateHud();
        if (m_delivered >= m_quota)
        {
            End(true, 0);
        }
    }

    private void ClockTells()
    {
        RunAudio? audio = Audio;
        if (!m_hurried && (m_timeLeft <= HurryAt))
        {
            m_hurried = true;
            _ = audio?.PlayOneShot(HurrySound, AudioBus.Effects);
            audio?.SetVoicePitch(audio.MusicVoice(), HurryMusicRate, HurryMusicEase);
        }

        if (m_timeLeft > TicksFrom)
        {
            Blink(false);
            return;
        }

        int second = (int)m_timeLeft;
        if (second != m_lastTick)
        {
            m_lastTick = second;
            _ = audio?.PlayOneShot(TickSound, AudioBus.Effects, 0.7f);
        }

        // Dim for the second half of every second: a blink in step with the ticks.
        Blink((m_timeLeft - second) < 0.5f);
    }

    /// The clock dimmed or not, set when it changes.
    private void Blink(bool dim)
    {
        Node? time = Hud("hud-time");
        if ((time == null) || (dim == m_dimmed))
        {
            return;
        }

        m_dimmed = dim;
        _ = time.Animate("opacity", dim ? "0.35" : "1", 0.0f, "linear");
    }

    /// The outcome goes out on the scene bus, which in a run is the run's: the Game and the Bike
    /// both hear it.
    private void End(bool cleared, int reason)
    {
        m_ended = true;
        Blink(false); // not left dim by the blink
        UpdateHud();
        if (cleared)
        {
            Bus?.Emit("QuotaMet", BehaviorValue.FromInt((int)m_timeLeft));
        }
        else
        {
            Bus?.Emit("LevelFailed", BehaviorValue.FromInt(reason));
        }
    }

    private void UpdateHud()
    {
        if (Hud("hud-time") == null)
        {
            return; // the HUD is not up
        }

        SetText("hud-time", ((int)(m_timeLeft + 0.99f)).ToString(CultureInfo.InvariantCulture));
        SetText("hud-papers", m_papersLeft.ToString(CultureInfo.InvariantCulture));
        SetText("hud-deliveries", m_delivered.ToString(CultureInfo.InvariantCulture) + " / "
            + m_quota.ToString(CultureInfo.InvariantCulture));
    }

    private void SetText(string id, string text)
    {
        if (Hud(id) is Label label)
        {
            label.Text = text;
        }
    }
}
