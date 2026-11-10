using System;
using Godot;

namespace GuitarProGamer
{
    /// <summary>The five difficulty stars, drawn once into textures. Each star is grander than the one before:
    /// 1 a plain embossed star · 2 bigger, glossier · 3 glowing · 4 sparkling · 5 the big one, with electricity crackling around it.</summary>
    public static class DifficultyStars
    {
        public static readonly string[] Names = { "Very easy", "Easy", "Medium", "Hard", "Very hard" };
        const int S = 3;                                   // texture pixels per interface pixel (kept sharp when scaled)
        const float H = 37, Cy = 21.5f;
        static readonly float[] R = { 7.6f, 8.3f, 9f, 9.8f, 10.8f };
        static readonly float[] Cx = new float[5];
        static readonly float W;
        static readonly ImageTexture[] _strip = new ImageTexture[6];

        static DifficultyStars()
        {
            float x = 1;
            for (int i = 0; i < 5; i++) { x += R[i] + (i == 4 ? 5 : 0); Cx[i] = x; x += R[i] + 1.5f; }
            W = x + 8;
        }

        public static float Aspect => W / H;
        public static Vector2 SizeFor(float height) => new(height * Aspect, height);

        /// <summary>Strip with the first `level` stars lit (1–5); the rest are faint outlines.</summary>
        public static Texture2D Strip(int level)
        {
            level = Math.Clamp(level, 0, 5);
            return _strip[level] ??= Render(level);
        }

        /// <summary>Segments of the lightning around the fifth star, in units of its radius (y up). Always the same ones.</summary>
        static readonly (float, float, float, float)[] Bolts = MakeBolts();
        static (float, float, float, float)[] MakeBolts()
        {
            var o = new System.Collections.Generic.List<(float, float, float, float)>();
            var rnd = new Random(7);
            float Rn(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            // each bolt starts at some angle near the star and zigzags roughly around it, sometimes forking
            float[] starts = { 0.25f, 1.05f, 1.9f, 2.75f, 3.6f, 4.45f, 5.35f };
            foreach (float a0 in starts)
            {
                float ang = a0 + Rn(-0.12f, 0.12f), r = Rn(0.35f, 1.2f), dir = rnd.Next(2) == 0 ? 1f : -1f;
                float x = MathF.Sin(ang) * r, y = MathF.Cos(ang) * r;
                int n = rnd.Next(2, 5);
                for (int k = 0; k < n; k++)
                {
                    ang += dir * Rn(0.14f, 0.4f);
                    r = Math.Clamp(r + Rn(-0.45f, 0.45f), 0.2f, 1.45f);
                    float nx = MathF.Sin(ang) * r, ny = Math.Clamp(MathF.Cos(ang) * r, -1.2f, 1.65f);
                    o.Add((x, y, nx, ny));
                    if (rnd.Next(3) == 0)
                    {
                        float fa = ang + Rn(-0.35f, 0.35f), fr = Math.Min(r + Rn(0.15f, 0.3f), 1.5f);
                        o.Add((nx, ny, MathF.Sin(fa) * fr, Math.Clamp(MathF.Cos(fa) * fr, -1.2f, 1.65f)));
                    }
                    x = nx; y = ny;
                }
            }
            return o.ToArray();
        }

        static float Smooth(float a, float b, float x) { float t = Math.Clamp((x - a) / (b - a), 0f, 1f); return t * t * (3 - 2 * t); }

        /// <summary>Signed distance to a five-pointed star (negative inside). y points up.</summary>
        static float Sd(float px, float py, float r, float rf)
        {
            const float k1x = 0.809016994f, k1y = -0.587785252f;
            px = Math.Abs(px);
            float d1 = 2f * Math.Max(k1x * px + k1y * py, 0f); px -= d1 * k1x; py -= d1 * k1y;
            float d2 = 2f * Math.Max(-k1x * px + k1y * py, 0f); px -= d2 * -k1x; py -= d2 * k1y;
            px = Math.Abs(px); py -= r;
            float bax = rf * -k1y, bay = rf * k1x - 1f;
            float h = Math.Clamp((px * bax + py * bay) / (bax * bax + bay * bay), 0f, r);
            float qx = px - bax * h, qy = py - bay * h;
            return MathF.Sqrt(qx * qx + qy * qy) * MathF.Sign(py * bax - px * bay);
        }

        static ImageTexture Render(int level)
        {
            int w = (int)(W * S), h = (int)(H * S);
            var buf = new float[w * h * 4];
            void Over(int idx, float r, float g, float b, float a)
            {
                if (a <= 0) return;
                a = Math.Min(a, 1f);
                float da = buf[idx + 3], oa = a + da * (1 - a);
                if (oa <= 0) return;
                buf[idx] = (r * a + buf[idx] * da * (1 - a)) / oa;
                buf[idx + 1] = (g * a + buf[idx + 1] * da * (1 - a)) / oa;
                buf[idx + 2] = (b * a + buf[idx + 2] * da * (1 - a)) / oa;
                buf[idx + 3] = oa;
            }
            for (int i = 0; i < 5; i++)
            {
                bool lit = i < level;
                int L = i + 1;
                float rad = lit ? R[i] : R[0] * 0.85f, reach = lit ? rad * (L == 5 ? 2.3f : 2.0f) : rad * 1.2f;
                int x0 = Math.Max(0, (int)((Cx[i] - reach) * S)), x1 = Math.Min(w - 1, (int)((Cx[i] + reach) * S));
                for (int y = 0; y < h; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = (x + 0.5f) / S - Cx[i], py = Cy - (y + 0.5f) / S;
                        float d = Sd(px, py, rad, 0.47f);
                        int idx = (y * w + x) * 4;
                        if (!lit)
                        {
                            Over(idx, 0.55f, 0.62f, 0.8f, Smooth(0.75f, 0.2f, Math.Abs(d + 0.5f)) * 0.3f);
                            continue;
                        }
                        float rho = MathF.Sqrt(px * px + py * py), th = MathF.Atan2(px, py);
                        // ---- behind the star: glow, or the aura of the fifth
                        if (L == 5) Over(idx, 1f, 0.82f, 0.3f, 0.9f * MathF.Exp(-Math.Max(d, 0f) / 3.8f) * Smooth(reach, reach * 0.7f, rho));
                        else if (L >= 2 && d > -0.5f)
                        {
                            float amt = L == 2 ? 0.28f : L == 3 ? 0.55f : 0.75f, gw = L == 2 ? 1.5f : L == 3 ? 2.4f : 3.2f;
                            Over(idx, 1f, 0.8f, 0.3f, amt * MathF.Exp(-Math.Max(d, 0f) / gw) * Smooth(reach, reach * 0.7f, rho));
                        }
                        // ---- the star: faceted relief (each point half in light, half in shade), rim and gloss
                        float a = Smooth(0.35f, -0.35f, d);
                        if (a > 0)
                        {
                            float cr = 1f, cg = L == 1 ? 0.72f : L == 5 ? 0.9f : 0.8f + 0.02f * L, cb = L == 5 ? 0.32f : 0.16f + 0.03f * L;
                            if (L == 1) cr = 0.93f;
                            float relief = 0.1f + 0.05f * L;
                            int k = (int)MathF.Floor(th / (MathF.PI / 5f));
                            float sh = 1f + relief * ((k & 1) != 0 ? 1f : -1f) + 0.12f * (py / rad);
                            cr *= sh; cg *= sh; cb *= sh;
                            float gloss = L == 1 ? 0f : 0.15f + 0.16f * L;
                            float gx = px + 0.25f * rad, gy = py - 0.3f * rad, gg = gloss * MathF.Exp(-(gx * gx + gy * gy) / (0.09f * rad * rad));
                            cr += gg; cg += gg; cb += gg;
                            float rim = Smooth(1.0f, 0.1f, -d) * 0.9f;
                            float or_ = L == 5 ? 0.7f : 0.42f, og = L == 5 ? 0.36f : 0.22f, ob = 0.02f;
                            cr = cr + (or_ - cr) * rim; cg = cg + (og - cg) * rim; cb = cb + (ob - cb) * rim;
                            Over(idx, Math.Min(cr, 1f), Math.Min(cg, 1f), Math.Min(cb, 1f), a);
                        }
                        // ---- sparkle: a four-ray glint on the fourth, a white-hot centre on the fifth
                        if (L == 5)
                        {
                            // crackling electricity around it: thin white bolts with a cyan halo
                            float best = 1e9f;
                            foreach (var (ax0, ay0, bx0, by0) in Bolts)
                            {
                                float ex = (bx0 - ax0) * rad, ey = (by0 - ay0) * rad, qx = px - ax0 * rad, qy = py - ay0 * rad;
                                float t = Math.Clamp((qx * ex + qy * ey) / (ex * ex + ey * ey), 0f, 1f);
                                float dx = qx - ex * t, dy = qy - ey * t;
                                best = Math.Min(best, dx * dx + dy * dy);
                            }
                            float bd = MathF.Sqrt(best);
                            Over(idx, 0.35f, 0.9f, 1f, MathF.Exp(-bd / 0.8f) * 0.7f);
                            Over(idx, 0.92f, 1f, 1f, Smooth(0.5f, 0.12f, bd));
                        }
                        if (L >= 4)
                        {
                            float len = rad * (L == 5 ? 1.5f : 1.7f), ax = Math.Abs(px), ay = Math.Abs(py);
                            float s = MathF.Exp(-ax * 1.5f) * MathF.Exp(-ay / (len * 0.45f)) + MathF.Exp(-ay * 1.5f) * MathF.Exp(-ax / (len * 0.45f));
                            Over(idx, 1f, 1f, 0.92f, s * (L == 5 ? 0.6f : 0.75f) * Smooth(reach, reach * 0.7f, Math.Max(ax, ay)));
                        }
                    }
            }
            var bytes = new byte[w * h * 4];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)Math.Clamp((int)(buf[i] * 255f + 0.5f), 0, 255);
            var img = Image.CreateFromData(w, h, false, Image.Format.Rgba8, bytes);
            return ImageTexture.CreateFromImage(img);
        }
    }
}
