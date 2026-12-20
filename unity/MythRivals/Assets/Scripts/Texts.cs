using MythRivals.Core;

namespace MythRivals.Game
{
    /// <summary>Textos en español. Los números salen de los datos, así nunca se desfasan del balance.</summary>
    public static class Texts
    {
        private static string S(int ms) => (ms / 1000f).ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("es-ES")) + " s";

        public static string Troop(UnitDef u, int level)
        {
            switch (u.id)
            {
                case "hoplitas": return level < 2 ? $"Bloquean {u.P("frontBlockPct")}% del daño frontal" : $"Falange: juntos reciben {u.P("phalanxPct")}% menos de daño";
                case "amazonas": return level < 2 ? $"Disparan a {u.range / 1000} casillas" : $"Cada {u.P("pierceEvery")}.ª flecha atraviesa a todos";
                case "minotauro": return level < 2 ? $"Embiste y aturde {S(u.P("stunMs"))}" : "La embestida arrolla a toda la línea";
                case "arpias": return level < 2 ? "Vuelan a la retaguardia rival" : "Al matar, saltan a otra víctima";
                case "ciclope": return level < 2 ? "Lanza rocas con daño en área" : $"Los escombros ralentizan {u.P("slowPct")}%";
                case "espartos": return level < 2 ? $"{u.count} guerreros que rodean al rival" : $"Reviven una vez con {u.P("revivePct")}% de vida";
                case "satiro": return level < 2 ? $"Aliados cercanos atacan {u.P("hastePct")}% más rápido" : $"Además cura {u.P("regenPct")}% de vida por segundo";
                case "circe": return level < 2 ? $"Convierte en cerdo a un rival {S(u.P("pigMs"))}" : $"Tras ser cerdo recibe +{u.P("vulnPct")}% de daño";
                default: return "";
            }
        }

        public static string ChampionBase(UnitDef c) => c.id == "medusa"
            ? $"Cada {S(c.P("gazeEveryMs"))} petrifica al rival más cercano"
            : $"Cada {c.P("rayEvery")}.º ataque lanza un rayo de {c.P("rayDamage")}";

        public static string Branch(UnitDef champion, int branch, int level)
        {
            var b = champion.branches[branch];
            switch (b.id)
            {
                case "petrificadora": return level < 3 ? $"Su mirada petrifica a {b.P("coneTargets")} rivales a la vez" : $"Los petrificados que mueren estallan: {b.P("shatterDamage")} de daño";
                case "reina_serpiente": return level < 3 ? $"Invoca una serpiente cada {S(b.P("summonEveryMs"))} (máx. {b.P("maxSnakes2")})" : $"Los envenenados que mueren se vuelven serpientes (máx. {b.P("maxSnakes3")})";
                case "tormenta": return level < 3 ? $"El rayo salta a {b.P("chainTargets")} rivales cercanos" : $"Cada {b.P("raysToStun")}.er rayo sobre un rival lo aturde";
                case "olimpo": return level < 3 ? $"Cada rayo bendice a un aliado: +{b.P("blessPct")}% de daño y escudo" : $"Bendice a {b.P("blessTargets3")} aliados y suman {b.P("sparkDamage")} de daño por golpe";
                default: return "";
            }
        }

        public static string Spell(SpellDef s)
        {
            switch (s.id)
            {
                case "flechas_apolo": return $"{s.P("mainDamage")} de daño al rival con más vida y {s.P("sideDamage")} a otros {s.P("sideTargets")}";
                case "egida": return $"Escudo de {s.P("shield")} en 3×3. Arrástrala";
                case "marea": return $"Empuja y ralentiza {s.P("slowPct")}% en 3 columnas. Arrástrala";
                case "ambrosia": return $"Cura {s.P("healPct")}% a los primeros {s.P("charges")} aliados malheridos";
                case "hades": return $"Las primeras {s.P("charges")} bajas vuelven {S(s.P("durationMs"))} como espíritus";
                default: return "";
            }
        }

        public static void Card(GameData d, PlayerState p, Card c, out string tag, out string title, out string body, out string art)
        {
            art = c.Id;
            switch (c.Type)
            {
                case CardType.Recruit: tag = "RECLUTAR"; title = d.Unit(c.Id).name; body = Troop(d.Unit(c.Id), 1); break;
                case CardType.Multiply: tag = "MULTIPLICAR"; title = d.Unit(c.Id).name; body = $"Otro grupo. Tendrás {p.CountOf(c.Id) + 1}"; break;
                case CardType.Upgrade: tag = "MEJORAR A NV. 2"; title = d.Unit(c.Id).name; body = Troop(d.Unit(c.Id), 2); break;
                case CardType.ChampionLevel3:
                    var u = d.Unit(c.Id);
                    tag = "EVOLUCIÓN FINAL"; title = u.branches[p.Branch].name; body = Branch(u, p.Branch, 3);
                    art = Art.ChampionKey(c.Id, u.branches[p.Branch].id, 3);
                    break;
                default: tag = "HECHIZO · 1 RONDA"; title = d.Spell(c.Id).name; body = Spell(d.Spell(c.Id)); break;
            }
        }
    }
}
