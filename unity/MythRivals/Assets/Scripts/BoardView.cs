using System;
using System.Collections.Generic;
using MythRivals.Core;
using UnityEngine;

namespace MythRivals.Game
{
    /// <summary>Tablero y colocación de piezas. Una casilla mide 1 de ancho y RowHeight de alto.</summary>
    public sealed class BoardView : MonoBehaviour
    {
        public const float RowHeight = 0.7f, Width = Combat.Cols, Height = Combat.RowsPerSide * 2 * RowHeight;

        public Action<Piece> Selected;
        private Transform pieces, zones;
        private SpriteRenderer hover;
        private Match match;
        private Camera cam;
        private Piece dragging;
        private readonly Dictionary<Piece, Transform> views = new Dictionary<Piece, Transform>();

        public static SpriteRenderer Sprite(Transform parent, string key, float x, float y, float w, float h, Color c, int order)
        {
            var r = new GameObject(key).AddComponent<SpriteRenderer>();
            r.transform.SetParent(parent, false);
            r.transform.localPosition = new Vector3(x, y, 0);
            r.transform.localScale = new Vector3(w, h, 1);
            r.sprite = Art.Get(key);
            r.color = c;
            r.sortingOrder = order;
            return r;
        }

        /// <summary>De milésimas de casilla del combate a posición local del tablero.</summary>
        public static Vector3 ToLocal(float x, float y) => new Vector3(x / Combat.Cell - Width / 2, (y / Combat.Cell - Combat.RowsPerSide) * RowHeight, 0);
        public static int OrderFor(float localY) => 1000 - Mathf.RoundToInt(localY * 100);
        public static float SizeOf(UnitDef d) => 0.2f + d.radius / 1000f * 2.3f;

        public void Build(Camera camera)
        {
            cam = camera;
            Sprite(transform, "cuadro", 0, 0, Width + 0.3f, Height + 0.3f, Art.Hex("6b4a3a"), -100);
            for (int c = 0; c < Combat.Cols; c++)
                for (int r = 0; r < Combat.RowsPerSide * 2; r++)
                {
                    bool odd = (c + r) % 2 == 0, mine = r < Combat.RowsPerSide;
                    var color = mine ? Art.Hex(odd ? "e9dcb8" : "dfcfa4") : Art.Hex(odd ? "e6c9a8" : "d9b891");
                    Sprite(transform, "cuadro", c - Width / 2 + 0.5f, (r - Combat.RowsPerSide + 0.5f) * RowHeight, 1, RowHeight, color, -90);
                }
            Sprite(transform, "cuadro", 0, 0, Width, 0.06f, new Color(1, 1, 1, 0.7f), -80);
            hover = Sprite(transform, "cuadro", 0, 0, 0.96f, RowHeight - 0.04f, new Color(0.25f, 0.55f, 1, 0.45f), -70);
            hover.enabled = false;
            zones = new GameObject("Zonas").transform; zones.SetParent(transform, false);
            pieces = new GameObject("Piezas").transform; pieces.SetParent(transform, false);
        }

        public void Clear()
        {
            views.Clear();
            dragging = null;
            hover.enabled = false;
            Ui.Clear(pieces);
            Ui.Clear(zones);
        }

        /// <summary>Muestra ambos ejércitos. El rival aparece como quedó en la ronda anterior.</summary>
        public void ShowDraft(Match m)
        {
            Clear();
            match = m;
            for (int player = 0; player < 2; player++)
            {
                var p = m.Players[player];
                var champ = m.Data.Unit(p.Deck.champion);
                Draw(p.Champion, player, champ, ChampionArt(m, player), p.ChampionLevel);
                foreach (var g in p.Groups) Draw(g, player, m.Data.Unit(g.Id), g.Id, p.Upgraded.Contains(g.Id) ? 2 : 1);
            }
            foreach (var s in m.Players[0].Spells) DrawSpell(s);
        }

        public static string ChampionArt(Match m, int player)
        {
            var p = m.Players[player];
            return Art.ChampionKey(p.Deck.champion, p.Branch < 0 ? null : m.Data.Unit(p.Deck.champion).branches[p.Branch].id, p.ChampionLevel);
        }

        private void Draw(Piece piece, int player, UnitDef def, string art, int level)
        {
            var root = new GameObject(piece.Id).transform;
            root.SetParent(pieces, false);
            var pos = CellCenter(piece.Col, piece.Row);
            root.localPosition = player == 0 ? pos : -pos;
            var off = Combat.Offsets[def.count - 1];
            float size = SizeOf(def), alpha = player == 0 ? 1 : 0.85f;
            for (int i = 0; i < def.count; i++)
            {
                float x = off[i * 2] / 1000f, y = off[i * 2 + 1] / 1000f * RowHeight;
                if (player == 1) { x = -x; y = -y; }
                int order = OrderFor(root.localPosition.y + y) * 4;
                Shadow(root, x, y, size, player, order - 2);
                Sprite(root, art, x, y + size * 0.28f, size, size, new Color(1, 1, 1, alpha), order);
            }
            // Una estrella por nivel a partir del 2.
            for (int i = 1; i < level; i++) Sprite(root, "estrella", (i - level / 2f) * 0.26f, -0.3f, 0.24f, 0.24f, Color.white, 8000);
            if (player == 0) views[piece] = root;
        }

        public static void Shadow(Transform root, float x, float y, float size, int team, int order)
        {
            Sprite(root, "disco", x, y - size * 0.1f, size * 0.86f, size * 0.42f, team == 0 ? Ui.Blue : Ui.Red, order);
            Sprite(root, "disco", x, y - size * 0.1f, size * 0.72f, size * 0.33f, new Color(0, 0, 0, 0.35f), order + 1);
        }

        private static bool HasZone(string spell) => spell == "egida" || spell == "marea";

        private void DrawSpell(Piece s)
        {
            if (!HasZone(s.Id)) return; // los demás actúan solos: se listan en la interfaz
            var root = new GameObject(s.Id).transform;
            root.SetParent(zones, false);
            views[s] = root;
            var c = s.Id == "egida" ? new Color(1, 0.8f, 0.2f, 0.28f) : new Color(0.2f, 0.65f, 1, 0.28f);
            Sprite(root, "cuadro", 0, 0, 3, s.Id == "egida" ? 3 * RowHeight : Height, c, -60);
            Sprite(root, "disco", 0.32f, 0.22f, 0.5f, 0.5f, Ui.Dark, 8100);
            Sprite(root, s.Id, 0.32f, 0.22f, 0.4f, 0.4f, Color.white, 8101);
            PlaceSpell(s);
        }

        private void PlaceSpell(Piece s)
        {
            var root = views[s];
            root.localPosition = CellCenter(s.Col, s.Row);
            // La ola cubre toda la columna aunque el icono esté en una fila.
            if (s.Id == "marea") root.GetChild(0).localPosition = new Vector3(0, -root.localPosition.y, 0);
        }

        private static Vector3 CellCenter(int col, int row) => ToLocal((col + 0.5f) * Combat.Cell, (row + 0.5f) * Combat.Cell);

        // ---------- Arrastre ----------

        private Vector3 Local(Vector2 screen)
        {
            var w = cam.ScreenToWorldPoint(new Vector3(screen.x, screen.y, -cam.transform.position.z));
            w.z = 0;
            return transform.InverseTransformPoint(w);
        }

        private static bool Cell(Vector3 p, out int col, out int row)
        {
            col = Mathf.FloorToInt(p.x + Width / 2);
            row = Mathf.FloorToInt(p.y / RowHeight + Combat.RowsPerSide);
            return col >= 0 && col < Combat.Cols && row >= 0 && row < Combat.RowsPerSide;
        }

        public void PointerDown(Vector2 screen)
        {
            if (match == null || match.Phase != Phase.Draft) return;
            var p = Local(screen);
            var me = match.Players[0];
            // El icono de un hechizo tiene prioridad sobre la tropa que está debajo.
            foreach (var s in me.Spells)
                if (views.TryGetValue(s, out var v) && ((Vector2)(p - v.localPosition - new Vector3(0.32f, 0.22f))).magnitude < 0.3f) { dragging = s; break; }
            if (dragging == null && Cell(p, out int c, out int r))
                dragging = me.Champion.Col == c && me.Champion.Row == r ? me.Champion : me.Groups.Find(g => g.Col == c && g.Row == r);
            if (dragging == null) return;
            Selected?.Invoke(dragging);
            PointerDrag(screen);
        }

        public void PointerDrag(Vector2 screen)
        {
            if (dragging == null) return;
            var p = Local(screen);
            bool ok = Cell(p, out int c, out int r);
            hover.enabled = ok;
            if (ok) hover.transform.localPosition = CellCenter(c, r);
            if (me(dragging)) { if (ok) { var keep = (dragging.Col, dragging.Row); dragging.Col = c; dragging.Row = r; PlaceSpell(dragging); (dragging.Col, dragging.Row) = keep; } }
            else views[dragging].localPosition = p + new Vector3(0, 0.12f, 0);

            bool me(Piece x) => match.Players[0].Spells.Contains(x);
        }

        public void PointerUp(Vector2 screen)
        {
            if (dragging == null) return;
            if (match.Phase == Phase.Draft && Cell(Local(screen), out int c, out int r)) match.Move(0, dragging, c, r);
            dragging = null;
            hover.enabled = false;
            ShowDraft(match);
        }
    }
}
