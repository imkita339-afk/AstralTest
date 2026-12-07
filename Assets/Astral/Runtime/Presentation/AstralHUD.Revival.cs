using UnityEngine;

namespace Astral
{
    public sealed partial class AstralHUD
    {
        void DrawRevivalPrompt()
        {
            if (Event.current.type != EventType.Repaint) return;
            bool down = Player.Health.Value <= 0;
            var target = down ? Player : Player.NearbyDownedAlly();
            if (!target) return;

            var rescuer = target.Rescuer();
            var center = new Vector2(width * .5f, height * .59f);
            bool anchored = false;
            if (!down && Camera.main)
            {
                var screen = Camera.main.WorldToScreenPoint(target.RevivalAnchor);
                if (screen.z > .1f && screen.x >= 0 && screen.x <= Screen.width && screen.y >= 0 && screen.y <= Screen.height)
                {
                    center = new Vector2(Mathf.Clamp(screen.x / scale, 155, width - 155),
                        Mathf.Clamp((Screen.height - screen.y) / scale - 48, 86, height - 55));
                    anchored = true;
                }
            }

            if (!rescuer && down)
            {
                LabelShadow(new Rect(center.x - 175, center.y, 350, 28), "Ты ранен · нужна помощь союзника", centered);
                return;
            }

            float progress = rescuer ? Mathf.Clamp01(1f - (float)(rescuer.Revival.Value.EndsAt - rescuer.CombatTime) / AstralPlayer.ReviveDuration) : 0f;
            var disc = new Rect(center.x - 17, center.y - 17, 34, 34);
            Rounded(disc, Texture2D.whiteTexture, new Color(.035f, .045f, .08f, .92f), 17);
            CircleLine(center, 16, new Color(.68f, .72f, .87f, .78f), 1);
            if (rescuer)
            {
                const int segments = 36;
                var previous = center + Vector2.down * 16;
                for (int i = 1; i <= Mathf.CeilToInt(progress * segments); i++)
                {
                    float angle = Mathf.Min(i / (float)segments, progress) * Mathf.PI * 2;
                    var point = center + new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle)) * 16;
                    Segment(previous, point, CosmicVisuals.Mint, 2.8f);
                    previous = point;
                }
                Fill(new Rect(center.x - 5, center.y - 1, 10, 2), ink);
                Fill(new Rect(center.x - 1, center.y - 5, 2, 10), ink);
            }
            else LabelShadow(disc, "E", centered);

            string hint = rescuer ? (down ? "Тебя поднимают" : "Возрождение") : "Удерживай E · Поднять союзника";
            bool showCost = !down && (!rescuer || rescuer == Player);
            float labelY = anchored ? center.y - (showCost ? 64 : 43) : center.y + 18;
            LabelShadow(new Rect(center.x - 150, labelY, 300, 24), hint, centered);
            if (showCost)
                LabelShadow(new Rect(center.x - 150, labelY + 22, 300, 22), "Цена · 50% текущего HP", centered);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (rescuer) RevivalVerification.ObserveHud(target.NetworkObjectId, progress);
#endif
        }
    }
}
