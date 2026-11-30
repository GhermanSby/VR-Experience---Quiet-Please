// GameOverScreen.cs  -  the message at the end of a run (game over).
//
// GameManager ends a run in two ways and raises RunFinished with the outcome:
//   Completed - every book is on its shelf
//   TimeUp    - the desk clock's countdown reached 00:00 (clock time, so in VS1 it comes sooner)
// This script then shows a panel standing over the table with the text for that VS and outcome, turned
// towards the player. (Placed in front of the player instead, it could end up inside a bookshelf.)
// If no table is found, it falls back to appearing in front of the player.
//
// The panel stays where it appeared (it does not follow the head, which is more comfortable in VR) and
// disappears when a new run starts, i.e. when the player restarts or switches VS on the wrist watch.
// There is no close button on purpose: in VS1 the overshooting hand would make a small button hard to
// hit, and the watch is how the player moves on anyway.
//
// The panel is built at runtime (a world-space canvas with TextMeshPro), so nothing has to be set up
// in the scene. If the scene has no GameOverScreen, GameManager adds one with the default texts below;
// add the component to an object yourself to edit the texts, colours and placement in the Inspector.

using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QuietPlease
{
    public class GameOverScreen : MonoBehaviour
    {
        [Serializable]
        public class EndMessage
        {
            public string title;
            [TextArea(2, 6)] public string message;

            public EndMessage(string title, string message)
            {
                this.title = title;
                this.message = message;
            }
        }

        [Header("Texts  -  you can use {placed} {total} {limit} {time}")]
        [SerializeField] private EndMessage vs1Completed = new EndMessage(
            "Congratulations!",
            "All {total} books are on the right shelves.\n\n" +
            "You can now switch to the <b>Normal</b> VS on your watch and do the same task again.");

        [SerializeField] private EndMessage vs1TimeUp = new EndMessage(
            "Time's up!",
            "The timer ran out with {placed} of {total} books on the shelves.\n\n" +
            "Use your watch to try again, or switch to the <b>Normal</b> VS.");

        [SerializeField] private EndMessage vs2Completed = new EndMessage(
            "Congratulations!",
            "All {total} books are on the right shelves.\n\n" +
            "Same library, same task. How different did it feel?");

        [SerializeField] private EndMessage vs2TimeUp = new EndMessage(
            "Time's up!",
            "The timer ran out with {placed} of {total} books on the shelves.\n\n" +
            "Use your watch to try again.");

        [Header("Look")]
        [SerializeField] private Color completedColor = new Color(0.45f, 0.9f, 0.55f);
        [SerializeField] private Color timeUpColor = new Color(1f, 0.72f, 0.3f);
        [SerializeField] private Color backgroundColor = new Color(0.06f, 0.08f, 0.12f, 0.92f);
        [SerializeField] private Color messageColor = new Color(0.93f, 0.95f, 1f);
        [Tooltip("Width and height of the panel in metres.")]
        [SerializeField] private Vector2 panelSize = new Vector2(0.8f, 0.45f);
        [SerializeField, Min(0f)] private float fadeInSeconds = 0.5f;

        [Header("Placement (standing over the table, turned towards the player)")]
        [Tooltip("The table the message appears on. Empty = the object tagged \"Table\", or else the object named Table Name.")]
        [SerializeField] private Transform table;
        [SerializeField] private string tableName = "desk";
        [Tooltip("Gap between the table top and the bottom edge of the panel, in metres.")]
        [SerializeField, Min(0f)] private float heightAboveTable = 0.1f;
        [Tooltip("The panel never appears closer to the player than this, in metres. Over the table it slides " +
                 "towards the far side (staying over the table) if the player is leaning over it.")]
        [SerializeField, Min(0.2f)] private float minDistance = 0.6f;

        [Header("Fallback placement (only if no table is found: in front of the player)")]
        [SerializeField, Min(0.2f)] private float distance = 1.1f;
        [Tooltip("Metres above (+) or below (-) eye height.")]
        [SerializeField] private float heightOffset = -0.05f;
        [Tooltip("If furniture or a wall is closer than Distance, the panel moves in front of it.")]
        [SerializeField] private LayerMask obstacleLayers = ~0;

        [Header("Sound (optional)")]
        [SerializeField] private AudioClip completedSound;
        [SerializeField] private AudioClip timeUpSound;
        [SerializeField, Range(0f, 1f)] private float soundVolume = 0.8f;

        private const float PixelsPerMetre = 1000f;   // canvas units: 1 unit = 1 mm
        private const float BorderWidth = 6f;
        private const float CastRadius = 0.15f;
        private const float SurfacePadding = 0.08f;
        private const string TableTag = "Table";

        private GameManager subscribedTo;
        private Canvas canvas;
        private CanvasGroup group;
        private Image border;
        private TMP_Text titleText;
        private TMP_Text messageText;
        private Coroutine fade;

        public bool IsShowing => canvas != null && canvas.gameObject.activeSelf;

        // ---- wiring -----------------------------------------------------------------

        private void OnEnable() => Subscribe();
        private void Start() => Subscribe();   // in case the GameManager was not ready in OnEnable

        private void OnDisable()
        {
            Unsubscribe();
            Hide();
        }

        private void OnDestroy()
        {
            if (canvas != null) Destroy(canvas.gameObject);
        }

        private void Subscribe()
        {
            if (subscribedTo != null || GameManager.Instance == null) return;
            subscribedTo = GameManager.Instance;
            subscribedTo.RunFinished += Show;
            subscribedTo.VSChanged += HandleVSChanged;
        }

        private void Unsubscribe()
        {
            if (subscribedTo == null) return;
            subscribedTo.RunFinished -= Show;
            subscribedTo.VSChanged -= HandleVSChanged;
            subscribedTo = null;
        }

        // A new run (restart or VS switch on the watch) removes the message.
        private void HandleVSChanged(VSProfile profile) => Hide();

        // ---- show / hide --------------------------------------------------------------

        public void Show(VSProfile profile, RunOutcome outcome, float runSeconds)
        {
            if (outcome == RunOutcome.None) return;

            bool vs2 = profile != null && profile.type == VSType.VS2_Trying;
            bool completed = outcome == RunOutcome.Completed;
            EndMessage text = vs2 ? (completed ? vs2Completed : vs2TimeUp)
                                  : (completed ? vs1Completed : vs1TimeUp);
            Color accent = completed ? completedColor : timeUpColor;

            Build();
            titleText.text = Fill(text.title, runSeconds);
            messageText.text = Fill(text.message, runSeconds);
            titleText.color = accent;
            border.color = accent;

            Place();
            canvas.gameObject.SetActive(true);

            if (fade != null) StopCoroutine(fade);
            fade = StartCoroutine(FadeIn());

            AudioClip clip = completed ? completedSound : timeUpSound;
            if (clip != null) AudioSource.PlayClipAtPoint(clip, canvas.transform.position, soundVolume);
        }

        public void Hide()
        {
            if (fade != null) { StopCoroutine(fade); fade = null; }
            if (canvas != null) canvas.gameObject.SetActive(false);
        }

        private IEnumerator FadeIn()
        {
            float t = 0f;
            group.alpha = 0f;
            while (t < fadeInSeconds)
            {
                t += Time.unscaledDeltaTime;
                group.alpha = Mathf.Clamp01(t / fadeInSeconds);
                yield return null;
            }
            group.alpha = 1f;
            fade = null;
        }

        // {placed} {total} {limit} {time}   ({limit} = the countdown length, e.g. "10:00")
        private static string Fill(string template, float runSeconds)
        {
            if (string.IsNullOrEmpty(template)) return "";

            TaskManager task = TaskManager.Instance;
            DigitalClock clock = FindAnyObjectByType<DigitalClock>();
            int seconds = Mathf.Max(0, Mathf.FloorToInt(runSeconds));

            return template
                .Replace("{placed}", task != null ? task.BooksPlaced.ToString() : "?")
                .Replace("{total}", task != null ? task.BooksTotal.ToString() : "?")
                .Replace("{limit}", clock != null && clock.HasTimeLimit ? clock.TimeLimitText : "the time limit")
                .Replace("{time}", $"{seconds / 60:00}:{seconds % 60:00}");
        }

        // ---- placement -------------------------------------------------------------------

        private void Place()
        {
            Transform head = FindHead();
            if (!PlaceOnTable(head)) PlaceInFrontOfPlayer(head);
        }

        // Centred over the table top, upright, turned towards where the player is when the run ends.
        private bool PlaceOnTable(Transform head)
        {
            Transform tableTransform = FindTable();
            if (tableTransform == null || !TryGetBounds(tableTransform, out Bounds top)) return false;

            Vector3 position = new Vector3(top.center.x, top.max.y + heightAboveTable + panelSize.y * 0.5f, top.center.z);
            if (head == null)
            {
                canvas.transform.position = position;
                return true;
            }

            Vector3 away = Vector3.ProjectOnPlane(position - head.position, Vector3.up);
            float gap = away.magnitude;
            Vector3 direction = gap > 0.01f ? away / gap : HorizontalForward(head);

            // Leaning over the table: slide the panel away from the player, but keep it over the table.
            if (gap < minDistance)
            {
                position += direction * (minDistance - gap);
                position.x = Mathf.Clamp(position.x, top.min.x, top.max.x);
                position.z = Mathf.Clamp(position.z, top.min.z, top.max.z);
            }

            canvas.transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
            return true;
        }

        private Transform FindTable()
        {
            if (table != null) return table;

            GameObject found = null;
            try { found = GameObject.FindWithTag(TableTag); }
            catch (UnityException) { }   // the "Table" tag is not defined in this project
            if (found == null && !string.IsNullOrEmpty(tableName)) found = GameObject.Find(tableName);

            if (found != null) table = found.transform;
            return table;
        }

        // World-space box around the table: its visible mesh, or else its colliders.
        private static bool TryGetBounds(Transform root, out Bounds bounds)
        {
            bounds = default;
            bool found = false;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>())
                if (r.enabled) Encapsulate(ref bounds, ref found, r.bounds);
            if (!found)
                foreach (Collider c in root.GetComponentsInChildren<Collider>())
                    if (c.enabled) Encapsulate(ref bounds, ref found, c.bounds);
            return found;
        }

        private static void Encapsulate(ref Bounds bounds, ref bool found, Bounds more)
        {
            if (found) bounds.Encapsulate(more);
            else { bounds = more; found = true; }
        }

        private void PlaceInFrontOfPlayer(Transform head)
        {
            if (head == null) return;   // keep the last position

            Vector3 forward = HorizontalForward(head);

            float d = distance;
            if (Physics.SphereCast(head.position, CastRadius, forward, out RaycastHit hit, distance,
                                   obstacleLayers, QueryTriggerInteraction.Ignore))
            {
                d = Mathf.Clamp(hit.distance - SurfacePadding, minDistance, distance);
            }

            Vector3 position = head.position + forward * d + Vector3.up * heightOffset;
            canvas.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward));
        }

        // Horizontal gaze direction, so the panel is upright even if the player looks down or up.
        private static Vector3 HorizontalForward(Transform head)
        {
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f)   // looking straight down or up
                forward = Vector3.ProjectOnPlane(head.forward.y < 0f ? head.up : -head.up, Vector3.up);
            return forward.normalized;
        }

        private static Transform FindHead()
        {
            OVRCameraRig rig = FindAnyObjectByType<OVRCameraRig>();
            if (rig != null && rig.centerEyeAnchor != null) return rig.centerEyeAnchor;
            return Camera.main != null ? Camera.main.transform : null;
        }

        // ---- the panel, built once at runtime ----------------------------------------------

        private void Build()
        {
            if (canvas != null) return;

            // Not parented to this object, so its scale and position never distort the panel.
            // Built active (TextMeshPro sets itself up in Awake); Show() places it in the same frame.
            var root = new GameObject("Game Over Panel", typeof(RectTransform));

            canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            group = root.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;

            var rect = (RectTransform)root.transform;
            rect.sizeDelta = panelSize * PixelsPerMetre;
            rect.localScale = Vector3.one / PixelsPerMetre;

            // Accent-coloured border, with the dark background inset on top of it.
            border = CreateImage("Border", rect, Color.white);
            Stretch(border.rectTransform, 0f);
            Image background = CreateImage("Background", rect, backgroundColor);
            Stretch(background.rectTransform, BorderWidth);

            float padding = 0.06f * PixelsPerMetre;
            float titleHeight = 0.09f * PixelsPerMetre;

            titleText = CreateText("Title", rect, 64f, FontStyles.Bold);
            RectTransform titleRect = titleText.rectTransform;
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0.5f, 1f);
            titleRect.anchoredPosition = new Vector2(0f, -padding * 0.6f);
            titleRect.sizeDelta = new Vector2(-2f * padding, titleHeight);

            messageText = CreateText("Message", rect, 34f, FontStyles.Normal);
            messageText.color = messageColor;
            messageText.enableAutoSizing = true;   // long custom texts shrink instead of spilling out
            messageText.fontSizeMin = 20f;
            messageText.fontSizeMax = 34f;
            RectTransform messageRect = messageText.rectTransform;
            messageRect.anchorMin = Vector2.zero;
            messageRect.anchorMax = Vector2.one;
            messageRect.offsetMin = new Vector2(padding, padding * 0.6f);
            messageRect.offsetMax = new Vector2(-padding, -(padding * 0.6f + titleHeight + padding * 0.3f));
        }

        private static Image CreateImage(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            Image image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static TMP_Text CreateText(string name, Transform parent, float size, FontStyles style)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI text = go.GetComponent<TextMeshProUGUI>();
            text.fontSize = size;
            text.fontStyle = style;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.richText = true;
            text.raycastTarget = false;
            return text;
        }

        private static void Stretch(RectTransform rect, float inset)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(inset, inset);
            rect.offsetMax = new Vector2(-inset, -inset);
        }
    }
}
