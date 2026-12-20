using System;
using System.Collections.Generic;

namespace MythRivals.Core
{
    public enum CardType { Recruit, Multiply, Upgrade, Spell, ChampionLevel3 }

    public struct Card
    {
        public CardType Type;
        public string Id;
        public override string ToString() => Type + ":" + Id;
    }

    /// <summary>Pieza colocable: un grupo de tropa, el campeón o un hechizo de la ronda.</summary>
    public sealed class Piece { public string Id; public int Col, Row; }

    public sealed class PlayerState
    {
        public DeckDef Deck;
        public int Lives, ChampionLevel = 1, Branch = -1, PicksLeft;
        public Piece Champion;
        public readonly List<Piece> Groups = new List<Piece>();
        public readonly List<Piece> Spells = new List<Piece>();
        public readonly HashSet<string> Upgraded = new HashSet<string>();
        public readonly List<Card> Offer = new List<Card>();
        internal Rng Rng;
        public int CountOf(string troop) => Groups.FindAll(g => g.Id == troop).Count;
    }

    public enum Phase { Draft, Combat, Over }

    /// <summary>
    /// Partida completa. Unity, los bots y un futuro servidor usan estas mismas llamadas:
    /// ChooseBranch / Pick / Move, luego StartCombat, correr el combate y EndCombat.
    /// </summary>
    public sealed class Match
    {
        public readonly GameData Data;
        public readonly PlayerState[] Players = new PlayerState[2];
        public int Round { get; private set; }
        public Phase Phase { get; private set; }
        public int Winner { get; private set; } = -1;
        public Combat Combat { get; private set; }
        public bool IsShowdown => Round >= Data.rules.showdownRound;
        private readonly Rng rng;

        public Match(GameData data, DeckDef a, DeckDef b, ulong seed)
        {
            Data = data;
            rng = new Rng(seed);
            for (int i = 0; i < 2; i++)
            {
                var deck = i == 0 ? a : b;
                data.ValidateDeck(deck);
                Players[i] = new PlayerState
                {
                    Deck = deck, Lives = data.rules.lives, Rng = new Rng(rng.NextULong()),
                    Champion = new Piece { Id = deck.champion, Col = 2, Row = 1 },
                };
            }
            NextRound();
        }

        private void NextRound()
        {
            Round++;
            Phase = Phase.Draft;
            foreach (var p in Players)
            {
                p.Spells.Clear();
                p.PicksLeft = Data.rules.picksPerRound;
                RollOffer(p);
            }
        }

        // ---------- Draft ----------

        public bool NeedsBranch(int player) => Round >= Data.rules.branchRound && Players[player].Branch < 0;

        public void ChooseBranch(int player, int branch)
        {
            Require(Phase == Phase.Draft && NeedsBranch(player), "No toca elegir rama");
            Require(branch == 0 || branch == 1, "Rama no válida");
            Players[player].Branch = branch;
            Players[player].ChampionLevel = 2;
            RollOffer(Players[player]);
        }

        public void Pick(int player, int index)
        {
            var p = Players[player];
            Require(Phase == Phase.Draft && !NeedsBranch(player) && p.PicksLeft > 0, "Ahora no se puede elegir carta");
            Require(index >= 0 && index < p.Offer.Count, "Carta no válida");
            var card = p.Offer[index];
            switch (card.Type)
            {
                case CardType.Recruit:
                case CardType.Multiply: p.Groups.Add(FreeCell(p, card.Id)); break;
                case CardType.Upgrade: p.Upgraded.Add(card.Id); break;
                case CardType.ChampionLevel3: p.ChampionLevel = 3; break;
                case CardType.Spell: p.Spells.Add(new Piece { Id = card.Id, Col = 2, Row = 2 }); break;
            }
            p.PicksLeft--;
            RollOffer(p);
        }

        private void RollOffer(PlayerState p)
        {
            p.Offer.Clear();
            if (p.PicksLeft == 0) return;
            var r = Data.rules;
            var pool = new List<Card>();
            var weights = new List<int>();
            void Add(CardType t, string id, int w) { pool.Add(new Card { Type = t, Id = id }); weights.Add(w); }

            bool room = p.Groups.Count < r.maxGroups;
            foreach (var t in p.Deck.troops)
            {
                bool owned = p.CountOf(t) > 0;
                if (!owned && room) Add(CardType.Recruit, t, r.weightRecruit);
                if (owned && room) Add(CardType.Multiply, t, r.weightMultiply);
                if (owned && !p.Upgraded.Contains(t)) Add(CardType.Upgrade, t, r.weightUpgrade);
            }
            // En la primera ronda solo hay tropas, para que nadie empiece sin ejército.
            if (Round > 1)
                foreach (var s in p.Deck.spells)
                    if (!p.Spells.Exists(x => x.Id == s)) Add(CardType.Spell, s, r.weightSpell);
            if (Round >= r.championL3Round && p.ChampionLevel == 2) Add(CardType.ChampionLevel3, p.Deck.champion, r.weightChampion);

            while (p.Offer.Count < r.offerSize && pool.Count > 0)
            {
                int sum = 0;
                foreach (int w in weights) sum += w;
                int roll = p.Rng.Next(sum), i = 0;
                while (roll >= weights[i]) roll -= weights[i++];
                p.Offer.Add(pool[i]);
                pool.RemoveAt(i);
                weights.RemoveAt(i);
            }
        }

        // ---------- Colocación ----------

        private static Piece At(PlayerState p, int col, int row)
        {
            if (p.Champion.Col == col && p.Champion.Row == row) return p.Champion;
            return p.Groups.Find(g => g.Col == col && g.Row == row);
        }

        private static Piece FreeCell(PlayerState p, string id)
        {
            for (int row = Combat.RowsPerSide - 1; row >= 0; row--)
                foreach (int col in new[] { 2, 1, 3, 0, 4 })
                    if (At(p, col, row) == null) return new Piece { Id = id, Col = col, Row = row };
            throw new InvalidOperationException("Tablero lleno");
        }

        /// <summary>Mueve una pieza; si la casilla está ocupada, las intercambia. Los hechizos no ocupan sitio.</summary>
        public void Move(int player, Piece piece, int col, int row)
        {
            var p = Players[player];
            Require(Phase == Phase.Draft, "Solo se puede mover antes del combate");
            Require(col >= 0 && col < Combat.Cols && row >= 0 && row < Combat.RowsPerSide, "Casilla fuera del tablero");
            bool spell = p.Spells.Contains(piece);
            Require(spell || piece == p.Champion || p.Groups.Contains(piece), "Esa pieza no es tuya");
            if (!spell)
            {
                var other = At(p, col, row);
                if (other != null) { other.Col = piece.Col; other.Row = piece.Row; }
            }
            piece.Col = col;
            piece.Row = row;
        }

        // ---------- Combate ----------

        public Combat StartCombat()
        {
            Require(Phase == Phase.Draft, "El combate ya empezó");
            for (int i = 0; i < 2; i++) Require(!NeedsBranch(i) && Players[i].PicksLeft == 0, "Faltan elecciones");
            Phase = Phase.Combat;
            return Combat = new Combat(Data, Army(Players[0]), Army(Players[1]), rng.NextULong());
        }

        private ArmySetup Army(PlayerState p)
        {
            var a = new ArmySetup();
            var champ = Data.Unit(p.Deck.champion);
            a.Units.Add(new UnitSetup { Def = champ, Level = p.ChampionLevel, Branch = p.Branch < 0 ? null : champ.branches[p.Branch], Col = p.Champion.Col, Row = p.Champion.Row });
            foreach (var g in p.Groups)
                a.Units.Add(new UnitSetup { Def = Data.Unit(g.Id), Level = p.Upgraded.Contains(g.Id) ? 2 : 1, Col = g.Col, Row = g.Row });
            foreach (var s in p.Spells)
                a.Spells.Add(new SpellSetup { Def = Data.Spell(s.Id), Col = s.Col, Row = s.Row });
            return a;
        }

        public void EndCombat()
        {
            Require(Phase == Phase.Combat && Combat.Finished, "El combate no ha terminado");
            var loser = Players[1 - Combat.Winner];
            loser.Lives = Math.Max(0, loser.Lives - (IsShowdown ? Data.rules.showdownLifeLoss : 1));
            if (loser.Lives == 0) { Phase = Phase.Over; Winner = Combat.Winner; }
            else NextRound();
        }

        private static void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    }
}
