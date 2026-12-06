using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// The aim mark on screen in place of the mouse cursor: a dot and four ticks at the cursor, the ticks as far apart as the
    /// aim wanders now (wide while running, tight in cover), red when the gun points at an enemy and faded while reloading.
    /// It stays on the cursor: the shake (<see cref="AimSway"/>) shows on the aim guide (<see cref="GunSights"/>), which
    /// points where the shots go. The system cursor is hidden while it is over the game, and comes back over the HUD panel.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Crosshair : MonoBehaviour
    {
        [SerializeField, Min(1)] private float tickLength = 9;
        [SerializeField, Min(1)] private float thickness = 2;
        [SerializeField, Min(0), Tooltip("Pixels between the centre and the ticks when the aim is steady.")]
        private float minGap = 5;
        [SerializeField, Min(1)] private float dotSize = 3;
        [SerializeField] private Color color = new Color(1f, 1f, 1f, 0.95f);
        [SerializeField] private Color targetColor = new Color(1f, 0.25f, 0.2f, 1f);
        [SerializeField] private Color shadow = new Color(0f, 0f, 0f, 0.55f);
        [SerializeField, Range(0, 1), Tooltip("Alpha multiplier while reloading.")]
        private float reloadingAlpha = 0.35f;

        private Player player;
        private Texture2D white;
        private bool hidCursor;

        /// <summary>
        /// Pixels from the centre to the ticks for an aim wandering <paramref name="spreadPixels"/>: at least
        /// <paramref name="gap"/>, plus the wander.
        /// </summary>
        internal static float Gap(float spreadPixels, float gap) => gap + Mathf.Max(0, spreadPixels);

        /// <summary>The four ticks (GUI rects: right, left, up, down) round <paramref name="center"/> (GUI pixels, y down).</summary>
        internal static Rect[] Ticks(Vector2 center, float gap, float length, float thickness)
        {
            float half = thickness * 0.5f;
            return new[]
            {
                new Rect(center.x + gap, center.y - half, length, thickness),
                new Rect(center.x - gap - length, center.y - half, length, thickness),
                new Rect(center.x - half, center.y - gap - length, thickness, length),
                new Rect(center.x - half, center.y + gap, thickness, length),
            };
        }

        /// <summary>A screen point (pixels, y up) as a GUI point (y down).</summary>
        internal static Vector2 ToGui(Vector2 screen, float screenHeight) => new Vector2(screen.x, screenHeight - screen.y);

        private void Awake() => player = GetComponent<Player>();

        private void LateUpdate()
        {
            bool show = Application.isFocused && player != null && player.Mode == PlayerMode.Combat && player.CursorScreen.HasValue;
            if (show != hidCursor)
            {
                Cursor.visible = !show;
                hidCursor = show;
            }
        }

        private void OnDisable()
        {
            if (hidCursor)
                Cursor.visible = true;
            hidCursor = false;
        }

        private void OnDestroy()
        {
            if (white != null)
                Destroy(white);
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || player == null || player.Mode != PlayerMode.Combat
                || !player.CursorScreen.HasValue || player.Sway == null)
                return;
            if (white == null)
                white = MakeWhite();
            float height = Screen.height;
            float alpha = player.Gun.Reloading ? reloadingAlpha : 1;
            Color mark = player.Aim.Target != null ? targetColor : color;
            mark.a *= alpha;

            Vector2 center = ToGui(player.CursorScreen.Value, height);
            float gap = Gap(player.Sway.Spread * height, minGap);
            foreach (var tick in Ticks(center, gap, tickLength, thickness))
                DrawShadowed(tick, mark);
            DrawShadowed(new Rect(center.x - dotSize * 0.5f, center.y - dotSize * 0.5f, dotSize, dotSize), mark);
        }

        private void DrawShadowed(Rect rect, Color tint)
        {
            Color dark = shadow;
            dark.a *= tint.a;
            Draw(new Rect(rect.x - 1, rect.y - 1, rect.width + 2, rect.height + 2), dark);
            Draw(rect, tint);
        }

        private void Draw(Rect rect, Color tint)
        {
            Color previous = GUI.color;
            GUI.color = tint;
            GUI.DrawTexture(rect, white);
            GUI.color = previous;
        }

        private static Texture2D MakeWhite()
        {
            var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave };
            texture.SetPixel(0, 0, Color.white);
            texture.Apply();
            return texture;
        }
    }
}
