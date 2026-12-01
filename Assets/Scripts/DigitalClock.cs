using System;
using QuietPlease;
using TMPro;
using UnityEngine;
using Random = UnityEngine.Random;

public enum ClockMode
{
    AlwaysNormal,          // 1:1 the whole time (VS2)
    DriftUnlessFidgeting   // "crazy", but normal while fidgeting (VS1)
}

// The desk clock is the run's countdown timer: it starts at Time Limit Minutes (e.g. 10:00) and counts
// down to 00:00. At 00:00 the run is lost: the timer stops and tells the GameManager (NotifyTimeUp).
// It also stops when the run ends the other way (all books shelved), showing the time that was left.
//
// With a GameManager in the scene the mode follows the active VS Profile (racingClock),
// and every VS switch restarts the countdown, because a switch restarts the run.
// Without a GameManager the Mode set in the Inspector is used.
//
// The countdown runs on CLOCK time, not real time. In VS1 the clock drifts (randomly too fast or too
// slow, see Drift), so the time usually runs out sooner. While the player fidgets it runs at real speed
// and slowly catches up with the real time left, which can give back time the clock raced through.
public class DigitalClock : VSBehaviour
{
    [Header("References")]
    [SerializeField] private TMP_Text display;

    [Header("Mode")]
    [SerializeField] private ClockMode mode = ClockMode.DriftUnlessFidgeting;

    [Header("Countdown")]
    [Tooltip("Length of the countdown in clock minutes; the run is over (game over) when it reaches 00:00. " +
             "Measured on this clock, so in VS1 it runs out faster while the clock races. " +
             "0 = no time limit (the clock then counts up from 00:00 instead).")]
    [SerializeField, Min(0f)] private float timeLimitMinutes = 10f;

    [Header("Drift")]
    [Tooltip("Slowest possible speed (1 = real time)")]
    [SerializeField] private float minSpeed = 0.2f;
    [Tooltip("Fastest possible speed")]
    [SerializeField] private float maxSpeed = 3f;
    [Tooltip("Random seconds between speed changes")]
    [SerializeField] private Vector2 speedChangeInterval = new Vector2(3f, 8f);
    [Tooltip("How quickly the speed blends toward the new target")]
    [SerializeField] private float speedSmoothing = 2f;

    [Header("Resync while fidgeting")]
    [Tooltip("Clock seconds per real second used to catch up to real time")]
    [SerializeField] private float catchUpRate = 2f;

    [Header("Colors")]
    [SerializeField] private Color normalColor = Color.white;
    [SerializeField] private Color fastColor = new Color(1f, 0.45f, 0.45f);
    [SerializeField] private Color slowColor = new Color(0.45f, 0.65f, 1f);
    [Tooltip("How far the speed can be from 1 and still count as normal (stays white)")]
    [SerializeField] private float normalTolerance = 0.1f;

    // Seconds since the run started: in real time, and as counted by this (possibly drifting) clock.
    private float realElapsed;
    private float clockElapsed;
    private float currentSpeed = 1f;
    private float targetSpeed = 1f;
    private float nextSpeedChangeTime;
    private int lastShownWholeSecond = -1;
    private bool stopped;

    public ClockMode Mode => mode;
    public float CurrentSpeed => currentSpeed;
    public bool IsFast => currentSpeed > 1f + normalTolerance;
    public void SetMode(ClockMode newMode) => mode = newMode;

    public bool HasTimeLimit => timeLimitMinutes > 0f;
    public bool IsTimeUp { get; private set; }
    public float RemainingClockSeconds => HasTimeLimit ? Mathf.Max(0f, LimitSeconds - clockElapsed) : float.PositiveInfinity;
    public string TimeLimitText => HasTimeLimit ? FormatTime(Mathf.RoundToInt(LimitSeconds)) : "";   // e.g. "10:00"
    public event Action TimeUp;

    private float LimitSeconds => timeLimitMinutes * 60f;

    private void Start() => ResetTime();

    protected override void ApplyProfile(VSProfile p)
    {
        mode = p.racingClock ? ClockMode.DriftUnlessFidgeting : ClockMode.AlwaysNormal;
        ResetTime();
    }

    // Back to the full countdown at real speed, so VS2 does not inherit VS1's drifted time.
    private void ResetTime()
    {
        realElapsed = clockElapsed = 0f;
        currentSpeed = targetSpeed = 1f;
        nextSpeedChangeTime = 0f;
        IsTimeUp = false;
        stopped = false;
        UpdateText(true);
        UpdateColor();
    }

    // Freezes the clock until the next run: at 00:00, or at the moment the last book was shelved.
    private void Stop()
    {
        stopped = true;
        currentSpeed = targetSpeed = 1f;   // IsFast off, so the room audio drops the racing tick
        UpdateColor();
        UpdateText(true);
    }

    private void Update()
    {
        if (stopped) return;

        GameManager gm = GameManager.Instance;
        if (gm != null && gm.Current != null)
        {
            if (gm.IsIntro) return;   // waiting for the player: no counting, but not stopped

            if (!gm.IsPlaying)
            {
                Stop();               // the run ended another way (all books shelved)
                return;
            }
        }

        float dt = Time.deltaTime;
        realElapsed += dt;

        bool fidgeting = FidgetTracker.Instance != null && FidgetTracker.Instance.IsFidgeting;
        bool drifting = mode == ClockMode.DriftUnlessFidgeting && !fidgeting;

        if (drifting)
        {
            if (Time.time >= nextSpeedChangeTime)
            {
                // Pick clearly slow or clearly fast, never close to 1
                targetSpeed = Random.value < 0.5f
                    ? Random.Range(minSpeed, 0.6f)
                    : Random.Range(1.6f, maxSpeed);
                nextSpeedChangeTime = Time.time + Random.Range(speedChangeInterval.x, speedChangeInterval.y);
            }

            currentSpeed = Mathf.Lerp(currentSpeed, targetSpeed, speedSmoothing * dt);
            clockElapsed += dt * currentSpeed;
        }
        else
        {
            targetSpeed = 1f;
            currentSpeed = Mathf.Lerp(currentSpeed, 1f, speedSmoothing * dt);
            clockElapsed += dt;

            // Slowly pull the clock back to the real time
            float diff = realElapsed - clockElapsed;
            float maxStep = catchUpRate * dt;
            clockElapsed += Mathf.Clamp(diff, -maxStep, maxStep);
        }

        if (HasTimeLimit && clockElapsed >= LimitSeconds)
        {
            clockElapsed = LimitSeconds;   // show exactly 00:00, even if it raced past it this frame
            IsTimeUp = true;
            Stop();
            Debug.Log("[DigitalClock] Time is up: the countdown reached 00:00.");
            TimeUp?.Invoke();
            if (gm != null) gm.NotifyTimeUp();
            return;
        }

        UpdateColor();
        UpdateText(false);
    }

    private void UpdateText(bool force)
    {
        if (display == null) return;
        // Counting down it rounds up, so 00:00 appears only when the time is really up.
        int seconds = HasTimeLimit ? Mathf.CeilToInt(LimitSeconds - clockElapsed) : Mathf.FloorToInt(clockElapsed);
        if (!force && seconds == lastShownWholeSecond) return;
        lastShownWholeSecond = seconds;

        display.text = FormatTime(seconds);
    }

    // mm:ss, e.g. "09:58"
    private static string FormatTime(int seconds)
    {
        seconds = Mathf.Max(0, seconds);
        return $"{seconds / 60:00}:{seconds % 60:00}";
    }

    private void UpdateColor()
    {
        if (display == null) return;
        Color target = normalColor;

        if (currentSpeed > 1f + normalTolerance)
        {
            float t = Mathf.InverseLerp(1f + normalTolerance, maxSpeed, currentSpeed);
            target = Color.Lerp(normalColor, fastColor, t);
        }
        else if (currentSpeed < 1f - normalTolerance)
        {
            float t = Mathf.InverseLerp(1f - normalTolerance, minSpeed, currentSpeed);
            target = Color.Lerp(normalColor, slowColor, t);
        }

        display.color = target;
    }
}