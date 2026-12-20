using System.Collections.Generic;

namespace MythRivals.Core
{
    /// <summary>Bot sencillo por reglas, con algo de azar. Usa solo las acciones de un jugador normal.</summary>
    public sealed class Bot
    {
        private readonly Rng rng;
        /// <summary>Cuánto valora los hechizos frente a lo normal. Muy negativo: casi nunca los elige.</summary>
        public int SpellBonus;
        public Bot(ulong seed) { rng = new Rng(seed); }

        public void PlayDraft(Match m, int me)
        {
            var p = m.Players[me];
            if (m.NeedsBranch(me)) m.ChooseBranch(me, rng.Next(2));
            while (p.PicksLeft > 0)
            {
                int best = 0, bestScore = int.MinValue;
                for (int i = 0; i < p.Offer.Count; i++)
                {
                    int s = Score(m, p, p.Offer[i]) + rng.Next(40);
                    if (s > bestScore) { bestScore = s; best = i; }
                }
                m.Pick(me, best);
            }
            Place(m, me);
        }

        private int Score(Match m, PlayerState p, Card c)
        {
            switch (c.Type)
            {
                case CardType.ChampionLevel3: return 120;
                case CardType.Recruit: return 100;
                case CardType.Multiply: return p.Upgraded.Contains(c.Id) ? 110 : 90;
                case CardType.Upgrade: return 35 + 30 * p.CountOf(c.Id);
                default: return SpellBonus + (p.Lives <= 1 || m.IsShowdown ? 90 : 60); // hechizo
            }
        }

        private void Place(Match m, int me)
        {
            var p = m.Players[me];
            var used = new HashSet<int>();
            Put(m, me, p.Champion, 1, used);
            foreach (var g in p.Groups) Put(m, me, g, PreferredRow(g.Id), used);
            foreach (var s in p.Spells) m.Move(me, s, 1 + rng.Next(3), 2);
        }

        private static int PreferredRow(string id)
        {
            switch (id)
            {
                case "hoplitas": case "minotauro": case "espartos": return 3;
                case "arpias": case "satiro": return 2;
                case "circe": return 1;
                default: return 0;
            }
        }

        private void Put(Match m, int me, Piece piece, int row, HashSet<int> used)
        {
            // Busca columna libre al azar en la fila ideal y, si está llena, en la siguiente.
            for (int k = 0; k < Combat.RowsPerSide; k++)
            {
                int r = (row + Combat.RowsPerSide - k) % Combat.RowsPerSide, start = rng.Next(Combat.Cols);
                for (int i = 0; i < Combat.Cols; i++)
                {
                    int c = (start + i) % Combat.Cols;
                    if (!used.Add(r * 10 + c)) continue;
                    m.Move(me, piece, c, r);
                    return;
                }
            }
        }
    }
}
