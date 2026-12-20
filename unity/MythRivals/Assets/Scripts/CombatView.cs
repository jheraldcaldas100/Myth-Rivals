using System;
using System.Collections;
using System.Collections.Generic;
using MythRivals.Core;
using UnityEngine;
using EventType = MythRivals.Core.EventType;

namespace MythRivals.Game
{
    /// <summary>
    /// Reproduce un Combat: avanza la simulación a 20 pasos por segundo, interpola posiciones
    /// y convierte sus eventos en efectos. No decide nada del resultado.
    /// </summary>
    public sealed class CombatView : MonoBehaviour
    {
        private sealed class UnitView
        {
            public Unit Unit;
            public Transform Root, Body;
            public SpriteRenderer Art, Bubble, Aura, HpBack, Hp, Mark;
            public Vector3 From, To;
            public float Size, Lunge, Flash, Dying = -1;
            public Vector3 LungeDir;
            public string Key;
        }

        private sealed class Fx
        {
            public Transform T; public SpriteRenderer R; public TextMesh Text;
            public float Age, Life; public Vector3 From, To; public float Size0, Size1; public Color Color; public bool Arc;
        }

        public float Speed = 1;
        /// <summary>Fracción de vida restante de cada ejército, para la interfaz.</summary>
        public readonly float[] ArmyHp = { 1, 1 };
        public Action<CombatEvent> OnSpell;

        private readonly Dictionary<int, UnitView> views = new Dictionary<int, UnitView>();
        private readonly List<int> gone = new List<int>();
        private readonly List<Fx> fx = new List<Fx>();
        private readonly Dictionary<int, int> damageText = new Dictionary<int, int>();
        private readonly long[] startHp = new long[2];
        private Combat combat;
        private int texts;

        public void Clear()
        {
            views.Clear(); fx.Clear(); damageText.Clear(); texts = 0; combat = null;
            Ui.Clear(transform);
        }

        public IEnumerator Play(Combat c)
        {
            Clear();
            combat = c;
            startHp[0] = startHp[1] = 0;
            foreach (var u in c.Units) startHp[u.Team] += u.MaxHp;
            Sync(true);

            const float dt = 1f / Combat.TicksPerSecond;
            float acc = 0, wait = 0.5f;
            while (wait > 0) { wait -= Time.deltaTime; Render(1, Time.deltaTime); yield return null; }
            while (!c.Finished)
            {
                float d = Mathf.Min(Time.deltaTime, 0.1f) * Speed;
                acc += d;
                while (acc >= dt && !c.Finished)
                {
                    acc -= dt;
                    c.Step();
                    foreach (var e in c.Events) Show(e);
                    Sync(false);
                }
                Render(acc / dt, d);
                yield return null;
            }
            for (float t = 0; t < 0.9f; t += Time.deltaTime) { Render(1, Time.deltaTime); yield return null; }
        }

        // ---------- Unidades ----------

        private void Sync(bool first)
        {
            long a = 0, b = 0;
            gone.Clear();
            gone.AddRange(views.Keys);
            foreach (var u in combat.Units)
            {
                if (!views.TryGetValue(u.Id, out var v)) v = Create(u);
                gone.Remove(u.Id);
                v.From = first ? BoardView.ToLocal(u.X, u.Y) : v.To;
                v.To = BoardView.ToLocal(u.X, u.Y);
                if (u.Alive) { v.Dying = -1; if (u.Team == 0) a += u.Hp; else b += u.Hp; }
                else if (v.Dying < 0) v.Dying = 0;
            }
            foreach (int id in gone) if (views[id].Dying < 0) views[id].Dying = 0;
            ArmyHp[0] = Mathf.Clamp01((float)a / startHp[0]);
            ArmyHp[1] = Mathf.Clamp01((float)b / startHp[1]);
        }

        private UnitView Create(Unit u)
        {
            var v = new UnitView { Unit = u, Size = BoardView.SizeOf(u.Def) };
            v.Root = new GameObject(u.Def.id + " " + u.Id).transform;
            v.Root.SetParent(transform, false);
            v.From = v.To = BoardView.ToLocal(u.X, u.Y);
            BoardView.Shadow(v.Root, 0, 0, v.Size, u.Team, 0);
            v.Body = new GameObject("Cuerpo").transform;
            v.Body.SetParent(v.Root, false);
            v.Key = u.IsChampion ? Art.ChampionKey(u.Def.id, u.Branch?.id, u.Level) : u.Def.id;
            v.Aura = BoardView.Sprite(v.Body, "brillo", 0, v.Size * 0.25f, v.Size * 1.8f, v.Size * 1.8f, Color.clear, 0);
            v.Art = BoardView.Sprite(v.Body, v.Key, 0, v.Size * 0.28f, v.Size, v.Size, Color.white, 0);
            v.Bubble = BoardView.Sprite(v.Body, "aro", 0, v.Size * 0.25f, v.Size * 1.25f, v.Size * 1.25f, Color.clear, 0);
            v.Mark = BoardView.Sprite(v.Body, "estrella", 0, v.Size * 0.95f, 0.26f, 0.26f, Color.clear, 0);
            float w = Mathf.Max(0.3f, v.Size * 0.7f);
            v.HpBack = BoardView.Sprite(v.Root, "cuadro", 0, v.Size * 0.88f, w + 0.05f, 0.1f, Art.Ink, 0);
            v.Hp = BoardView.Sprite(v.Root, "cuadro", 0, v.Size * 0.88f, w, 0.06f, u.Team == 0 ? Ui.Blue : Ui.Red, 0);
            views[u.Id] = v;
            return v;
        }

        private void Render(float alpha, float dt)
        {
            int tick = combat.Tick;
            gone.Clear();
            foreach (var kv in views)
            {
                var v = kv.Value; var u = v.Unit;
                var pos = Vector3.Lerp(v.From, v.To, alpha);
                bool moving = (v.To - v.From).sqrMagnitude > 0.00002f, off = combat.Disabled(u);
                v.Lunge = Mathf.Max(0, v.Lunge - dt * 5);
                v.Flash = Mathf.Max(0, v.Flash - dt * 6);
                v.Root.localPosition = pos;
                float hop = moving && !off ? Mathf.Abs(Mathf.Sin(Time.time * 11 + u.Id)) * 0.07f : 0;
                if (u.Is("arpias")) hop = 0.18f + Mathf.Sin(Time.time * 9 + u.Id) * 0.04f;
                v.Body.localPosition = v.LungeDir * (Mathf.Sin(v.Lunge * Mathf.PI) * 0.18f) + new Vector3(0, hop, 0);

                bool pig = tick < u.PigUntil, stone = tick < u.PetrifiedUntil, stun = tick < u.StunUntil, bless = tick < u.BlessUntil;
                string key = pig ? "cerdo" : v.Key;
                if (v.Art.sprite != Art.Get(key)) v.Art.sprite = Art.Get(key);
                var color = stone ? Art.Hex("8f96a3") : u.IsSpirit ? new Color(0.45f, 1, 0.95f, 0.65f) : tick < u.PoisonUntil ? Art.Hex("a9e89a") : tick < u.SlowUntil ? Art.Hex("9fc4ff") : Color.white;
                color = Color.Lerp(color, new Color(1, 0.35f, 0.35f, color.a), v.Flash * 0.7f);
                float scale = 1;
                if (v.Dying >= 0)
                {
                    v.Dying += dt * 3.5f;
                    color.a *= Mathf.Clamp01(1 - v.Dying);
                    scale = 1 - 0.5f * Mathf.Clamp01(v.Dying);
                    if (v.Dying >= 1) gone.Add(kv.Key);
                }
                v.Art.color = color;
                v.Body.localScale = new Vector3(scale, scale, 1);
                v.Aura.color = bless ? new Color(1, 0.8f, 0.2f, 0.75f) : tick < u.VulnUntil ? new Color(1, 0.2f, 0.6f, 0.6f) : Color.clear;
                v.Bubble.color = u.Shield > 0 ? new Color(0.45f, 0.85f, 1, 0.85f) : Color.clear;
                v.Mark.color = stun && !stone ? Color.white : Color.clear;
                v.Mark.transform.localRotation = Quaternion.Euler(0, 0, Time.time * 200);

                float w = Mathf.Max(0.3f, v.Size * 0.7f), f = Mathf.Clamp01((float)u.Hp / u.MaxHp);
                v.Hp.transform.localScale = new Vector3(w * f, 0.06f, 1);
                v.Hp.transform.localPosition = new Vector3(-w * (1 - f) / 2, v.HpBack.transform.localPosition.y, 0);
                v.Hp.enabled = v.HpBack.enabled = v.Dying < 0;

                int o = BoardView.OrderFor(pos.y) * 4;
                v.Root.GetChild(0).GetComponent<SpriteRenderer>().sortingOrder = o - 3;
                v.Root.GetChild(1).GetComponent<SpriteRenderer>().sortingOrder = o - 2;
                v.Aura.sortingOrder = o - 1; v.Art.sortingOrder = o; v.Bubble.sortingOrder = o + 1;
                v.Mark.sortingOrder = v.HpBack.sortingOrder = 7000; v.Hp.sortingOrder = 7001;
            }
            foreach (int id in gone) { Destroy(views[id].Root.gameObject); views.Remove(id); }

            for (int i = fx.Count - 1; i >= 0; i--)
            {
                var e = fx[i];
                e.Age += dt;
                if (e.Age < 0) continue;
                float t = e.Age / e.Life;
                if (t >= 1) { if (e.Text != null) texts--; Destroy(e.T.gameObject); fx.RemoveAt(i); continue; }
                e.T.gameObject.SetActive(true);
                var p = Vector3.Lerp(e.From, e.To, t);
                if (e.Arc) p.y += Mathf.Sin(t * Mathf.PI) * 1.1f;
                e.T.localPosition = p;
                var col = e.Color; col.a *= e.Arc ? 1 : 1 - t * t;
                if (e.Text != null) e.Text.color = col;
                else
                {
                    e.R.color = col;
                    if (e.Size1 > 0) { float s = Mathf.Lerp(e.Size0, e.Size1, t); e.T.localScale = new Vector3(s, s, 1); }
                }
            }
        }

        // ---------- Efectos ----------

        private Vector3 Center(int id, Vector3 fallback) => views.TryGetValue(id, out var v) ? v.To + new Vector3(0, v.Size * 0.28f, 0) : fallback;

        private void Show(CombatEvent e)
        {
            var at = BoardView.ToLocal(e.X, e.Y);
            var target = Center(e.Target, at);
            var source = Center(e.Source, at);
            views.TryGetValue(e.Source, out var sv);
            views.TryGetValue(e.Target, out var tv);
            switch (e.Type)
            {
                case EventType.Attack:
                    if (sv == null) break;
                    sv.Lunge = 1;
                    sv.LungeDir = (target - source).normalized;
                    if (e.Id == "amazonas") Bolt(source, target, 0.05f, Art.Hex("fff1c4"), 0.16f);
                    else if (e.Id == "medusa") Dot("brillo", source, target, 0.4f, 0.4f, 0.2f, Art.Hex("7dff8a"));
                    else if (e.Id == "zeus") Dot("brillo", source, target, 0.45f, 0.45f, 0.2f, Art.Hex("8fd3ff"));
                    else if (e.Id == "circe") Dot("brillo", source, target, 0.4f, 0.4f, 0.2f, Art.Hex("ff7fc0"));
                    else if (e.Id == "satiro") Dot("brillo", source, target, 0.3f, 0.3f, 0.2f, Art.Hex("ffe27a"));
                    break;
                case EventType.Damage:
                    if (tv != null) tv.Flash = 1;
                    damageText.TryGetValue(e.Target, out int sum);
                    sum += e.Value;
                    // Agrupa golpes pequeños en un solo número para no llenar la pantalla.
                    if (sum >= 90) { Float(target, sum.ToString(), sum >= 300 ? 0.075f : 0.05f, sum >= 300 ? Ui.Gold : Color.white); sum = 0; }
                    damageText[e.Target] = sum;
                    break;
                case EventType.Heal: if (e.Value >= 30) Float(target, "+" + e.Value, 0.05f, Art.Hex("6dff8f")); break;
                case EventType.Ray:
                    Bolt(source, target, 0.16f, Art.Hex("8fe3ff"), 0.3f);
                    Dot("brillo", target, target, 0.3f, 1.3f, 0.3f, Art.Hex("c8f1ff"));
                    break;
                case EventType.Bless: Bolt(source, target, 0.1f, Ui.Gold, 0.35f); break;
                case EventType.Petrify: Bolt(source, target, 0.22f, new Color(0.75f, 1, 0.5f, 0.7f), 0.4f); break;
                case EventType.Shatter:
                    Dot("aro", at, at, 0.3f, 2.8f, 0.4f, Art.Hex("c9ced8"));
                    for (int i = 0; i < 6; i++) { var d = Quaternion.Euler(0, 0, i * 60 + 20) * Vector3.right; Dot("roca", target, target + d, 0.25f, 0.1f, 0.45f, Color.white); }
                    break;
                case EventType.Pig: Dot("brillo", target, target, 0.4f, 1.8f, 0.4f, Art.Hex("ff7fc0")); break;
                case EventType.Stun: Dot("aro", target, target, 0.3f, 1.1f, 0.25f, Ui.Gold); break;
                case EventType.Summon: Dot("brillo", target, target, 1.2f, 0.3f, 0.4f, Art.Hex("59e08a")); break;
                case EventType.Revive: Dot("brillo", target, target, 0.3f, 1.4f, 0.6f, Art.Hex("6ff5ea")); break;
                case EventType.Charge: case EventType.Jump: Dot("aro", source, source, 0.3f, 1.1f, 0.3f, Color.white); break;
                case EventType.RockThrown:
                    var r = Dot("roca", source, at, 0.45f, 0.45f, 0.6f, Color.white);
                    r.Arc = true;
                    break;
                case EventType.RockLanded: Dot("aro", at, at, 0.4f, 2.1f, 0.35f, Art.Hex("d9b891")); break;
                case EventType.Spell: ShowSpell(e, at); OnSpell?.Invoke(e); break;
            }
        }

        private void ShowSpell(CombatEvent e, Vector3 at)
        {
            switch (e.Id)
            {
                case "flechas_apolo":
                    foreach (var h in combat.Events)
                        if (h.Type == EventType.Damage && h.Source == h.Target && h.Value >= 100 && views.TryGetValue(h.Target, out var v) && v.Unit.Team != e.Value)
                            Bolt(v.To + new Vector3(0.6f, 3.5f, 0), v.To, 0.14f, Ui.Gold, 0.35f);
                    break;
                case "egida": Dot("aro", at, at, 0.5f, 3.4f, 0.6f, Ui.Gold); break;
                case "marea":
                    float dir = e.Value == 0 ? 1 : -1;
                    for (int i = 0; i < 3; i++)
                    {
                        var x = new Vector3(at.x, 0, 0);
                        var w = Dot("cuadro", x + new Vector3(0, -dir * (2.5f + i * 0.5f), 0), x + new Vector3(0, dir * (2.8f - i * 0.5f), 0), 0, 0, 0.8f, new Color(0.25f, 0.7f, 1, 0.6f - i * 0.12f));
                        w.T.localScale = new Vector3(3, 0.4f, 1);
                    }
                    break;
            }
        }

        private Fx Dot(string art, Vector3 from, Vector3 to, float size0, float size1, float life, Color c)
        {
            var r = BoardView.Sprite(transform, art, from.x, from.y, size0, size0, c, 7500);
            var f = new Fx { T = r.transform, R = r, From = from, To = to, Size0 = size0, Size1 = size1, Life = life, Color = c };
            fx.Add(f);
            return f;
        }

        private void Bolt(Vector3 a, Vector3 b, float width, Color c, float life)
        {
            var d = b - a;
            if (d.sqrMagnitude < 0.001f) return;
            var mid = (a + b) / 2;
            var r = BoardView.Sprite(transform, "cuadro", mid.x, mid.y, d.magnitude, width, c, 7400);
            r.transform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            fx.Add(new Fx { T = r.transform, R = r, From = mid, To = mid, Life = life, Color = c });
        }

        private void Float(Vector3 at, string text, float size, Color c)
        {
            if (texts >= 22) return;
            texts++;
            var t = new GameObject("Numero").AddComponent<TextMesh>();
            t.transform.SetParent(transform, false);
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.text = text; t.fontSize = 64; t.characterSize = size; t.fontStyle = FontStyle.Bold;
            t.anchor = TextAnchor.MiddleCenter; t.color = c;
            var m = t.GetComponent<MeshRenderer>();
            m.sharedMaterial = t.font.material;
            m.sortingOrder = 7800;
            var from = at + new Vector3(UnityEngine.Random.Range(-0.2f, 0.2f), 0.3f, 0);
            t.transform.localPosition = from;
            fx.Add(new Fx { T = t.transform, Text = t, From = from, To = from + new Vector3(0, 0.6f, 0), Life = 0.7f, Color = c });
        }
    }
}
