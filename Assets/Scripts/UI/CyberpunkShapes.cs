using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace AirCroft.UI
{
    /// <summary>
    /// Draws a Cyberpunk 2077 45-degree chamfered panel with optional left accent rail and corner notches.
    /// </summary>
    [UxmlElement]
    public partial class ChamferFrameElement : VisualElement
    {
        [UxmlAttribute]
        public float CutSize { get; set; } = 18f;

        [UxmlAttribute]
        public float StrokeWidth { get; set; } = 1.5f;

        [UxmlAttribute]
        public float RailWidth { get; set; } = 4f;

        [UxmlAttribute]
        public Color FillColor { get; set; } = new Color(0.051f, 0.059f, 0.086f, 0.92f);

        [UxmlAttribute]
        public Color StrokeColor { get; set; } = new Color(0f, 0.941f, 1f, 0.85f);

        [UxmlAttribute]
        public Color RailColor { get; set; } = new Color(0.988f, 0.933f, 0.035f, 1f);

        [UxmlAttribute]
        public bool CutTopLeft { get; set; } = false;

        [UxmlAttribute]
        public bool CutTopRight { get; set; } = true;

        [UxmlAttribute]
        public bool CutBottomRight { get; set; } = true;

        [UxmlAttribute]
        public bool CutBottomLeft { get; set; } = true;

        [UxmlAttribute]
        public bool OpenBracketMode { get; set; } = false;

        [UxmlAttribute]
        public Color CornerAccentColor { get; set; } = new Color(0.369f, 0.965f, 1f, 0.9f);

        public ChamferFrameElement()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += OnGenerateVisualContent;
        }

        private void OnGenerateVisualContent(MeshGenerationContext ctx)
        {
            Rect r = contentRect;
            if (r.width < 2f || r.height < 2f)
                return;

            float c = Mathf.Clamp(CutSize, 0f, Mathf.Min(r.width, r.height) * 0.45f);
            float x0 = r.x;
            float y0 = r.y;
            float x1 = r.x + r.width;
            float y1 = r.y + r.height;

            Painter2D p = ctx.painter2D;
            p.lineJoin = LineJoin.Miter;
            p.lineCap = LineCap.Butt;

            p.BeginPath();
            p.MoveTo(new Vector2(CutTopLeft ? x0 + c : x0, y0));
            if (CutTopRight)
            {
                p.LineTo(new Vector2(x1 - c, y0));
                p.LineTo(new Vector2(x1, y0 + c));
            }
            else
            {
                p.LineTo(new Vector2(x1, y0));
            }

            if (CutBottomRight)
            {
                p.LineTo(new Vector2(x1, y1 - c));
                p.LineTo(new Vector2(x1 - c, y1));
            }
            else
            {
                p.LineTo(new Vector2(x1, y1));
            }

            if (CutBottomLeft)
            {
                p.LineTo(new Vector2(x0 + c, y1));
                p.LineTo(new Vector2(x0, y1 - c));
            }
            else
            {
                p.LineTo(new Vector2(x0, y1));
            }

            if (CutTopLeft)
                p.LineTo(new Vector2(x0, y0 + c));
            p.ClosePath();

            if (FillColor.a > 0.001f)
            {
                p.fillColor = FillColor;
                p.Fill();
            }

            if (StrokeWidth > 0.05f && StrokeColor.a > 0.001f)
            {
                if (OpenBracketMode)
                {
                    // CP2077 open-bracket floating optical framing (no heavy closed box!)
                    float arm = Mathf.Clamp(Mathf.Min(r.width, r.height) * 0.24f, 12f, 26f);
                    p.strokeColor = StrokeColor;
                    p.lineWidth = StrokeWidth;
                    p.BeginPath();
                    // Top-left L
                    p.MoveTo(new Vector2(x0, y0 + arm));
                    p.LineTo(new Vector2(x0, y0));
                    p.LineTo(new Vector2(x0 + arm * 1.3f, y0));
                    // Top-right chamfer tick
                    if (CutTopRight)
                    {
                        p.MoveTo(new Vector2(x1 - c - arm * 0.8f, y0));
                        p.LineTo(new Vector2(x1 - c, y0));
                        p.LineTo(new Vector2(x1, y0 + c));
                        p.LineTo(new Vector2(x1, y0 + c + arm * 0.6f));
                    }
                    else
                    {
                        p.MoveTo(new Vector2(x1 - arm, y0));
                        p.LineTo(new Vector2(x1, y0));
                        p.LineTo(new Vector2(x1, y0 + arm));
                    }
                    // Bottom-right chamfer bracket
                    if (CutBottomRight)
                    {
                        p.MoveTo(new Vector2(x1, y1 - c - arm * 0.7f));
                        p.LineTo(new Vector2(x1, y1 - c));
                        p.LineTo(new Vector2(x1 - c, y1));
                        p.LineTo(new Vector2(x1 - c - arm * 1.1f, y1));
                    }
                    else
                    {
                        p.MoveTo(new Vector2(x1, y1 - arm));
                        p.LineTo(new Vector2(x1, y1));
                        p.LineTo(new Vector2(x1 - arm, y1));
                    }
                    // Subtle bottom hairline
                    p.MoveTo(new Vector2(CutBottomLeft ? x0 + c : x0, y1));
                    p.LineTo(new Vector2(x0 + r.width * 0.42f, y1));
                    p.Stroke();
                }
                else
                {
                    p.strokeColor = StrokeColor;
                    p.lineWidth = StrokeWidth;
                    p.Stroke();

                    // Subtle CP2077 corner accent ticks
                    if (CornerAccentColor.a > 0.01f)
                    {
                        float tick = Mathf.Clamp(c * 1.15f, 10f, 22f);
                        p.strokeColor = CornerAccentColor;
                        p.lineWidth = StrokeWidth + 0.8f;
                        p.BeginPath();
                        if (CutTopRight)
                        {
                            p.MoveTo(new Vector2(x1 - c - tick, y0));
                            p.LineTo(new Vector2(x1 - c, y0));
                            p.LineTo(new Vector2(x1, y0 + c));
                        }
                        if (CutBottomRight)
                        {
                            p.MoveTo(new Vector2(x1, y1 - c - tick * 0.6f));
                            p.LineTo(new Vector2(x1, y1 - c));
                            p.LineTo(new Vector2(x1 - c, y1));
                        }
                        p.Stroke();
                    }
                }
            }

            if (RailWidth > 0.1f && RailColor.a > 0.001f)
            {
                float topY = CutTopLeft ? y0 + c : y0;
                float botY = CutBottomLeft ? y1 - c : y1;
                p.BeginPath();
                p.MoveTo(new Vector2(x0, topY));
                p.LineTo(new Vector2(x0 + RailWidth, topY));
                p.LineTo(new Vector2(x0 + RailWidth, botY));
                p.LineTo(new Vector2(x0, botY));
                p.ClosePath();
                p.fillColor = RailColor;
                p.Fill();

                // Soft outer crimson/accent glow bleed beside rail
                p.BeginPath();
                p.MoveTo(new Vector2(x0 + RailWidth, topY));
                p.LineTo(new Vector2(x0 + RailWidth + 10f, topY));
                p.LineTo(new Vector2(x0 + RailWidth + 10f, botY));
                p.LineTo(new Vector2(x0 + RailWidth, botY));
                p.ClosePath();
                p.fillColor = new Color(RailColor.r, RailColor.g, RailColor.b, 0.09f);
                p.Fill();
            }
        }
    }

    /// <summary>
    /// Draws Cyberpunk 2077 slanted parallelogram segmented progress/resource bars.
    /// </summary>
    [UxmlElement]
    public partial class SlantedBarElement : VisualElement
    {
        [UxmlAttribute]
        public int SegmentCount { get; set; } = 14;

        [UxmlAttribute]
        public float FillFraction { get; set; } = 1f;

        [UxmlAttribute]
        public Color ActiveColor { get; set; } = new Color(0f, 0.941f, 1f, 1f);

        [UxmlAttribute]
        public Color InactiveColor { get; set; } = new Color(0.141f, 0.165f, 0.227f, 0.85f);

        [UxmlAttribute]
        public float SkewPixels { get; set; } = 4f;

        [UxmlAttribute]
        public float GapPixels { get; set; } = 4f;

        public SlantedBarElement()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += OnGenerateVisualContent;
        }

        public void SetProgress(float fraction, Color activeColor)
        {
            float clamped = Mathf.Clamp01(fraction);
            if (Mathf.Abs(clamped - FillFraction) > 0.002f || activeColor != ActiveColor)
            {
                FillFraction = clamped;
                ActiveColor = activeColor;
                MarkDirtyRepaint();
            }
        }

        private void OnGenerateVisualContent(MeshGenerationContext ctx)
        {
            Rect r = contentRect;
            int count = Mathf.Max(1, SegmentCount);
            if (r.width < 8f || r.height < 3f)
                return;

            float skew = Mathf.Clamp(SkewPixels, 0f, r.height);
            float gap = Mathf.Max(1f, GapPixels);
            float usableW = Mathf.Max(1f, r.width - skew - gap * (count - 1));
            float segW = usableW / count;
            float litExact = Mathf.Clamp01(FillFraction) * count;

            Painter2D p = ctx.painter2D;
            for (int i = 0; i < count; i++)
            {
                float sx = r.x + i * (segW + gap);
                float syTop = r.y;
                float syBot = r.y + r.height;

                bool fullLit = i + 1 <= litExact;
                bool partial = !fullLit && i < litExact;

                p.BeginPath();
                p.MoveTo(new Vector2(sx + skew, syTop));
                p.LineTo(new Vector2(sx + skew + segW, syTop));
                p.LineTo(new Vector2(sx + segW, syBot));
                p.LineTo(new Vector2(sx, syBot));
                p.ClosePath();

                if (fullLit)
                {
                    p.fillColor = ActiveColor;
                }
                else if (partial)
                {
                    float frac = litExact - i;
                    p.fillColor = Color.Lerp(InactiveColor, ActiveColor, Mathf.Clamp01(frac));
                }
                else
                {
                    p.fillColor = InactiveColor;
                }

                p.Fill();
            }
        }
    }

    /// <summary>
    /// Full-screen Painter2D Kiroshi combat visor overlay for 60 Hz reticles, tapes, lock rings,
    /// lead pips, manual guidance circles, hitmarkers, and off-screen arrows.
    /// </summary>
    public class KiroshiVisorElement : VisualElement
    {
        public struct DiamondMarker
        {
            public Vector2 ScreenPos;
            public Vector2 RawPos;
            public float Size;
            public Color Color;
            public bool OnScreen;
            public bool DrawLockBrackets;
            public bool LockedStyle;
            public float HealthFraction;
            public bool ShowHealthBar;
            public bool ShowRangeGauge;
            public bool WeaponInRange;
            public bool WeaponOffBore;
            public float RangeProximity01;
        }

        public struct LineAndCircle
        {
            public bool Active;
            public Vector2 Center;
            public float Radius;
            public Color Color;
            public bool Dashed;
        }

        public struct LeadIndicatorData
        {
            public bool Active;
            public Vector2 TargetPos;
            public Vector2 LeadPos;
            public float InnerRadius;
            public bool Aligned;
            public bool FreeAim;
        }

        public float SpeedKmh;
        public float Throttle01;
        public float AltitudeMeters;
        public bool ShowFlightTapes;

        public bool ShowCenterVisor;
        public bool IsFreeAiming;
        public bool IsInsideDeadzone;
        public float DeadzoneRadiusPx;
        public bool HasNosePos;
        public Vector2 NosePos;
        public bool HasCursorPos;
        public Vector2 CursorPos;

        public bool ShowHitmarker;
        public bool HitmarkerIsKill;
        public float HitmarkerAlpha;
        public float HitmarkerScale = 1f;

        public float LockSpinDegrees;
        public bool LocalRadarJammed;

        // Cyberpunk 2077 Kiroshi diegetic feel & reactive visor state
        public Vector2 ParallaxOffset;
        public float DamageFlash01;
        public float LowHullPulse01;
        public float BoostIntensity01;
        public float JamStatic01;
        public float TimeSec;

        // Phase 6C.3: Light peripheral Kiroshi ability & VFX visor reactions
        public float EmpArcs01;
        public float WarpSnap01;
        public Color WarpSnapColor = new Color(0.369f, 0.965f, 1f, 1f);
        public float ChronoRewind01;
        public float CobraGForce01;
        public float KamikazeOverlay01;
        public float StealthOverlay01;
        public float OverdriveOverlay01;
        public float WeaponKick01;
        public Color WeaponKickColor = new Color(0.369f, 0.965f, 1f, 1f);
        public float BlastGlare01;
        public Color BlastGlareColor = new Color(1f, 0.45f, 0.12f, 1f);
        public float CyberHack01;

        // Phase 5C: Killer & Victim elimination animations
        public float KillBurstProgress01;
        public float KillPulse01;
        public bool DeathFxActive;
        public float DeathElapsedSec;
        public float RebootFlash01;

        public LineAndCircle ManualGuidanceCircle;
        public LeadIndicatorData LeadIndicator;
        public readonly List<DiamondMarker> Diamonds = new List<DiamondMarker>(16);

        private static readonly Color Cyan = new Color(0.369f, 0.965f, 1f, 0.94f);
        private static readonly Color Yellow = new Color(0.988f, 0.933f, 0.035f, 0.96f);
        private static readonly Color Crimson = new Color(1f, 0.231f, 0.361f, 0.96f);
        private static readonly Color Teal = new Color(0.078f, 0.902f, 0.824f, 0.92f);

        public KiroshiVisorElement()
        {
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0;
            style.top = 0;
            style.right = 0;
            style.bottom = 0;
            generateVisualContent += OnGenerateVisualContent;
        }

        private void OnGenerateVisualContent(MeshGenerationContext ctx)
        {
            Rect r = contentRect;
            if (r.width < 10f || r.height < 10f)
                return;

            Painter2D p = ctx.painter2D;
            p.lineCap = LineCap.Butt;
            p.lineJoin = LineJoin.Miter;

            Vector2 center = new Vector2(r.width * 0.5f, r.height * 0.5f);

            if (ShowFlightTapes)
            {
                DrawKiroshiOpticsFrame(p, r);
                DrawReactiveVisorFx(p, r, center);
                DrawFlightTapes(p, center + ParallaxOffset * 0.45f, r);
            }

            if (ShowCenterVisor)
                DrawAimReticles(p, center);

            if (ManualGuidanceCircle.Active)
                DrawCircle(p, ManualGuidanceCircle.Center, ManualGuidanceCircle.Radius, ManualGuidanceCircle.Color, 1.8f, ManualGuidanceCircle.Dashed, 36);

            if (LeadIndicator.Active)
                DrawLeadIndicator(p);

            for (int i = 0; i < Diamonds.Count; i++)
                DrawDiamondMarker(p, Diamonds[i], center);

            if (KillBurstProgress01 > 0.001f || KillPulse01 > 0.001f)
                DrawKillBurstFx(p, r, center);

            if (DeathFxActive)
                DrawDeathFlatlineFx(p, r, center);

            if (RebootFlash01 > 0.005f)
                DrawRebootFlashFx(p, r);
        }

        private void DrawKiroshiOpticsFrame(Painter2D p, Rect r)
        {
            // Subtle curved/angled Kiroshi perimeter corner ticks that sway slightly with flight parallax
            Vector2 off = ParallaxOffset * 0.35f;
            float m = 16f;
            float leg = 32f;
            Color frameCol = LowHullPulse01 > 0.05f
                ? Color.Lerp(new Color(Crimson.r, Crimson.g, Crimson.b, 0.22f), new Color(Crimson.r, Crimson.g, Crimson.b, 0.52f), LowHullPulse01)
                : new Color(Crimson.r, Crimson.g, Crimson.b, 0.26f);

            p.strokeColor = frameCol;
            p.lineWidth = 1.4f;
            p.BeginPath();
            // Top-left
            p.MoveTo(new Vector2(m, m + leg) + off);
            p.LineTo(new Vector2(m, m) + off);
            p.LineTo(new Vector2(m + leg + 18f, m) + off);
            // Top-right
            p.MoveTo(new Vector2(r.width - m - leg - 18f, m) + off);
            p.LineTo(new Vector2(r.width - m, m) + off);
            p.LineTo(new Vector2(r.width - m, m + leg) + off);
            // Bottom-left
            p.MoveTo(new Vector2(m, r.height - m - leg) + off);
            p.LineTo(new Vector2(m, r.height - m) + off);
            p.LineTo(new Vector2(m + leg + 18f, r.height - m) + off);
            // Bottom-right
            p.MoveTo(new Vector2(r.width - m - leg - 18f, r.height - m) + off);
            p.LineTo(new Vector2(r.width - m, r.height - m) + off);
            p.LineTo(new Vector2(r.width - m, r.height - m - leg) + off);
            p.Stroke();

            // Subtle upper horizon compass ticks centered at top
            float topY = 12f + off.y * 0.5f;
            float cx = r.width * 0.5f + off.x * 0.6f;
            p.strokeColor = new Color(Cyan.r, Cyan.g, Cyan.b, 0.22f);
            p.lineWidth = 1f;
            p.BeginPath();
            p.MoveTo(new Vector2(cx - 140f, topY));
            p.LineTo(new Vector2(cx + 140f, topY));
            for (int i = -6; i <= 6; i++)
            {
                float tx = cx + i * 22f;
                float th = (i == 0) ? 7f : (i % 3 == 0 ? 5f : 3f);
                p.MoveTo(new Vector2(tx, topY));
                p.LineTo(new Vector2(tx, topY + th));
            }
            p.Stroke();
        }

        private void DrawReactiveVisorFx(Painter2D p, Rect r, Vector2 center)
        {
            // 1. Peripheral boost speed streaks when thrust/afterburner/overdrive is active
            if (BoostIntensity01 > 0.04f)
            {
                float a = BoostIntensity01 * 0.34f;
                p.strokeColor = new Color(Cyan.r, Cyan.g, Cyan.b, a);
                p.lineWidth = 1.4f;
                p.BeginPath();
                int count = 10;
                for (int i = 0; i < count; i++)
                {
                    float phase = ((TimeSec * 3.8f + i * 0.37f) % 1f);
                    float y = r.height * (0.14f + (i / (float)(count - 1)) * 0.72f);
                    float len = Mathf.Lerp(18f, 64f, BoostIntensity01) * (0.55f + 0.45f * phase);
                    float inset = phase * 26f;
                    // Left edge streak
                    p.MoveTo(new Vector2(inset, y));
                    p.LineTo(new Vector2(inset + len, y + (y - center.y) * 0.04f));
                    // Right edge streak
                    p.MoveTo(new Vector2(r.width - inset, y));
                    p.LineTo(new Vector2(r.width - inset - len, y + (y - center.y) * 0.04f));
                }
                p.Stroke();
            }

            // 2. Low-hull critical crimson edge vignette pulse
            float edgeRed = Mathf.Max(DamageFlash01 * 0.9f, LowHullPulse01 * 0.48f);
            if (edgeRed > 0.02f)
            {
                float band = Mathf.Lerp(10f, 34f, edgeRed);
                Color wash = new Color(Crimson.r, Crimson.g, Crimson.b, edgeRed * 0.32f);
                p.fillColor = wash;
                // Left & right crimson retinal flash bars
                p.BeginPath();
                p.MoveTo(new Vector2(0f, 0f)); p.LineTo(new Vector2(band, 0f)); p.LineTo(new Vector2(band * 0.35f, r.height)); p.LineTo(new Vector2(0f, r.height)); p.ClosePath();
                p.Fill();
                p.BeginPath();
                p.MoveTo(new Vector2(r.width, 0f)); p.LineTo(new Vector2(r.width - band, 0f)); p.LineTo(new Vector2(r.width - band * 0.35f, r.height)); p.LineTo(new Vector2(r.width, r.height)); p.ClosePath();
                p.Fill();
                // Top & bottom thin crimson edge
                p.BeginPath();
                p.MoveTo(new Vector2(0f, 0f)); p.LineTo(new Vector2(r.width, 0f)); p.LineTo(new Vector2(r.width, band * 0.4f)); p.LineTo(new Vector2(0f, band * 0.4f)); p.ClosePath();
                p.Fill();
                p.BeginPath();
                p.MoveTo(new Vector2(0f, r.height - band * 0.4f)); p.LineTo(new Vector2(r.width, r.height - band * 0.4f)); p.LineTo(new Vector2(r.width, r.height)); p.LineTo(new Vector2(0f, r.height)); p.ClosePath();
                p.Fill();
            }

            // 3. Chromatic horizontal optical glitch tears on damage impact or radar jamming/EMP
            float glitch = Mathf.Max(DamageFlash01, JamStatic01 * 0.7f);
            if (glitch > 0.05f)
            {
                int bars = glitch > 0.45f ? 5 : 2;
                for (int i = 0; i < bars; i++)
                {
                    float seed = Mathf.Sin(TimeSec * 47.3f + i * 19.1f) * 0.5f + 0.5f;
                    float y = r.height * (0.08f + seed * 0.84f);
                    float h = 1.5f + (i % 3) * 1.8f;
                    float shift = Mathf.Cos(TimeSec * 61f + i * 11f) * 14f * glitch;
                    // Crimson split line
                    p.fillColor = new Color(Crimson.r, Crimson.g, Crimson.b, glitch * 0.28f);
                    p.BeginPath();
                    p.MoveTo(new Vector2(Mathf.Max(0f, shift), y));
                    p.LineTo(new Vector2(r.width, y));
                    p.LineTo(new Vector2(r.width, y + h));
                    p.LineTo(new Vector2(Mathf.Max(0f, shift), y + h));
                    p.ClosePath();
                    p.Fill();
                    // Offset ice-cyan chromatic fringe
                    p.fillColor = new Color(Cyan.r, Cyan.g, Cyan.b, glitch * 0.22f);
                    p.BeginPath();
                    p.MoveTo(new Vector2(0f, y + h));
                    p.LineTo(new Vector2(r.width - Mathf.Abs(shift), y + h));
                    p.LineTo(new Vector2(r.width - Mathf.Abs(shift), y + h + 1.5f));
                    p.LineTo(new Vector2(0f, y + h + 1.5f));
                    p.ClosePath();
                    p.Fill();
                }
            }

            // 4. Phase 6C.3: Light Peripheral Ability & VFX Visor Reactions (keeps center aim 100% clear!)

            // 4a. EMP Nova / Shock Impact: crackling cyan-violet electric arcs crawling along the 4 visor corners
            if (EmpArcs01 > 0.03f)
            {
                float a = EmpArcs01 * 0.72f;
                Vector2[] corners = { Vector2.zero, new Vector2(r.width, 0f), new Vector2(0f, r.height), new Vector2(r.width, r.height) };
                Vector2[] inwardX = { Vector2.right, Vector2.left, Vector2.right, Vector2.left };
                Vector2[] inwardY = { Vector2.down, Vector2.down, Vector2.up, Vector2.up };
                for (int c = 0; c < 4; c++)
                {
                    p.strokeColor = (c % 2 == 0) ? new Color(Cyan.r, Cyan.g, Cyan.b, a) : new Color(0.55f, 0.42f, 1f, a * 0.9f);
                    p.lineWidth = 1.6f;
                    p.BeginPath();
                    Vector2 cur = corners[c] + inwardX[c] * 8f + inwardY[c] * 8f;
                    p.MoveTo(cur);
                    float arcReach = Mathf.Lerp(55f, 155f, EmpArcs01);
                    for (int s = 1; s <= 5; s++)
                    {
                        float f = s / 5f;
                        float j1 = Mathf.Sin(TimeSec * 52f + c * 9.3f + s * 4.7f) * 14f * EmpArcs01;
                        float j2 = Mathf.Cos(TimeSec * 44f + c * 5.1f + s * 6.3f) * 12f * EmpArcs01;
                        Vector2 dir = (s % 2 == 0) ? inwardX[c] : (inwardX[c] * 0.65f + inwardY[c] * 0.65f);
                        cur = corners[c] + dir * (arcReach * f) + new Vector2(j1, j2);
                        p.LineTo(cur);
                    }
                    p.Stroke();
                }
            }

            // 4b. Phase Blink & Spatial Switch: quick radial corner warp-snap lines + subtle edge flash
            if (WarpSnap01 > 0.03f)
            {
                float a = WarpSnap01 * 0.58f;
                p.strokeColor = new Color(WarpSnapColor.r, WarpSnapColor.g, WarpSnapColor.b, a);
                p.lineWidth = 1.8f;
                p.BeginPath();
                int rays = 14;
                for (int i = 0; i < rays; i++)
                {
                    float ang = (i / (float)rays) * Mathf.PI * 2f;
                    Vector2 d = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                    float outerR = Mathf.Max(r.width, r.height) * 0.56f;
                    float innerR = outerR - Mathf.Lerp(40f, 175f, WarpSnap01);
                    p.MoveTo(center + d * outerR);
                    p.LineTo(center + d * innerR);
                }
                p.Stroke();
            }

            // 4c. Temporal Anchor Rewind: golden-cyan upward chrono scan-band sweep
            if (ChronoRewind01 > 0.03f)
            {
                float sweepY = r.height * ChronoRewind01;
                p.fillColor = new Color(Yellow.r, Yellow.g, Yellow.b, ChronoRewind01 * 0.16f);
                p.BeginPath();
                p.MoveTo(new Vector2(0f, sweepY - 12f)); p.LineTo(new Vector2(r.width, sweepY - 12f));
                p.LineTo(new Vector2(r.width, sweepY + 12f)); p.LineTo(new Vector2(0f, sweepY + 12f));
                p.ClosePath();
                p.Fill();
                p.strokeColor = new Color(Cyan.r, Cyan.g, Cyan.b, ChronoRewind01 * 0.65f);
                p.lineWidth = 2f;
                p.BeginPath();
                p.MoveTo(new Vector2(0f, sweepY)); p.LineTo(new Vector2(r.width, sweepY));
                p.Stroke();
            }

            // 4d. Cobra Turn: peripheral high-G inward compression brackets
            if (CobraGForce01 > 0.03f)
            {
                float inset = Mathf.Lerp(16f, 68f, CobraGForce01);
                float a = CobraGForce01 * 0.52f;
                p.strokeColor = new Color(Cyan.r, Cyan.g, Cyan.b, a);
                p.lineWidth = 2.2f;
                p.BeginPath();
                // Left inward chevron bracket
                p.MoveTo(new Vector2(inset - 12f, center.y - 95f));
                p.LineTo(new Vector2(inset + 14f, center.y));
                p.LineTo(new Vector2(inset - 12f, center.y + 95f));
                // Right inward chevron bracket
                p.MoveTo(new Vector2(r.width - inset + 12f, center.y - 95f));
                p.LineTo(new Vector2(r.width - inset - 14f, center.y));
                p.LineTo(new Vector2(r.width - inset + 12f, center.y + 95f));
                p.Stroke();
            }

            // 4e. Kamikaze Overdrive (continuous): pulsing fiery amber-orange side chevron warning ticks
            if (KamikazeOverlay01 > 0.03f)
            {
                float pulse = 0.65f + 0.35f * Mathf.Sin(TimeSec * 14f);
                float a = KamikazeOverlay01 * pulse * 0.48f;
                p.strokeColor = new Color(1f, 0.45f, 0.08f, a);
                p.lineWidth = 2.0f;
                p.BeginPath();
                for (int i = 0; i < 6; i++)
                {
                    float y = r.height * (0.20f + i * 0.12f);
                    float xShift = ((TimeSec * 3.5f + i * 0.25f) % 1f) * 14f;
                    p.MoveTo(new Vector2(10f + xShift, y - 9f)); p.LineTo(new Vector2(20f + xShift, y)); p.LineTo(new Vector2(10f + xShift, y + 9f));
                    p.MoveTo(new Vector2(r.width - 10f - xShift, y - 9f)); p.LineTo(new Vector2(r.width - 20f - xShift, y)); p.LineTo(new Vector2(r.width - 10f - xShift, y + 9f));
                }
                p.Stroke();
            }

            // 4f. Stealth Cloak (continuous): delicate neutral silver-glass optical perimeter rim (no blue tint)
            if (StealthOverlay01 > 0.03f)
            {
                float a = StealthOverlay01 * (0.22f + 0.06f * Mathf.Sin(TimeSec * 5f));
                p.strokeColor = new Color(0.92f, 0.95f, 0.98f, a);
                p.lineWidth = 2.0f;
                p.BeginPath();
                p.MoveTo(new Vector2(8f, 8f)); p.LineTo(new Vector2(r.width - 8f, 8f));
                p.LineTo(new Vector2(r.width - 8f, r.height - 8f)); p.LineTo(new Vector2(8f, r.height - 8f));
                p.ClosePath();
                p.Stroke();
            }

            // 4g. Overdrive Ultimate (continuous): violet-cyan peripheral energy streaks
            if (OverdriveOverlay01 > 0.03f)
            {
                float a = OverdriveOverlay01 * 0.36f;
                p.strokeColor = new Color(0.75f, 0.34f, 1f, a);
                p.lineWidth = 1.6f;
                p.BeginPath();
                for (int i = 0; i < 8; i++)
                {
                    float ph = ((TimeSec * 4.5f + i * 0.31f) % 1f);
                    float y = r.height * (0.12f + i * 0.11f);
                    float len = 28f + ph * 46f;
                    p.MoveTo(new Vector2(ph * 18f, y)); p.LineTo(new Vector2(ph * 18f + len, y));
                    p.MoveTo(new Vector2(r.width - ph * 18f, y)); p.LineTo(new Vector2(r.width - ph * 18f - len, y));
                }
                p.Stroke();
            }

            // 4h. Railgun / Missile Firing Kick: crisp subtle reticle pulse + tiny weapon-colored corner ticks
            if (WeaponKick01 > 0.03f)
            {
                float a = WeaponKick01 * 0.55f;
                Vector2 aim = (!IsFreeAiming && HasNosePos) ? NosePos : center;
                float kr = Mathf.Lerp(16f, 34f, 1f - WeaponKick01);
                p.strokeColor = new Color(WeaponKickColor.r, WeaponKickColor.g, WeaponKickColor.b, a);
                p.lineWidth = 1.6f;
                p.BeginPath();
                p.MoveTo(aim + new Vector2(-kr, -4f)); p.LineTo(aim + new Vector2(-kr - 8f, -4f));
                p.MoveTo(aim + new Vector2( kr, -4f)); p.LineTo(aim + new Vector2( kr + 8f, -4f));
                p.MoveTo(aim + new Vector2(-kr,  4f)); p.LineTo(aim + new Vector2(-kr - 8f,  4f));
                p.MoveTo(aim + new Vector2( kr,  4f)); p.LineTo(aim + new Vector2( kr + 8f,  4f));
                p.Stroke();
            }

            // 4i. Nearby Explosion Concussion Glare + Hacking Drone Breach Pulse
            if (BlastGlare01 > 0.03f)
            {
                float edge = Mathf.Lerp(8f, 26f, BlastGlare01);
                p.fillColor = new Color(BlastGlareColor.r, BlastGlareColor.g, BlastGlareColor.b, BlastGlare01 * 0.22f);
                p.BeginPath();
                p.MoveTo(Vector2.zero); p.LineTo(new Vector2(r.width, 0f)); p.LineTo(new Vector2(r.width, edge)); p.LineTo(new Vector2(0f, edge)); p.ClosePath();
                p.Fill();
                p.BeginPath();
                p.MoveTo(new Vector2(0f, r.height - edge)); p.LineTo(new Vector2(r.width, r.height - edge)); p.LineTo(new Vector2(r.width, r.height)); p.LineTo(new Vector2(0f, r.height)); p.ClosePath();
                p.Fill();
            }

            if (CyberHack01 > 0.03f)
            {
                float a = CyberHack01 * 0.45f;
                p.strokeColor = new Color(0.95f, 0.24f, 1f, a);
                p.lineWidth = 1.5f;
                p.BeginPath();
                for (int i = 0; i < 4; i++)
                {
                    float y = r.height * (0.16f + ((TimeSec * 1.9f + i * 0.23f) % 0.68f));
                    p.MoveTo(new Vector2(18f, y)); p.LineTo(new Vector2(96f, y));
                    p.MoveTo(new Vector2(r.width - 96f, y)); p.LineTo(new Vector2(r.width - 18f, y));
                }
                p.Stroke();
            }
        }

        private void DrawKillBurstFx(Painter2D p, Rect r, Vector2 center)
        {
            Vector2 origin = (!IsFreeAiming && HasNosePos) ? NosePos : center;

            // 1. Expanding crimson + acid-yellow X-slash & shattering lock diamond
            if (KillBurstProgress01 > 0.001f && KillBurstProgress01 < 1f)
            {
                float t = Mathf.Clamp01(KillBurstProgress01);
                float ease = 1f - Mathf.Pow(1f - t, 3f);
                float fade = t < 0.2f ? (t / 0.2f) : (1f - (t - 0.2f) / 0.8f);
                fade = Mathf.Clamp01(fade);

                // Inner punchy acid-yellow X
                float innerStart = Mathf.Lerp(5f, 14f, ease);
                float innerEnd = Mathf.Lerp(18f, 36f, ease);
                p.strokeColor = new Color(Yellow.r, Yellow.g, Yellow.b, fade * 0.96f);
                p.lineWidth = Mathf.Lerp(3.2f, 1.4f, ease);
                p.BeginPath();
                p.MoveTo(origin + new Vector2(-innerStart, -innerStart)); p.LineTo(origin + new Vector2(-innerEnd, -innerEnd));
                p.MoveTo(origin + new Vector2(innerStart, -innerStart)); p.LineTo(origin + new Vector2(innerEnd, -innerEnd));
                p.MoveTo(origin + new Vector2(-innerStart, innerStart)); p.LineTo(origin + new Vector2(-innerEnd, innerEnd));
                p.MoveTo(origin + new Vector2(innerStart, innerStart)); p.LineTo(origin + new Vector2(innerEnd, innerEnd));
                p.Stroke();

                // Outer crimson slash echoes
                float outerStart = innerStart + 4f;
                float outerEnd = innerEnd + 11f;
                p.strokeColor = new Color(Crimson.r, Crimson.g, Crimson.b, fade * 0.92f);
                p.lineWidth = Mathf.Lerp(2.4f, 1f, ease);
                p.BeginPath();
                p.MoveTo(origin + new Vector2(-outerStart, -outerStart)); p.LineTo(origin + new Vector2(-outerEnd, -outerEnd));
                p.MoveTo(origin + new Vector2(outerStart, -outerStart)); p.LineTo(origin + new Vector2(outerEnd, -outerEnd));
                p.MoveTo(origin + new Vector2(-outerStart, outerStart)); p.LineTo(origin + new Vector2(-outerEnd, outerEnd));
                p.MoveTo(origin + new Vector2(outerStart, outerStart)); p.LineTo(origin + new Vector2(outerEnd, outerEnd));
                p.Stroke();

                // 4 shattering diamond corners expanding outward
                float dRadius = Mathf.Lerp(16f, 54f, ease);
                float arm = Mathf.Lerp(10f, 5f, ease);
                p.strokeColor = new Color(Cyan.r, Cyan.g, Cyan.b, fade * 0.85f);
                p.lineWidth = 1.6f;
                p.BeginPath();
                // Top corner
                p.MoveTo(origin + new Vector2(-arm, -dRadius + arm));
                p.LineTo(origin + new Vector2(0f, -dRadius));
                p.LineTo(origin + new Vector2(arm, -dRadius + arm));
                // Right corner
                p.MoveTo(origin + new Vector2(dRadius - arm, -arm));
                p.LineTo(origin + new Vector2(dRadius, 0f));
                p.LineTo(origin + new Vector2(dRadius - arm, arm));
                // Bottom corner
                p.MoveTo(origin + new Vector2(-arm, dRadius - arm));
                p.LineTo(origin + new Vector2(0f, dRadius));
                p.LineTo(origin + new Vector2(arm, dRadius - arm));
                // Left corner
                p.MoveTo(origin + new Vector2(-dRadius + arm, -arm));
                p.LineTo(origin + new Vector2(-dRadius, 0f));
                p.LineTo(origin + new Vector2(-dRadius + arm, arm));
                p.Stroke();
            }

            // 2. Brief crimson + cyan optical edge pulse on kill confirm
            if (KillPulse01 > 0.01f)
            {
                float band = Mathf.Lerp(6f, 22f, KillPulse01);
                p.fillColor = new Color(Crimson.r, Crimson.g, Crimson.b, KillPulse01 * 0.24f);
                p.BeginPath();
                p.MoveTo(new Vector2(0f, 0f)); p.LineTo(new Vector2(r.width, 0f)); p.LineTo(new Vector2(r.width, band)); p.LineTo(new Vector2(0f, band)); p.ClosePath();
                p.Fill();

                p.fillColor = new Color(Cyan.r, Cyan.g, Cyan.b, KillPulse01 * 0.22f);
                p.BeginPath();
                p.MoveTo(new Vector2(0f, r.height - band)); p.LineTo(new Vector2(r.width, r.height - band)); p.LineTo(new Vector2(r.width, r.height)); p.LineTo(new Vector2(0f, r.height)); p.ClosePath();
                p.Fill();
            }
        }

        private void DrawDeathFlatlineFx(Painter2D p, Rect r, Vector2 center)
        {
            float t = Mathf.Max(0f, DeathElapsedSec);
            float intro = Mathf.Clamp01(t / 0.22f);
            float shatter01 = Mathf.Clamp01(1f - t / 0.55f);

            // 1. Dark crimson-noir optical shutdown wash
            p.fillColor = new Color(0.08f, 0.015f, 0.035f, Mathf.Lerp(0.18f, 0.52f, intro));
            p.BeginPath();
            p.MoveTo(new Vector2(0f, 0f)); p.LineTo(new Vector2(r.width, 0f)); p.LineTo(new Vector2(r.width, r.height)); p.LineTo(new Vector2(0f, r.height)); p.ClosePath();
            p.Fill();

            // 2. Fine horizontal CRT shutdown scanlines
            p.strokeColor = new Color(Crimson.r, Crimson.g, Crimson.b, 0.075f * intro);
            p.lineWidth = 1f;
            p.BeginPath();
            for (float y = 3f; y < r.height; y += 5f)
            {
                p.MoveTo(new Vector2(0f, y));
                p.LineTo(new Vector2(r.width, y));
            }
            p.Stroke();

            // 3. Initial 0.55s impact shatter ring + heavy chromatic glitch bars
            if (shatter01 > 0.01f)
            {
                float ease = 1f - Mathf.Pow(shatter01, 2f);
                float ringR = Mathf.Lerp(24f, Mathf.Min(r.width, r.height) * 0.42f, ease);
                p.strokeColor = new Color(Crimson.r, Crimson.g, Crimson.b, shatter01 * 0.85f);
                p.lineWidth = Mathf.Lerp(4f, 1.5f, ease);
                p.BeginPath();
                p.MoveTo(center + new Vector2(0f, -ringR));
                p.LineTo(center + new Vector2(ringR, 0f));
                p.LineTo(center + new Vector2(0f, ringR));
                p.LineTo(center + new Vector2(-ringR, 0f));
                p.ClosePath();
                p.Stroke();

                // Heavy RGB tear bars
                for (int i = 0; i < 8; i++)
                {
                    float seed = Mathf.Sin(t * 73f + i * 17.3f) * 0.5f + 0.5f;
                    float y = r.height * (0.06f + seed * 0.88f);
                    float h = 2f + (i % 4) * 2.5f;
                    float xShift = Mathf.Cos(t * 90f + i * 9f) * 32f * shatter01;
                    p.fillColor = new Color(Crimson.r, Crimson.g, Crimson.b, shatter01 * 0.42f);
                    p.BeginPath();
                    p.MoveTo(new Vector2(Mathf.Max(0f, xShift), y));
                    p.LineTo(new Vector2(r.width, y));
                    p.LineTo(new Vector2(r.width, y + h));
                    p.LineTo(new Vector2(Mathf.Max(0f, xShift), y + h));
                    p.ClosePath();
                    p.Fill();

                    p.fillColor = new Color(Cyan.r, Cyan.g, Cyan.b, shatter01 * 0.30f);
                    p.BeginPath();
                    p.MoveTo(new Vector2(0f, y + h));
                    p.LineTo(new Vector2(r.width - Mathf.Abs(xShift), y + h));
                    p.LineTo(new Vector2(r.width - Mathf.Abs(xShift), y + h + 2f));
                    p.LineTo(new Vector2(0f, y + h + 2f));
                    p.ClosePath();
                    p.Fill();
                }
            }

            // 4. Animated ECG Flatline Trace above Respawn modal
            float ecgW = Mathf.Min(640f, r.width * 0.52f);
            float ecgX0 = center.x - ecgW * 0.5f;
            float ecgY = r.height * 0.22f;
            float progress = Mathf.Clamp01(t / 1.1f);
            int samples = 64;
            int activeSamples = Mathf.Max(2, Mathf.RoundToInt(samples * progress));

            p.strokeColor = new Color(Crimson.r, Crimson.g, Crimson.b, 0.92f);
            p.lineWidth = 2.2f;
            p.BeginPath();
            Vector2 lastPt = new Vector2(ecgX0, ecgY);
            for (int i = 0; i < activeSamples; i++)
            {
                float u = i / (float)(samples - 1);
                float x = ecgX0 + u * ecgW;
                // Two fading heartbeat spikes on the left, then dead flatline to the right
                float spike = 0f;
                if (u > 0.12f && u < 0.22f)
                {
                    float lu = (u - 0.12f) / 0.10f;
                    spike = lu < 0.35f ? Mathf.Lerp(0f, -26f, lu / 0.35f)
                        : (lu < 0.65f ? Mathf.Lerp(-26f, 16f, (lu - 0.35f) / 0.30f) : Mathf.Lerp(16f, 0f, (lu - 0.65f) / 0.35f));
                }
                else if (u > 0.28f && u < 0.36f)
                {
                    float lu = (u - 0.28f) / 0.08f;
                    spike = lu < 0.4f ? Mathf.Lerp(0f, -12f, lu / 0.4f) : Mathf.Lerp(-12f, 0f, (lu - 0.4f) / 0.6f);
                }
                Vector2 pt = new Vector2(x, ecgY + spike);
                if (i == 0) p.MoveTo(pt); else p.LineTo(pt);
                lastPt = pt;
            }
            p.Stroke();

            // Glowing pulse dot at flatline trace head
            p.fillColor = new Color(1f, 0.92f, 0.94f, 0.96f);
            p.BeginPath();
            p.MoveTo(lastPt + new Vector2(0f, -4f));
            p.LineTo(lastPt + new Vector2(4f, 0f));
            p.LineTo(lastPt + new Vector2(0f, 4f));
            p.LineTo(lastPt + new Vector2(-4f, 0f));
            p.ClosePath();
            p.Fill();
        }

        private void DrawRebootFlashFx(Painter2D p, Rect r)
        {
            float sweepY = Mathf.Lerp(r.height, 0f, RebootFlash01);
            p.fillColor = new Color(Cyan.r, Cyan.g, Cyan.b, RebootFlash01 * 0.20f);
            p.BeginPath();
            p.MoveTo(new Vector2(0f, 0f)); p.LineTo(new Vector2(r.width, 0f)); p.LineTo(new Vector2(r.width, r.height)); p.LineTo(new Vector2(0f, r.height)); p.ClosePath();
            p.Fill();

            p.strokeColor = new Color(Cyan.r, Cyan.g, Cyan.b, RebootFlash01 * 0.95f);
            p.lineWidth = 3f;
            p.BeginPath();
            p.MoveTo(new Vector2(0f, sweepY));
            p.LineTo(new Vector2(r.width, sweepY));
            p.Stroke();
        }

        private void DrawFlightTapes(Painter2D p, Vector2 center, Rect r)
        {
            float tapeOffsetX = Mathf.Min(290f, r.width * 0.19f);
            float halfH = 100f;
            float leftX = center.x - tapeOffsetX;
            float rightX = center.x + tapeOffsetX;

            // Left Airspeed / Throttle rail
            p.strokeColor = new Color(Cyan.r, Cyan.g, Cyan.b, 0.42f);
            p.lineWidth = 1.2f;
            p.BeginPath();
            p.MoveTo(new Vector2(leftX, center.y - halfH));
            p.LineTo(new Vector2(leftX, center.y + halfH));
            for (int i = -4; i <= 4; i++)
            {
                float ty = center.y + i * 24f;
                float len = i == 0 ? 14f : 7f;
                p.MoveTo(new Vector2(leftX - len, ty));
                p.LineTo(new Vector2(leftX, ty));
            }
            p.Stroke();

            // Throttle indicator pip along left rail
            float thrY = Mathf.Lerp(center.y + halfH, center.y - halfH, Mathf.Clamp01(Throttle01));
            p.BeginPath();
            p.MoveTo(new Vector2(leftX + 4f, thrY));
            p.LineTo(new Vector2(leftX + 13f, thrY - 5f));
            p.LineTo(new Vector2(leftX + 13f, thrY + 5f));
            p.ClosePath();
            p.fillColor = Yellow;
            p.Fill();

            // Right Altitude rail
            p.strokeColor = new Color(Cyan.r, Cyan.g, Cyan.b, 0.42f);
            p.lineWidth = 1.2f;
            p.BeginPath();
            p.MoveTo(new Vector2(rightX, center.y - halfH));
            p.LineTo(new Vector2(rightX, center.y + halfH));
            for (int i = -4; i <= 4; i++)
            {
                float ty = center.y + i * 24f;
                float len = i == 0 ? 14f : 7f;
                p.MoveTo(new Vector2(rightX, ty));
                p.LineTo(new Vector2(rightX + len, ty));
            }
            p.Stroke();

            p.BeginPath();
            p.MoveTo(new Vector2(rightX - 4f, center.y));
            p.LineTo(new Vector2(rightX - 13f, center.y - 5f));
            p.LineTo(new Vector2(rightX - 13f, center.y + 5f));
            p.ClosePath();
            p.fillColor = Cyan;
            p.Fill();
        }

        private void DrawAimReticles(Painter2D p, Vector2 center)
        {
            if (IsFreeAiming)
            {
                DrawCrosshair(p, center, 16f, Cyan, 2f);
                DrawCircle(p, center, 24f, Cyan, 1.8f, false, 32);
                DrawCircle(p, center, 38f, new Color(Yellow.r, Yellow.g, Yellow.b, 0.55f), 1.2f, true, 24);
                return;
            }

            if (DeadzoneRadiusPx > 2f)
            {
                Color dzCol = IsInsideDeadzone
                    ? new Color(0.18f, 0.9f, 0.62f, 0.36f)
                    : new Color(Cyan.r, Cyan.g, Cyan.b, 0.2f);
                DrawCircle(p, center, DeadzoneRadiusPx, dzCol, 1.2f, true, 32);
            }

            if (HasNosePos)
            {
                DrawCrosshair(p, NosePos, 10f, Teal, 1.8f);
                if (ShowHitmarker)
                    DrawHitmarker(p, NosePos);
            }

            if (HasCursorPos)
            {
                if (HasNosePos && Vector2.Distance(NosePos, CursorPos) > 10f)
                {
                    p.strokeColor = new Color(Cyan.r, Cyan.g, Cyan.b, 0.48f);
                    p.lineWidth = 1.2f;
                    DrawDashedLine(p, NosePos, CursorPos, 6f, 5f);
                }
                DrawCircle(p, CursorPos, 14f, Yellow, 1.6f, false, 24);
            }
        }

        private void DrawHitmarker(Painter2D p, Vector2 pos)
        {
            Color col = HitmarkerIsKill ? Crimson : Yellow;
            col.a = Mathf.Clamp01(HitmarkerAlpha);
            float inner = 4f * HitmarkerScale;
            float outer = 13f * HitmarkerScale;

            p.strokeColor = col;
            p.lineWidth = HitmarkerIsKill ? 2.6f : 2.1f;
            p.BeginPath();
            p.MoveTo(pos + new Vector2(-outer, -outer));
            p.LineTo(pos + new Vector2(-inner, -inner));
            p.MoveTo(pos + new Vector2(outer, -outer));
            p.LineTo(pos + new Vector2(inner, -inner));
            p.MoveTo(pos + new Vector2(-outer, outer));
            p.LineTo(pos + new Vector2(-inner, inner));
            p.MoveTo(pos + new Vector2(outer, outer));
            p.LineTo(pos + new Vector2(inner, inner));
            p.Stroke();
        }

        private void DrawLeadIndicator(Painter2D p)
        {
            Color lineCol = LeadIndicator.FreeAim
                ? new Color(Cyan.r, Cyan.g, Cyan.b, 0.55f)
                : new Color(Yellow.r, Yellow.g, Yellow.b, 0.5f);
            p.strokeColor = lineCol;
            p.lineWidth = 1.4f;
            DrawDashedLine(p, LeadIndicator.TargetPos, LeadIndicator.LeadPos, 5f, 4f);

            Color outerCol = LeadIndicator.Aligned
                ? new Color(0.18f, 0.95f, 0.55f, 0.85f)
                : (LeadIndicator.FreeAim ? Cyan : Yellow);
            Color innerCol = LeadIndicator.Aligned
                ? new Color(0.18f, 0.95f, 0.55f, 1f)
                : (LeadIndicator.FreeAim ? Cyan : Crimson);

            DrawCircle(p, LeadIndicator.LeadPos, 12f, outerCol, 1.4f, false, 20);
            DrawCircle(p, LeadIndicator.LeadPos, Mathf.Max(3f, LeadIndicator.InnerRadius), innerCol, 1.6f, false, 16);

            p.BeginPath();
            p.MoveTo(LeadIndicator.LeadPos + new Vector2(-2f, 0f));
            p.LineTo(LeadIndicator.LeadPos + new Vector2(2f, 0f));
            p.MoveTo(LeadIndicator.LeadPos + new Vector2(0f, -2f));
            p.LineTo(LeadIndicator.LeadPos + new Vector2(0f, 2f));
            p.strokeColor = innerCol;
            p.lineWidth = 1.6f;
            p.Stroke();
        }

        private void DrawDiamondMarker(Painter2D p, DiamondMarker m, Vector2 center)
        {
            float half = m.Size * 0.5f;
            Color darkHalo = new Color(0.03f, 0.02f, 0.06f, 0.92f);

            if (m.OnScreen)
            {
                float strokeW = m.LockedStyle ? 3.2f : 2.5f;

                // Subtle dark translucent fill + crisp outer contrast halo so markers pop on bright day sky and neon towers alike
                p.BeginPath();
                p.MoveTo(m.ScreenPos + new Vector2(0f, -half));
                p.LineTo(m.ScreenPos + new Vector2(half, 0f));
                p.LineTo(m.ScreenPos + new Vector2(0f, half));
                p.LineTo(m.ScreenPos + new Vector2(-half, 0f));
                p.ClosePath();
                p.fillColor = new Color(0.04f, 0.02f, 0.07f, m.LockedStyle ? 0.42f : 0.32f);
                p.Fill();
                p.strokeColor = darkHalo;
                p.lineWidth = strokeW + 3.2f;
                p.Stroke();

                // Bright neon diamond
                p.strokeColor = m.Color;
                p.lineWidth = strokeW;
                p.BeginPath();
                p.MoveTo(m.ScreenPos + new Vector2(0f, -half));
                p.LineTo(m.ScreenPos + new Vector2(half, 0f));
                p.LineTo(m.ScreenPos + new Vector2(0f, half));
                p.LineTo(m.ScreenPos + new Vector2(-half, 0f));
                p.ClosePath();
                p.Stroke();

                // High-contrast center pip + outer vertex ticks for hostile aircraft / clones
                if (m.ShowHealthBar)
                {
                    float tickLen = m.LockedStyle ? 5.5f : 4.5f;
                    p.strokeColor = darkHalo;
                    p.lineWidth = 4.2f;
                    p.BeginPath();
                    p.MoveTo(m.ScreenPos + new Vector2(0f, -half - 1.5f));
                    p.LineTo(m.ScreenPos + new Vector2(0f, -half - 1.5f - tickLen));
                    p.MoveTo(m.ScreenPos + new Vector2(0f, half + 1.5f));
                    p.LineTo(m.ScreenPos + new Vector2(0f, half + 1.5f + tickLen));
                    p.MoveTo(m.ScreenPos + new Vector2(-half - 1.5f, 0f));
                    p.LineTo(m.ScreenPos + new Vector2(-half - 1.5f - tickLen, 0f));
                    p.MoveTo(m.ScreenPos + new Vector2(half + 1.5f, 0f));
                    p.LineTo(m.ScreenPos + new Vector2(half + 1.5f + tickLen, 0f));
                    p.Stroke();

                    p.strokeColor = m.Color;
                    p.lineWidth = 2.0f;
                    p.BeginPath();
                    p.MoveTo(m.ScreenPos + new Vector2(0f, -half - 1.5f));
                    p.LineTo(m.ScreenPos + new Vector2(0f, -half - 1.5f - tickLen));
                    p.MoveTo(m.ScreenPos + new Vector2(0f, half + 1.5f));
                    p.LineTo(m.ScreenPos + new Vector2(0f, half + 1.5f + tickLen));
                    p.MoveTo(m.ScreenPos + new Vector2(-half - 1.5f, 0f));
                    p.LineTo(m.ScreenPos + new Vector2(-half - 1.5f - tickLen, 0f));
                    p.MoveTo(m.ScreenPos + new Vector2(half + 1.5f, 0f));
                    p.LineTo(m.ScreenPos + new Vector2(half + 1.5f + tickLen, 0f));
                    p.Stroke();

                    p.BeginPath();
                    p.Arc(m.ScreenPos, 3.6f, 0f, 360f);
                    p.ClosePath();
                    p.fillColor = darkHalo;
                    p.Fill();

                    p.BeginPath();
                    p.Arc(m.ScreenPos, 2.2f, 0f, 360f);
                    p.ClosePath();
                    p.fillColor = new Color(1f, 0.96f, 0.92f, 0.98f);
                    p.Fill();
                }

                if (m.DrawLockBrackets)
                {
                    float bHalf = half + 10f;
                    float leg = Mathf.Max(8f, bHalf * 0.48f);
                    Color bracketCol = LocalRadarJammed ? Yellow : (m.LockedStyle ? Crimson : m.Color);

                    // Dark contrast halo behind lock brackets
                    p.strokeColor = darkHalo;
                    p.lineWidth = 5.4f;
                    p.BeginPath();
                    p.MoveTo(m.ScreenPos + new Vector2(-bHalf, -bHalf + leg));
                    p.LineTo(m.ScreenPos + new Vector2(-bHalf, -bHalf));
                    p.LineTo(m.ScreenPos + new Vector2(-bHalf + leg, -bHalf));
                    p.MoveTo(m.ScreenPos + new Vector2(bHalf - leg, -bHalf));
                    p.LineTo(m.ScreenPos + new Vector2(bHalf, -bHalf));
                    p.LineTo(m.ScreenPos + new Vector2(bHalf, -bHalf + leg));
                    p.MoveTo(m.ScreenPos + new Vector2(-bHalf, bHalf - leg));
                    p.LineTo(m.ScreenPos + new Vector2(-bHalf, bHalf));
                    p.LineTo(m.ScreenPos + new Vector2(-bHalf + leg, bHalf));
                    p.MoveTo(m.ScreenPos + new Vector2(bHalf - leg, bHalf));
                    p.LineTo(m.ScreenPos + new Vector2(bHalf, bHalf));
                    p.LineTo(m.ScreenPos + new Vector2(bHalf, bHalf - leg));
                    p.Stroke();

                    p.strokeColor = bracketCol;
                    p.lineWidth = 2.8f;
                    p.BeginPath();
                    // Top-left
                    p.MoveTo(m.ScreenPos + new Vector2(-bHalf, -bHalf + leg));
                    p.LineTo(m.ScreenPos + new Vector2(-bHalf, -bHalf));
                    p.LineTo(m.ScreenPos + new Vector2(-bHalf + leg, -bHalf));
                    // Top-right
                    p.MoveTo(m.ScreenPos + new Vector2(bHalf - leg, -bHalf));
                    p.LineTo(m.ScreenPos + new Vector2(bHalf, -bHalf));
                    p.LineTo(m.ScreenPos + new Vector2(bHalf, -bHalf + leg));
                    // Bottom-left
                    p.MoveTo(m.ScreenPos + new Vector2(-bHalf, bHalf - leg));
                    p.LineTo(m.ScreenPos + new Vector2(-bHalf, bHalf));
                    p.LineTo(m.ScreenPos + new Vector2(-bHalf + leg, bHalf));
                    // Bottom-right
                    p.MoveTo(m.ScreenPos + new Vector2(bHalf - leg, bHalf));
                    p.LineTo(m.ScreenPos + new Vector2(bHalf, bHalf));
                    p.LineTo(m.ScreenPos + new Vector2(bHalf, bHalf - leg));
                    p.Stroke();

                    if (m.LockedStyle)
                    {
                        Color readyGreen = new Color(0.18f, 0.96f, 0.65f, 0.98f);
                        Color spinCol = LocalRadarJammed
                            ? Yellow
                            : (m.ShowRangeGauge
                                ? (m.WeaponInRange ? readyGreen : (m.WeaponOffBore ? Yellow : new Color(Crimson.r, Crimson.g, Crimson.b, 0.82f)))
                                : new Color(Cyan.r, Cyan.g, Cyan.b, 0.85f));
                        DrawRotatedBrackets(p, m.ScreenPos, bHalf + 8f, LockSpinDegrees, spinCol);

                        // Vertical lock-range gauge on right side of locked target bracket
                        if (m.ShowRangeGauge && !LocalRadarJammed)
                        {
                            float gx = m.ScreenPos.x + bHalf + 12f;
                            float gyTop = m.ScreenPos.y - bHalf;
                            float gyBot = m.ScreenPos.y + bHalf;
                            float gHeight = gyBot - gyTop;
                            float fill01 = Mathf.Clamp01(m.RangeProximity01);
                            Color gaugeCol = m.WeaponInRange ? readyGreen : (m.WeaponOffBore ? Yellow : new Color(1f, 0.35f, 0.25f, 0.95f));

                            // Track
                            p.BeginPath();
                            p.MoveTo(new Vector2(gx, gyTop));
                            p.LineTo(new Vector2(gx, gyBot));
                            p.strokeColor = new Color(0.05f, 0.06f, 0.1f, 0.92f);
                            p.lineWidth = 5.5f;
                            p.Stroke();

                            // Fill from bottom up (fuller = deeper inside weapon range)
                            if (fill01 > 0.01f)
                            {
                                p.BeginPath();
                                p.MoveTo(new Vector2(gx, gyBot));
                                p.LineTo(new Vector2(gx, gyBot - gHeight * fill01));
                                p.strokeColor = gaugeCol;
                                p.lineWidth = 3.5f;
                                p.Stroke();
                            }

                            // Top/bottom cap ticks
                            p.BeginPath();
                            p.MoveTo(new Vector2(gx - 3.5f, gyTop));
                            p.LineTo(new Vector2(gx + 3.5f, gyTop));
                            p.MoveTo(new Vector2(gx - 3.5f, gyBot));
                            p.LineTo(new Vector2(gx + 3.5f, gyBot));
                            p.strokeColor = gaugeCol;
                            p.lineWidth = 1.8f;
                            p.Stroke();
                        }
                    }
                }

                if (m.ShowHealthBar)
                {
                    float barW = Mathf.Clamp(m.Size * 2.1f, 44f, 68f);
                    float barY = m.ScreenPos.y + half + 9f;
                    float xL = m.ScreenPos.x - barW * 0.5f;
                    p.BeginPath();
                    p.MoveTo(new Vector2(xL - 1.5f, barY));
                    p.LineTo(new Vector2(xL + barW + 1.5f, barY));
                    p.lineWidth = 6.5f;
                    p.strokeColor = darkHalo;
                    p.Stroke();

                    p.BeginPath();
                    p.MoveTo(new Vector2(xL, barY));
                    p.LineTo(new Vector2(xL + barW * Mathf.Clamp01(m.HealthFraction), barY));
                    p.lineWidth = 3.8f;
                    p.strokeColor = m.LockedStyle ? Crimson : m.Color;
                    p.Stroke();
                }
            }
            else
            {
                Vector2 dir = (m.RawPos - center).normalized;
                if (dir.sqrMagnitude < 0.001f)
                    dir = Vector2.down;
                Vector2 perp = new Vector2(-dir.y, dir.x);
                float tip = half * 1.15f;
                float tail = half * 0.85f;
                float wing = half * 0.82f;

                // Bold off-screen chevron with dark high-contrast outline halo
                p.BeginPath();
                p.MoveTo(m.ScreenPos + dir * tip);
                p.LineTo(m.ScreenPos - dir * tail + perp * wing);
                p.LineTo(m.ScreenPos - dir * (tail * 0.32f));
                p.LineTo(m.ScreenPos - dir * tail - perp * wing);
                p.ClosePath();
                p.strokeColor = darkHalo;
                p.lineWidth = 4.4f;
                p.Stroke();
                p.fillColor = m.Color;
                p.Fill();

                // Crisp bright inner core chevron so off-screen hostiles pop against bright sky or city edge
                p.BeginPath();
                p.MoveTo(m.ScreenPos + dir * (tip * 0.55f));
                p.LineTo(m.ScreenPos - dir * (tail * 0.45f) + perp * (wing * 0.42f));
                p.LineTo(m.ScreenPos - dir * (tail * 0.16f));
                p.LineTo(m.ScreenPos - dir * (tail * 0.45f) - perp * (wing * 0.42f));
                p.ClosePath();
                p.fillColor = new Color(1f, 0.96f, 0.92f, 0.82f);
                p.Fill();
            }
        }

        private static void DrawRotatedBrackets(Painter2D p, Vector2 center, float radius, float deg, Color col)
        {
            float rad = deg * Mathf.Deg2Rad;
            Color halo = new Color(0.03f, 0.02f, 0.06f, 0.85f);
            for (int pass = 0; pass < 2; pass++)
            {
                p.strokeColor = pass == 0 ? halo : col;
                p.lineWidth = pass == 0 ? 3.8f : 1.8f;
                for (int i = 0; i < 4; i++)
                {
                    float a0 = rad + i * (Mathf.PI * 0.5f) - 0.30f;
                    float a1 = a0 + 0.60f;
                    p.BeginPath();
                    p.MoveTo(center + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * radius);
                    p.LineTo(center + new Vector2(Mathf.Cos((a0 + a1) * 0.5f), Mathf.Sin((a0 + a1) * 0.5f)) * (radius + 2.5f));
                    p.LineTo(center + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * radius);
                    p.Stroke();
                }
            }
        }

        private static void DrawCrosshair(Painter2D p, Vector2 c, float radius, Color col, float width)
        {
            float gap = Mathf.Max(3f, radius * 0.3f);
            p.strokeColor = col;
            p.lineWidth = width;
            p.BeginPath();
            p.MoveTo(c + new Vector2(-radius, 0f));
            p.LineTo(c + new Vector2(-gap, 0f));
            p.MoveTo(c + new Vector2(gap, 0f));
            p.LineTo(c + new Vector2(radius, 0f));
            p.MoveTo(c + new Vector2(0f, -radius));
            p.LineTo(c + new Vector2(0f, -gap));
            p.MoveTo(c + new Vector2(0f, gap));
            p.LineTo(c + new Vector2(0f, radius));
            p.Stroke();
        }

        private static void DrawCircle(Painter2D p, Vector2 c, float radius, Color col, float width, bool dashed, int segments)
        {
            if (radius < 1f)
                return;

            p.strokeColor = col;
            p.lineWidth = width;
            float step = (Mathf.PI * 2f) / segments;
            if (!dashed)
            {
                p.BeginPath();
                for (int i = 0; i <= segments; i++)
                {
                    float a = i * step;
                    Vector2 pt = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                    if (i == 0) p.MoveTo(pt);
                    else p.LineTo(pt);
                }
                p.Stroke();
            }
            else
            {
                p.BeginPath();
                for (int i = 0; i < segments; i += 2)
                {
                    float a0 = i * step;
                    float a1 = (i + 1) * step;
                    p.MoveTo(c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * radius);
                    p.LineTo(c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * radius);
                }
                p.Stroke();
            }
        }

        private static void DrawDashedLine(Painter2D p, Vector2 a, Vector2 b, float dashLen, float gapLen)
        {
            Vector2 delta = b - a;
            float total = delta.magnitude;
            if (total < 1f)
                return;

            Vector2 dir = delta / total;
            float step = dashLen + gapLen;
            p.BeginPath();
            for (float d = 0f; d < total; d += step)
            {
                float dEnd = Mathf.Min(total, d + dashLen);
                p.MoveTo(a + dir * d);
                p.LineTo(a + dir * dEnd);
            }
            p.Stroke();
        }
    }

    /// <summary>
    /// Authentic Cyberpunk 2077 red-noir atmospheric backdrop with subtle tactical grid,
    /// fine CRT scanlines, crimson corner glow washes, and asymmetric hardware trim rails.
    /// </summary>
    [UxmlElement]
    public partial class CyberBackdropElement : VisualElement
    {
        [UxmlAttribute]
        public float GridSpacing { get; set; } = 64f;

        [UxmlAttribute]
        public float ScanlineOpacity { get; set; } = 0.06f;

        [UxmlAttribute]
        public Color GlowColor { get; set; } = new Color(0.95f, 0.16f, 0.28f, 0.16f);

        public CyberBackdropElement()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += OnGenerateVisualContent;
        }

        private void OnGenerateVisualContent(MeshGenerationContext ctx)
        {
            Rect r = contentRect;
            if (r.width < 16f || r.height < 16f)
                return;

            Painter2D p = ctx.painter2D;

            // 1. Asymmetric CP2077 crimson-noir edge glow slashes (top-left & bottom-right)
            if (GlowColor.a > 0.002f)
            {
                p.fillColor = GlowColor;
                p.BeginPath();
                p.MoveTo(new Vector2(0f, 0f));
                p.LineTo(new Vector2(r.width * 0.44f, 0f));
                p.LineTo(new Vector2(r.width * 0.22f, r.height * 0.48f));
                p.LineTo(new Vector2(0f, r.height * 0.65f));
                p.ClosePath();
                p.Fill();

                p.fillColor = new Color(0.08f, 0.72f, 0.85f, GlowColor.a * 0.55f);
                p.BeginPath();
                p.MoveTo(new Vector2(r.width, r.height));
                p.LineTo(new Vector2(r.width * 0.56f, r.height));
                p.LineTo(new Vector2(r.width * 0.82f, r.height * 0.52f));
                p.LineTo(new Vector2(r.width, r.height * 0.35f));
                p.ClosePath();
                p.Fill();
            }

            // 2. Subtle tactical coordinate grid
            float spacing = Mathf.Max(32f, GridSpacing);
            p.strokeColor = new Color(1f, 0.25f, 0.38f, 0.055f);
            p.lineWidth = 1f;
            p.BeginPath();
            for (float x = spacing; x < r.width; x += spacing)
            {
                p.MoveTo(new Vector2(x, 0f));
                p.LineTo(new Vector2(x, r.height));
            }
            for (float y = spacing; y < r.height; y += spacing)
            {
                p.MoveTo(new Vector2(0f, y));
                p.LineTo(new Vector2(r.width, y));
            }
            p.Stroke();

            // 3. Subtle CRT horizontal scanlines (every 4px)
            if (ScanlineOpacity > 0.002f)
            {
                p.strokeColor = new Color(0f, 0f, 0f, ScanlineOpacity);
                p.lineWidth = 1.2f;
                p.BeginPath();
                for (float y = 2f; y < r.height; y += 4f)
                {
                    p.MoveTo(new Vector2(0f, y));
                    p.LineTo(new Vector2(r.width, y));
                }
                p.Stroke();
            }

            // 4. Diagonal micro-trim lines & corner barcode ticks
            p.strokeColor = new Color(1f, 0.24f, 0.36f, 0.32f);
            p.lineWidth = 1.5f;
            p.BeginPath();
            p.MoveTo(new Vector2(0f, r.height - 26f));
            p.LineTo(new Vector2(210f, r.height - 26f));
            p.LineTo(new Vector2(236f, r.height));
            p.MoveTo(new Vector2(r.width, 84f));
            p.LineTo(new Vector2(r.width - 140f, 84f));
            p.LineTo(new Vector2(r.width - 160f, 64f));
            p.Stroke();

            // Decorative CP2077 barcode bars bottom-left
            p.fillColor = new Color(0.988f, 0.933f, 0.035f, 0.35f);
            float bx = 38f;
            float by = r.height - 18f;
            float[] widths = { 3f, 7f, 2f, 5f, 2f, 9f, 3f, 2f, 6f, 3f };
            for (int i = 0; i < widths.Length; i++)
            {
                p.BeginPath();
                p.MoveTo(new Vector2(bx, by));
                p.LineTo(new Vector2(bx + widths[i], by));
                p.LineTo(new Vector2(bx + widths[i], by + 8f));
                p.LineTo(new Vector2(bx, by + 8f));
                p.ClosePath();
                p.Fill();
                bx += widths[i] + 3f;
            }
        }
    }

    /// <summary>
    /// Crisp Painter2D geometric Cyberpunk iconography for all 19 AirCroft weapons and abilities.
    /// </summary>
    [UxmlElement]
    public partial class AbilityGlyphElement : VisualElement
    {
        private string _abilityId = string.Empty;
        private Color _glyphColor = new Color(0.369f, 0.965f, 1f, 1f);

        [UxmlAttribute]
        public string AbilityId
        {
            get => _abilityId;
            set
            {
                if (_abilityId != value)
                {
                    _abilityId = value ?? string.Empty;
                    MarkDirtyRepaint();
                }
            }
        }

        [UxmlAttribute]
        public Color GlyphColor
        {
            get => _glyphColor;
            set
            {
                if (_glyphColor != value)
                {
                    _glyphColor = value;
                    MarkDirtyRepaint();
                }
            }
        }

        public AbilityGlyphElement()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += OnGenerateVisualContent;
        }

        public void SetGlyph(string abilityId, Color color)
        {
            bool changed = false;
            string id = abilityId ?? string.Empty;
            if (_abilityId != id)
            {
                _abilityId = id;
                changed = true;
            }
            if (_glyphColor != color)
            {
                _glyphColor = color;
                changed = true;
            }
            if (changed)
                MarkDirtyRepaint();
        }

        private void OnGenerateVisualContent(MeshGenerationContext ctx)
        {
            Rect r = contentRect;
            float s = Mathf.Min(r.width, r.height);
            if (s < 6f)
                return;

            Vector2 c = new Vector2(r.x + r.width * 0.5f, r.y + r.height * 0.5f);
            float u = s * 0.42f; // normalized radius
            Painter2D p = ctx.painter2D;
            p.lineCap = LineCap.Butt;
            p.lineJoin = LineJoin.Miter;
            p.strokeColor = _glyphColor;
            p.fillColor = _glyphColor;
            p.lineWidth = Mathf.Clamp(s * 0.085f, 1.4f, 2.8f);

            string id = _abilityId;
            if (id.Contains("cannon") || id.Contains("tracer"))
            {
                // Autocannon: triple rapid-fire slanted tracer chevrons + muzzle dot
                p.BeginPath();
                p.MoveTo(c + new Vector2(-u, u * 0.6f)); p.LineTo(c + new Vector2(u * 0.1f, -u * 0.5f));
                p.MoveTo(c + new Vector2(-u * 0.35f, u * 0.9f)); p.LineTo(c + new Vector2(u * 0.85f, -u * 0.3f));
                p.MoveTo(c + new Vector2(-u * 0.85f, -u * 0.1f)); p.LineTo(c + new Vector2(u * 0.35f, -u * 0.95f));
                p.Stroke();
            }
            else if (id.Contains("salvo"))
            {
                // Rocket Salvo: twin angled warhead rockets
                DrawMiniRocket(p, c + new Vector2(-u * 0.36f, u * 0.12f), u * 0.65f);
                DrawMiniRocket(p, c + new Vector2(u * 0.36f, -u * 0.12f), u * 0.65f);
            }
            else if (id.Contains("homing"))
            {
                // Homing Missile: diamond lock bracket + warhead dot
                p.BeginPath();
                p.MoveTo(c + new Vector2(0f, -u)); p.LineTo(c + new Vector2(u, 0f)); p.LineTo(c + new Vector2(0f, u)); p.LineTo(c + new Vector2(-u, 0f)); p.ClosePath();
                p.MoveTo(c + new Vector2(-u * 0.45f, 0f)); p.LineTo(c + new Vector2(u * 0.45f, 0f));
                p.MoveTo(c + new Vector2(0f, -u * 0.45f)); p.LineTo(c + new Vector2(0f, u * 0.45f));
                p.Stroke();
            }
            else if (id.Contains("shock"))
            {
                // Shock Rocket: crisp electric lightning bolt
                p.BeginPath();
                p.MoveTo(c + new Vector2(u * 0.2f, -u));
                p.LineTo(c + new Vector2(-u * 0.5f, u * 0.05f));
                p.LineTo(c + new Vector2(u * 0.08f, u * 0.05f));
                p.LineTo(c + new Vector2(-u * 0.25f, u));
                p.LineTo(c + new Vector2(u * 0.55f, -u * 0.15f));
                p.LineTo(c + new Vector2(-u * 0.02f, -u * 0.15f));
                p.ClosePath();
                p.Fill();
            }
            else if (id.Contains("rail"))
            {
                // 360 Rail Gun: circular optic ring + piercing diagonal rail beam
                DrawRing(p, c, u * 0.72f, 16);
                p.BeginPath();
                p.MoveTo(c + new Vector2(-u, u * 0.7f)); p.LineTo(c + new Vector2(u, -u * 0.7f));
                p.MoveTo(c + new Vector2(u * 0.35f, -u * 0.95f)); p.LineTo(c + new Vector2(u, -u * 0.7f)); p.LineTo(c + new Vector2(u * 0.75f, -u * 0.05f));
                p.Stroke();
            }
            else if (id.Contains("drone") || id.Contains("hack"))
            {
                // Hacking Drone: cybernetic eye + outer hex wings
                p.BeginPath();
                p.MoveTo(c + new Vector2(-u, 0f));
                p.LineTo(c + new Vector2(-u * 0.45f, -u * 0.55f));
                p.LineTo(c + new Vector2(u * 0.45f, -u * 0.55f));
                p.LineTo(c + new Vector2(u, 0f));
                p.LineTo(c + new Vector2(u * 0.45f, u * 0.55f));
                p.LineTo(c + new Vector2(-u * 0.45f, u * 0.55f));
                p.ClosePath();
                p.Stroke();
                DrawRing(p, c, u * 0.28f, 12);
            }
            else if (id.Contains("manual"))
            {
                // Manual Missile: crosshair guidance circle + center target pip
                DrawRing(p, c, u * 0.85f, 18);
                p.BeginPath();
                p.MoveTo(c + new Vector2(-u * 1.05f, 0f)); p.LineTo(c + new Vector2(-u * 0.4f, 0f));
                p.MoveTo(c + new Vector2(u * 0.4f, 0f)); p.LineTo(c + new Vector2(u * 1.05f, 0f));
                p.MoveTo(c + new Vector2(0f, -u * 1.05f)); p.LineTo(c + new Vector2(0f, -u * 0.4f));
                p.MoveTo(c + new Vector2(0f, u * 0.4f)); p.LineTo(c + new Vector2(0f, u * 1.05f));
                p.Stroke();
            }
            else if (id.Contains("afterburner"))
            {
                // Afterburner: triple upward thrust chevrons
                p.BeginPath();
                for (int i = -1; i <= 1; i++)
                {
                    float y = i * u * 0.52f;
                    p.MoveTo(c + new Vector2(-u * 0.72f, y + u * 0.28f));
                    p.LineTo(c + new Vector2(0f, y - u * 0.34f));
                    p.LineTo(c + new Vector2(u * 0.72f, y + u * 0.28f));
                }
                p.Stroke();
            }
            else if (id.Contains("cobra"))
            {
                // Cobra Snap-Turn: sharp 180-degree hairpin reversal arrow
                p.BeginPath();
                p.MoveTo(c + new Vector2(-u * 0.55f, u * 0.85f));
                p.LineTo(c + new Vector2(-u * 0.55f, -u * 0.35f));
                p.LineTo(c + new Vector2(0f, -u * 0.85f));
                p.LineTo(c + new Vector2(u * 0.55f, -u * 0.35f));
                p.LineTo(c + new Vector2(u * 0.55f, u * 0.7f));
                p.MoveTo(c + new Vector2(u * 0.15f, u * 0.32f));
                p.LineTo(c + new Vector2(u * 0.55f, u * 0.78f));
                p.LineTo(c + new Vector2(u * 0.95f, u * 0.32f));
                p.Stroke();
            }
            else if (id.Contains("blink") || id.Contains("phase"))
            {
                // Phase Blink: staggered forward warp silhouettes
                p.BeginPath();
                p.MoveTo(c + new Vector2(-u * 0.9f, -u * 0.55f)); p.LineTo(c + new Vector2(-u * 0.2f, 0f)); p.LineTo(c + new Vector2(-u * 0.9f, u * 0.55f));
                p.MoveTo(c + new Vector2(-u * 0.25f, -u * 0.65f)); p.LineTo(c + new Vector2(u * 0.45f, 0f)); p.LineTo(c + new Vector2(-u * 0.25f, u * 0.65f));
                p.MoveTo(c + new Vector2(u * 0.35f, -u * 0.75f)); p.LineTo(c + new Vector2(u * 1.0f, 0f)); p.LineTo(c + new Vector2(u * 0.35f, u * 0.75f));
                p.Stroke();
            }
            else if (id.Contains("temporal") || id.Contains("rewind") || id.Contains("anchor"))
            {
                // Temporal Rewind: open counter-clockwise loop + rewind arrow
                p.BeginPath();
                int segs = 14;
                for (int i = 0; i <= segs; i++)
                {
                    float a = Mathf.Lerp(-0.35f, Mathf.PI * 1.55f, i / (float)segs);
                    Vector2 pt = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (u * 0.78f);
                    if (i == 0) p.MoveTo(pt); else p.LineTo(pt);
                }
                p.MoveTo(c + new Vector2(-u * 0.15f, -u * 0.95f));
                p.LineTo(c + new Vector2(-u * 0.55f, -u * 0.58f));
                p.LineTo(c + new Vector2(-u * 0.02f, -u * 0.38f));
                p.Stroke();
            }
            else if (id.Contains("clone") || id.Contains("holo"))
            {
                // Holo-Clone: twin offset jet deltas
                DrawJetDelta(p, c + new Vector2(-u * 0.35f, u * 0.15f), u * 0.65f, false);
                DrawJetDelta(p, c + new Vector2(u * 0.3f, -u * 0.18f), u * 0.65f, true);
            }
            else if (id.Contains("switch") || id.Contains("spatial"))
            {
                // Spatial Switch: opposing swap arrows
                p.BeginPath();
                p.MoveTo(c + new Vector2(-u * 0.85f, -u * 0.35f)); p.LineTo(c + new Vector2(u * 0.85f, -u * 0.35f));
                p.MoveTo(c + new Vector2(u * 0.42f, -u * 0.75f)); p.LineTo(c + new Vector2(u * 0.85f, -u * 0.35f)); p.LineTo(c + new Vector2(u * 0.42f, u * 0.05f));
                p.MoveTo(c + new Vector2(u * 0.85f, u * 0.35f)); p.LineTo(c + new Vector2(-u * 0.85f, u * 0.35f));
                p.MoveTo(c + new Vector2(-u * 0.42f, -u * 0.05f)); p.LineTo(c + new Vector2(-u * 0.85f, u * 0.35f)); p.LineTo(c + new Vector2(-u * 0.42f, u * 0.75f));
                p.Stroke();
            }
            else if (id.Contains("overdrive"))
            {
                // Overdrive: surging 4-point star core + outer chevrons
                p.BeginPath();
                p.MoveTo(c + new Vector2(0f, -u)); p.LineTo(c + new Vector2(u * 0.32f, -u * 0.32f));
                p.LineTo(c + new Vector2(u, 0f)); p.LineTo(c + new Vector2(u * 0.32f, u * 0.32f));
                p.LineTo(c + new Vector2(0f, u)); p.LineTo(c + new Vector2(-u * 0.32f, u * 0.32f));
                p.LineTo(c + new Vector2(-u, 0f)); p.LineTo(c + new Vector2(-u * 0.32f, -u * 0.32f));
                p.ClosePath();
                p.Fill();
            }
            else if (id.Contains("swarm"))
            {
                // Missile Swarm: fanning 3-way volley arrows
                p.BeginPath();
                p.MoveTo(c + new Vector2(0f, u * 0.85f)); p.LineTo(c + new Vector2(0f, -u * 0.9f));
                p.MoveTo(c + new Vector2(-u * 0.25f, u * 0.85f)); p.LineTo(c + new Vector2(-u * 0.85f, -u * 0.65f));
                p.MoveTo(c + new Vector2(u * 0.25f, u * 0.85f)); p.LineTo(c + new Vector2(u * 0.85f, -u * 0.65f));
                p.Stroke();
            }
            else if (id.Contains("emp"))
            {
                // EMP Arena Nova: concentric pulsing wave rings + core dot
                DrawRing(p, c, u * 0.92f, 18);
                DrawRing(p, c, u * 0.52f, 14);
                p.BeginPath();
                p.MoveTo(c + new Vector2(-u * 0.18f, 0f)); p.LineTo(c + new Vector2(u * 0.18f, 0f));
                p.MoveTo(c + new Vector2(0f, -u * 0.18f)); p.LineTo(c + new Vector2(0f, u * 0.18f));
                p.Stroke();
            }
            else if (id.Contains("invis") || id.Contains("cloak"))
            {
                // Invisibility: stealth eye with diagonal slash
                p.BeginPath();
                p.MoveTo(c + new Vector2(-u * 0.95f, 0f));
                p.LineTo(c + new Vector2(0f, -u * 0.55f));
                p.LineTo(c + new Vector2(u * 0.95f, 0f));
                p.LineTo(c + new Vector2(0f, u * 0.55f));
                p.ClosePath();
                p.MoveTo(c + new Vector2(-u * 0.85f, u * 0.85f));
                p.LineTo(c + new Vector2(u * 0.85f, -u * 0.85f));
                p.Stroke();
            }
            else if (id.Contains("kamikaze"))
            {
                // Kamikaze: hazard X-blast diamond
                p.BeginPath();
                p.MoveTo(c + new Vector2(-u * 0.85f, -u * 0.85f)); p.LineTo(c + new Vector2(u * 0.85f, u * 0.85f));
                p.MoveTo(c + new Vector2(u * 0.85f, -u * 0.85f)); p.LineTo(c + new Vector2(-u * 0.85f, u * 0.85f));
                p.MoveTo(c + new Vector2(0f, -u)); p.LineTo(c + new Vector2(u, 0f)); p.LineTo(c + new Vector2(0f, u)); p.LineTo(c + new Vector2(-u, 0f)); p.ClosePath();
                p.Stroke();
            }
            else if (id.Contains("phantom") || id.Contains("squadron"))
            {
                // Phantom Squadron: 3-jet delta formation
                DrawJetDelta(p, c + new Vector2(0f, -u * 0.42f), u * 0.46f, true);
                DrawJetDelta(p, c + new Vector2(-u * 0.58f, u * 0.42f), u * 0.42f, false);
                DrawJetDelta(p, c + new Vector2(u * 0.58f, u * 0.42f), u * 0.42f, false);
            }
            else if (id.Contains("kill_flatline"))
            {
                // Stylized Cyberpunk flatline skull / shattered-reticle emblem for Kill Popup
                p.BeginPath();
                // Angular cranium hexagon
                p.MoveTo(c + new Vector2(-u * 0.68f, -u * 0.25f));
                p.LineTo(c + new Vector2(-u * 0.38f, -u * 0.88f));
                p.LineTo(c + new Vector2(u * 0.38f, -u * 0.88f));
                p.LineTo(c + new Vector2(u * 0.68f, -u * 0.25f));
                p.LineTo(c + new Vector2(u * 0.55f, u * 0.35f));
                p.LineTo(c + new Vector2(u * 0.32f, u * 0.85f));
                p.LineTo(c + new Vector2(-u * 0.32f, u * 0.85f));
                p.LineTo(c + new Vector2(-u * 0.55f, u * 0.35f));
                p.ClosePath();
                // Cyber visor eyes (X-slits)
                p.MoveTo(c + new Vector2(-u * 0.42f, -u * 0.18f)); p.LineTo(c + new Vector2(-u * 0.10f, u * 0.08f));
                p.MoveTo(c + new Vector2(u * 0.42f, -u * 0.18f)); p.LineTo(c + new Vector2(u * 0.10f, u * 0.08f));
                // Jaw ticks
                p.MoveTo(c + new Vector2(-u * 0.15f, u * 0.45f)); p.LineTo(c + new Vector2(-u * 0.15f, u * 0.82f));
                p.MoveTo(c + new Vector2(u * 0.15f, u * 0.45f)); p.LineTo(c + new Vector2(u * 0.15f, u * 0.82f));
                p.Stroke();
            }
            else
            {
                // Fallback cyber hexagon
                DrawRing(p, c, u * 0.72f, 6);
            }
        }

        private static void DrawMiniRocket(Painter2D p, Vector2 c, float u)
        {
            p.BeginPath();
            p.MoveTo(c + new Vector2(0f, -u));
            p.LineTo(c + new Vector2(u * 0.45f, u * 0.2f));
            p.LineTo(c + new Vector2(0f, u * 0.85f));
            p.LineTo(c + new Vector2(-u * 0.45f, u * 0.2f));
            p.ClosePath();
            p.Stroke();
        }

        private static void DrawJetDelta(Painter2D p, Vector2 c, float u, bool filled)
        {
            p.BeginPath();
            p.MoveTo(c + new Vector2(0f, -u));
            p.LineTo(c + new Vector2(u * 0.85f, u * 0.78f));
            p.LineTo(c + new Vector2(0f, u * 0.35f));
            p.LineTo(c + new Vector2(-u * 0.85f, u * 0.78f));
            p.ClosePath();
            if (filled) p.Fill(); else p.Stroke();
        }

        private static void DrawRing(Painter2D p, Vector2 c, float radius, int segs)
        {
            float step = Mathf.PI * 2f / segs;
            p.BeginPath();
            for (int i = 0; i <= segs; i++)
            {
                float a = i * step;
                Vector2 pt = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                if (i == 0) p.MoveTo(pt); else p.LineTo(pt);
            }
            p.Stroke();
        }
    }
}
