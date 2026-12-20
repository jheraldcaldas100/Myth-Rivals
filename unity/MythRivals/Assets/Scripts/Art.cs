using System;
using System.Collections.Generic;
using UnityEngine;

namespace MythRivals.Game
{
    /// <summary>
    /// Figuras provisionales dibujadas por código. Para usar arte final basta con añadir
    /// Assets/Resources/Arte/{clave}.png (por ejemplo hoplitas, zeus_tormenta_3): tiene prioridad.
    /// </summary>
    public static class Art
    {
        public static readonly Color Ink = Hex("2a1f33");
        private static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();

        public static Color Hex(string h)
        {
            ColorUtility.TryParseHtmlString("#" + h, out var c);
            return c;
        }

        public static string ChampionKey(string id, string branch, int level) =>
            branch == null || level < 2 ? id : id + "_" + branch + "_" + level;

        public static Sprite Get(string key)
        {
            if (cache.TryGetValue(key, out var s) && s != null) return s;
            s = Resources.Load<Sprite>("Arte/" + key);
            if (s == null) s = Draw(key);
            cache[key] = s;
            return s;
        }

        // ---------- Pincel: formas con borde suave, coordenadas de -1 a 1 ----------

        private sealed class Canvas
        {
            public const int N = 144;
            public readonly Color[] Px = new Color[N * N];
            public Color Line = Ink;
            public float LineWidth = 0.055f;

            public void Fill(Func<Vector2, float> sdf, Color c, bool outline = true)
            {
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        float d = sdf(new Vector2((x + 0.5f) / N * 2 - 1, (y + 0.5f) / N * 2 - 1));
                        if (outline) Blend(y * N + x, Line, Cover(d - LineWidth));
                        Blend(y * N + x, c, Cover(d));
                    }
            }

            private static float Cover(float d) => Mathf.Clamp01(0.5f - d * N / 2);

            private void Blend(int i, Color c, float a)
            {
                a *= c.a;
                if (a <= 0) return;
                var o = Px[i];
                float outA = a + o.a * (1 - a);
                Px[i] = new Color((c.r * a + o.r * o.a * (1 - a)) / outA, (c.g * a + o.g * o.a * (1 - a)) / outA, (c.b * a + o.b * o.a * (1 - a)) / outA, outA);
            }

            public void Circle(float x, float y, float r, Color c, bool outline = true) =>
                Fill(p => (p - new Vector2(x, y)).magnitude - r, c, outline);

            public void Oval(float x, float y, float rx, float ry, Color c, bool outline = true)
            {
                float m = Mathf.Min(rx, ry);
                Fill(p => (new Vector2((p.x - x) / rx, (p.y - y) / ry).magnitude - 1) * m, c, outline);
            }

            public void Bar(float ax, float ay, float bx, float by, float r, Color c, bool outline = true)
            {
                Vector2 a = new Vector2(ax, ay), ab = new Vector2(bx, by) - a;
                Fill(p => (p - a - ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude)).magnitude - r, c, outline);
            }

            public void Poly(Color c, params float[] xy) => Poly(c, true, xy);

            public void Poly(Color c, bool outline, params float[] xy)
            {
                int n = xy.Length / 2;
                var v = new Vector2[n];
                for (int i = 0; i < n; i++) v[i] = new Vector2(xy[i * 2], xy[i * 2 + 1]);
                Fill(p =>
                {
                    float d = float.MaxValue; bool inside = false;
                    for (int i = 0, j = n - 1; i < n; j = i++)
                    {
                        Vector2 e = v[j] - v[i], w = p - v[i];
                        d = Mathf.Min(d, (w - e * Mathf.Clamp01(Vector2.Dot(w, e) / e.sqrMagnitude)).sqrMagnitude);
                        if (v[i].y > p.y != v[j].y > p.y && p.x < (v[j].x - v[i].x) * (p.y - v[i].y) / (v[j].y - v[i].y) + v[i].x) inside = !inside;
                    }
                    return (inside ? -1 : 1) * Mathf.Sqrt(d);
                }, c, outline);
            }

            public void Eyes(float y, float gap, Color iris)
            {
                foreach (int s in new[] { -1, 1 })
                {
                    Oval(s * gap, y, 0.095f, 0.12f, Color.white);
                    Circle(s * gap, y - 0.02f, 0.055f, iris, false);
                }
            }

            public void Person(Color skin, Color cloth)
            {
                Bar(-0.2f, -0.72f, -0.2f, -0.85f, 0.1f, skin);
                Bar(0.2f, -0.72f, 0.2f, -0.85f, 0.1f, skin);
                Oval(0, -0.45f, 0.4f, 0.34f, cloth);
                Circle(0, 0.15f, 0.43f, skin);
            }

            public Sprite Build(Vector4 border = default, float ppu = N)
            {
                var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                t.SetPixels(Px);
                t.Apply(false, true);
                return Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect, border);
            }
        }

        // ---------- Figuras ----------

        private static Sprite Draw(string key)
        {
            var g = new Canvas();
            Color skin = Hex("f2c197"), gold = Hex("ffc83d"), bronze = Hex("c98a3c"), wood = Hex("8a5a35"), steel = Hex("cfd8e3"), red = Hex("d8413f"), white = Color.white;
            string[] part = key.Split('_');

            if (part[0] == "medusa") { Medusa(g, key); return g.Build(); }
            if (part[0] == "zeus") { Zeus(g, key); return g.Build(); }

            switch (key)
            {
                // ---- Formas básicas para interfaz y efectos ----
                case "cuadro": g.Fill(p => -1, white, false); break;
                case "disco": g.Circle(0, 0, 0.96f, white, false); break;
                case "aro": g.Fill(p => Mathf.Abs(p.magnitude - 0.88f) - 0.07f, white, false); break;
                case "brillo": for (int i = 0; i < g.Px.Length; i++) { float x = (i % Canvas.N + 0.5f) / Canvas.N * 2 - 1, y = (i / Canvas.N + 0.5f) / Canvas.N * 2 - 1; float a = Mathf.Clamp01(1 - Mathf.Sqrt(x * x + y * y)); g.Px[i] = new Color(1, 1, 1, a * a); } break;
                case "panel":
                    g.Fill(p => { var q = new Vector2(Mathf.Max(Mathf.Abs(p.x) - 0.66f, 0), Mathf.Max(Mathf.Abs(p.y) - 0.66f, 0)); return q.magnitude - 0.33f; }, white, false);
                    return g.Build(new Vector4(50, 50, 50, 50), 200);
                case "estrella": g.Poly(gold, 0, 0.9f, 0.25f, 0.3f, 0.88f, 0.25f, 0.38f, -0.15f, 0.55f, -0.8f, 0, -0.42f, -0.55f, -0.8f, -0.38f, -0.15f, -0.88f, 0.25f, -0.25f, 0.3f); break;
                case "corazon":
                    g.Fill(p => { p.x = Mathf.Abs(p.x); float lobes = (p - new Vector2(0.37f, 0.25f)).magnitude - 0.44f; float tip = Mathf.Max((p.x + p.y * -1f - 0.75f - 0.08f) * 0.707f, p.y - 0.25f); return Mathf.Min(lobes, tip); }, Hex("ff5468"));
                    g.Circle(-0.42f, 0.38f, 0.11f, Hex("ffc3ca"), false);
                    break;

                // ---- Tropas ----
                case "hoplitas":
                    g.Bar(0.62f, -0.85f, 0.62f, 0.75f, 0.045f, wood);
                    g.Poly(steel, 0.5f, 0.68f, 0.62f, 0.96f, 0.74f, 0.68f);
                    g.Person(skin, Hex("b5342f"));
                    g.Bar(0, 0.55f, 0, 0.86f, 0.13f, red);
                    g.Fill(p => Mathf.Max((p - new Vector2(0, 0.17f)).magnitude - 0.48f, 0.12f - p.y + (Mathf.Abs(p.x) > 0.27f ? -0.45f : 0)), bronze);
                    g.Bar(0, 0.2f, 0, 0.02f, 0.05f, bronze);
                    g.Eyes(0.06f, 0.17f, Ink);
                    g.Circle(-0.35f, -0.42f, 0.4f, bronze);
                    g.Circle(-0.35f, -0.42f, 0.28f, red, false);
                    g.Bar(-0.47f, -0.57f, -0.35f, -0.27f, 0.035f, gold, false);
                    g.Bar(-0.23f, -0.57f, -0.35f, -0.27f, 0.035f, gold, false);
                    break;
                case "amazonas":
                    g.Oval(0, 0.02f, 0.55f, 0.6f, Hex("7a3b22"));
                    g.Person(Hex("d99a6c"), Hex("2fa37b"));
                    g.Fill(p => Mathf.Max((p - new Vector2(0, 0.17f)).magnitude - 0.47f, 0.32f - p.y - Mathf.Abs(p.x) * 0.5f), Hex("7a3b22"));
                    g.Bar(-0.4f, 0.33f, 0.4f, 0.33f, 0.045f, gold);
                    g.Eyes(0.08f, 0.17f, Hex("1f6b4f"));
                    g.Fill(p => Mathf.Max(Mathf.Abs((p - new Vector2(0.25f, -0.25f)).magnitude - 0.55f) - 0.05f, 0.5f - p.x), wood);
                    g.Bar(0.5f, 0.24f, 0.5f, -0.74f, 0.015f, white, false);
                    g.Bar(0.2f, -0.25f, 0.85f, -0.25f, 0.03f, steel);
                    break;
                case "minotauro":
                    foreach (int s in new[] { -1, 1 })
                    {
                        g.Poly(Hex("f3e6c8"), s * 0.35f, 0.42f, s * 0.85f, 0.5f, s * 0.9f, 0.95f, s * 0.68f, 0.68f, s * 0.35f, 0.66f);
                        g.Oval(s * 0.58f, 0.28f, 0.18f, 0.1f, Hex("7b4a2d"));
                        g.Bar(s * 0.5f, -0.3f, s * 0.68f, -0.6f, 0.15f, Hex("8d5735"));
                    }
                    g.Oval(0, -0.48f, 0.52f, 0.42f, Hex("8d5735"));
                    g.Bar(-0.35f, -0.62f, 0.35f, -0.62f, 0.06f, red);
                    g.Circle(0, 0.22f, 0.47f, Hex("8d5735"));
                    g.Oval(0, -0.02f, 0.33f, 0.22f, Hex("d9a981"));
                    g.Circle(-0.11f, 0.0f, 0.04f, Ink, false); g.Circle(0.11f, 0.0f, 0.04f, Ink, false);
                    g.Fill(p => Mathf.Max(Mathf.Abs((p - new Vector2(0, -0.12f)).magnitude - 0.1f) - 0.025f, p.y + 0.1f), gold);
                    g.Eyes(0.32f, 0.18f, red);
                    break;
                case "arpias":
                    foreach (int s in new[] { -1, 1 })
                        g.Poly(Hex("8e5bc7"), s * 0.15f, -0.1f, s * 0.6f, 0.55f, s * 0.98f, 0.45f, s * 0.9f, 0.1f, s * 0.95f, -0.2f, s * 0.7f, -0.25f, s * 0.65f, -0.5f, s * 0.2f, -0.45f);
                    g.Bar(-0.15f, -0.65f, -0.18f, -0.88f, 0.05f, gold); g.Bar(0.15f, -0.65f, 0.18f, -0.88f, 0.05f, gold);
                    g.Oval(0, -0.38f, 0.28f, 0.34f, Hex("b98be0"));
                    g.Poly(Hex("5c3590"), -0.4f, 0.2f, -0.45f, 0.85f, -0.12f, 0.62f, 0, 0.95f, 0.12f, 0.62f, 0.45f, 0.85f, 0.4f, 0.2f);
                    g.Circle(0, 0.2f, 0.37f, Hex("f0cfb0"));
                    g.Eyes(0.26f, 0.15f, Hex("c22f6b"));
                    g.Poly(gold, -0.1f, 0.12f, 0.1f, 0.12f, 0, -0.08f);
                    break;
                case "ciclope":
                    g.Bar(0.72f, -0.5f, 0.78f, 0.35f, 0.13f, wood);
                    g.Bar(-0.5f, -0.3f, -0.72f, -0.55f, 0.15f, Hex("7fb069")); g.Bar(0.5f, -0.3f, 0.72f, -0.45f, 0.15f, Hex("7fb069"));
                    g.Oval(0, -0.48f, 0.55f, 0.43f, Hex("7fb069"));
                    g.Oval(0, -0.68f, 0.45f, 0.2f, wood);
                    g.Poly(Hex("f3e6c8"), -0.12f, 0.62f, 0, 0.95f, 0.12f, 0.62f);
                    g.Circle(0, 0.2f, 0.5f, Hex("8fc276"));
                    g.Circle(0, 0.28f, 0.25f, white);
                    g.Circle(0, 0.26f, 0.13f, Hex("e08a1e"), false); g.Circle(0, 0.26f, 0.065f, Ink, false);
                    g.Bar(-0.22f, 0.58f, 0.22f, 0.58f, 0.05f, Hex("4e6e3c"));
                    g.Bar(-0.18f, -0.1f, 0.18f, -0.1f, 0.03f, Ink, false);
                    g.Poly(white, false, 0.06f, -0.09f, 0.12f, 0.03f, 0.18f, -0.09f);
                    break;
                case "espartos":
                    g.Bar(0.6f, -0.85f, 0.6f, 0.7f, 0.05f, wood);
                    g.Poly(steel, 0.46f, 0.6f, 0.6f, 0.95f, 0.74f, 0.6f);
                    g.Person(Hex("efe9d5"), Hex("6f7c8f"));
                    foreach (float y in new[] { -0.35f, -0.5f, -0.65f }) g.Bar(-0.2f, y, 0.2f, y, 0.035f, Hex("efe9d5"), false);
                    g.Oval(-0.17f, 0.1f, 0.13f, 0.15f, Ink, false); g.Oval(0.17f, 0.1f, 0.13f, 0.15f, Ink, false);
                    g.Circle(-0.17f, 0.09f, 0.05f, Hex("ff7a3d"), false); g.Circle(0.17f, 0.09f, 0.05f, Hex("ff7a3d"), false);
                    foreach (float x in new[] { -0.12f, 0f, 0.12f }) g.Bar(x, -0.14f, x, -0.22f, 0.02f, Ink, false);
                    g.Fill(p => Mathf.Max((p - new Vector2(0, 0.17f)).magnitude - 0.47f, 0.32f - p.y), Hex("6f7c8f"));
                    break;
                case "satiro":
                    foreach (int s in new[] { -1, 1 })
                    {
                        g.Poly(Hex("d9c7a0"), s * 0.15f, 0.5f, s * 0.35f, 0.95f, s * 0.38f, 0.45f);
                        g.Poly(skin, s * 0.35f, 0.25f, s * 0.8f, 0.35f, s * 0.38f, 0.02f);
                    }
                    g.Person(skin, Hex("8a5a35"));
                    g.Fill(p => Mathf.Max((p - new Vector2(0, 0.17f)).magnitude - 0.46f, 0.36f - p.y), Hex("a0522d"));
                    g.Poly(Hex("a0522d"), -0.2f, -0.2f, 0.2f, -0.2f, 0, -0.52f);
                    g.Eyes(0.14f, 0.17f, Hex("3d7a2a"));
                    for (int i = 0; i < 4; i++) g.Bar(-0.27f + i * 0.18f, -0.1f, -0.27f + i * 0.18f, -0.5f + i * 0.08f, 0.075f, Hex("f0c75e"));
                    g.Bar(-0.3f, -0.2f, 0.3f, -0.2f, 0.035f, red, false);
                    break;
                case "circe":
                    g.Oval(0, -0.05f, 0.56f, 0.68f, Hex("4b2a7b"));
                    g.Person(Hex("f7d3b5"), Hex("7d3fb5"));
                    g.Fill(p => Mathf.Max((p - new Vector2(0, 0.17f)).magnitude - 0.47f, 0.3f - p.y - Mathf.Abs(p.x) * 0.7f), Hex("4b2a7b"));
                    g.Bar(-0.36f, 0.42f, 0.36f, 0.42f, 0.04f, gold); g.Circle(0, 0.45f, 0.09f, Hex("ff5fa8"));
                    g.Eyes(0.1f, 0.17f, Hex("7d3fb5"));
                    g.Bar(-0.07f, -0.14f, 0.07f, -0.14f, 0.025f, red, false);
                    g.Bar(0.55f, -0.8f, 0.68f, 0.3f, 0.045f, wood);
                    g.Circle(0.7f, 0.45f, 0.17f, Hex("ff5fa8")); g.Circle(0.65f, 0.5f, 0.05f, white, false);
                    break;
                case "serpiente":
                    g.Oval(0, -0.6f, 0.7f, 0.25f, Hex("2f8f4e")); g.Oval(0, -0.38f, 0.5f, 0.2f, Hex("3fae62"));
                    g.Bar(0, -0.3f, 0, 0.25f, 0.2f, Hex("3fae62"));
                    g.Oval(0, 0.4f, 0.38f, 0.32f, Hex("3fae62"));
                    g.Eyes(0.47f, 0.17f, red);
                    g.Bar(0, 0.16f, 0, 0.0f, 0.03f, red, false);
                    break;
                case "cerdo":
                    foreach (int s in new[] { -1, 1 }) { g.Poly(Hex("f08aa6"), s * 0.2f, 0.5f, s * 0.55f, 0.85f, s * 0.6f, 0.3f); g.Bar(s * 0.28f, -0.65f, s * 0.28f, -0.82f, 0.12f, Hex("f08aa6")); }
                    g.Oval(0, -0.15f, 0.72f, 0.62f, Hex("ffa9c0"));
                    g.Eyes(0.15f, 0.3f, Ink);
                    g.Oval(0, -0.12f, 0.26f, 0.19f, Hex("f08aa6")); g.Oval(-0.09f, -0.12f, 0.04f, 0.07f, Ink, false); g.Oval(0.09f, -0.12f, 0.04f, 0.07f, Ink, false);
                    break;
                case "roca": g.Poly(Hex("8b8794"), -0.7f, -0.35f, -0.6f, 0.4f, -0.1f, 0.72f, 0.5f, 0.55f, 0.75f, -0.05f, 0.4f, -0.65f, -0.3f, -0.7f); g.Poly(Hex("aaa6b3"), false, -0.45f, 0.2f, -0.1f, 0.5f, 0.3f, 0.4f, 0, 0.1f); break;

                // ---- Hechizos ----
                case "flechas_apolo":
                    foreach (float x in new[] { -0.5f, 0f, 0.5f })
                    {
                        float y = x == 0 ? -0.15f : 0.1f;
                        g.Bar(x, y + 0.7f, x, y - 0.4f, 0.05f, wood);
                        g.Poly(gold, x - 0.17f, y - 0.35f, x + 0.17f, y - 0.35f, x, y - 0.75f);
                        g.Poly(red, x - 0.15f, y + 0.85f, x, y + 0.65f, x + 0.15f, y + 0.85f, x + 0.15f, y + 0.6f, x, y + 0.4f, x - 0.15f, y + 0.6f);
                    }
                    break;
                case "egida":
                    g.Poly(gold, -0.7f, 0.7f, 0, 0.85f, 0.7f, 0.7f, 0.65f, -0.1f, 0, -0.85f, -0.65f, -0.1f);
                    g.Poly(Hex("3f7fd1"), false, -0.52f, 0.54f, 0, 0.66f, 0.52f, 0.54f, 0.48f, -0.05f, 0, -0.6f, -0.48f, -0.05f);
                    g.Circle(0, 0.12f, 0.25f, gold, false); g.Circle(-0.09f, 0.15f, 0.05f, Ink, false); g.Circle(0.09f, 0.15f, 0.05f, Ink, false);
                    break;
                case "marea":
                    g.Fill(p => p.y - 0.15f - 0.25f * Mathf.Sin(p.x * 5), Hex("8fd9f5"), false);
                    g.Fill(p => p.y + 0.15f - 0.22f * Mathf.Sin(p.x * 5 + 1.5f), Hex("3fa7e0"), false);
                    g.Fill(p => p.y + 0.5f - 0.18f * Mathf.Sin(p.x * 5 + 3), Hex("2272b8"), false);
                    g.Bar(0, -0.75f, 0, 0.7f, 0.06f, gold); g.Bar(-0.3f, 0.35f, 0.3f, 0.35f, 0.06f, gold); g.Bar(-0.3f, 0.35f, -0.3f, 0.75f, 0.06f, gold); g.Bar(0.3f, 0.35f, 0.3f, 0.75f, 0.06f, gold);
                    break;
                case "ambrosia":
                    g.Bar(0, -0.2f, 0, -0.6f, 0.1f, gold); g.Oval(0, -0.7f, 0.38f, 0.12f, gold);
                    g.Fill(p => Mathf.Max((p - new Vector2(0, 0.35f)).magnitude - 0.6f, p.y - 0.35f), gold);
                    g.Oval(0, 0.35f, 0.58f, 0.14f, Hex("ff7fb0")); g.Circle(0.2f, 0.65f, 0.09f, Hex("ff7fb0")); g.Circle(-0.15f, 0.75f, 0.06f, Hex("ff7fb0"));
                    break;
                case "hades":
                    g.Poly(Hex("3fd0c9"), -0.6f, -0.5f, -0.75f, 0.2f, -0.45f, 0.1f, -0.35f, 0.75f, -0.05f, 0.45f, 0.2f, 0.95f, 0.4f, 0.3f, 0.7f, 0.45f, 0.6f, -0.5f);
                    g.Circle(0, -0.1f, 0.45f, Hex("f4f0e0")); g.Bar(-0.15f, -0.55f, 0.15f, -0.55f, 0.13f, Hex("f4f0e0"));
                    g.Oval(-0.18f, -0.1f, 0.13f, 0.15f, Ink, false); g.Oval(0.18f, -0.1f, 0.13f, 0.15f, Ink, false); g.Poly(Ink, false, -0.06f, -0.33f, 0.06f, -0.33f, 0, -0.22f);
                    break;
                default: g.Circle(0, 0, 0.7f, Color.magenta); Debug.LogWarning("Figura sin dibujar: " + key); break;
            }
            return g.Build();
        }

        private static void Medusa(Canvas g, string key)
        {
            bool stone = key.Contains("petrificadora"), queen = key.Contains("serpiente"), max = key.EndsWith("3");
            Color skin = stone ? Hex("dfe3ea") : queen ? Hex("6cc57a") : Hex("a5cf8c");
            Color snake = stone ? Hex("8d95a8") : queen ? Hex("1f7d45") : Hex("3f9a57");
            Color cloth = stone ? Hex("b9c0d0") : queen ? Hex("14603a") : Hex("7a5bb0"), gold = Hex("ffc83d");
            if (max) Glow(g, stone ? gold : Hex("59e08a"));
            for (int i = 0; i < 7; i++)
            {
                float a = Mathf.PI * (0.02f + i * 0.16f), x = Mathf.Cos(a), y = Mathf.Sin(a);
                g.Bar(x * 0.35f, 0.2f + y * 0.35f, x * 0.68f, 0.2f + y * 0.62f, 0.085f, snake);
                g.Circle(x * 0.72f, 0.2f + y * 0.66f, 0.115f, snake);
                g.Circle(x * 0.75f, 0.23f + y * 0.66f, 0.035f, gold, false);
            }
            if (queen) { g.Bar(0.2f, -0.75f, 0.7f, -0.8f, 0.13f, snake); g.Bar(0.7f, -0.8f, 0.85f, -0.5f, 0.09f, snake); }
            g.Person(skin, cloth);
            g.Bar(-0.3f, -0.35f, 0.3f, -0.35f, 0.04f, gold);
            g.Eyes(0.12f, 0.18f, stone ? Hex("f0a500") : red());
            g.Bar(-0.1f, -0.12f, 0.1f, -0.12f, 0.025f, Ink, false);
            if (queen || max) Crown(g, 0.5f);

            Color red() => Hex("d8413f");
        }

        private static void Zeus(Canvas g, string key)
        {
            bool storm = key.Contains("tormenta"), king = key.Contains("olimpo"), max = key.EndsWith("3");
            Color hair = storm ? Hex("c3cde6") : Color.white, cloth = storm ? Hex("2c4a9a") : king ? Hex("f2b92c") : Hex("6fa8e8"), gold = Hex("ffc83d");
            if (max) Glow(g, storm ? Hex("58b8ff") : gold);
            if (storm) foreach (var c in new[] { new Vector3(-0.6f, 0.55f, 0.27f), new Vector3(0.6f, 0.55f, 0.27f), new Vector3(0, 0.72f, 0.26f), new Vector3(-0.32f, 0.68f, 0.26f), new Vector3(0.32f, 0.68f, 0.26f) }) g.Circle(c.x, c.y, c.z, Hex("55607f"));
            g.Circle(0, 0.2f, 0.53f, hair);
            g.Person(Hex("f2c197"), cloth);
            g.Bar(-0.3f, -0.2f, 0.25f, -0.65f, 0.06f, king ? Color.white : gold);
            g.Fill(p => Mathf.Max((p - new Vector2(0, 0.2f)).magnitude - 0.47f, 0.38f - p.y - Mathf.Abs(p.x) * 0.3f), hair);
            g.Poly(hair, -0.42f, 0.08f, -0.2f, -0.02f, 0, 0.02f, 0.2f, -0.02f, 0.42f, 0.08f, 0.3f, -0.35f, 0, -0.6f, -0.3f, -0.35f);
            g.Bar(-0.08f, -0.1f, 0.08f, -0.1f, 0.03f, Hex("b5524a"), false);
            g.Eyes(0.16f, 0.17f, storm ? Hex("2aa8ff") : Hex("3b6fc4"));
            g.Bar(-0.27f, 0.34f, -0.08f, 0.3f, 0.035f, hair); g.Bar(0.27f, 0.34f, 0.08f, 0.3f, 0.035f, hair);
            g.Poly(storm ? Hex("7fdcff") : gold, 0.62f, 0.35f, 0.9f, 0.35f, 0.76f, 0, 0.95f, 0, 0.5f, -0.7f, 0.62f, -0.18f, 0.45f, -0.18f);
            if (king) Crown(g, 0.6f);
            if (king && max)
            {
                g.Poly(Hex("7a4a26"), -0.95f, 0.15f, -0.72f, 0.1f, -0.5f, 0.15f, -0.55f, -0.3f, -0.72f, -0.42f, -0.9f, -0.3f);
                g.Circle(-0.72f, 0.2f, 0.16f, Color.white); g.Poly(gold, -0.78f, 0.17f, -0.66f, 0.17f, -0.72f, 0.04f); g.Circle(-0.78f, 0.24f, 0.03f, Ink, false); g.Circle(-0.66f, 0.24f, 0.03f, Ink, false);
            }
        }

        private static void Crown(Canvas g, float y) =>
            g.Poly(Hex("ffc83d"), -0.32f, y, -0.38f, y + 0.36f, -0.18f, y + 0.18f, 0, y + 0.4f, 0.18f, y + 0.18f, 0.38f, y + 0.36f, 0.32f, y);

        private static void Glow(Canvas g, Color c)
        {
            for (int i = 4; i > 0; i--) g.Circle(0, 0, 0.6f + i * 0.095f, new Color(c.r, c.g, c.b, 0.16f), false);
        }
    }
}
