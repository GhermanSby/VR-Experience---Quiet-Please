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

// With a GameManager in the scene the mode follows the active VS Profile (racingClock),
// and every VS switch restarts the clock at the start time, because a switch restarts the run.
// Without a GameManager the Mode set in the Inspector is used.
//
// Time limit: the run is lost when the time this clock SHOWS reaches start time + Time Limit Minutes.
// It is clock time, not real time: in VS1 the clock races, so the deadline comes sooner unless the
// player fidgets. The clock then stops at the deadline and tells the GameManager (NotifyTimeUp).
// It also stops when the run ends the other way (all books shelved), showing the finishing time.
public class DigitalClock : VSBehaviour
{
    [Header("References")]
    [SerializeField] private TMP_Text display;

    [Header("Mode")]
    [SerializeField] private ClockMode mode = ClockMode.DriftUnlessFidgeting;

    [Header("Start time")]
    [SerializeField] private int startHour = 14;
    [SerializeField] private int startMinute = 0;
    [SerializeField] private bool showSeconds = true;

    [Header("Time limit")]
    [Tooltip("Clock minutes after the start time when the run is over (game over). Measured on this " +
             "clock, so in VS1 it runs out faster while the clock races. 0 = no time limit.")]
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

    private float realSeconds;
    private float shownSeconds;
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
    public float RemainingClockSeconds => HasTimeLimit ? Mathf.Max(0f, DeadlineSeconds - shownSeconds) : float.PositiveInfinity;
    public string DeadlineText => HasTimeLimit ? FormatTime(DeadlineSeconds, false) : "";   // e.g. "12:10"
    public event Action TimeUp;

    private float StartSeconds => startHour * 3600f + startMinute * 60f;
    private float DeadlineSeconds => StartSeconds + timeLimitMinutes * 60f;

    private void Start() => ResetTime();

    protected override void ApplyProfile(VSProfile p)
    {
        mode = p.racingClock ? ClockMode.DriftUnlessFidgeting : ClockMode.AlwaysNormal;
        ResetTime();
    }

    // Back to the start time at real speed, so VS2 does not inherit VS1's drifted time.
    private void ResetTime()
    {
        realSeconds = shownSeconds = StartSeconds;
        currentSpeed = targetSpeed = 1f;
        nextSpeedChangeTime = 0f;
        IsTimeUp = false;
        stopped = false;
        UpdateText(true);
        UpdateColor();
    }

    // Freezes the clock until the next run: at the deadline, or at the moment the last book was shelved.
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
        if (gm != null && gm.Current != null && !gm.IsPlaying)
        {
            Stop();   // the run ended another way (all books shelved)
            return;
        }

        float dt = Time.deltaTime;
        realSeconds += dt;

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
            shownSeconds += dt * currentSpeed;
        }
        else
        {
            targetSpeed = 1f;
            currentSpeed = Mathf.Lerp(currentSpeed, 1f, speedSmoothing * dt);
            shownSeconds += dt;

            // Slowly pull the displayed time back to the real time
            float diff = realSeconds - shownSeconds;
            float maxStep = catchUpRate * dt;
            shownSeconds += Mathf.Clamp(diff, -maxStep, maxStep);
        }

        if (HasTimeLimit && shownSeconds >= DeadlineSeconds)
        {
            shownSeconds = DeadlineSeconds;   // show exactly the deadline, even if it raced past it this frame
            IsTimeUp = true;
            Stop();
            Debug.Log($"[DigitalClock] Time is up: the clock reached {DeadlineText}.");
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
        int total = Mathf.FloorToInt(shownSeconds);
        if (!force && total == lastShownWholeSecond) return;
        lastShownWholeSecond = total;

        display.text = FormatTime(shownSeconds, showSeconds);
    }

    private static string FormatTime(float seconds, bool withSeconds)
    {
        int total = Mathf.FloorToInt(seconds);
        total = ((total % 86400) + 86400) % 86400;
        int h = total / 3600;
        int m = (total % 3600) / 60;
        int s = total % 60;
        return withSeconds ? $"{h:00}:{m:00}:{s:00}" : $"{h:00}:{m:00}";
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