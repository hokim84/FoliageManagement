using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// The player's latest status message ("Arrived.", "Destination blocked") and how long it stays up. The player's parts
    /// write to it; the HUD shows it while <see cref="Visible"/>.
    /// </summary>
    public sealed class StatusLine
    {
        private string text = "";
        private float until;

        public string Text => text;
        /// <summary>True while the latest message is still shown.</summary>
        public bool Visible => text.Length > 0 && Time.time < until;

        /// <summary>Shows <paramref name="message"/> for <paramref name="seconds"/>.</summary>
        public void Show(string message, float seconds)
        {
            text = message ?? "";
            until = Time.time + seconds;
        }
    }
}
