using System;
using System.Windows;
using System.Windows.Media;
using Vesper.Models;

namespace Vesper.Widgets
{
    public enum StorybookPose
    {
        Idle,
        Walking,
        Sleeping,
        Eating,
        Drinking,
        Playing,
        Sunbathing,
        Grooming,
        Stretching,
        Sniffing,
        Curious,
        MusicVibing,
        Kneading,
        Airborne,
        Dragging
    }

    public sealed class PetRigState
    {
        public const int TailNodes = 6;

        public double[] TailX = new double[TailNodes];
        public double[] TailY = new double[TailNodes];
        public bool TailInitialized;

        public double EarLag;
        public double EarLagVel;
        public double HeadTilt;
        public double LookX;
        public double LookY;
        public double EarTwitch;
        public double CollarSwing;
        public double CollarSwingVel;
        public bool BirdGliding;
        public double BirdPitchDeg;

        public void ResetTail(double startX, double startY, double dir, double s)
        {
            for (int i = 0; i < TailNodes; i++)
            {
                TailX[i] = startX - dir * i * 7.2 * s;
                TailY[i] = startY - i * 2.8 * s;
            }
            TailInitialized = true;
        }

        public void StepSecondaryPhysics(
            double dt,
            PetSpecies sp,
            StorybookPose pose,
            bool facingRight,
            double scale,
            double bodyVelX,
            double bodyVelY,
            double animTime,
            double musicEnergy,
            double bassLevel,
            double targetTiltDeg,
            double earTwitchTarget)
        {
            double s = Math.Max(0.4, scale);
            double dir = facingRight ? 1.0 : -1.0;

            // Smooth spring head tilt & ear twitch
            HeadTilt += (targetTiltDeg - HeadTilt) * Math.Min(1.0, dt * 7.0);
            if (earTwitchTarget > EarTwitch) EarTwitch = earTwitchTarget;
            if (EarTwitch > 0.005) EarTwitch *= Math.Pow(0.08, dt); else EarTwitch = 0;

            // Spring-lagged ears & collar tag reacting to vertical/horizontal acceleration
            double earGoal = Math.Max(-0.9, Math.Min(0.9, -bodyVelX * 0.0022 * dir + bodyVelY * 0.0018));
            double earAcc = 52.0 * (earGoal - EarLag) - 7.5 * EarLagVel;
            EarLagVel += earAcc * dt;
            EarLag += EarLagVel * dt;

            double colGoal = Math.Max(-14.0, Math.Min(14.0, -bodyVelX * 0.06 * dir));
            double colAcc = 65.0 * (colGoal - CollarSwing) - 5.5 * CollarSwingVel;
            CollarSwingVel += colAcc * dt;
            CollarSwing += CollarSwingVel * dt;

            // Multi-segment spring/Verlet tail chain in local pet coordinates (origin = floor anchor under pet)
            double segLen = (sp == PetSpecies.Cat ? 6.6 : (sp == PetSpecies.Dog ? 5.6 : 4.2)) * s;
            double rootX = (sp == PetSpecies.Cat ? -18.5 : (sp == PetSpecies.Dog ? -22.5 : -17.0)) * s;
            double rootY = (sp == PetSpecies.Cat ? -14.5 : (sp == PetSpecies.Dog ? -16.5 : -12.0)) * s;
            if (pose == StorybookPose.Sleeping)
            {
                rootX = -15.5 * s;
                rootY = -10.0 * s;
            }
            if (!TailInitialized)
            {
                for (int i = 0; i < TailNodes; i++)
                {
                    TailX[i] = rootX - i * segLen;
                    TailY[i] = rootY - i * segLen * 0.35;
                }
                TailInitialized = true;
            }

            TailX[0] = rootX;
            TailY[0] = rootY;

            double waveFreq = (pose == StorybookPose.MusicVibing) ? 7.5 :
                              (pose == StorybookPose.Playing ? 8.5 :
                              (pose == StorybookPose.Sleeping ? 1.1 :
                              (sp == PetSpecies.Dog ? 5.5 : 1.9)));
            double waveAmp = (pose == StorybookPose.Sleeping ? 0.5 :
                             (pose == StorybookPose.MusicVibing ? (2.2 + bassLevel * 4.2) :
                             (pose == StorybookPose.Playing ? 3.8 :
                             (sp == PetSpecies.Dog ? 3.2 : 2.1)))) * s;

            for (int i = 1; i < TailNodes; i++)
            {
                double t = (double)i / (TailNodes - 1);
                double tgtX;
                double tgtY;
                if (pose == StorybookPose.Sleeping && sp == PetSpecies.Cat)
                {
                    // Wrap plushly around front paws!
                    double ang = 2.7 - t * 2.5;
                    tgtX = Math.Cos(ang) * (20 + t * 4) * s;
                    tgtY = -6.0 * s + Math.Sin(ang) * 7.5 * s;
                }
                else if (pose == StorybookPose.Stretching)
                {
                    tgtX = rootX - t * 14 * s;
                    tgtY = rootY - t * 34 * s;
                }
                else if (pose == StorybookPose.Dragging)
                {
                    tgtX = rootX - t * 10 * s;
                    tgtY = rootY + t * 22 * s;
                }
                else if (sp == PetSpecies.Cat)
                {
                    // Graceful S-curve upright storybook cat tail (gentle phase step = zero kinks!)
                    double sway = Math.Sin(animTime * waveFreq - i * 0.28) * waveAmp * (0.35 + t * 0.9);
                    tgtX = rootX - Math.Sin(t * 1.65) * 14 * s + sway * 0.45 - bodyVelX * 0.015 * dir * t;
                    tgtY = rootY - t * 30 * s + Math.Cos(t * 1.9) * 3.5 * s + bodyVelY * 0.01 * t;
                }
                else // Dog
                {
                    double wag = Math.Sin(animTime * waveFreq - i * 0.24) * waveAmp * (0.35 + t * 1.0);
                    tgtX = rootX - t * 22 * s - bodyVelX * 0.015 * dir * t;
                    tgtY = rootY - t * 18 * s + wag + bodyVelY * 0.01 * t;
                }

                double follow = Math.Min(1.0, dt * (11.5 - t * 4.0));
                TailX[i] += (tgtX - TailX[i]) * follow;
                TailY[i] += (tgtY - TailY[i]) * follow;

                // Distance constraint keeps tail length physically consistent
                double dx = TailX[i] - TailX[i - 1];
                double dy = TailY[i] - TailY[i - 1];
                double dist = Math.Sqrt(dx * dx + dy * dy);
                if (dist > 0.001)
                {
                    TailX[i] = TailX[i - 1] + (dx / dist) * segLen;
                    TailY[i] = TailY[i - 1] + (dy / dist) * segLen;
                }
            }
        }
    }

    public static class PetRenderer
    {
        public static Color Blend(Color a, Color b, double t)
        {
            if (t < 0) t = 0; else if (t > 1) t = 1;
            return Color.FromRgb(
                (byte)(a.R + (b.R - a.R) * t),
                (byte)(a.G + (b.G - a.G) * t),
                (byte)(a.B + (b.B - a.B) * t));
        }

        public static Color NightSafe(ThemePalette th, Color desired)
        {
            if (th == null) return desired;
            if (th.Id == "night-red")
            {
                double luma = (0.299 * desired.R + 0.587 * desired.G + 0.114 * desired.B) / 255.0;
                return Blend(th.Background, th.TextPrimary, Math.Min(0.92, luma));
            }
            if (th.Id == "mono-ink")
            {
                byte m = (byte)(0.299 * desired.R + 0.587 * desired.G + 0.114 * desired.B);
                return Color.FromRgb(m, m, m);
            }
            return desired;
        }

        private static Brush Solid(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private static Brush AlphaBrush(Color c, byte a)
        {
            SolidColorBrush b = new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B));
            b.Freeze();
            return b;
        }

        private static LinearGradientBrush FurGrad(Color topC, Color botC, double angleDeg)
        {
            LinearGradientBrush lg = new LinearGradientBrush(topC, botC, angleDeg);
            lg.Freeze();
            return lg;
        }

        private static RadialGradientBrush SoftOvalGrad(Color centerC, Color edgeC)
        {
            RadialGradientBrush rg = new RadialGradientBrush(centerC, edgeC);
            rg.Freeze();
            return rg;
        }

        public static void DrawPet(
            DrawingContext dc,
            PetSpecies sp,
            PetRigState rig,
            ThemePalette th,
            PetState st,
            StorybookPose pose,
            double px,
            double py,
            double s,
            bool facingRight,
            double animTime,
            double musicEnergy,
            double bassLevel,
            double beatPulse,
            bool isBlinking,
            double squashX,
            double squashY,
            double dragSwayDeg,
            double rimLightAlpha,
            Color rimLightColor)
        {
            Color coatBase = NightSafe(th, st.ResolveCoatColor(th));
            Color furLight = Blend(coatBase, NightSafe(th, Color.FromRgb(242, 232, 214)), 0.24);
            Color furShadow = Blend(coatBase, th.Background, 0.30);
            Color furDeep = Blend(coatBase, th.Background, 0.48);
            Color bellyTone = Blend(coatBase, NightSafe(th, Color.FromRgb(236, 224, 204)), 0.38);
            Color stripeTone = Blend(coatBase, th.Background, 0.26);
            Color earPink = NightSafe(th, Color.FromRgb(188, 134, 126));
            Color eyeDark = Blend(th.Background, th.TextPrimary, 0.08);
            Color irisTone = NightSafe(th, sp == PetSpecies.Cat ? Color.FromRgb(148, 138, 98) : Color.FromRgb(112, 82, 58));
            Color catchLight = AlphaBrushColor(th, 195);
            Color outlineSoft = Blend(coatBase, th.Background, 0.44);
            Pen softPen = new Pen(AlphaBrush(outlineSoft, 145), Math.Max(0.85, 1.15 * s))
            {
                LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            softPen.Freeze();

            bool sleeping = (pose == StorybookPose.Sleeping);
            bool sunbathe = (pose == StorybookPose.Sunbathing);
            bool dragging = (pose == StorybookPose.Dragging);
            bool airborne = (pose == StorybookPose.Airborne);
            bool walking = (pose == StorybookPose.Walking);
            bool vibing = (pose == StorybookPose.MusicVibing || (musicEnergy > 0.15 && !sleeping && !dragging));
            bool closedEyes = !dragging && (sleeping || isBlinking || sunbathe);

            double breathe = Math.Sin(animTime * (sleeping ? 1.65 : 2.9)) * 1.45 * s;
            double musicBounce = vibing ? Math.Abs(Math.Sin(animTime * 8.2)) * (2.2 + bassLevel * 4.6 + beatPulse * 2.1) * s * Math.Max(0.3, musicEnergy) : 0;
            double dir = facingRight ? 1.0 : -1.0;

            dc.PushTransform(new TranslateTransform(px, py - musicBounce));
            if (Math.Abs(dragSwayDeg) > 0.05) dc.PushTransform(new RotateTransform(dragSwayDeg));
            dc.PushTransform(new ScaleTransform(dir * squashX, squashY));

            if (sp == PetSpecies.Cat)
                DrawCatStorybook(dc, rig, pose, th, s, animTime, breathe, walking, sleeping, dragging, airborne, vibing, closedEyes, furLight, coatBase, furShadow, furDeep, bellyTone, stripeTone, earPink, eyeDark, irisTone, catchLight, softPen, rimLightAlpha, rimLightColor);
            else if (sp == PetSpecies.Dog)
                DrawDogStorybook(dc, rig, pose, th, s, animTime, breathe, walking, sleeping, dragging, airborne, vibing, closedEyes, furLight, coatBase, furShadow, furDeep, bellyTone, stripeTone, earPink, eyeDark, irisTone, catchLight, softPen, rimLightAlpha, rimLightColor);
            else if (sp == PetSpecies.Bird)
                DrawBirdStorybook(dc, rig, pose, th, s, animTime, breathe, walking, sleeping, dragging, airborne, vibing, closedEyes, furLight, coatBase, furShadow, furDeep, bellyTone, earPink, eyeDark, catchLight, softPen, rimLightAlpha, rimLightColor);
            else if (sp == PetSpecies.GuineaPig)
                DrawGuineaPigStorybook(dc, rig, pose, th, s, animTime, breathe, walking, sleeping, dragging, airborne, closedEyes, furLight, coatBase, furShadow, furDeep, bellyTone, stripeTone, earPink, eyeDark, catchLight, softPen, rimLightAlpha, rimLightColor);
            else
                DrawRabbitStorybook(dc, rig, pose, th, s, animTime, breathe, walking, sleeping, dragging, airborne, vibing, closedEyes, furLight, coatBase, furShadow, furDeep, bellyTone, earPink, eyeDark, irisTone, catchLight, softPen, rimLightAlpha, rimLightColor);

            dc.Pop(); // scale
            if (Math.Abs(dragSwayDeg) > 0.05) dc.Pop();
            dc.Pop(); // translate
        }

        private static Color AlphaBrushColor(ThemePalette th, byte a)
        {
            Color c = th.TextPrimary;
            return Color.FromArgb(a, c.R, c.G, c.B);
        }

        private static void DrawTaperedTail(DrawingContext dc, PetRigState rig, Color baseC, Color tipC, Pen softPen, double baseW, double tipW)
        {
            if (!rig.TailInitialized) return;
            int n = PetRigState.TailNodes;
            // Draw smooth tapered overlapping circles/segments from thick base to soft rounded tip (zero clubby bulb!)
            for (int i = 0; i < n - 1; i++)
            {
                double t0 = (double)i / (n - 1);
                double t1 = (double)(i + 1) / (n - 1);
                double midT = (t0 + t1) * 0.5;
                double w = baseW * (1.0 - midT * 0.68) + tipW * (midT * 0.68);
                Color segC = Blend(baseC, tipC, midT);
                Pen p = new Pen(Solid(segC), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                p.Freeze();
                dc.DrawLine(p, new Point(rig.TailX[i], rig.TailY[i]), new Point(rig.TailX[i + 1], rig.TailY[i + 1]));
            }
            // Extra-smooth sub-step soft highlight near tip
            double ax = rig.TailX[n - 2], ay = rig.TailY[n - 2];
            double bx = rig.TailX[n - 1], by = rig.TailY[n - 1];
            double tx = ax + (bx - ax) * 0.72;
            double ty = ay + (by - ay) * 0.72;
            dc.DrawEllipse(Solid(tipC), null, new Point(tx, ty), tipW * 0.36, tipW * 0.36);
        }

        private static void DrawLimb(DrawingContext dc, double hipX, double hipY, double pawX, double pawY, double upperW, double lowerW, Brush fill, Pen softPen, bool pawPad)
        {
            double midX = (hipX + pawX) * 0.5 - 1.5;
            double midY = (hipY + pawY) * 0.5 + 1.0;
            StreamGeometry limb = new StreamGeometry();
            using (StreamGeometryContext ctx = limb.Open())
            {
                ctx.BeginFigure(new Point(hipX - upperW * 0.45, hipY), true, true);
                ctx.QuadraticBezierTo(new Point(midX - lowerW * 0.55, midY), new Point(pawX - lowerW * 0.5, pawY), true, false);
                ctx.QuadraticBezierTo(new Point(pawX + lowerW * 0.65, pawY + 1.5), new Point(pawX + lowerW * 0.55, pawY - 1.8), true, false);
                ctx.QuadraticBezierTo(new Point(midX + upperW * 0.42, midY), new Point(hipX + upperW * 0.5, hipY), true, false);
            }
            limb.Freeze();
            dc.DrawGeometry(fill, softPen, limb);
            if (pawPad)
                dc.DrawEllipse(fill, softPen, new Point(pawX + 1.4, pawY - 0.5), lowerW * 0.58, lowerW * 0.42);
        }

        private static void DrawCatStorybook(
            DrawingContext dc, PetRigState rig, StorybookPose pose, ThemePalette th, double s,
            double t, double breathe, bool walking, bool sleeping, bool dragging, bool airborne, bool vibing, bool closedEyes,
            Color furLight, Color coat, Color furShadow, Color furDeep, Color belly, Color stripe, Color earPink,
            Color eyeDark, Color irisTone, Color catchLight, Pen softPen, double rimAlpha, Color rimColor)
        {
            bool stretching = (pose == StorybookPose.Stretching);
            bool grooming = (pose == StorybookPose.Grooming);
            bool eating = (pose == StorybookPose.Eating || pose == StorybookPose.Drinking);
            bool sniffing = (pose == StorybookPose.Sniffing);
            bool kneading = (pose == StorybookPose.Kneading);

            // Tail behind body (smooth sleek taper)
            DrawTaperedTail(dc, rig, furShadow, furLight, softPen, 7.2 * s, 3.6 * s);

            double walkPh = walking ? Math.Sin(t * 11.5) : 0;
            double liftA = walking ? Math.Max(0, Math.Cos(t * 11.5)) * 5.2 * s : 0;
            double liftB = walking ? Math.Max(0, -Math.Cos(t * 11.5)) * 5.2 * s : 0;
            double bodyBob = walking ? -Math.Abs(Math.Sin(t * 11.5)) * 1.9 * s : 0;
            if (Math.Abs(bodyBob) > 0.05) dc.PushTransform(new TranslateTransform(0, bodyBob));

            if (!sleeping)
            {
                // Far legs (darker matte shading for real 2D depth)
                Brush farLegB = Solid(furShadow);
                if (dragging)
                {
                    DrawLimb(dc, -10 * s, -12 * s, -13 * s, 6 * s, 8 * s, 5.2 * s, farLegB, softPen, true);
                    DrawLimb(dc, 8 * s, -12 * s, 11 * s, 7 * s, 7 * s, 5.0 * s, farLegB, softPen, true);
                }
                else if (airborne)
                {
                    DrawLimb(dc, -11 * s, -12 * s, -22 * s, -2 * s, 8.5 * s, 5.2 * s, farLegB, softPen, true);
                    DrawLimb(dc, 8 * s, -13 * s, 21 * s, -6 * s, 7.2 * s, 5.0 * s, farLegB, softPen, true);
                }
                else
                {
                    double kneadF = kneading ? Math.Sin(t * 6.0) * 2.5 * s : 0;
                    double strReach = stretching ? 11 * s : 0;
                    DrawLimb(dc, -10 * s, -12 * s, -11 * s - walkPh * 7.8 * s, -0.5 * s - liftB, 8.5 * s, 5.4 * s, farLegB, softPen, true);
                    DrawLimb(dc, 8 * s, -12 * s, 9 * s + strReach + walkPh * 7.2 * s, -0.5 * s - liftA - kneadF, 7.2 * s, 5.0 * s, farLegB, softPen, true);
                }
            }

            // Sculpted Storybook Body Silhouette (curved arched spine + plump haunch + soft chest)
            StreamGeometry body = new StreamGeometry();
            using (StreamGeometryContext ctx = body.Open())
            {
                if (sleeping)
                {
                    ctx.BeginFigure(new Point(-23 * s, -3 * s), true, true);
                    ctx.BezierTo(new Point(-25 * s, -20 * s - breathe * 0.6), new Point(-6 * s, -24 * s - breathe * 0.8), new Point(11 * s, -21 * s - breathe * 0.6), true, false);
                    ctx.BezierTo(new Point(25 * s, -17 * s), new Point(25 * s, -2 * s), new Point(14 * s, -1 * s), true, false);
                    ctx.QuadraticBezierTo(new Point(-2 * s, 1 * s), new Point(-23 * s, -3 * s), true, false);
                }
                else if (stretching)
                {
                    ctx.BeginFigure(new Point(-22 * s, -14 * s), true, true);
                    ctx.BezierTo(new Point(-18 * s, -28 * s - breathe), new Point(-4 * s, -26 * s), new Point(4 * s, -15 * s), true, false);
                    ctx.BezierTo(new Point(12 * s, -9 * s), new Point(20 * s, -11 * s), new Point(19 * s, -4 * s), true, false);
                    ctx.QuadraticBezierTo(new Point(4 * s, -1 * s), new Point(-16 * s, -4 * s), true, false);
                }
                else
                {
                    double arch = dragging ? 4.5 * s : 0;
                    ctx.BeginFigure(new Point(-21 * s, -11 * s + breathe * 0.25), true, true);
                    ctx.BezierTo(new Point(-22 * s, -24 * s - breathe * 0.6), new Point(-8 * s, -26 * s - breathe * 0.7 + arch), new Point(5 * s, -24 * s - breathe * 0.5), true, false);
                    ctx.BezierTo(new Point(17 * s, -22 * s), new Point(21 * s, -14 * s), new Point(18 * s, -7 * s), true, false);
                    ctx.BezierTo(new Point(12 * s, -2 * s), new Point(-13 * s, -2 * s), new Point(-21 * s, -11 * s + breathe * 0.25), true, false);
                }
            }
            body.Freeze();
            dc.DrawGeometry(FurGrad(furLight, furShadow, 90), softPen, body);

            // Clip markings, belly tuft, and rim light strictly inside body silhouette!
            dc.PushClip(body);
            if (!sleeping)
                dc.DrawEllipse(AlphaBrush(belly, 165), null, new Point(12 * s, (stretching ? -9 : -13) * s + breathe * 0.25), 7.2 * s, 8.8 * s);
            Brush stripeB = AlphaBrush(stripe, 96);
            double syBase = sleeping ? -20 * s : (stretching ? -21 * s : -23 * s);
            dc.DrawEllipse(stripeB, null, new Point(-10 * s, syBase + 2.2 * s), 3.0 * s, 6.2 * s);
            dc.DrawEllipse(stripeB, null, new Point(-2 * s, syBase + 1.2 * s), 3.2 * s, 6.8 * s);
            dc.DrawEllipse(stripeB, null, new Point(6 * s, syBase + 2.5 * s), 2.8 * s, 5.5 * s);
            if (rimAlpha > 0.02)
                dc.DrawEllipse(AlphaBrush(rimColor, (byte)(rimAlpha * 88)), null, new Point(-2 * s, syBase + 1.0 * s), 16 * s, 3.0 * s);
            dc.Pop();

            // Near foreground legs (with gentle paw lift & kneading)
            if (!sleeping)
            {
                Brush nearLegB = FurGrad(coat, furShadow, 90);
                if (dragging)
                {
                    DrawLimb(dc, -14 * s, -11 * s, -15 * s, 8 * s, 9 * s, 5.6 * s, nearLegB, softPen, true);
                    DrawLimb(dc, 10 * s, -11 * s, 13 * s, 9 * s, 7.6 * s, 5.2 * s, nearLegB, softPen, true);
                }
                else if (airborne)
                {
                    DrawLimb(dc, -13 * s, -11 * s, -24 * s, -1 * s, 9 * s, 5.5 * s, nearLegB, softPen, true);
                    DrawLimb(dc, 10 * s, -12 * s, 24 * s, -5 * s, 7.5 * s, 5.2 * s, nearLegB, softPen, true);
                }
                else
                {
                    double kneadN = kneading ? -Math.Sin(t * 6.0) * 2.5 * s : 0;
                    double strReach = stretching ? 13 * s : 0;
                    DrawLimb(dc, -13 * s, -11 * s, -13 * s + walkPh * 8.0 * s, -0.5 * s - liftA, 9.2 * s, 5.6 * s, nearLegB, softPen, true);
                    if (!grooming)
                        DrawLimb(dc, 10 * s, -11 * s, 11 * s + strReach - walkPh * 7.4 * s, -0.5 * s - liftB - kneadN, 7.6 * s, 5.2 * s, nearLegB, softPen, true);
                }
            }

            // Head & Face
            double hx = sleeping ? 11 * s : (stretching ? 18 * s : 14.5 * s);
            double hy = sleeping ? -14.5 * s : ((stretching ? -19 : -28.5) * s + (eating ? 10.5 * s : 0) + (sniffing ? 8.5 * s : 0) + breathe * 0.35);

            dc.PushTransform(new TranslateTransform(hx, hy));
            dc.PushTransform(new RotateTransform(rig.HeadTilt + (eating ? 14 : 0) + (sniffing ? 11 : 0)));

            double ef = rig.EarTwitch * Math.Sin(t * 42.0) * 2.8 * s;
            // Sculpted rounded triangular ears + inner warm gradient + fur tufts
            DrawStoryEar(dc, -9.5 * s, -7.5 * s, -13.5 * s + ef, -21.5 * s, -1.5 * s, -12.5 * s, furShadow, coat, earPink, softPen, s);
            DrawStoryEar(dc, 1.5 * s, -12.5 * s, 10.5 * s - ef * 0.7, -22.5 * s, 11.5 * s, -7 * s, coat, furLight, earPink, softPen, s);

            // Soft cheek fur tufts around head silhouette
            StreamGeometry head = new StreamGeometry();
            using (StreamGeometryContext ctx = head.Open())
            {
                ctx.BeginFigure(new Point(-12.5 * s, -2 * s), true, true);
                ctx.BezierTo(new Point(-14 * s, -11 * s), new Point(-6 * s, -14 * s), new Point(2 * s, -13.5 * s), true, false);
                ctx.BezierTo(new Point(11 * s, -13 * s), new Point(14.5 * s, -6 * s), new Point(13.8 * s, 2 * s), true, false);
                ctx.BezierTo(new Point(15.2 * s, 4.5 * s), new Point(11 * s, 11.2 * s), new Point(1 * s, 11.8 * s), true, false);
                ctx.BezierTo(new Point(-9 * s, 11.5 * s), new Point(-15 * s, 6 * s), new Point(-12.5 * s, -2 * s), true, false);
            }
            head.Freeze();
            dc.DrawGeometry(FurGrad(furLight, coat, 105), softPen, head);

            // Gentle muzzle pillow & forehead tabby mark
            dc.DrawEllipse(AlphaBrush(belly, 165), null, new Point(5.8 * s, 4.2 * s), 6.2 * s, 4.4 * s);
            dc.DrawLine(new Pen(AlphaBrush(stripe, 90), 1.4 * s) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new Point(-1 * s, -11 * s), new Point(-0.5 * s, -7 * s));
            dc.DrawLine(new Pen(AlphaBrush(stripe, 90), 1.3 * s) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new Point(3 * s, -11 * s), new Point(2.5 * s, -7.2 * s));

            // Soft eyes, iris, catchlight, whiskers, matte pink nose
            DrawExpressiveFace(dc, 3.8 * s, -0.5 * s, rig.LookX, rig.LookY, closedEyes, dragging, false, eyeDark, irisTone, catchLight, earPink, s, true);

            // Face-washing paw animation when grooming
            if (grooming)
            {
                double pb = Math.Sin(t * 8.5) * 3.2 * s;
                dc.DrawEllipse(FurGrad(coat, furShadow, 90), softPen, new Point(8.5 * s, 4.5 * s + pb), 5.0 * s, 4.2 * s);
            }

            dc.Pop();
            dc.Pop();
            if (Math.Abs(bodyBob) > 0.05) dc.Pop();
        }

        private static void DrawDogStorybook(
            DrawingContext dc, PetRigState rig, StorybookPose pose, ThemePalette th, double s,
            double t, double breathe, bool walking, bool sleeping, bool dragging, bool airborne, bool vibing, bool closedEyes,
            Color furLight, Color coat, Color furShadow, Color furDeep, Color belly, Color stripe, Color earPink,
            Color eyeDark, Color irisTone, Color catchLight, Pen softPen, double rimAlpha, Color rimColor)
        {
            bool stretching = (pose == StorybookPose.Stretching);
            bool eating = (pose == StorybookPose.Eating || pose == StorybookPose.Drinking);
            bool sniffing = (pose == StorybookPose.Sniffing);
            bool playBow = (pose == StorybookPose.Playing);

            // Feathered multi-segment wagging tail (smooth taper, no kinked tip)
            DrawTaperedTail(dc, rig, coat, furLight, softPen, 7.6 * s, 3.4 * s);

            double walkPh = walking ? Math.Sin(t * 10.5) : 0;
            double liftA = walking ? Math.Max(0, Math.Cos(t * 10.5)) * 5.5 * s : 0;
            double liftB = walking ? Math.Max(0, -Math.Cos(t * 10.5)) * 5.5 * s : 0;
            double bodyBob = walking ? -Math.Abs(Math.Sin(t * 10.5)) * 2.1 * s : 0;
            if (Math.Abs(bodyBob) > 0.05) dc.PushTransform(new TranslateTransform(0, bodyBob));

            if (!sleeping)
            {
                Brush farLegB = Solid(furShadow);
                if (dragging)
                {
                    double kick = Math.Sin(t * 7.2) * 2.2 * s;
                    DrawLimb(dc, -14 * s, -12 * s, -16 * s + kick, 3.2 * s, 8.2 * s, 5.2 * s, farLegB, softPen, true);
                    DrawLimb(dc, 10 * s, -13 * s, 12 * s - kick, 3.6 * s, 7.6 * s, 5.0 * s, farLegB, softPen, true);
                }
                else if (airborne)
                {
                    DrawLimb(dc, -15 * s, -12 * s, -25 * s, -2 * s, 9 * s, 5.6 * s, farLegB, softPen, true);
                    DrawLimb(dc, 11 * s, -13 * s, 23 * s, -6 * s, 8 * s, 5.4 * s, farLegB, softPen, true);
                }
                else
                {
                    double reach = (stretching || playBow) ? 12 * s : 0;
                    DrawLimb(dc, -14 * s, -12 * s, -14 * s - walkPh * 8.2 * s, -0.5 * s - liftB, 9.4 * s, 5.8 * s, farLegB, softPen, true);
                    DrawLimb(dc, 10 * s, -13 * s, 11 * s + reach + walkPh * 7.8 * s, -0.5 * s - liftA, 8.5 * s, 5.6 * s, farLegB, softPen, true);
                }
            }

            // Friendly solid Golden/Storybook Dog torso
            StreamGeometry body = new StreamGeometry();
            using (StreamGeometryContext ctx = body.Open())
            {
                if (sleeping)
                {
                    ctx.BeginFigure(new Point(-26 * s, -3 * s), true, true);
                    ctx.BezierTo(new Point(-28 * s, -21 * s - breathe * 0.6), new Point(-6 * s, -25 * s - breathe * 0.7), new Point(13 * s, -21 * s - breathe * 0.5), true, false);
                    ctx.BezierTo(new Point(28 * s, -17 * s), new Point(28 * s, -2 * s), new Point(16 * s, -1 * s), true, false);
                    ctx.QuadraticBezierTo(new Point(-3 * s, 1 * s), new Point(-26 * s, -3 * s), true, false);
                }
                else
                {
                    double frontDrop = (stretching || playBow) ? 6.5 * s : 0;
                    ctx.BeginFigure(new Point(-24 * s, -12 * s), true, true);
                    ctx.BezierTo(new Point(-26 * s, -26 * s - breathe * 0.6), new Point(-6 * s, -28 * s - breathe * 0.7), new Point(11 * s, -25 * s + frontDrop * 0.5), true, false);
                    ctx.BezierTo(new Point(22 * s, -22 * s + frontDrop), new Point(24 * s, -10 * s + frontDrop), new Point(18 * s, -6 * s + frontDrop * 0.3), true, false);
                    ctx.BezierTo(new Point(11 * s, -2 * s), new Point(-16 * s, -2 * s), new Point(-24 * s, -12 * s), true, false);
                }
            }
            body.Freeze();
            dc.DrawGeometry(FurGrad(furLight, furShadow, 90), softPen, body);

            // Clip belly bib & warm rim light cleanly inside torso silhouette
            dc.PushClip(body);
            if (!sleeping)
                dc.DrawEllipse(AlphaBrush(belly, 185), null, new Point(14 * s, (playBow ? -10 : -15) * s + breathe * 0.3), 8.5 * s, 10.0 * s);
            if (rimAlpha > 0.02)
                dc.DrawEllipse(AlphaBrush(rimColor, (byte)(rimAlpha * 82)), null, new Point(-3 * s, (sleeping ? -21 : -24) * s), 18 * s, 3.4 * s);
            dc.Pop();

            // Foreground legs
            if (!sleeping)
            {
                Brush nearLegB = FurGrad(coat, furShadow, 90);
                if (dragging)
                {
                    double kick = Math.Sin(t * 7.2 + 1.1) * 2.6 * s;
                    DrawLimb(dc, -17 * s, -12 * s, -19 * s + kick, 4.0 * s, 8.8 * s, 5.5 * s, nearLegB, softPen, true);
                    DrawLimb(dc, 12 * s, -12 * s, 14 * s - kick, 4.6 * s, 7.8 * s, 5.2 * s, nearLegB, softPen, true);
                }
                else if (airborne)
                {
                    DrawLimb(dc, -17 * s, -12 * s, -27 * s, -1 * s, 9.8 * s, 5.8 * s, nearLegB, softPen, true);
                    DrawLimb(dc, 12 * s, -12 * s, 26 * s, -5 * s, 8.5 * s, 5.6 * s, nearLegB, softPen, true);
                }
                else
                {
                    double reach = (stretching || playBow) ? 14 * s : 0;
                    DrawLimb(dc, -17 * s, -12 * s, -16 * s + walkPh * 8.2 * s, -0.5 * s - liftA, 10.2 * s, 6.2 * s, nearLegB, softPen, true);
                    DrawLimb(dc, 12 * s, -12 * s, 13 * s + reach - walkPh * 7.8 * s, -0.5 * s - liftB, 8.8 * s, 5.8 * s, nearLegB, softPen, true);
                }
            }

            // Cozy woven accent collar + swinging brass tag!
            double cxCol = sleeping ? 10 * s : 14 * s;
            double cyCol = sleeping ? -16 * s : ((playBow || stretching) ? -18 * s : -23 * s);
            dc.DrawRoundedRectangle(Solid(th.Accent), softPen, new Rect(cxCol - 8 * s, cyCol, 15 * s, 5.5 * s), 2.8 * s, 2.8 * s);
            dc.PushTransform(new TranslateTransform(cxCol + 3 * s, cyCol + 5.5 * s));
            dc.PushTransform(new RotateTransform(rig.CollarSwing));
            dc.DrawEllipse(Solid(Blend(th.Accent, th.TextPrimary, 0.35)), softPen, new Point(0, 3.2 * s), 2.9 * s, 2.9 * s);
            dc.Pop();
            dc.Pop();

            // Sculpted Dog Head + Soft Muzzle + Floppy Spring-Lagged Velvet Ears
            double hx = sleeping ? 13 * s : ((stretching || playBow) ? 20 * s : 17 * s);
            double hy = sleeping ? -17 * s : ((stretching || playBow ? -22 : -30.5) * s + (eating ? 11 * s : 0) + (sniffing ? 9 * s : 0) + breathe * 0.35);

            dc.PushTransform(new TranslateTransform(hx, hy));
            dc.PushTransform(new RotateTransform(rig.HeadTilt + (eating ? 16 : 0) + (sniffing ? 12 : 0)));

            // Back floppy ear
            dc.PushTransform(new TranslateTransform(9 * s, -6 * s));
            dc.PushTransform(new RotateTransform(-16 + rig.EarLag * 18.0));
            dc.DrawEllipse(Solid(furDeep), softPen, new Point(1.5 * s, 7 * s), 5.2 * s, 10.5 * s);
            dc.Pop();
            dc.Pop();

            // Rounded head + gentle muzzle bridge
            dc.DrawEllipse(FurGrad(furLight, coat, 100), softPen, new Point(0, 0), 14 * s, 13 * s);
            dc.DrawEllipse(FurGrad(belly, coat, 90), softPen, new Point(10.5 * s, 3.4 * s), 8.2 * s, 6.0 * s);

            // Happy peeking tongue when vibing / playing
            if ((vibing || pose == StorybookPose.Playing) && !sleeping && !eating && !dragging)
            {
                double pant = Math.Sin(t * 10.0) * 1.1 * s;
                dc.DrawEllipse(Solid(earPink), softPen, new Point(12.2 * s, 8.2 * s + pant * 0.4), 2.9 * s, 4.4 * s + pant * 0.3);
            }

            // Front floppy velvet ear trailing smoothly behind motion!
            dc.PushTransform(new TranslateTransform(-7.5 * s, -6.5 * s));
            dc.PushTransform(new RotateTransform(18 + rig.EarLag * 24.0 - rig.EarTwitch * 10.0));
            StreamGeometry fEar = new StreamGeometry();
            using (StreamGeometryContext ctx = fEar.Open())
            {
                ctx.BeginFigure(new Point(0, 0), true, true);
                ctx.BezierTo(new Point(-9 * s, 4 * s), new Point(-10 * s, 16 * s), new Point(-2 * s, 19 * s), true, false);
                ctx.BezierTo(new Point(5 * s, 18 * s), new Point(6 * s, 6 * s), new Point(0, 0), true, false);
            }
            fEar.Freeze();
            dc.DrawGeometry(FurGrad(coat, furDeep, 90), softPen, fEar);
            dc.Pop();
            dc.Pop();

            // Soft expressive dog face + glossy dark nose
            DrawExpressiveFace(dc, 5.2 * s, -2.0 * s, rig.LookX, rig.LookY, closedEyes, dragging, false, eyeDark, irisTone, catchLight, furDeep, s, false);
            dc.DrawEllipse(AlphaBrush(catchLight, 155), null, new Point(15.2 * s, 0.2 * s), 1.4 * s, 1.0 * s); // moist nose glint

            dc.Pop();
            dc.Pop();
            if (Math.Abs(bodyBob) > 0.05) dc.Pop();
        }

        private static void DrawBirdStorybook(
            DrawingContext dc, PetRigState rig, StorybookPose pose, ThemePalette th, double s,
            double t, double breathe, bool walking, bool sleeping, bool dragging, bool airborne, bool vibing, bool closedEyes,
            Color furLight, Color coat, Color furShadow, Color furDeep, Color belly, Color earPink,
            Color eyeDark, Color catchLight, Pen softPen, double rimAlpha, Color rimColor)
        {
            bool singing = (vibing && !sleeping);
            double tailPump = Math.Sin(t * (singing ? 12.0 : 3.0)) * (airborne ? 2.0 : 4.0);
            if (airborne && Math.Abs(rig.BirdPitchDeg) > 0.2)
                dc.PushTransform(new RotateTransform(rig.BirdPitchDeg));

            // Layered tail feather fan
            dc.PushTransform(new TranslateTransform(-11 * s, -4 * s));
            dc.PushTransform(new RotateTransform(tailPump + (airborne ? -12 : 0)));
            dc.DrawRoundedRectangle(Solid(furDeep), softPen, new Rect(-13 * s, -3 * s, 14 * s, 5.2 * s), 2.5 * s, 2.5 * s);
            dc.DrawRoundedRectangle(Solid(furShadow), softPen, new Rect(-15 * s, -0.5 * s, 15 * s, 5.2 * s), 2.5 * s, 2.5 * s);
            dc.Pop();
            dc.Pop();

            // Little legs & toes clutching perch/card edge
            Pen legP = new Pen(Solid(Blend(th.Accent, furDeep, 0.3)), Math.Max(1.4, 1.8 * s)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            legP.Freeze();
            if (!airborne)
            {
                double bStep = walking ? Math.Sin(t * 12.5) * 3.8 * s : 0;
                double bLiftA = walking ? Math.Max(0, Math.Cos(t * 12.5)) * 2.8 * s : 0;
                double bLiftB = walking ? Math.Max(0, -Math.Cos(t * 12.5)) * 2.8 * s : 0;
                dc.DrawLine(legP, new Point(-3 * s, 3 * s), new Point(-3.5 * s + bStep, 12.5 * s - bLiftA));
                dc.DrawLine(legP, new Point(4 * s, 3 * s), new Point(3.8 * s - bStep, 12.5 * s - bLiftB));
                dc.DrawLine(legP, new Point(-6 * s + bStep, 12.5 * s - bLiftA), new Point(-0.5 * s + bStep, 12.5 * s - bLiftA));
                dc.DrawLine(legP, new Point(1.2 * s - bStep, 12.5 * s - bLiftB), new Point(6.8 * s - bStep, 12.5 * s - bLiftB));
            }

            // Sculpted plump songbird torso with breast gradient
            StreamGeometry torso = new StreamGeometry();
            using (StreamGeometryContext ctx = torso.Open())
            {
                ctx.BeginFigure(new Point(-13 * s, -4 * s), true, true);
                ctx.BezierTo(new Point(-12 * s, -17 * s - breathe * 0.4), new Point(-2 * s, -22 * s - breathe * 0.5), new Point(9 * s, -19 * s), true, false);
                ctx.BezierTo(new Point(16 * s, -15 * s), new Point(17 * s, -3 * s), new Point(10 * s, 4 * s), true, false);
                ctx.BezierTo(new Point(3 * s, 8 * s), new Point(-9 * s, 6 * s), new Point(-13 * s, -4 * s), true, false);
            }
            torso.Freeze();
            dc.DrawGeometry(FurGrad(coat, furShadow, 90), softPen, torso);
            // Warm cream belly plumage clipped smoothly inside torso
            dc.PushClip(torso);
            dc.DrawEllipse(AlphaBrush(belly, 195), null, new Point(7 * s, -1 * s), 9.2 * s, 8.8 * s);
            if (rimAlpha > 0.02)
                dc.DrawEllipse(AlphaBrush(rimColor, (byte)(rimAlpha * 75)), null, new Point(2 * s, -17.5 * s), 9 * s, 2.2 * s);
            dc.Pop();

            // Delicate crown tuft feathers seated right into crown
            double perk = (singing || pose == StorybookPose.Curious) ? -1.8 * s : 0;
            dc.DrawEllipse(Solid(coat), softPen, new Point(3.8 * s, -19.2 * s + perk), 3.8 * s, 2.2 * s);
            dc.DrawEllipse(Solid(furLight), softPen, new Point(0.4 * s, -18.8 * s + perk * 0.6), 3.1 * s, 1.9 * s);

            // Articulated layered wing (smooth gliding soar when cruising/descending, rhythmic figure-8 beat when climbing!)
            double flap = airborne
                ? (rig.BirdGliding ? (-18.0 + Math.Sin(t * 2.5) * 4.0) : (Math.Sin(t * 17.5) * 34.0))
                : (singing ? Math.Sin(t * 16.0) * 14.0 : 0);
            double wingStretchX = (airborne && rig.BirdGliding) ? 1.32 : (airborne ? 1.18 : 1.0);
            dc.PushTransform(new TranslateTransform(-1 * s, -8 * s));
            dc.PushTransform(new RotateTransform(-10 + flap));
            dc.PushTransform(new ScaleTransform(wingStretchX, 1.0));
            StreamGeometry wing = new StreamGeometry();
            using (StreamGeometryContext ctx = wing.Open())
            {
                ctx.BeginFigure(new Point(4 * s, -4 * s), true, true);
                ctx.BezierTo(new Point(-9 * s, -6 * s), new Point(-16 * s, 3 * s), new Point(-11 * s, 7 * s), true, false);
                ctx.BezierTo(new Point(-4 * s, 9 * s), new Point(7 * s, 5 * s), new Point(4 * s, -4 * s), true, false);
            }
            wing.Freeze();
            dc.DrawGeometry(FurGrad(furShadow, furDeep, 120), softPen, wing);
            dc.DrawLine(new Pen(AlphaBrush(furLight, 90), 1.0 * s), new Point(-9 * s, 2 * s), new Point(1 * s, 1 * s));
            dc.DrawLine(new Pen(AlphaBrush(furLight, 90), 1.0 * s), new Point(-7 * s, 5 * s), new Point(2 * s, 3.5 * s));
            dc.Pop();
            dc.Pop();
            dc.Pop();

            // Curved beak (opens gently while singing!)
            double beakOpen = singing ? Math.Abs(Math.Sin(t * 12.0)) * 2.5 * s : 0;
            StreamGeometry topBeak = new StreamGeometry();
            using (StreamGeometryContext ctx = topBeak.Open())
            {
                ctx.BeginFigure(new Point(13.5 * s, -13.5 * s), true, true);
                ctx.LineTo(new Point(21.5 * s, -11.5 * s - beakOpen * 0.5), true, false);
                ctx.LineTo(new Point(14 * s, -9.8 * s), true, false);
            }
            topBeak.Freeze();
            dc.DrawGeometry(Solid(th.Accent), softPen, topBeak);
            if (beakOpen > 0.4)
            {
                StreamGeometry botBeak = new StreamGeometry();
                using (StreamGeometryContext ctx = botBeak.Open())
                {
                    ctx.BeginFigure(new Point(13.5 * s, -9.8 * s), true, true);
                    ctx.LineTo(new Point(19.5 * s, -8.5 * s + beakOpen), true, false);
                    ctx.LineTo(new Point(13.0 * s, -7.2 * s), true, false);
                }
                botBeak.Freeze();
                dc.DrawGeometry(Solid(Blend(th.Accent, furDeep, 0.25)), null, botBeak);
            }

            // Soft rosy cheek blush & expressive eye with catchlight
            dc.DrawEllipse(AlphaBrush(earPink, 125), null, new Point(10.2 * s, -8.2 * s), 2.5 * s, 1.7 * s);
            if (closedEyes)
            {
                StreamGeometry be = new StreamGeometry();
                using (StreamGeometryContext ctx = be.Open())
                {
                    ctx.BeginFigure(new Point(5.2 * s, -12.6 * s), false, false);
                    ctx.QuadraticBezierTo(new Point(8.0 * s, -10.5 * s), new Point(10.8 * s, -12.6 * s), true, false);
                }
                be.Freeze();
                dc.DrawGeometry(null, new Pen(Solid(eyeDark), 1.45 * s) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, be);
            }
            else
            {
                double er = dragging ? 2.8 * s : 2.35 * s;
                dc.DrawEllipse(Solid(eyeDark), null, new Point(8.0 * s, -12.5 * s), er, er);
                dc.DrawEllipse(Solid(catchLight), null, new Point(8.8 * s, -13.3 * s), 0.9 * s, 0.9 * s);
            }
            if (airborne && Math.Abs(rig.BirdPitchDeg) > 0.2)
                dc.Pop();
        }

        private static void DrawGuineaPigStorybook(
            DrawingContext dc, PetRigState rig, StorybookPose pose, ThemePalette th, double s,
            double t, double breathe, bool walking, bool sleeping, bool dragging, bool airborne, bool closedEyes,
            Color furLight, Color coat, Color furShadow, Color furDeep, Color belly, Color stripe, Color earPink,
            Color eyeDark, Color catchLight, Pen softPen, double rimAlpha, Color rimColor)
        {
            double waddle = walking ? Math.Sin(t * 13.5) * 3.2 : 0;
            double pStep = walking ? Math.Sin(t * 13.5) * 5.0 * s : 0;
            double pLiftA = walking ? Math.Max(0, Math.Cos(t * 13.5)) * 3.2 * s : 0;
            double pLiftB = walking ? Math.Max(0, -Math.Cos(t * 13.5)) * 3.2 * s : 0;

            dc.PushTransform(new RotateTransform(waddle));

            // Alternating stubby storybook feet (far + near pairs for lively scurrying!)
            if (!sleeping)
            {
                double dragDrop = dragging ? 4.5 * s : 0;
                Brush farFoot = AlphaBrush(Blend(earPink, furDeep, 0.35), 220);
                dc.DrawEllipse(farFoot, softPen, new Point(-11 * s + pStep, -0.5 * s - pLiftB + dragDrop), 4.4 * s, 2.5 * s);
                dc.DrawEllipse(farFoot, softPen, new Point(11 * s - pStep, -0.5 * s - pLiftA + dragDrop), 4.0 * s, 2.3 * s);
                dc.DrawEllipse(Solid(earPink), softPen, new Point(-13 * s - pStep, -0.5 * s - pLiftA + dragDrop), 4.8 * s, 2.7 * s);
                dc.DrawEllipse(Solid(earPink), softPen, new Point(9 * s + pStep, -0.5 * s - pLiftB + dragDrop), 4.4 * s, 2.5 * s);
            }

            // Velvety plump loaf silhouette
            StreamGeometry body = new StreamGeometry();
            using (StreamGeometryContext ctx = body.Open())
            {
                ctx.BeginFigure(new Point(-24 * s, -8 * s), true, true);
                ctx.BezierTo(new Point(-25 * s, -22 * s - breathe * 0.5), new Point(-8 * s, -26 * s - breathe * 0.6), new Point(9 * s, -24 * s - breathe * 0.4), true, false);
                ctx.BezierTo(new Point(22 * s, -21 * s), new Point(25 * s, -9 * s), new Point(19 * s, -2.5 * s), true, false);
                ctx.BezierTo(new Point(8 * s, 0.5 * s), new Point(-14 * s, 1 * s), new Point(-24 * s, -8 * s), true, false);
            }
            body.Freeze();
            dc.DrawGeometry(FurGrad(furLight, furShadow, 90), softPen, body);

            // Clip calico saddle patch, cheek cream & rim light cleanly inside silhouette
            dc.PushClip(body);
            dc.DrawEllipse(AlphaBrush(stripe, 130), null, new Point(-7 * s, -14 * s), 11.2 * s, 10.8 * s);
            dc.DrawEllipse(AlphaBrush(belly, 165), null, new Point(14 * s, -8 * s), 8.8 * s, 6.6 * s);
            if (rimAlpha > 0.02)
                dc.DrawEllipse(AlphaBrush(rimColor, (byte)(rimAlpha * 80)), null, new Point(-1 * s, -22 * s), 15 * s, 2.8 * s);
            dc.Pop();

            // Petal-shaped folded ear
            double ef = rig.EarTwitch * Math.Sin(t * 36.0) * 1.8 * s;
            dc.DrawEllipse(Solid(furDeep), softPen, new Point(6.5 * s, -21.5 * s + ef * 0.4), 5.8 * s, 4.2 * s);
            dc.DrawEllipse(AlphaBrush(earPink, 140), null, new Point(6.8 * s, -20.8 * s + ef * 0.4), 3.6 * s, 2.3 * s);

            // Twitching nose & glossy dark button eye
            double twitch = Math.Sin(t * (pose == StorybookPose.Sniffing ? 22.0 : 9.0)) * 0.9 * s;
            if (closedEyes)
            {
                StreamGeometry ge = new StreamGeometry();
                using (StreamGeometryContext ctx = ge.Open())
                {
                    ctx.BeginFigure(new Point(11 * s, -13.5 * s), false, false);
                    ctx.QuadraticBezierTo(new Point(14 * s, -11.4 * s), new Point(17 * s, -13.5 * s), true, false);
                }
                ge.Freeze();
                dc.DrawGeometry(null, new Pen(Solid(eyeDark), 1.45 * s) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, ge);
            }
            else
            {
                double er = dragging ? 2.9 * s : 2.35 * s;
                dc.DrawEllipse(Solid(eyeDark), null, new Point(13.8 * s, -13.8 * s), er, er);
                dc.DrawEllipse(Solid(catchLight), null, new Point(14.6 * s, -14.6 * s), 0.9 * s, 0.9 * s);
            }
            dc.DrawEllipse(Solid(earPink), null, new Point(21.5 * s, -10.5 * s + twitch * 0.35), 2.1 * s, 1.6 * s);

            dc.Pop();
        }

        private static void DrawRabbitStorybook(
            DrawingContext dc, PetRigState rig, StorybookPose pose, ThemePalette th, double s,
            double t, double breathe, bool walking, bool sleeping, bool dragging, bool airborne, bool vibing, bool closedEyes,
            Color furLight, Color coat, Color furShadow, Color furDeep, Color belly, Color earPink,
            Color eyeDark, Color irisTone, Color catchLight, Pen softPen, double rimAlpha, Color rimColor)
        {
            double hop = (walking || pose == StorybookPose.Playing) ? Math.Abs(Math.Sin(t * 8.2)) * -10.5 * s : 0;
            bool grooming = (pose == StorybookPose.Grooming);
            bool eating = (pose == StorybookPose.Eating || pose == StorybookPose.Drinking);

            dc.PushTransform(new TranslateTransform(0, hop));

            // Multi-puff cotton ball tail
            dc.DrawEllipse(Solid(th.TextPrimary), softPen, new Point(-20 * s, -10 * s), 6.8 * s, 6.4 * s);
            dc.DrawEllipse(AlphaBrush(belly, 220), null, new Point(-21 * s, -12 * s), 4.0 * s, 3.8 * s);

            // Sculpted bunny body + strong haunch
            StreamGeometry body = new StreamGeometry();
            using (StreamGeometryContext ctx = body.Open())
            {
                ctx.BeginFigure(new Point(-19 * s, -8 * s), true, true);
                ctx.BezierTo(new Point(-20 * s, -22 * s - breathe * 0.5), new Point(-6 * s, -26 * s - breathe * 0.6), new Point(9 * s, -22 * s), true, false);
                ctx.BezierTo(new Point(19 * s, -18 * s), new Point(20 * s, -5 * s), new Point(12 * s, -1.5 * s), true, false);
                ctx.BezierTo(new Point(2 * s, 1 * s), new Point(-14 * s, 1 * s), new Point(-19 * s, -8 * s), true, false);
            }
            body.Freeze();
            dc.DrawGeometry(FurGrad(furLight, furShadow, 90), softPen, body);
            dc.PushClip(body);
            if (rimAlpha > 0.02)
                dc.DrawEllipse(AlphaBrush(rimColor, (byte)(rimAlpha * 80)), null, new Point(-2 * s, -22 * s), 13 * s, 2.8 * s);
            dc.Pop();

            // Far & near sculpted hind feet + dainty front paws with lively hop stride!
            if (!sleeping)
            {
                double hopPh = (walking || pose == StorybookPose.Playing) ? Math.Sin(t * 8.2) : 0;
                double kickBack = (airborne ? -7.5 : hopPh * -6.5) * s;
                double reachFwd = (airborne ? 6.0 : hopPh * 5.2) * s;
                double dragDrop = dragging ? 4.5 * s : 0;
                Brush farPawB = Solid(furShadow);
                dc.DrawEllipse(farPawB, softPen, new Point(-7 * s + kickBack * 0.75, -2.5 * s + dragDrop), 7.8 * s, 3.2 * s);
                dc.DrawEllipse(farPawB, softPen, new Point(9 * s + reachFwd * 0.75, -2.0 * s + dragDrop), 4.0 * s, 3.0 * s);
                dc.DrawEllipse(FurGrad(coat, furShadow, 90), softPen, new Point(-9 * s + kickBack, -2.5 * s + dragDrop), 8.5 * s, 3.6 * s);
                dc.DrawEllipse(FurGrad(coat, furShadow, 90), softPen, new Point(11 * s + reachFwd, -2.0 * s + dragDrop), 4.3 * s, 3.2 * s);
            }

            // Head & Long Spring-Lagged Velvet Ears
            double hx = sleeping ? 10 * s : 12.5 * s;
            double hy = (sleeping ? -14.5 : -25.5) * s + (eating ? 8 * s : 0) + breathe * 0.3;
            dc.PushTransform(new TranslateTransform(hx, hy));
            dc.PushTransform(new RotateTransform(rig.HeadTilt + (eating ? 12 : 0)));

            double earFold = sleeping ? -52 : (grooming ? -35 : -10);
            double ef = rig.EarTwitch * 12.0;

            // Back ear
            dc.PushTransform(new TranslateTransform(-2.5 * s, -8.5 * s));
            dc.PushTransform(new RotateTransform(earFold - 10 + rig.EarLag * 20.0 + ef * 0.4));
            dc.DrawEllipse(FurGrad(coat, furShadow, 90), softPen, new Point(0, -13 * s), 4.6 * s, 14.5 * s);
            dc.DrawEllipse(AlphaBrush(earPink, 175), null, new Point(0, -13 * s), 2.2 * s, 9.8 * s);
            dc.Pop();
            dc.Pop();

            // Front ear
            dc.PushTransform(new TranslateTransform(3.2 * s, -8.5 * s));
            dc.PushTransform(new RotateTransform(earFold + 6 + rig.EarLag * 24.0 - ef));
            dc.DrawEllipse(FurGrad(furLight, coat, 90), softPen, new Point(0, -13.5 * s), 4.8 * s, 15.0 * s);
            dc.DrawEllipse(AlphaBrush(earPink, 185), null, new Point(0, -13.5 * s), 2.3 * s, 10.2 * s);
            dc.Pop();
            dc.Pop();

            // Plump bunny cheeks & head
            dc.DrawEllipse(FurGrad(furLight, coat, 100), softPen, new Point(0, 0), 12.8 * s, 11.6 * s);
            dc.DrawEllipse(AlphaBrush(belly, 165), null, new Point(5.8 * s, 3.8 * s), 6.2 * s, 4.4 * s);

            DrawExpressiveFace(dc, 3.6 * s, -0.5 * s, rig.LookX, rig.LookY, closedEyes, dragging, false, eyeDark, irisTone, catchLight, earPink, s, true);
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }

        private static void DrawStoryEar(DrawingContext dc, double x1, double y1, double x2, double y2, double x3, double y3, Color outerA, Color outerB, Color inner, Pen softPen, double s)
        {
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext ctx = g.Open())
            {
                ctx.BeginFigure(new Point(x1, y1), true, true);
                ctx.QuadraticBezierTo(new Point((x1 + x2) * 0.5 - 1 * s, (y1 + y2) * 0.5), new Point(x2, y2), true, false);
                ctx.QuadraticBezierTo(new Point((x2 + x3) * 0.5 + 1 * s, (y2 + y3) * 0.5), new Point(x3, y3), true, false);
            }
            g.Freeze();
            dc.DrawGeometry(FurGrad(outerA, outerB, 90), softPen, g);

            StreamGeometry ig = new StreamGeometry();
            using (StreamGeometryContext ctx = ig.Open())
            {
                double cx = (x1 + x2 + x3) / 3.0;
                double cy = (y1 + y2 + y3) / 3.0;
                ctx.BeginFigure(new Point((x1 + cx) * 0.52, (y1 + cy) * 0.52), true, true);
                ctx.LineTo(new Point((x2 + cx) * 0.52, (y2 + cy) * 0.52), true, false);
                ctx.LineTo(new Point((x3 + cx) * 0.52, (y3 + cy) * 0.52), true, false);
            }
            ig.Freeze();
            dc.DrawGeometry(AlphaBrush(inner, 165), null, ig);
        }

        private static void DrawExpressiveFace(
            DrawingContext dc, double cx, double cy, double lookX, double lookY,
            bool closed, bool surprised, bool happy, Color eyeDark, Color irisTone, Color catchLight, Color noseC, double s, bool whiskers)
        {
            if (closed)
            {
                Pen ep = new Pen(Solid(eyeDark), Math.Max(1.2, 1.55 * s)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                ep.Freeze();
                StreamGeometry le = new StreamGeometry();
                using (StreamGeometryContext ctx = le.Open())
                {
                    ctx.BeginFigure(new Point(cx - 5.8 * s, cy - 0.6 * s), false, false);
                    ctx.QuadraticBezierTo(new Point(cx - 3.4 * s, cy + 1.9 * s), new Point(cx - 1.0 * s, cy - 0.6 * s), true, false);
                }
                le.Freeze();
                dc.DrawGeometry(null, ep, le);

                StreamGeometry re = new StreamGeometry();
                using (StreamGeometryContext ctx = re.Open())
                {
                    ctx.BeginFigure(new Point(cx + 1.6 * s, cy - 0.6 * s), false, false);
                    ctx.QuadraticBezierTo(new Point(cx + 4.0 * s, cy + 1.9 * s), new Point(cx + 6.4 * s, cy - 0.6 * s), true, false);
                }
                re.Freeze();
                dc.DrawGeometry(null, ep, re);
            }
            else
            {
                double rx = surprised ? 2.6 * s : 2.2 * s;
                double ry = surprised ? 2.85 * s : 2.4 * s;
                double pxOff = Math.Max(-0.9, Math.Min(0.9, lookX)) * 0.9 * s;
                double pyOff = Math.Max(-0.8, Math.Min(0.8, lookY)) * 0.7 * s;

                // Subtle soft iris ring + dark pupil + tiny quiet catchlight
                dc.DrawEllipse(Solid(irisTone), null, new Point(cx - 3.6 * s, cy - 1.0 * s), rx * 1.15, ry * 1.15);
                dc.DrawEllipse(Solid(eyeDark), null, new Point(cx - 3.6 * s + pxOff, cy - 1.0 * s + pyOff), rx * 0.85, ry * 0.9);
                dc.DrawEllipse(Solid(catchLight), null, new Point(cx - 2.9 * s + pxOff * 0.4, cy - 1.8 * s), 0.78 * s, 0.78 * s);

                dc.DrawEllipse(Solid(irisTone), null, new Point(cx + 3.6 * s, cy - 1.0 * s), rx * 1.15, ry * 1.15);
                dc.DrawEllipse(Solid(eyeDark), null, new Point(cx + 3.6 * s + pxOff, cy - 1.0 * s + pyOff), rx * 0.85, ry * 0.9);
                dc.DrawEllipse(Solid(catchLight), null, new Point(cx + 4.3 * s + pxOff * 0.4, cy - 1.8 * s), 0.78 * s, 0.78 * s);
            }

            // Soft nose & subtle calm w-smile line
            dc.DrawEllipse(Solid(noseC), null, new Point(cx + 0.5 * s, cy + 3.2 * s), 2.1 * s, 1.55 * s);
            Pen mouthP = new Pen(AlphaBrush(eyeDark, 140), Math.Max(0.8, 0.95 * s)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            mouthP.Freeze();
            dc.DrawLine(mouthP, new Point(cx + 0.5 * s, cy + 4.4 * s), new Point(cx - 1.6 * s, cy + 5.7 * s));
            dc.DrawLine(mouthP, new Point(cx + 0.5 * s, cy + 4.4 * s), new Point(cx + 2.6 * s, cy + 5.7 * s));

            if (whiskers)
            {
                Pen wp = new Pen(AlphaBrush(catchLight, 92), Math.Max(0.7, 0.85 * s)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                wp.Freeze();
                dc.DrawLine(wp, new Point(cx - 6.2 * s, cy + 3.0 * s), new Point(cx - 13.5 * s, cy + 1.8 * s));
                dc.DrawLine(wp, new Point(cx - 6.0 * s, cy + 4.4 * s), new Point(cx - 13.0 * s, cy + 5.0 * s));
                dc.DrawLine(wp, new Point(cx + 7.2 * s, cy + 3.0 * s), new Point(cx + 14.2 * s, cy + 1.8 * s));
                dc.DrawLine(wp, new Point(cx + 7.0 * s, cy + 4.4 * s), new Point(cx + 13.6 * s, cy + 5.0 * s));
            }
        }
    }
}
