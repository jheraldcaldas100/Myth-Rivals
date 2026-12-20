using System.Diagnostics;
using System.Text.Json;
using MythRivals.Core;

// Uso: dotnet run -c Release --project tools/MythRivals.Sim -- [partidas=4000] [semilla=1] [ruta del json] [partidas|duelos|cartas|hechizos|sesgo|todo]
int matches = args.Length > 0 ? int.Parse(args[0]) : 4000;
ulong seed = args.Length > 1 ? ulong.Parse(args[1]) : 1;
string mode = args.Length > 3 ? args[3] : "todo";
bool Runs(string m) => mode == "todo" || mode == m;
string path = args.Length > 2 && args[2] != "-" ? args[2] : Path.Combine(AppContext.BaseDirectory, "griega.json");
var data = JsonSerializer.Deserialize<GameData>(File.ReadAllText(path), new JsonSerializerOptions { IncludeFields = true })!.Init();

var clock = Stopwatch.StartNew();
if (Runs("partidas"))
{
    var results = new Result[matches];
    Parallel.For(0, matches, i => results[i] = Play(data, seed * 1_000_003UL + (ulong)i));
    Report(results);
}
if (Runs("duelos")) Duels();
if (Runs("cartas")) CardValue();
if (Runs("hechizos")) SpellStyles();
if (Runs("sesgo")) SideBias();
Console.WriteLine($"\nTiempo: {clock.Elapsed.TotalSeconds:F1} s");

static DeckDef RandomDeck(GameData d, Rng r)
{
    List<string> Take(List<string> pool, int n)
    {
        while (pool.Count > n) pool.RemoveAt(r.Next(pool.Count));
        return pool;
    }
    return new DeckDef
    {
        name = "azar", champion = d.champions[r.Next(d.champions.Count)].id,
        troops = Take(d.troops.Select(t => t.id).ToList(), 4), spells = Take(d.spells.Select(s => s.id).ToList(), 3),
    };
}

static Result Play(GameData d, ulong s, int bonus0 = 0, int bonus1 = 0)
{
    var r = new Rng(s);
    var m = new Match(d, RandomDeck(d, r), RandomDeck(d, r), r.NextULong());
    var bots = new[] { new Bot(r.NextULong()) { SpellBonus = bonus0 }, new Bot(r.NextULong()) { SpellBonus = bonus1 } };
    var res = new Result();
    while (m.Phase != Phase.Over)
    {
        for (int i = 0; i < 2; i++) bots[i].PlayDraft(m, i);
        var spells = m.Players.Select(p => p.Spells.Select(x => x.Id).ToArray()).ToArray();
        var c = m.StartCombat();
        c.Run();
        int lead = m.Players[0].Groups.Count - m.Players[1].Groups.Count;
        res.Leads.Add((Math.Abs(lead), lead == 0 || (lead > 0) == (c.Winner == 0)));
        res.CombatTicks.Add(c.Tick);
        if (res.FirstWinner < 0) res.FirstWinner = c.Winner;
        for (int i = 0; i < 2; i++) foreach (var sp in spells[i]) res.SpellUses.Add((sp, c.Winner == i));
        m.EndCombat();
    }
    res.Winner = m.Winner;
    res.Rounds = m.Round;
    for (int i = 0; i < 2; i++)
    {
        var p = m.Players[i];
        res.Champions[i] = p.Deck.champion;
        res.Branches[i] = p.Branch < 0 ? "ninguna" : d.Unit(p.Deck.champion).branches[p.Branch].id;
        res.Level3[i] = p.ChampionLevel == 3;
        res.Troops[i] = p.Deck.troops.ToArray();
    }
    return res;
}

void Report(Result[] rs)
{
    Console.WriteLine($"== Partidas ({rs.Length}, mazos al azar, mismo bot) ==");
    Console.WriteLine($"Rondas: media {rs.Average(r => r.Rounds):F2}  [{string.Join(", ", rs.GroupBy(r => r.Rounds).OrderBy(g => g.Key).Select(g => $"{g.Key}: {100.0 * g.Count() / rs.Length:F0}%"))}]");
    var t = rs.SelectMany(r => r.CombatTicks).OrderBy(x => x).ToArray();
    Console.WriteLine($"Combate: mediana {t[t.Length / 2] / 20.0:F1} s, p95 {t[t.Length * 95 / 100] / 20.0:F1} s, en tiempo extra {100.0 * t.Count(x => x > data.rules.overtimeSeconds * 20) / t.Length:F1}%");
    Console.WriteLine($"Gana el bando 0: {100.0 * rs.Count(r => r.Winner == 0) / rs.Length:F1}%");
    Console.WriteLine($"Gana quien ganó la ronda 1: {100.0 * rs.Count(r => r.Winner == r.FirstWinner) / rs.Length:F1}%");
    Console.WriteLine($"Partidas donde alguien llega a nivel 3: {100.0 * rs.Count(r => r.Level3[0] || r.Level3[1]) / rs.Length:F1}%");

    Console.WriteLine("Gana la ronda quien tiene más grupos: " + string.Join(", ", rs.SelectMany(r => r.Leads).Where(l => l.Item1 > 0).GroupBy(l => l.Item1).OrderBy(g => g.Key).Select(g => $"+{g.Key}: {100 * g.Average(l => l.Item2 ? 1.0 : 0):F0}% (n={g.Count()})")));

    var sides = rs.SelectMany(r => new[] { 0, 1 }.Select(i => (r, i, win: r.Winner == i))).ToArray();
    Table("Campeón", sides.Select(s => (s.r.Champions[s.i], s.win)));
    Table("Rama", sides.Select(s => (s.r.Branches[s.i], s.win)));
    Table("Tropa en el mazo", sides.SelectMany(s => s.r.Troops[s.i].Select(x => (x, s.win))));
    Table("Hechizo (gana la ronda en que se usa)", rs.SelectMany(r => r.SpellUses));
}

static void Table(string title, IEnumerable<(string id, bool win)> rows)
{
    Console.WriteLine($"\n-- {title} --");
    foreach (var g in rows.GroupBy(x => x.id).OrderByDescending(g => g.Average(x => x.win ? 1.0 : 0)))
        Console.WriteLine($"{g.Key,-18}{100 * g.Average(x => x.win ? 1.0 : 0),6:F1}%   n={g.Count()}");
}

// Tropa contra tropa: 2 grupos por lado, sin campeón, en columnas al azar.
void Duels()
{
    const int n = 200;
    foreach (int level in new[] { 1, 2 })
    {
        Console.WriteLine($"\n-- Duelos nivel {level}: % que gana la fila --");
        Console.WriteLine(new string(' ', 11) + string.Concat(data.troops.Select(t => $"{t.id[..Math.Min(6, t.id.Length)],8}")));
        foreach (var a in data.troops)
        {
            var row = data.troops.AsParallel().AsOrdered().Select(b =>
            {
                int wins = 0;
                for (int i = 0; i < n; i++)
                {
                    var r = new Rng((ulong)(i * 7919 + 13));
                    ArmySetup Army(UnitDef u)
                    {
                        int row = u.range > 1000 ? 1 : 3, c = r.Next(Combat.Cols);
                        var s = new ArmySetup();
                        s.Units.Add(new UnitSetup { Def = u, Level = level, Col = c, Row = row });
                        s.Units.Add(new UnitSetup { Def = u, Level = level, Col = (c + 1 + r.Next(4)) % Combat.Cols, Row = row });
                        return s;
                    }
                    if (new Combat(data, Army(a), Army(b), r.NextULong()).Run() == 0) wins++;
                }
                return 100 * wins / n;
            }).ToArray();
            Console.WriteLine($"{a.id,-11}" + string.Concat(row.Select(x => $"{x,8}")));
        }
    }
}


// Valor de una carta extra: ejércitos de ronda 4 jugados por bots; el mismo combate sin y con el añadido.
void CardValue()
{
    const int n = 1500;
    Console.WriteLine("\n-- Valor de una carta en ronda 4 (puntos de victoria que añade a ese combate) --");
    double Rate(Action<ArmySetup, Rng>? extra) => 100.0 * Enumerable.Range(0, n).AsParallel().Count(i =>
    {
        var r = new Rng((ulong)i * 104729 + 7);
        ArmySetup Army()
        {
            var deck = RandomDeck(data, r);
            var champ = data.Unit(deck.champion);
            var a = new ArmySetup();
            a.Units.Add(new UnitSetup { Def = champ, Level = 2, Branch = champ.branches[r.Next(2)], Col = r.Next(5), Row = 1 });
            for (int g = 0; g < 5; g++) AddGroup(a, data.Unit(deck.troops[r.Next(4)]), r);
            return a;
        }
        var mine = Army(); var foe = Army(); ulong s = r.NextULong();
        extra?.Invoke(mine, r);
        return new Combat(data, mine, foe, s).Run() == 0;
    }) / n;
    double baseline = Rate(null);
    Console.WriteLine($"{"(sin carta extra)",-18}{baseline,6:F1}%");
    foreach (var t in data.troops) Console.WriteLine($"{"grupo " + t.id,-18}{Rate((a, r) => AddGroup(a, t, r)) - baseline,+6:F1}");
    foreach (var sp in data.spells) Console.WriteLine($"{sp.id,-18}{Rate((a, r) => a.Spells.Add(new SpellSetup { Def = sp, Col = 1 + r.Next(3), Row = 2 })) - baseline,+6:F1}");
}


// ¿Compensa elegir hechizos? Mismo bot, cambiando solo cuánto los valora.
void SpellStyles()
{
    const int n = 5000;
    Console.WriteLine("\n-- Estilo con hechizos contra el bot que nunca los elige (% de partidas ganadas) --");
    foreach (var (name, bonus) in new[] { ("nunca", -1000), ("normal", 0), ("a menudo", 35), ("siempre", 1000) })
        Console.WriteLine($"{name,-18}{100.0 * Enumerable.Range(0, n).AsParallel().Count(i => Play(data, seed * 7_000_003UL + (ulong)i, bonus, -1000).Winner == 0) / n,6:F1}%");
}

// Ventaja de bando: cada pieza contra sí misma en posiciones al azar. Debe rondar 50%.
void SideBias()
{
    const int n = 40000;
    Console.WriteLine($"\n-- Victorias del bando 0 por pieza (n={n}, ruido normal ±0,75) --");
    var cases = new List<(string, UnitDef, int, BranchDef?)>();
    foreach (var t in data.troops) { cases.Add((t.id + " 1", t, 1, null)); cases.Add((t.id + " 2", t, 2, null)); }
    foreach (var c in data.champions) foreach (var b in c.branches) cases.Add((b.id, c, 3, b));
    foreach (var (name, def, level, branch) in cases)
    {
        int wins = Enumerable.Range(0, n).AsParallel().Count(i =>
        {
            var r = new Rng(((ulong)i + seed * 1_000_000) * 15485863 + 11);
            ArmySetup Army()
            {
                var a = new ArmySetup();
                a.Units.Add(new UnitSetup { Def = def, Level = level, Branch = branch, Col = r.Next(5), Row = 1 });
                for (int g = 0; g < (branch == null ? 2 : 0); g++) AddGroup(a, def, r);
                return a;
            }
            return new Combat(data, Army(), Army(), r.NextULong()).Run() == 0;
        });
        Console.WriteLine($"{name,-18}{100.0 * wins / n,6:F1}%");
    }
}
static void AddGroup(ArmySetup a, UnitDef u, Rng r)
{
    int row = u.id switch { "hoplitas" or "minotauro" or "espartos" => 3, "arpias" or "satiro" => 2, "circe" => 1, _ => 0 };
    for (; ; row = (row + 3) % 4)
        for (int i = 0, c = r.Next(5); i < 5; i++, c = (c + 1) % 5)
            if (!a.Units.Exists(x => x.Col == c && x.Row == row)) { a.Units.Add(new UnitSetup { Def = u, Col = c, Row = row }); return; }
}

class Result
{
    public int Winner, FirstWinner = -1, Rounds;
    public List<int> CombatTicks = new();
    public List<(int, bool)> Leads = new();
    public List<(string, bool)> SpellUses = new();
    public string[] Champions = new string[2], Branches = new string[2];
    public bool[] Level3 = new bool[2];
    public string[][] Troops = new string[2][];
}
