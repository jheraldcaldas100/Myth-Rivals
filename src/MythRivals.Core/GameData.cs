using System;
using System.Collections.Generic;

namespace MythRivals.Core
{
    // Campos públicos y listas (sin diccionarios) para que JsonUtility de Unity pueda cargarlos.
    [Serializable] public class Param { public string k; public int v; }

    [Serializable]
    public class ParamOwner
    {
        public string id;
        public string name;
        public List<Param> @params = new List<Param>();
        [NonSerialized] private Dictionary<string, int> index;

        public int P(string key)
        {
            if (index.TryGetValue(key, out int v)) return v;
            throw new KeyNotFoundException($"Falta el parámetro '{key}' en '{id}'");
        }

        internal void BuildIndex()
        {
            index = new Dictionary<string, int>();
            foreach (var p in @params) index.Add(p.k, p.v);
        }
    }

    [Serializable] public class BranchDef : ParamOwner { }
    [Serializable] public class SpellDef : ParamOwner { public string role; }

    /// <summary>Tropa, campeón o invocación. Distancias en milésimas de casilla, tiempos en ms.</summary>
    [Serializable]
    public class UnitDef : ParamOwner
    {
        public string role;
        public int count, hp, damage, intervalMs, range, speed, radius;
        public List<BranchDef> branches = new List<BranchDef>();
    }

    [Serializable]
    public class DeckDef
    {
        public string name, champion;
        public List<string> troops = new List<string>();
        public List<string> spells = new List<string>();
    }

    [Serializable]
    public class Rules
    {
        public int lives, picksPerRound, offerSize, maxGroups;
        public int branchRound, championL3Round, showdownRound, showdownLifeLoss;
        public int troopLevel2Pct, overtimeSeconds;
        public int weightRecruit, weightMultiply, weightUpgrade, weightSpell, weightChampion;
    }

    [Serializable]
    public class GameData
    {
        public Rules rules;
        public List<UnitDef> champions = new List<UnitDef>();
        public List<UnitDef> troops = new List<UnitDef>();
        public List<UnitDef> summons = new List<UnitDef>();
        public List<SpellDef> spells = new List<SpellDef>();
        public List<DeckDef> decks = new List<DeckDef>();

        [NonSerialized] private Dictionary<string, UnitDef> units;
        [NonSerialized] private Dictionary<string, SpellDef> spellIndex;

        public UnitDef Unit(string id) => units[id];
        public SpellDef Spell(string id) => spellIndex[id];

        /// <summary>Llamar una vez tras cargar el JSON. Después los datos son de solo lectura.</summary>
        public GameData Init()
        {
            units = new Dictionary<string, UnitDef>();
            spellIndex = new Dictionary<string, SpellDef>();
            foreach (var list in new[] { champions, troops, summons })
                foreach (var u in list)
                {
                    if (u.hp <= 0 || u.count <= 0 || u.intervalMs <= 0 || u.range <= 0)
                        throw new ArgumentException($"Estadísticas no válidas en '{u.id}'");
                    u.BuildIndex();
                    foreach (var b in u.branches) b.BuildIndex();
                    units.Add(u.id, u);
                }
            foreach (var c in champions)
                if (c.branches.Count != 2) throw new ArgumentException($"'{c.id}' necesita 2 ramas");
            foreach (var s in spells) { s.BuildIndex(); spellIndex.Add(s.id, s); }
            foreach (var d in decks) ValidateDeck(d);
            return this;
        }

        public void ValidateDeck(DeckDef d)
        {
            if (!champions.Exists(c => c.id == d.champion)) throw new ArgumentException("Campeón no válido: " + d.champion);
            if (d.troops.Count != 4 || new HashSet<string>(d.troops).Count != 4 || !d.troops.TrueForAll(t => troops.Exists(x => x.id == t)))
                throw new ArgumentException("El mazo necesita 4 tropas distintas");
            if (d.spells.Count != 3 || new HashSet<string>(d.spells).Count != 3 || !d.spells.TrueForAll(spellIndex.ContainsKey))
                throw new ArgumentException("El mazo necesita 3 hechizos distintos");
        }
    }

    /// <summary>Azar propio (SplitMix64): misma semilla, mismo resultado en cualquier plataforma.</summary>
    public sealed class Rng
    {
        private ulong s;
        public Rng(ulong seed) { s = seed; }
        public ulong NextULong()
        {
            s += 0x9E3779B97F4A7C15UL;
            ulong z = s;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
        public int Next(int max) => (int)(NextULong() % (ulong)max);
    }
}
