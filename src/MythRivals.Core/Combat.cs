using System;
using System.Collections.Generic;

namespace MythRivals.Core
{
    public sealed class Unit
    {
        public int Id, Team, Level;
        public UnitDef Def;
        public BranchDef Branch;           // solo campeones de nivel 2 o más
        public bool IsChampion, IsSummon, IsSpirit;
        public int X, Y, FaceX, FaceY;     // milésimas de casilla
        public int Hp, MaxHp, Shield, ShieldUntil, Damage;
        public int Cooldown;               // ticks x 100
        public Unit Target;
        public int StunUntil, PetrifiedUntil, PigUntil, VulnUntil, VulnPct, SlowUntil, SlowPct;
        public int PoisonUntil, PoisonDps;
        public int BlessUntil, BlessPct, BlessSpark;
        public bool Charging;
        internal int AbilityAt, SummonAt, AttackCount, RetargetPhase, RaysTaken, SpiritUntil, PigVulnPct, PigVulnTicks;
        internal int HastePct, RegenPct;
        internal bool Revived, HadesUsed;
        public bool Alive => Hp > 0;
        public bool Is(string id) => Def.id == id;
    }

    public sealed class UnitSetup { public UnitDef Def; public int Level = 1, Col, Row; public BranchDef Branch; }
    public sealed class SpellSetup { public SpellDef Def; public int Col, Row; }
    /// <summary>Fila 0 = retaguardia, fila 3 = frente, vistas desde cada jugador.</summary>
    public sealed class ArmySetup
    {
        public List<UnitSetup> Units = new List<UnitSetup>();
        public List<SpellSetup> Spells = new List<SpellSetup>();
    }

    public enum EventType { Attack, Damage, Death, Revive, Heal, Shield, Stun, Petrify, Shatter, Pig, Summon, Ray, Bless, Charge, RockThrown, RockLanded, Spell, Jump }

    /// <summary>Lo que Unity necesita para reproducir animaciones y efectos.</summary>
    public struct CombatEvent { public int Tick; public EventType Type; public int Source, Target, Value, X, Y; public string Id; }

    /// <summary>
    /// Combate automático determinista, solo con enteros. Se avanza con Step():
    /// el simulador lo corre de golpe y Unity lo avanza al ritmo del juego.
    /// </summary>
    public sealed class Combat
    {
        public const int TicksPerSecond = 20, Cols = 5, RowsPerSide = 4, Cell = 1000;
        public const int Width = Cols * Cell, Height = RowsPerSide * 2 * Cell;

        public readonly List<Unit> Units = new List<Unit>();
        public readonly List<CombatEvent> Events = new List<CombatEvent>(); // solo los del último tick
        public readonly long[] DamageDealt = new long[2];
        public int Tick { get; private set; }
        public bool Finished { get; private set; }
        public int Winner { get; private set; } = -1;

        private struct Hit { public Unit Source, Target; public int Team, X, Y, Amount; public bool Attack, Pure; }
        private struct Rock { public Unit Source; public int X, Y, LandAt, Damage; public bool Rubble; }
        private struct Zone { public int Team, X, Y, Radius, Until, SlowPct; }
        private sealed class ActiveSpell { public SpellDef Def; public int Team, X, Y, Charges; }

        private readonly GameData data;
        private readonly Rng rng;
        private readonly List<Hit> hits = new List<Hit>();
        private readonly List<Rock> rocks = new List<Rock>();
        private readonly List<Zone> zones = new List<Zone>();
        private readonly List<ActiveSpell> spells = new List<ActiveSpell>();
        private readonly List<Unit> order = new List<Unit>();
        private int nextId;

        public Combat(GameData data, ArmySetup a, ArmySetup b, ulong seed)
        {
            this.data = data;
            rng = new Rng(seed);
            AddArmy(a, 0);
            AddArmy(b, 1);
        }

        public static int Ticks(int ms) => ms * TicksPerSecond / 1000;

        public int Run()
        {
            while (!Finished) Step();
            return Winner;
        }

        // ---------- Preparación ----------

        /// <summary>Posición (x, y) de cada unidad dentro de su casilla, según el tamaño del grupo.</summary>
        public static readonly int[][] Offsets =
        {
            new[] { 0, 0 },
            new[] { -250, 0, 250, 0 },
            new[] { -280, -150, 280, -150, 0, 250 },
            new[] { -250, -250, 250, -250, -250, 250, 250, 250 },
            new[] { -300, 250, 0, 300, 300, 250, -180, -250, 180, -250 },
        };

        private static void ToWorld(int team, int col, int row, int dx, int dy, out int x, out int y)
        {
            x = col * Cell + Cell / 2 + dx;
            y = row * Cell + Cell / 2 + dy;
            if (team == 1) { x = Width - x; y = Height - y; }
        }

        private void AddArmy(ArmySetup army, int team)
        {
            foreach (var s in army.Units)
            {
                if (s.Col < 0 || s.Col >= Cols || s.Row < 0 || s.Row >= RowsPerSide) throw new ArgumentException("Casilla fuera del tablero");
                var off = Offsets[s.Def.count - 1];
                for (int i = 0; i < s.Def.count; i++)
                {
                    ToWorld(team, s.Col, s.Row, off[i * 2], off[i * 2 + 1], out int x, out int y);
                    Spawn(s.Def, team, s.Level, s.Branch, x, y);
                }
            }
            foreach (var s in army.Spells)
            {
                ToWorld(team, s.Col, s.Row, 0, 0, out int x, out int y);
                int charges = s.Def.id == "ambrosia" || s.Def.id == "hades" ? s.Def.P("charges") : 1;
                spells.Add(new ActiveSpell { Def = s.Def, Team = team, X = x, Y = y, Charges = charges });
            }
        }

        private Unit Spawn(UnitDef def, int team, int level, BranchDef branch, int x, int y)
        {
            bool champion = def.branches.Count > 0;
            int pct = !champion && level >= 2 ? 100 + data.rules.troopLevel2Pct : 100;
            var u = new Unit
            {
                Id = nextId++, Team = team, Def = def, Level = level, Branch = branch, IsChampion = champion,
                X = Clamp(x, 0, Width), Y = Clamp(y, 0, Height), FaceX = 0, FaceY = team == 0 ? 1 : -1,
                MaxHp = def.hp * pct / 100, Damage = def.damage * pct / 100,
                Cooldown = rng.Next(6) * 100, RetargetPhase = rng.Next(10),
            };
            u.Hp = u.MaxHp;
            if (u.Is("medusa")) u.AbilityAt = Tick + Ticks(2000);
            if (u.Is("circe")) u.AbilityAt = Tick + Ticks(2000);
            u.SummonAt = Tick + Ticks(1000);
            Units.Add(u);
            return u;
        }

        // ---------- Bucle ----------

        public void Step()
        {
            if (Finished) return;
            Tick++;
            Events.Clear();

            TimedSpells();
            LandRocks();
            Statuses();
            if (Tick % 5 == 1) Auras();

            FairOrder();
            foreach (var u in order) Act(u);

            if (Tick > data.rules.overtimeSeconds * TicksPerSecond && Tick % TicksPerSecond == 0) Overtime();
            ResolveHits();
            if (Tick % 2 == 0) Separate();
            CheckEnd();
            if (!Finished) Units.RemoveAll(u => !u.Alive);
        }

        /// <summary>Empieza un bando al azar y ambos conservan su orden interno: así nadie tiene ventaja.</summary>
        private void FairOrder()
        {
            order.Clear();
            int first = rng.Next(2);
            foreach (var u in Units) if (u.Team == first) order.Add(u);
            foreach (var u in Units) if (u.Team != first) order.Add(u);
        }

        private void CheckEnd()
        {
            bool a = false, b = false;
            foreach (var u in Units) if (u.Alive) { if (u.Team == 0) a = true; else b = true; }
            if (a && b) return;
            Finished = true;
            // Si caen a la vez gana quien hizo más daño; si también empatan, decide el azar.
            if (a != b) Winner = a ? 0 : 1;
            else if (DamageDealt[0] != DamageDealt[1]) Winner = DamageDealt[0] > DamageDealt[1] ? 0 : 1;
            else Winner = rng.Next(2);
        }

        private void Overtime()
        {
            int seconds = Tick / TicksPerSecond - data.rules.overtimeSeconds;
            foreach (var u in Units)
                if (u.Alive) hits.Add(new Hit { Target = u, Team = -1, Amount = Math.Max(1, u.MaxHp * 3 * seconds / 100), Pure = true });
        }

        private void Statuses()
        {
            foreach (var u in Units)
            {
                if (!u.Alive) continue;
                if (u.Shield > 0 && Tick >= u.ShieldUntil) u.Shield = 0;
                if (u.PigUntil != 0 && Tick >= u.PigUntil)
                {
                    u.PigUntil = 0;
                    if (u.PigVulnPct > 0) { u.VulnPct = u.PigVulnPct; u.VulnUntil = Tick + u.PigVulnTicks; }
                }
                if (u.IsSpirit && Tick >= u.SpiritUntil) { u.Hp = 0; Emit(EventType.Death, u, u, 0); continue; }
                if (Tick % TicksPerSecond == 0)
                {
                    if (Tick < u.PoisonUntil) hits.Add(new Hit { Target = u, Team = 1 - u.Team, Amount = u.PoisonDps, Pure = true });
                    if (u.RegenPct > 0) Heal(u, u.MaxHp * u.RegenPct / 100);
                }
            }
            zones.RemoveAll(z => Tick >= z.Until);
            foreach (var z in zones)
                foreach (var u in Units)
                    if (u.Alive && u.Team != z.Team && Near(u, z.X, z.Y, z.Radius)) Slow(u, z.SlowPct, 2);
        }

        private void Auras()
        {
            foreach (var u in Units) { u.HastePct = 0; u.RegenPct = 0; }
            foreach (var s in Units)
            {
                if (!s.Alive || !s.Is("satiro") || Disabled(s)) continue;
                int r = s.Def.P("auraRadius");
                foreach (var u in Units)
                {
                    if (!u.Alive || u.Team != s.Team || !Near(u, s.X, s.Y, r)) continue;
                    u.HastePct = s.Def.P("hastePct");
                    if (s.Level >= 2) u.RegenPct = s.Def.P("regenPct");
                }
            }
        }

        public bool Disabled(Unit u) => Tick < u.StunUntil || Tick < u.PetrifiedUntil || Tick < u.PigUntil;

        private int SlowFactor(Unit u) => Tick < u.SlowUntil ? 100 - u.SlowPct : 100;

        private void Act(Unit u)
        {
            if (!u.Alive) return;
            if (Disabled(u)) { u.Charging = false; return; }

            ChooseTarget(u);
            if (u.Target == null) return;
            Abilities(u);

            u.Cooldown = Math.Max(0, u.Cooldown - (100 + u.HastePct) * SlowFactor(u) / 100);
            int dist = Dist(u, u.Target);
            u.FaceX = u.Target.X - u.X;
            u.FaceY = u.Target.Y - u.Y;

            if (u.Is("minotauro") && Charge(u, dist)) return;
            if (dist > u.Def.range) MoveTowards(u, u.Target.X, u.Target.Y, u.Def.speed * SlowFactor(u) / 100, dist);
            else if (u.Cooldown == 0)
            {
                u.Cooldown = Ticks(u.Def.intervalMs) * 100;
                Attack(u);
            }
        }

        private void ChooseTarget(Unit u)
        {
            bool valid = u.Target != null && u.Target.Alive;
            if (valid && (u.Is("arpias") || Dist(u, u.Target) <= u.Def.range || (Tick + u.RetargetPhase) % 10 != 0)) return;
            if (!valid && u.Is("arpias") && u.Target == null)
            {
                // Primera presa: la unidad más retrasada; entre las de la misma fila, la más cercana.
                Unit best = null; long score = long.MinValue;
                foreach (var e in Units)
                {
                    if (!e.Alive || e.Team == u.Team) continue;
                    int depth = (u.Team == 0 ? e.Y : Height - e.Y) / Cell;
                    long s = depth * 1000000L - Dist(u, e);
                    if (s > score) { score = s; best = e; }
                }
                u.Target = best;
                return;
            }
            u.Target = Nearest(u.X, u.Y, 1 - u.Team, int.MaxValue, null);
        }

        private void Attack(Unit u)
        {
            u.AttackCount++;
            var t = u.Target;
            Emit(EventType.Attack, u, t, 0);
            int dmg = OutgoingDamage(u);

            if (u.Is("ciclope"))
            {
                rocks.Add(new Rock { Source = u, X = t.X, Y = t.Y, LandAt = Tick + Ticks(u.Def.P("flightMs")), Damage = dmg, Rubble = u.Level >= 2 });
                Emit(EventType.RockThrown, u, t, 0);
                return;
            }
            if (u.Is("amazonas") && u.Level >= 2 && u.AttackCount % u.Def.P("pierceEvery") == 0)
            {
                foreach (var e in Units)
                    if (e.Alive && e.Team != u.Team && InLine(u, t.X - u.X, t.Y - u.Y, e, u.Def.range, u.Def.P("pierceWidth"))) AddHit(u, e, dmg, true);
                return;
            }
            AddHit(u, t, dmg, true);

            if (u.Is("serpiente")) { t.PoisonDps = u.Def.P("poisonDps"); t.PoisonUntil = Tick + Ticks(u.Def.P("poisonMs")); }
            if (u.Is("zeus") && u.AttackCount % u.Def.P("rayEvery") == 0) Ray(u, t);
        }

        private int OutgoingDamage(Unit u) => Tick < u.BlessUntil ? u.Damage * (100 + u.BlessPct) / 100 + u.BlessSpark : u.Damage;

        // ---------- Habilidades ----------

        private void Abilities(Unit u)
        {
            if (u.Is("medusa"))
            {
                if (Tick >= u.AbilityAt) Gaze(u);
                if (u.Branch != null && u.Branch.id == "reina_serpiente" && Tick >= u.SummonAt && TrySnake(u, u.X, u.Y))
                    u.SummonAt = Tick + Ticks(u.Branch.P("summonEveryMs"));
            }
            else if (u.Is("circe") && Tick >= u.AbilityAt) Polymorph(u);
        }

        private void Gaze(Unit m)
        {
            int range = m.Def.P("gazeRange");
            var first = Nearest(m.X, m.Y, 1 - m.Team, range, null);
            if (first == null) return;
            m.AbilityAt = Tick + Ticks(m.Def.P("gazeEveryMs"));
            Petrify(m, first);
            if (m.Branch == null || m.Branch.id != "petrificadora") return;

            // Cono de 90 grados centrado en el primer objetivo.
            int left = m.Branch.P("coneTargets") - 1;
            var taken = new HashSet<Unit> { first };
            while (left-- > 0)
            {
                Unit best = null; int bd = range + 1;
                foreach (var e in Units)
                {
                    if (!e.Alive || e.Team == m.Team || taken.Contains(e)) continue;
                    int d = Dist(m, e);
                    long dot = (long)(e.X - m.X) * (first.X - m.X) + (long)(e.Y - m.Y) * (first.Y - m.Y);
                    if (d < bd && dot * 1000 >= 707L * d * Dist(m, first)) { best = e; bd = d; }
                }
                if (best == null) break;
                taken.Add(best);
                Petrify(m, best);
            }
        }

        private void Petrify(Unit m, Unit t)
        {
            t.PetrifiedUntil = Tick + Ticks(m.Def.P("petrifyMs"));
            Emit(EventType.Petrify, m, t, 0);
        }

        private bool TrySnake(Unit m, int x, int y)
        {
            int count = 0;
            foreach (var u in Units) if (u.Alive && u.Team == m.Team && u.Is("serpiente")) count++;
            if (count >= m.Branch.P(m.Level >= 3 ? "maxSnakes3" : "maxSnakes2")) return false;
            var s = Spawn(data.Unit("serpiente"), m.Team, 1, null, x, y + (m.Team == 0 ? 400 : -400));
            s.IsSummon = true;
            Emit(EventType.Summon, m, s, 0);
            return true;
        }

        private void Polymorph(Unit c)
        {
            Unit best = null;
            foreach (var e in Units)
                if (e.Alive && e.Team != c.Team && !e.IsChampion && Tick >= e.PigUntil && Dist(c, e) <= c.Def.range && (best == null || e.Hp > best.Hp)) best = e;
            if (best == null) return;
            c.AbilityAt = Tick + Ticks(c.Def.P("pigEveryMs"));
            best.PigUntil = Tick + Ticks(c.Def.P("pigMs"));
            best.PigVulnPct = c.Level >= 2 ? c.Def.P("vulnPct") : 0;
            best.PigVulnTicks = Ticks(c.Def.P("vulnMs"));
            Emit(EventType.Pig, c, best, 0);
        }

        private bool Charge(Unit u, int dist)
        {
            if (!u.Charging)
            {
                if (Tick < u.AbilityAt || dist < u.Def.P("chargeMinDist")) return false;
                u.Charging = true;
                Emit(EventType.Charge, u, u.Target, 0);
            }
            if (dist > u.Def.range)
            {
                MoveTowards(u, u.Target.X, u.Target.Y, u.Def.P("chargeSpeed") * SlowFactor(u) / 100, dist);
                return true;
            }
            u.Charging = false;
            u.AbilityAt = Tick + Ticks(u.Def.P("chargeEveryMs"));
            int dx = u.Target.X - u.X, dy = u.Target.Y - u.Y;
            foreach (var e in Units)
            {
                if (!e.Alive || e.Team == u.Team) continue;
                if (e != u.Target && (u.Level < 2 || !InLine(u, dx, dy, e, u.Def.P("lineLength"), u.Def.P("lineWidth")))) continue;
                Stun(u, e, Ticks(u.Def.P("stunMs")));
                AddHit(u, e, OutgoingDamage(u), true);
            }
            return true;
        }

        private void Ray(Unit z, Unit t)
        {
            int dmg = z.Def.P("rayDamage");
            StrikeRay(z, t, dmg);
            if (z.Branch == null) return;
            if (z.Branch.id == "tormenta")
            {
                var taken = new HashSet<Unit> { t };
                for (int i = 0; i < z.Branch.P("chainTargets"); i++)
                {
                    var next = Nearest(t.X, t.Y, t.Team, z.Branch.P("chainRadius"), taken);
                    if (next == null) break;
                    taken.Add(next);
                    StrikeRay(z, next, dmg * z.Branch.P("chainPct") / 100);
                }
            }
            else
            {
                var taken = new HashSet<Unit> { z };
                for (int i = 0; i < (z.Level >= 3 ? z.Branch.P("blessTargets3") : 1); i++)
                {
                    var ally = Nearest(z.X, z.Y, z.Team, int.MaxValue, taken);
                    if (ally == null) break;
                    taken.Add(ally);
                    int until = Tick + Ticks(z.Branch.P("blessMs"));
                    ally.BlessUntil = until;
                    ally.BlessPct = z.Branch.P("blessPct");
                    ally.BlessSpark = z.Level >= 3 ? z.Branch.P("sparkDamage") : 0;
                    GiveShield(ally, z.Branch.P("blessShield"), until);
                    Emit(EventType.Bless, z, ally, 0);
                }
            }
        }

        private void StrikeRay(Unit z, Unit t, int dmg)
        {
            Emit(EventType.Ray, z, t, dmg);
            AddHit(z, t, dmg, false);
            if (z.Level < 3 || z.Branch.id != "tormenta") return;
            if (++t.RaysTaken % z.Branch.P("raysToStun") == 0) Stun(z, t, Ticks(z.Branch.P("stunMs")));
        }

        private void LandRocks()
        {
            foreach (var r in rocks)
            {
                if (r.LandAt != Tick) continue;
                int radius = r.Source.Def.P("splashRadius");
                Events.Add(new CombatEvent { Tick = Tick, Type = EventType.RockLanded, Source = r.Source.Id, Target = -1, X = r.X, Y = r.Y });
                foreach (var e in Units)
                    if (e.Alive && e.Team != r.Source.Team && Near(e, r.X, r.Y, radius)) AddHit(r.Source, e, r.Damage, false);
                if (r.Rubble)
                    zones.Add(new Zone { Team = r.Source.Team, X = r.X, Y = r.Y, Radius = radius, Until = Tick + Ticks(r.Source.Def.P("rubbleMs")), SlowPct = r.Source.Def.P("slowPct") });
            }
            rocks.RemoveAll(r => r.LandAt <= Tick);
        }

        // ---------- Hechizos ----------

        private void TimedSpells()
        {
            foreach (var s in spells)
            {
                if (s.Charges == 0) continue;
                switch (s.Def.id)
                {
                    case "egida":
                        s.Charges = 0;
                        EmitSpell(s);
                        foreach (var u in Units)
                            if (u.Alive && u.Team == s.Team && Math.Abs(u.X - s.X) <= 1500 && Math.Abs(u.Y - s.Y) <= 1500)
                                GiveShield(u, s.Def.P("shield"), Tick + Ticks(s.Def.P("durationMs")));
                        break;
                    case "flechas_apolo":
                        if (Tick < Ticks(s.Def.P("atMs"))) break;
                        s.Charges = 0;
                        EmitSpell(s);
                        var enemies = Units.FindAll(u => u.Alive && u.Team != s.Team);
                        enemies.Sort((p, q) => p.Hp != q.Hp ? q.Hp.CompareTo(p.Hp) : p.Id.CompareTo(q.Id));
                        for (int i = 0; i < enemies.Count && i <= s.Def.P("sideTargets"); i++)
                            hits.Add(new Hit { Target = enemies[i], Team = s.Team, Amount = s.Def.P(i == 0 ? "mainDamage" : "sideDamage") });
                        break;
                    case "marea":
                        if (Tick < Ticks(s.Def.P("atMs"))) break;
                        s.Charges = 0;
                        EmitSpell(s);
                        foreach (var u in Units)
                        {
                            if (!u.Alive || u.Team == s.Team || Math.Abs(u.X - s.X) > 1500) continue;
                            u.Y = Clamp(u.Y + (s.Team == 0 ? 1 : -1) * s.Def.P("push"), 0, Height);
                            u.Charging = false;
                            Slow(u, s.Def.P("slowPct"), Ticks(s.Def.P("slowMs")));
                        }
                        break;
                }
            }
        }

        private ActiveSpell Charged(string id, int team) => spells.Find(s => s.Team == team && s.Charges > 0 && s.Def.id == id);

        private void EmitSpell(ActiveSpell s) =>
            Events.Add(new CombatEvent { Tick = Tick, Type = EventType.Spell, Source = -1, Target = -1, Value = s.Team, X = s.X, Y = s.Y, Id = s.Def.id });

        // ---------- Daño, curación y muerte ----------

        private void AddHit(Unit s, Unit t, int amount, bool attack) =>
            hits.Add(new Hit { Source = s, Target = t, Team = s.Team, X = s.X, Y = s.Y, Amount = amount, Attack = attack });

        /// <summary>Los golpes del tick se aplican juntos. Una muerte puede añadir golpes a la misma cola.</summary>
        private void ResolveHits()
        {
            for (int i = 0; i < hits.Count; i++)
            {
                var h = hits[i];
                var t = h.Target;
                if (!t.Alive) continue;
                int dmg = h.Pure ? h.Amount : IncomingDamage(h);
                int total = dmg;
                if (t.Shield > 0 && h.Team >= 0)
                {
                    int absorbed = Math.Min(t.Shield, dmg);
                    t.Shield -= absorbed;
                    dmg -= absorbed;
                }
                t.Hp = Math.Max(0, t.Hp - dmg);
                if (h.Team >= 0) DamageDealt[h.Team] += total;
                Emit(EventType.Damage, h.Source ?? t, t, total);

                if (!t.Alive) Die(t, h);
                else
                {
                    var s = Charged("ambrosia", t.Team);
                    if (s != null && (long)t.Hp * 100 < (long)t.MaxHp * s.Def.P("thresholdPct"))
                    {
                        s.Charges--;
                        EmitSpell(s);
                        Heal(t, t.MaxHp * s.Def.P("healPct") / 100);
                    }
                }
            }
            hits.Clear();
        }

        private int IncomingDamage(Hit h)
        {
            var t = h.Target;
            int d = h.Amount;
            if (Tick < t.VulnUntil) d = d * (100 + t.VulnPct) / 100;
            if (t.Is("hoplitas") && h.Source != null)
            {
                long front = (long)(h.X - t.X) * t.FaceX + (long)(h.Y - t.Y) * t.FaceY;
                if (front > 0) d = d * (100 - t.Def.P("frontBlockPct")) / 100;
                if (t.Level >= 2 && Units.Exists(u => u != t && u.Alive && u.Team == t.Team && u.Is("hoplitas") && Near(u, t.X, t.Y, t.Def.P("phalanxRadius"))))
                    d = d * (100 - t.Def.P("phalanxPct")) / 100;
            }
            return Math.Max(1, d);
        }

        private void Die(Unit t, Hit h)
        {
            if (Tick < t.PetrifiedUntil) Shatter(t);
            Emit(EventType.Death, h.Source ?? t, t, 0);

            if (Tick < t.PoisonUntil)
            {
                var m = Units.Find(u => u.Alive && u.Team != t.Team && u.Level >= 3 && u.Branch != null && u.Branch.id == "reina_serpiente");
                if (m != null) TrySnake(m, t.X, t.Y);
            }

            var k = h.Source;
            if (h.Attack && k != null && k.Alive && k.Level >= 2 && k.Is("arpias"))
            {
                var next = Nearest(k.X, k.Y, 1 - k.Team, k.Def.P("jumpRange"), null);
                if (next != null)
                {
                    int d = Dist(k, next);
                    if (d > k.Def.range) MoveTowards(k, next.X, next.Y, (d - k.Def.range / 2) * TicksPerSecond, d);
                    k.Target = next;
                    k.Cooldown = Math.Min(k.Cooldown, 600);
                    Emit(EventType.Jump, k, next, 0);
                }
            }

            if (t.Is("espartos") && t.Level >= 2 && !t.Revived && !t.IsSpirit)
            {
                t.Revived = true;
                Restore(t, t.Def.P("revivePct"));
                return;
            }
            var hades = t.IsChampion || t.IsSummon || t.HadesUsed ? null : Charged("hades", t.Team);
            if (hades != null)
            {
                hades.Charges--;
                EmitSpell(hades);
                t.HadesUsed = t.IsSpirit = true;
                t.SpiritUntil = Tick + Ticks(hades.Def.P("durationMs"));
                Restore(t, hades.Def.P("hpPct"));
            }
        }

        private void Restore(Unit t, int pct)
        {
            t.Hp = t.MaxHp * pct / 100;
            t.Shield = t.StunUntil = t.PetrifiedUntil = t.PigUntil = t.PoisonUntil = t.VulnUntil = t.SlowUntil = 0;
            Emit(EventType.Revive, t, t, t.Hp);
        }

        private void Shatter(Unit t)
        {
            var m = Units.Find(u => u.Team != t.Team && u.Level >= 3 && u.Branch != null && u.Branch.id == "petrificadora");
            if (m == null) return;
            Emit(EventType.Shatter, m, t, 0);
            foreach (var e in Units)
                if (e != t && e.Alive && e.Team == t.Team && Near(e, t.X, t.Y, m.Branch.P("shatterRadius")))
                    hits.Add(new Hit { Source = m, Target = e, Team = m.Team, X = t.X, Y = t.Y, Amount = m.Branch.P("shatterDamage") });
        }

        private void Heal(Unit u, int amount)
        {
            int before = u.Hp;
            u.Hp = Math.Min(u.MaxHp, u.Hp + amount);
            if (u.Hp > before) Emit(EventType.Heal, u, u, u.Hp - before);
        }

        private void GiveShield(Unit u, int amount, int until)
        {
            u.Shield = Math.Max(u.Shield, amount);
            u.ShieldUntil = Math.Max(u.ShieldUntil, until);
            Emit(EventType.Shield, u, u, amount);
        }

        private void Stun(Unit s, Unit t, int ticks)
        {
            t.StunUntil = Math.Max(t.StunUntil, Tick + ticks);
            Emit(EventType.Stun, s, t, ticks);
        }

        private void Slow(Unit u, int pct, int ticks)
        {
            u.SlowPct = pct;
            u.SlowUntil = Math.Max(u.SlowUntil, Tick + ticks);
        }

        // ---------- Geometría ----------

        private static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;

        private static int Dist(Unit a, Unit b)
        {
            long dx = a.X - b.X, dy = a.Y - b.Y;
            return (int)Math.Sqrt(dx * dx + dy * dy);
        }

        private static bool Near(Unit u, int x, int y, int r)
        {
            long dx = u.X - x, dy = u.Y - y;
            return dx * dx + dy * dy <= (long)r * r;
        }

        private static bool InLine(Unit from, long dx, long dy, Unit e, int length, int width)
        {
            long len = (long)Math.Sqrt(dx * dx + dy * dy);
            if (len == 0) return false;
            long ex = e.X - from.X, ey = e.Y - from.Y;
            long along = (ex * dx + ey * dy) / len, side = Math.Abs(ex * dy - ey * dx) / len;
            return along >= 0 && along <= length && side <= width;
        }

        private Unit Nearest(int x, int y, int team, int maxDist, HashSet<Unit> except)
        {
            Unit best = null;
            long bd = maxDist == int.MaxValue ? long.MaxValue : (long)maxDist * maxDist + 1;
            foreach (var e in Units)
            {
                if (!e.Alive || e.Team != team || (except != null && except.Contains(e))) continue;
                long dx = e.X - x, dy = e.Y - y, d = dx * dx + dy * dy;
                if (d < bd) { bd = d; best = e; }
            }
            return best;
        }

        private static void MoveTowards(Unit u, int x, int y, int speed, int dist)
        {
            int step = Math.Min(speed / TicksPerSecond, dist);
            if (dist == 0) return;
            u.X = Clamp(u.X + (int)((long)(x - u.X) * step / dist), 0, Width);
            u.Y = Clamp(u.Y + (int)((long)(y - u.Y) * step / dist), 0, Height);
        }

        /// <summary>Evita que las unidades se amontonen. Las arpías vuelan y no chocan.</summary>
        private void Separate()
        {
            FairOrder();
            int n = order.Count;
            for (int i = 0; i < n; i++)
            {
                var a = order[i];
                if (!a.Alive || a.Is("arpias")) continue;
                for (int j = i + 1; j < n; j++)
                {
                    var b = order[j];
                    int min = a.Def.radius + b.Def.radius;
                    int dx = b.X - a.X, dy = b.Y - a.Y;
                    if (dx >= min || dx <= -min || dy >= min || dy <= -min || !b.Alive || b.Is("arpias")) continue;
                    int d = Dist(a, b);
                    if (d >= min) continue;
                    if (d == 0) { dx = 1; dy = 0; d = 1; }
                    int push = (min - d) / 2;
                    a.X = Clamp(a.X - dx * push / d, 0, Width);
                    a.Y = Clamp(a.Y - dy * push / d, 0, Height);
                    b.X = Clamp(b.X + dx * push / d, 0, Width);
                    b.Y = Clamp(b.Y + dy * push / d, 0, Height);
                }
            }
        }

        private void Emit(EventType type, Unit s, Unit t, int value) =>
            Events.Add(new CombatEvent { Tick = Tick, Type = type, Source = s.Id, Target = t.Id, Value = value, X = t.X, Y = t.Y, Id = s.Def.id });
    }
}
