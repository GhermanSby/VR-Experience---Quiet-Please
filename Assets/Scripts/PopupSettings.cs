// PopupSettings.cs - holds the Sticky Note intrusive thoughts.
// Lives at Assets/QuietPlease/Popups/Resources/PopupSettings.asset

using System;
using UnityEngine;

namespace QuietPlease
{
    [CreateAssetMenu(menuName = "Quiet Please/Popup Settings", fileName = "PopupSettings")]
    public class PopupSettings : ScriptableObject
    {
        [Serializable]
        public class Thought
        {
            public string title;
            [TextArea(1, 3)] public string message;

            public Thought() { }

            public Thought(string title, string message)
            {
                this.title = title;
                this.message = message;
            }
        }

        public const string ResourcePath = "PopupSettings";

        [Tooltip("The intrusive thoughts VS1 picks from at random.")]
        public Thought[] thoughts = DefaultThoughts();

        static PopupSettings cached;

        public static PopupSettings Current
        {
            get
            {
                if (cached == null) cached = Resources.Load<PopupSettings>(ResourcePath);
                return cached;
            }
        }

        public Thought RandomThought()
        {
            if (thoughts == null || thoughts.Length == 0) return null;
            return thoughts[UnityEngine.Random.Range(0, thoughts.Length)];
        }

        public string TitleFor(Thought thought)
        {
            return thought != null ? thought.title : string.Empty;
        }

        public static Thought[] DefaultThoughts()
        {
            return new[]
            {
                new Thought("Dinner?",        "What should I eat for dinner today?"),
                new Thought("Reminder",       "Wait… what was the task again?"),
                new Thought("Which colour?",  "Hold on, which colour was this book?"),
                new Thought("That clock",     "Is that clock getting louder, or is it just me?"),
                new Thought("The door",       "Did I lock the door this morning?"),
                new Thought("Unread message", "I still haven't replied to that message from three days ago."),
                new Thought("Deadline?",      "Is the essay due Friday… or was it today?"),
                new Thought("Time check",     "How long have I been standing here?"),
                new Thought("Phone?",         "Was that my phone? I'll just check. One second."),
                new Thought("Random thought", "How do they even make paper? I need to look that up. Now."),
                new Thought("New idea",       "What if I sorted these by size instead?"),
                new Thought("New hobby",      "New plan: learn the guitar. Starting tonight."),
                new Thought("Laundry",        "The laundry is still in the machine. Since yesterday."),
                new Thought("Dentist",        "I said I'd book the dentist. Did I book the dentist?"),
                new Thought("Song stuck",     "That song from this morning is stuck in my head again."),
                new Thought("Yesterday",      "Was I weird in that conversation yesterday?"),
            };
        }
    }
}