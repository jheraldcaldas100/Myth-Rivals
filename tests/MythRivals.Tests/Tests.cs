using System.Text.Json;
using MythRivals.Core;
using Xunit;

public class Tests
{
    static readonly GameData D = Load();

    static GameData Load()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "griega.json"));
        var d = JsonSerializer.Deserialize<GameData>(json, new JsonSerializerOptions { IncludeFields = true })!;
        // Muñeco de pruebas: no se mueve y casi no hace daño.
        d.summons.Add(new UnitDef { id = "muneco", name = "Muñeco", count = 1, hp = 100000, damage = 1, intervalMs = 1000, range = 1000, speed = 0, radius = 100 });
        d.summons.Add(new UnitDef { id = "debil", name = "Débil", count = 1, hp = 10, damage = 1, intervalMs = 1000, range = 1000, speed = 0, radius = 100 });
        return d.Init();
    }

    static UnitSetup U(string id, int col, int row, int level = 1, int branch = -1)
    {
        var def = D.Unit(id);
        return new UnitSetup { Def = def, Level = level, Col = col, Row = row, Branch = branch < 0 ? null : def.branches[branch] };
    }
    static ArmySetup A(params UnitSetup[] u) { var a = new ArmySetup(); a.Units.AddRange(u); return a; }
    static ArmySetup With(ArmySetup a, string spell, int col = 2, int row = 2) { a.Spells.Add(new SpellSetup { Def = D.Spell(spell), Col = col, Row = row }); return a; }

    static List<CombatEvent> Run(Combat c, int ticks)
    {
        var all = new List<CombatEvent>();
        for (int i = 0; i < ticks && !c.Finished; i++) { c.Step(); all.AddRange(c.Events); }
        return all;
    }
    static int Count(IEnumerable<CombatEvent> e, EventType t) => e.Count(x => x.Type == t);

    // ---- Combate general ----

    [Fact]
    public void MismaSemillaMismoCombate()
    {
        string Trace()
        {
            var c = new Combat(D, A(U("medusa", 2, 1, 3, 1), U("espartos", 1, 3, 2), U("circe", 3, 1)), A(U("zeus", 2, 1, 3, 0), U("minotauro", 1, 3, 2), U("arpias", 3, 2, 2)), 99);
            return string.Join("|", Run(c, 5000).Select(e => $"{e.Tick},{e.Type},{e.Source},{e.Target},{e.Value},{e.X},{e.Y}")) + c.Winner;
        }
        Assert.Equal(Trace(), Trace());
    }

    [Fact]
    public void ElTiempoExtraTerminaCualquierCombate()
    {
        var c = new Combat(D, A(U("muneco", 2, 0)), A(U("muneco", 2, 0)), 1);
        c.Run();
        Assert.InRange(c.Tick / 20, 30, 45);
    }

    [Theory]
    [InlineData("hoplitas", 1)]
    [InlineData("circe", 2)]
    [InlineData("espartos", 2)]
    public void NingunBandoTieneVentaja(string troop, int level)
    {
        // Estos casos llegaron a desviarse hasta 1,7 puntos; con 40 000 combates el error típico es 0,25.
        const int n = 40000;
        int wins = Enumerable.Range(0, n).AsParallel().Count(i =>
        {
            var r = new Rng((ulong)i * 15485863 + 5);
            ArmySetup Army() { int c = r.Next(5); return A(U(troop, c, 1, level), U(troop, (c + 1) % 5, r.Next(2), level), U(troop, (c + 2) % 5, 3, level)); }
            return new Combat(D, Army(), Army(), r.NextULong()).Run() == 0;
        });
        Assert.InRange(100.0 * wins / n, 49, 51);
    }

    // ---- Campeones ----

    [Theory]
    [InlineData(1, -1, 1)]
    [InlineData(2, 0, 3)]
    public void MedusaPetrifica(int level, int branch, int expected)
    {
        var foes = A(U("muneco", 1, 3), U("muneco", 2, 3), U("muneco", 3, 3), U("muneco", 2, 2));
        var e = Run(new Combat(D, A(U("medusa", 2, 2, level, branch)), foes, 1), 60);
        Assert.Equal(expected, Count(e, EventType.Petrify));
    }

    [Fact]
    public void PetrificadoQueMuereEstallaEnNivel3()
    {
        var foes = A(U("debil", 2, 3), U("muneco", 1, 3), U("muneco", 3, 3));
        // Medusa espera lejos: el débil sigue vivo cuando recibe la mirada y muere petrificado.
        var c = new Combat(D, A(U("medusa", 2, 3, 3, 0)), foes, 1);
        foreach (var u in c.Units.Where(u => u.Team == 0)) u.Cooldown = 4500;
        var e = Run(c, 80);
        Assert.Equal(1, Count(e, EventType.Shatter));
        Assert.Equal(2, e.Count(x => x.Type == EventType.Damage && x.Value == D.Unit("medusa").branches[0].P("shatterDamage")));
    }

    [Fact]
    public void ReinaSerpienteRespetaElMaximo()
    {
        var c = new Combat(D, A(U("medusa", 2, 1, 2, 1)), A(U("muneco", 2, 3)), 1);
        int max = 0;
        for (int i = 0; i < 590; i++) { c.Step(); max = Math.Max(max, c.Units.Count(u => u.Is("serpiente"))); }
        Assert.Equal(3, max);
    }

    [Fact]
    public void EnvenenadoQueMuereCreaSerpienteEnNivel3()
    {
        var c = new Combat(D, A(U("medusa", 2, 0, 3, 1)), A(U("debil", 2, 0), U("muneco", 4, 0)), 1);
        var v = c.Units.First(u => u.Is("debil"));
        v.PoisonUntil = 1000; v.PoisonDps = 15;
        int before = 0, after = 0;
        for (int i = 0; i < 20; i++) { before = c.Units.Count(u => u.Is("serpiente")); c.Step(); after = c.Units.Count(u => u.Is("serpiente")); }
        Assert.False(v.Alive);
        Assert.True(after > before);
    }

    [Theory]
    [InlineData(1, -1, 1)]
    [InlineData(2, 0, 4)]
    public void ZeusLanzaRayoAlCuartoAtaque(int level, int branch, int rays)
    {
        var foes = A(U("muneco", 2, 3), U("muneco", 1, 3), U("muneco", 3, 3), U("muneco", 2, 2), U("muneco", 1, 2));
        var e = Run(new Combat(D, A(U("zeus", 2, 2, level, branch)), foes, 1), 110);
        int first = e.First(x => x.Type == EventType.Ray).Tick;
        Assert.Equal(4, e.Count(x => x.Type == EventType.Attack && x.Id == "zeus" && x.Tick <= first));
        Assert.Equal(rays, e.Count(x => x.Type == EventType.Ray && x.Tick == first));
    }

    [Fact]
    public void TormentaAturdeAlTercerRayoEnNivel3()
    {
        var e = Run(new Combat(D, A(U("zeus", 2, 2, 3, 0)), A(U("muneco", 2, 3)), 1), 400);
        int third = e.Where(x => x.Type == EventType.Ray).ElementAt(2).Tick;
        Assert.Equal(third, e.First(x => x.Type == EventType.Stun).Tick);
    }

    [Theory]
    [InlineData(2, 1, 0)]
    [InlineData(3, 3, 40)]
    public void OlimpoBendiceAliados(int level, int blessed, int spark)
    {
        var mine = A(U("zeus", 2, 2, level, 1), U("muneco", 1, 2), U("muneco", 3, 2), U("muneco", 2, 1), U("muneco", 0, 0));
        var c = new Combat(D, mine, A(U("muneco", 2, 3)), 1);
        while (c.Units.All(u => u.BlessUntil == 0)) c.Step();
        var b = c.Units.Where(u => u.BlessUntil > c.Tick).ToList();
        Assert.Equal(blessed, b.Count);
        Assert.All(b, u => { Assert.Equal(D.Unit("zeus").branches[1].P("blessShield"), u.Shield); Assert.Equal(spark, u.BlessSpark); Assert.Equal(0, u.Team); });
    }

    // ---- Tropas ----

    static int HopliteDamage(int level, int hoplites, bool behind)
    {
        // Golpe conocido: arquera contra un hoplita que mira hacia su objetivo.
        var mine = hoplites == 2 ? A(U("hoplitas", 2, 3, level)) : A(U("hoplitas", 2, 3, level), U("muneco", 0, 0));
        var c = new Combat(D, mine, A(U("amazonas", 2, 3), U("muneco", 2, 2)), 1);
        var hs = c.Units.Where(u => u.Is("hoplitas")).ToList();
        if (hoplites == 1) hs[1].Hp = 0;
        foreach (var a in c.Units.Where(u => u.Is("amazonas"))) { a.Cooldown = 0; if (behind) a.Y = 100; }
        foreach (var h in hs) { h.StunUntil = 1000; h.FaceX = 0; h.FaceY = 1; }
        return Run(c, 2).First(x => x.Type == EventType.Damage && hs.Any(h => h.Id == x.Target)).Value;
    }

    [Fact]
    public void HoplitasBloqueanDeFrenteYFormanFalange()
    {
        int dmg = D.Unit("amazonas").damage;
        Assert.Equal(dmg * 70 / 100, HopliteDamage(1, 2, false));
        Assert.Equal(dmg, HopliteDamage(1, 2, true));
        Assert.Equal(dmg * 70 / 100 * 75 / 100, HopliteDamage(2, 2, false));
        Assert.Equal(dmg * 70 / 100, HopliteDamage(2, 1, false));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    public void CadaTerceraFlechaAtraviesaEnNivel2(int level, int targets)
    {
        var c = new Combat(D, A(U("amazonas", 2, 3, level)), A(U("muneco", 2, 3), U("muneco", 2, 2)), 1);
        c.Units.RemoveAll(u => u.Is("amazonas") && u.X != 2500);
        var e = Run(c, 80);
        int third = e.Where(x => x.Type == EventType.Attack && x.Id == "amazonas").ElementAt(2).Tick;
        Assert.Equal(targets, e.Count(x => x.Type == EventType.Damage && x.Tick == third && x.Id == "amazonas"));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 3)]
    public void MinotauroEmbisteYAturde(int level, int stunned)
    {
        var e = Run(new Combat(D, A(U("minotauro", 2, 1, level)), A(U("muneco", 2, 3), U("muneco", 2, 2), U("muneco", 2, 1), U("muneco", 0, 2)), 1), 60);
        Assert.Equal(stunned, Count(e, EventType.Stun));
    }

    [Fact]
    public void ArpiasVanALaRetaguardiaYSaltanEnNivel2()
    {
        var c = new Combat(D, A(U("arpias", 2, 3, 2)), A(U("muneco", 2, 3), U("debil", 2, 0), U("debil", 3, 0)), 1);
        c.Step();
        Assert.All(c.Units.Where(u => u.Is("arpias")), u => Assert.Equal("debil", u.Target.Def.id));
        Assert.True(Count(Run(c, 100), EventType.Jump) > 0);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void CiclopeDanaEnAreaYDejaEscombros(int level, bool slows)
    {
        var c = new Combat(D, A(U("ciclope", 2, 3, level)), A(U("muneco", 2, 3), U("muneco", 3, 3)), 1);
        var e = Run(c, 30);
        Assert.Equal(2, e.Count(x => x.Type == EventType.Damage && x.Id == "ciclope"));
        Assert.Equal(slows, c.Units.Where(u => u.Is("muneco")).All(u => u.SlowUntil > c.Tick));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 5)]
    public void EspartosRevivenUnaVezEnNivel2(int level, int revives)
    {
        var c = new Combat(D, A(U("espartos", 2, 3, level)), A(U("minotauro", 2, 3), U("minotauro", 1, 3), U("minotauro", 3, 3)), 1);
        var e = Run(c, 5000);
        Assert.Equal(1, c.Winner);
        Assert.Equal(revives, Count(e, EventType.Revive));
        if (level == 2) Assert.All(e.Where(x => x.Type == EventType.Revive), x => Assert.Equal(D.Unit("espartos").hp * 120 / 100 * 40 / 100, x.Value));
    }

    [Fact]
    public void SatiroAceleraSinAcumularYCuraEnNivel2()
    {
        int Attacks(int satyrs)
        {
            var a = A(U("muneco", 2, 3));
            for (int i = 0; i < satyrs; i++) a.Units.Add(U("satiro", 1 + 2 * i, 3));
            var c = new Combat(D, a, A(U("muneco", 2, 3)), 1);
            int id = c.Units.First(u => u.Is("muneco") && u.Team == 0).Id;
            return Run(c, 580).Count(x => x.Type == EventType.Attack && x.Source == id);
        }
        Assert.True(Attacks(1) > Attacks(0));
        Assert.Equal(Attacks(1), Attacks(2));

        var h = new Combat(D, A(U("satiro", 2, 1, 2), U("muneco", 2, 2)), A(U("muneco", 2, 0)), 1);
        var hurt = h.Units.First(u => u.Is("muneco") && u.Team == 0);
        hurt.Hp = 1000;
        Run(h, 20);
        Assert.Equal(1000 + 2000, hurt.Hp);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 25)]
    public void CirceTransformaPeroNoACampeones(int level, int vuln)
    {
        var c = new Combat(D, A(U("circe", 2, 2, level)), A(U("muneco", 2, 2)), 1);
        var d = c.Units.First(u => u.Is("muneco"));
        Assert.Equal(1, Count(Run(c, 60), EventType.Pig));
        Assert.True(c.Disabled(d));
        Run(c, 45);
        Assert.False(c.Disabled(d));
        Assert.Equal(vuln, d.VulnPct);

        Assert.Equal(0, Count(Run(new Combat(D, A(U("circe", 2, 2, level)), A(U("zeus", 2, 2)), 1), 400), EventType.Pig));
    }

    // ---- Hechizos ----

    [Fact]
    public void FlechasDeApolo()
    {
        var e = Run(new Combat(D, With(A(U("muneco", 2, 0)), "flechas_apolo"), A(U("muneco", 0, 0), U("muneco", 1, 0), U("muneco", 2, 0), U("muneco", 3, 0)), 1), 61);
        int main = D.Spell("flechas_apolo").P("mainDamage"), side = D.Spell("flechas_apolo").P("sideDamage");
        Assert.Equal(new[] { main, side, side }, e.Where(x => x.Type == EventType.Damage).Select(x => x.Value));
        Assert.All(e.Where(x => x.Type == EventType.Damage), x => Assert.Equal(60, x.Tick));
    }

    [Fact]
    public void EgidaSoloCubre3x3YCaduca()
    {
        var c = new Combat(D, With(A(U("muneco", 2, 2), U("muneco", 3, 3), U("muneco", 0, 0)), "egida"), A(U("muneco", 2, 0)), 1);
        Run(c, 2);
        Assert.Equal(new[] { true, true, false }, c.Units.Where(u => u.Team == 0).Select(u => u.Shield > 0));
        Run(c, Combat.Ticks(D.Spell("egida").P("durationMs")));
        Assert.All(c.Units, u => Assert.Equal(0, u.Shield));
    }

    [Fact]
    public void MareaEmpujaTresColumnas()
    {
        // La columna 4 del rival queda en la columna 0 del mundo, fuera de la ola centrada en 2.
        var c = new Combat(D, With(A(U("muneco", 2, 0)), "marea"), A(U("muneco", 2, 3), U("muneco", 4, 3)), 1);
        int at = Combat.Ticks(D.Spell("marea").P("atMs")), push = D.Spell("marea").P("push");
        Run(c, at - 1);
        Assert.All(c.Units.Where(u => u.Team == 1), u => Assert.Equal(4500, u.Y));
        Run(c, 2);
        var y = c.Units.Where(u => u.Team == 1).Select(u => u.Y).ToArray();
        Assert.Equal(new[] { 4500 + push, 4500 }, y);
    }

    [Fact]
    public void AmbrosiaGastaSusCargas()
    {
        var c = new Combat(D, With(A(U("muneco", 0, 3), U("muneco", 1, 3), U("muneco", 2, 3), U("muneco", 3, 3)), "ambrosia"),
            A(U("muneco", 4, 3), U("muneco", 3, 3), U("muneco", 2, 3), U("muneco", 1, 3)), 1);
        foreach (var u in c.Units.Where(u => u.Team == 0)) u.Hp = 39000;
        Assert.Equal(Math.Min(4, D.Spell("ambrosia").P("charges")), Count(Run(c, 200), EventType.Heal));
    }

    [Fact]
    public void HadesDevuelveEspiritusTemporales()
    {
        var c = new Combat(D, With(A(U("espartos", 2, 3), U("muneco", 0, 0)), "hades"), A(U("minotauro", 2, 3), U("minotauro", 1, 3)), 1);
        var e = Run(c, 500);
        Assert.Equal(D.Spell("hades").P("charges"), Count(e, EventType.Revive));
        Assert.DoesNotContain(c.Units, u => u.IsSpirit);
    }

    // ---- Partida ----

    static void DraftFirst(Match m)
    {
        for (int i = 0; i < 2; i++)
        {
            if (m.NeedsBranch(i)) m.ChooseBranch(i, 0);
            while (m.Players[i].PicksLeft > 0) m.Pick(i, 0);
        }
    }

    [Fact]
    public void LaPartidaCumpleLasReglas()
    {
        for (ulong s = 0; s < 200; s++)
        {
            var m = new Match(D, D.decks[0], D.decks[1], s);
            var bots = new[] { new Bot(s), new Bot(s + 1) };
            Assert.All(m.Players, p => Assert.All(p.Offer, c => Assert.Equal(CardType.Recruit, c.Type)));
            while (m.Phase != Phase.Over)
            {
                int round = m.Round;
                for (int i = 0; i < 2; i++)
                {
                    Assert.Equal(round == 2, m.NeedsBranch(i));
                    if (round < 4) Assert.DoesNotContain(m.Players[i].Offer, c => c.Type == CardType.ChampionLevel3);
                    Assert.Equal(m.Players[i].Offer.Count, m.Players[i].Offer.Distinct().Count());
                    bots[i].PlayDraft(m, i);
                    var p = m.Players[i];
                    Assert.True(p.Groups.Count <= 8);
                    var cells = p.Groups.Append(p.Champion).Select(x => (x.Col, x.Row)).ToList();
                    Assert.Equal(cells.Count, cells.Distinct().Count());
                }
                int before = m.Players.Sum(p => p.Lives);
                m.StartCombat().Run();
                int loserLives = m.Players[1 - m.Combat.Winner].Lives;
                m.EndCombat();
                Assert.Equal(before - Math.Min(loserLives, round >= 5 ? 2 : 1), m.Players.Sum(p => p.Lives));
            }
            Assert.InRange(m.Round, 4, 6);
            Assert.Equal(0, m.Players[1 - m.Winner].Lives);
        }
    }

    [Fact]
    public void AccionesFueraDeTurnoFallan()
    {
        var m = new Match(D, D.decks[0], D.decks[1], 1);
        Assert.Throws<InvalidOperationException>(() => m.StartCombat());
        Assert.Throws<InvalidOperationException>(() => m.ChooseBranch(0, 0));
        DraftFirst(m);
        Assert.Throws<InvalidOperationException>(() => m.Pick(0, 0));
        Assert.Throws<InvalidOperationException>(() => m.Move(0, m.Players[1].Champion, 0, 0));
    }

    [Fact]
    public void MoverAUnaCasillaOcupadaIntercambia()
    {
        var m = new Match(D, D.decks[0], D.decks[1], 1);
        DraftFirst(m);
        var (a, b) = (m.Players[0].Groups[0], m.Players[0].Champion);
        var (from, to) = ((a.Col, a.Row), (b.Col, b.Row));
        m.Move(0, a, b.Col, b.Row);
        Assert.Equal(to, (a.Col, a.Row));
        Assert.Equal(from, (b.Col, b.Row));
    }

    [Fact]
    public void RechazaMazosNoValidos()
    {
        var d = new DeckDef { champion = "zeus", troops = { "circe", "circe", "satiro", "arpias" }, spells = { "egida", "marea", "hades" } };
        Assert.Throws<ArgumentException>(() => D.ValidateDeck(d));
    }
}
