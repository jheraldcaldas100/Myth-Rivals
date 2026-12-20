using System;
using System.Collections;
using MythRivals.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace MythRivals.Game
{
    /// <summary>Flujo de la partida: menú, draft, colocación, combate y resultado. Las reglas viven en MythRivals.Core.</summary>
    public sealed class GameController : MonoBehaviour
    {
        // Alturas en unidades de interfaz (1080 de ancho) reservadas fuera del tablero.
        private const float TopBar = 170, BottomZone = 560, UnitsPerWorld = 1080 / 5.6f;

        /// <summary>Un bot juega también por el jugador. Para pruebas: ?auto en la web.</summary>
        public static bool AutoPlay;
        public static float AutoSpeed = 1;

        public Match Match { get; private set; }
        public int MatchesFinished { get; private set; }

        private GameData data;
        private Camera cam;
        private Canvas canvas;
        private RectTransform screen, top, bottom, overlay;
        private BoardView board;
        private CombatView combatView;
        private Text info, rivalInfo;
        private readonly Image[] armyBars = new Image[2];
        private float aspect;
        private int choice;
        private float speed = 1;

        private void Start()
        {
            Application.targetFrameRate = 60;
            if (Application.absoluteURL.Contains("?auto")) AutoPlay = true;
            data = JsonUtility.FromJson<GameData>(Resources.Load<TextAsset>("griega").text).Init();

            cam = Camera.main;
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Ui.Dark;
            cam.transform.position = new Vector3(0, 0, -10);

            board = new GameObject("Tablero").AddComponent<BoardView>();
            board.Build(cam);
            combatView = new GameObject("Combate").AddComponent<CombatView>();
            combatView.transform.SetParent(board.transform, false);

            BuildUi();
            Layout();
            StartCoroutine(Main());
        }

        private void Update()
        {
            if (!Mathf.Approximately(aspect, cam.aspect)) Layout();
            if (Match != null && Match.Phase == Phase.Combat)
                for (int i = 0; i < 2; i++)
                    if (armyBars[i] != null) armyBars[i].rectTransform.anchorMax = new Vector2(combatView.ArmyHp[i], 1);
        }

        private void Layout()
        {
            aspect = cam.aspect;
            cam.orthographicSize = Mathf.Max(1920 / UnitsPerWorld / 2, 2.8f / aspect);
            float s = cam.orthographicSize, low = -s + BottomZone / UnitsPerWorld, high = s - TopBar / UnitsPerWorld;
            // Más aire arriba que abajo: las cabezas de la última fila sobresalen del tablero.
            float spare = Mathf.Max(0, high - low - BoardView.Height);
            board.transform.position = new Vector3(0, low + BoardView.Height / 2 + spare * 0.3f, 0);
        }

        // ---------- Interfaz ----------

        private void BuildUi()
        {
            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem));
                es.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }
            canvas = new GameObject("Interfaz", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 5;
            canvas.sortingOrder = 10000;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            screen = Ui.Box(canvas.transform, "Pantalla", new Vector2(0.5f, 0), new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1080, 0));
            var touch = Ui.Fill(screen, "Toques");
            touch.Paint(Color.clear, "cuadro", true);
            var input = touch.gameObject.AddComponent<BoardInput>();
            input.Down = board.PointerDown; input.Drag = board.PointerDrag; input.Up = board.PointerUp;
            board.Selected = ShowPieceInfo;

            top = Ui.Box(screen, "Arriba", new Vector2(0, 1), Vector2.one, new Vector2(0.5f, 1), Vector2.zero, new Vector2(0, TopBar));
            bottom = Ui.Box(screen, "Abajo", Vector2.zero, new Vector2(1, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(0, BottomZone));
            overlay = Ui.Fill(screen, "Encima");
        }

        private void RefreshTop()
        {
            Ui.Clear(top);
            var back = Ui.Fill(top, "Fondo");
            back.offsetMin = new Vector2(-4000, 0); back.offsetMax = new Vector2(4000, 400);
            back.Paint(Ui.Dark, "cuadro");
            for (int i = 0; i < 2; i++)
            {
                float side = i;
                int s = i == 0 ? 1 : -1;
                var face = Ui.At(top, "Cara", side, 1, s * 16, -14, 130, 130);
                face.Paint(i == 0 ? Ui.Blue : Ui.Red);
                Ui.Box(face, "Figura", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-14, -14)).Paint(Color.white, BoardView.ChampionArt(Match, i));
                for (int h = 0; h < data.rules.lives; h++)
                    Ui.At(top, "Vida", side, 1, s * (160 + h * 58), -18, 54, 54).Paint(h < Match.Players[i].Lives ? Color.white : new Color(0, 0, 0, 0.45f), "corazon");
                var p = Match.Players[i];
                string name = p.Branch < 0 ? data.Unit(p.Deck.champion).name : data.Unit(p.Deck.champion).branches[p.Branch].name;
                Ui.At(top, "Nombre", side, 1, s * 160, -84, 330, 60).Write($"{name}\nNivel {p.ChampionLevel}", 25, Ui.Cream, i == 0 ? TextAnchor.UpperLeft : TextAnchor.UpperRight);
            }
            var round = Ui.At(top, "Ronda", 0.5f, 1, 0, -20, 200, 110);
            round.Write(Match.IsShowdown ? "SHOW\nDOWN" : "RONDA\n" + Match.Round, 38, Match.IsShowdown ? Ui.Red : Ui.Gold, outline: true);
        }

        private RectTransform Dim(float alpha)
        {
            Ui.Clear(overlay);
            var d = Ui.Fill(overlay, "Fondo");
            d.offsetMin = new Vector2(-4000, -4000); d.offsetMax = new Vector2(4000, 4000);
            d.Paint(new Color(0.08f, 0.05f, 0.14f, alpha), "cuadro", true);
            return Ui.Fill(overlay, "Contenido");
        }

        private IEnumerator WaitChoice(int auto = 0)
        {
            choice = -1;
            if (AutoPlay) { yield return null; choice = auto; }
            while (choice < 0) yield return null;
        }

        private IEnumerator Pause(float seconds)
        {
            for (float t = 0; t < seconds; t += Time.deltaTime * (AutoPlay ? AutoSpeed : 1)) yield return null;
        }

        private IEnumerator Banner(string title, string sub, Color c, float seconds)
        {
            Ui.Clear(overlay);
            var b = Ui.At(overlay, "Cartel", 0.5f, 0.62f, 0, 0, 960, 250);
            b.Paint(new Color(0.14f, 0.1f, 0.21f, 0.94f));
            Ui.At(b, "Titulo", 0.5f, 1, 0, -28, 920, 110).Write(title, 74, c, outline: true);
            Ui.At(b, "Detalle", 0.5f, 0, 0, 28, 900, 80).Write(sub, 34, Ui.Cream);
            for (float t = 0; t < 0.18f; t += Time.deltaTime) { b.localScale = Vector3.one * Mathf.SmoothStep(0.6f, 1, t / 0.18f); yield return null; }
            b.localScale = Vector3.one;
            yield return Pause(seconds);
            Ui.Clear(overlay);
        }

        // ---------- Flujo ----------

        private IEnumerator Main()
        {
            while (true)
            {
                yield return Menu();
                yield return PlayMatch(choice);
                MatchesFinished++;
            }
        }

        private IEnumerator Menu()
        {
            Ui.Clear(top); Ui.Clear(bottom);
            board.Clear(); combatView.Clear();
            var m = Dim(1);
            Ui.At(m, "Titulo", 0.5f, 1, 0, -150, 1000, 150).Write("MYTH RIVALS", 128, Ui.Gold, outline: true);
            Ui.At(m, "Sub", 0.5f, 1, 0, -310, 1000, 60).Write("Arena griega · Elige tu campeón", 42, Ui.Cream);
            for (int i = 0; i < data.decks.Count; i++)
            {
                int index = i;
                var deck = data.decks[i];
                var champ = data.Unit(deck.champion);
                var card = Ui.At(m, "Mazo " + deck.name, 0.5f, 1, 0, -420 - i * 660, 980, 620);
                card.Paint(Ui.Panel);
                card.Click(() => choice = index);
                Ui.At(card, "Campeon", 0, 1, 30, -30, 300, 300).Paint(Color.white, deck.champion);
                Ui.At(card, "Nombre", 0, 1, 350, -36, 600, 76).Write(champ.name.ToUpper(), 64, Ui.Gold, TextAnchor.MiddleLeft, outline: true);
                Ui.At(card, "Base", 0, 1, 350, -122, 600, 80).Write(Texts.ChampionBase(champ), 32, Ui.Cream, TextAnchor.UpperLeft, false);
                for (int b = 0; b < 2; b++)
                {
                    Ui.At(card, "Rama", 0, 1, 350, -222 - b * 62, 56, 56).Paint(Color.white, Art.ChampionKey(champ.id, champ.branches[b].id, 3));
                    Ui.At(card, "Rama", 0, 1, 420, -222 - b * 62, 540, 56).Write(champ.branches[b].name, 34, Color.white, TextAnchor.MiddleLeft);
                }
                for (int t = 0; t < 4; t++) Icon(card, deck.troops[t], data.Unit(deck.troops[t]).name, 24 + t * 133, Art.Hex("56407c"));
                for (int s = 0; s < 3; s++) Icon(card, deck.spells[s], null, 24 + (4 + s) * 133, Art.Hex("2c4a7a"));
            }
            yield return WaitChoice(UnityEngine.Random.Range(0, data.decks.Count));
            Ui.Clear(overlay);

            void Icon(Transform card, string id, string name, float x, Color c)
            {
                var r = Ui.At(card, id, 0, 0, x, 24, 126, 200);
                r.Paint(c);
                Ui.At(r, "Figura", 0.5f, 1, 0, -8, 118, 118).Paint(Color.white, id);
                Ui.At(r, "Nombre", 0.5f, 0, 0, 8, 124, 66).Write(name ?? ShortSpell(id), 22, Color.white);
            }
        }

        private static string ShortSpell(string id)
        {
            switch (id) { case "flechas_apolo": return "Flechas"; case "egida": return "Égida"; case "marea": return "Marea"; case "ambrosia": return "Ambrosía"; default: return "Hades"; }
        }

        private IEnumerator PlayMatch(int deck)
        {
            ulong seed = (ulong)DateTime.UtcNow.Ticks;
            Match = new Match(data, data.decks[deck], data.decks[1 - deck], seed);
            var rival = new Bot(seed + 1);
            var auto = new Bot(seed + 2);

            while (Match.Phase != Phase.Over)
            {
                combatView.Clear();
                board.gameObject.SetActive(true);
                board.ShowDraft(Match);
                RefreshTop();
                Ui.Clear(bottom);
                if (Match.Round == data.rules.showdownRound)
                    yield return Banner("¡SHOWDOWN!", $"Desde ahora cada derrota quita {data.rules.showdownLifeLoss} vidas", Ui.Red, 1.6f);

                if (AutoPlay) { auto.PlayDraft(Match, 0); board.ShowDraft(Match); yield return Pause(0.4f); }
                else yield return Draft();

                rival.PlayDraft(Match, 1);
                var combat = Match.StartCombat();
                RefreshTop();
                board.Clear();
                ShowCombatPanel();
                combatView.Speed = AutoPlay ? AutoSpeed : speed;
                yield return combatView.Play(combat);

                bool won = combat.Winner == 0;
                int before = Match.Players[1 - combat.Winner].Lives;
                Match.EndCombat();
                int lost = before - Match.Players[1 - combat.Winner].Lives;
                RefreshTop();
                if (Match.Phase != Phase.Over)
                    yield return Banner(won ? "¡RONDA GANADA!" : "RONDA PERDIDA", (won ? "El rival pierde " : "Pierdes ") + (lost == 1 ? "1 vida" : lost + " vidas"), won ? Ui.Green : Ui.Red, 1.4f);
            }
            yield return End();
        }

        private IEnumerator End()
        {
            bool won = Match.Winner == 0;
            Ui.Clear(bottom);
            var e = Dim(0.88f);
            Ui.At(e, "Titulo", 0.5f, 1, 0, -300, 1000, 170).Write(won ? "¡VICTORIA!" : "DERROTA", 140, won ? Ui.Gold : Ui.Red, outline: true);
            Ui.At(e, "Figura", 0.5f, 0.55f, 0, 0, 560, 560).Paint(Color.white, BoardView.ChampionArt(Match, Match.Winner));
            Ui.At(e, "Detalle", 0.5f, 0, 0, 420, 1000, 70).Write($"Partida de {Match.Round} rondas", 42, Ui.Cream);
            Ui.TextButton(e, "OTRA PARTIDA", Ui.Green, 0.5f, 0, 0, 230, 620, 150, 60, () => choice = 0);
            yield return WaitChoice();
            Ui.Clear(overlay);
        }

        // ---------- Draft ----------

        private IEnumerator Draft()
        {
            if (Match.NeedsBranch(0))
            {
                yield return ChooseBranch();
                board.ShowDraft(Match);
                RefreshTop();
            }
            var me = Match.Players[0];
            while (me.PicksLeft > 0)
            {
                ShowOffer();
                yield return WaitChoice();
                Match.Pick(0, choice);
                board.ShowDraft(Match);
                RefreshTop();
            }
            ShowReady();
            yield return WaitChoice();
        }

        private IEnumerator ChooseBranch()
        {
            var champ = data.Unit(Match.Players[0].Deck.champion);
            var o = Dim(0.9f);
            Ui.At(o, "Titulo", 0.5f, 1, 0, -170, 1040, 100).Write($"¿EN QUÉ SE CONVIERTE {champ.name.ToUpper()}?", 54, Ui.Gold, outline: true);
            Ui.At(o, "Sub", 0.5f, 1, 0, -280, 1000, 60).Write("Su camino dura toda la partida", 36, Ui.Cream);
            for (int i = 0; i < 2; i++)
            {
                int index = i;
                var b = champ.branches[i];
                var card = Ui.At(o, "Rama " + b.name, i, 1, i == 0 ? 24 : -24, -400, 504, 1080);
                card.Paint(Ui.Panel);
                card.Click(() => choice = index);
                Ui.At(card, "Figura", 0.5f, 1, 0, -30, 400, 400).Paint(Color.white, Art.ChampionKey(champ.id, b.id, 2));
                Ui.At(card, "Nombre", 0.5f, 1, 0, -440, 480, 110).Write(b.name.ToUpper(), 44, Ui.Gold, outline: true);
                Ui.At(card, "N2", 0.5f, 1, 0, -570, 460, 40).Write("NIVEL 2", 28, Art.Hex("8fd3ff"));
                Ui.At(card, "T2", 0.5f, 1, 0, -612, 450, 150).Write(Texts.Branch(champ, i, 2), 36, Color.white, TextAnchor.UpperCenter, false);
                Ui.At(card, "N3", 0.5f, 1, 0, -780, 460, 40).Write("NIVEL 3", 28, Ui.Gold);
                Ui.At(card, "F3", 0.5f, 0, 0, 14, 130, 130).Paint(Color.white, Art.ChampionKey(champ.id, b.id, 3));
                Ui.At(card, "T3", 0.5f, 1, 0, -822, 450, 150).Write(Texts.Branch(champ, i, 3), 36, Color.white, TextAnchor.UpperCenter, false);
            }
            yield return WaitChoice();
            Match.ChooseBranch(0, choice);
            Ui.Clear(overlay);
        }

        private static Color CardColor(CardType t)
        {
            switch (t)
            {
                case CardType.Recruit: return Ui.Blue;
                case CardType.Multiply: return Ui.Green;
                case CardType.Upgrade: return Ui.Purple;
                case CardType.Spell: return Art.Hex("2f9fb8");
                default: return Art.Hex("d98a1c");
            }
        }

        private Text Info(string text)
        {
            var r = Ui.At(bottom, "Info", 0.5f, 1, 0, -6, 1050, 64);
            r.Paint(new Color(0, 0, 0, 0.35f));
            return info = Ui.Fill(r, "Texto").Write(text, 30, Ui.Cream);
        }

        private void ShowOffer()
        {
            Ui.Clear(bottom);
            var me = Match.Players[0];
            Info(me.PicksLeft == 1 ? "Elige 1 carta más" : $"Elige {me.PicksLeft} cartas");
            for (int i = 0; i < me.Offer.Count; i++)
            {
                int index = i;
                var c = me.Offer[i];
                Texts.Card(data, me, c, out string tag, out string title, out string body, out string art);
                var r = Ui.At(bottom, "Carta " + c, 0.5f, 1, (i - (me.Offer.Count - 1) / 2f) * 352, -84, 340, 460);
                r.Paint(CardColor(c.Type));
                r.Click(() => choice = index);
                Ui.At(r, "Tipo", 0.5f, 1, 0, -8, 330, 44).Write(tag, 26, Color.white, outline: true);
                var inner = Ui.At(r, "Cuerpo", 0.5f, 0, 0, 10, 320, 396);
                inner.Paint(Ui.Dark);
                Ui.At(inner, "Figura", 0.5f, 1, 0, -8, 180, 180).Paint(Color.white, art);
                Ui.At(inner, "Nombre", 0.5f, 1, 0, -192, 312, 68).Write(title, 34, Ui.Gold);
                Ui.At(inner, "Texto", 0.5f, 1, 0, -262, 300, 130).Write(body, 30, Ui.Cream, TextAnchor.UpperCenter, false);
            }
        }

        private void ShowReady()
        {
            Ui.Clear(bottom);
            Info("Arrastra tus piezas para colocarlas. Toca una para ver qué hace");
            Ui.TextButton(bottom, "¡A LUCHAR!", Ui.Green, 0.5f, 1, 0, -100, 620, 150, 64, () => choice = 0);
            var spells = Match.Players[0].Spells;
            for (int i = 0; i < spells.Count; i++)
            {
                var s = data.Spell(spells[i].Id);
                var r = Ui.At(bottom, "Hechizo", 0.5f, 1, 0, -270 - i * 116, 980, 106);
                r.Paint(Ui.Panel);
                Ui.At(r, "Figura", 0, 0.5f, 14, 0, 88, 88).Paint(Color.white, s.id);
                Ui.At(r, "Texto", 0, 0.5f, 120, 0, 840, 96).Write($"{s.name}: {Texts.Spell(s)}", 29, Ui.Cream, TextAnchor.MiddleLeft, false);
            }
        }

        private void ShowPieceInfo(Piece p)
        {
            if (info == null) return;
            var me = Match.Players[0];
            if (p == me.Champion)
            {
                var c = data.Unit(p.Id);
                info.text = me.Branch < 0 ? Texts.ChampionBase(c) : Texts.Branch(c, me.Branch, me.ChampionLevel);
            }
            else if (me.Spells.Contains(p)) info.text = Texts.Spell(data.Spell(p.Id));
            else info.text = data.Unit(p.Id).name + ": " + Texts.Troop(data.Unit(p.Id), me.Upgraded.Contains(p.Id) ? 2 : 1);
        }

        // ---------- Panel de combate ----------

        private void ShowCombatPanel()
        {
            Ui.Clear(bottom);
            for (int i = 0; i < 2; i++)
            {
                var back = Ui.At(bottom, "Fuerza", 0.5f, 1, 0, -20 - i * 92, 980, 76);
                back.Paint(new Color(0, 0, 0, 0.5f));
                var bar = Ui.Box(back, "Barra", Vector2.zero, Vector2.one, new Vector2(0, 0.5f), Vector2.zero, Vector2.zero);
                armyBars[i] = bar.Paint(i == 0 ? Ui.Blue : Ui.Red, "cuadro");
                Ui.Fill(back, "Texto").Write(i == 0 ? "Tu ejército" : "Ejército rival", 32, Color.white, outline: true);
            }
            rivalInfo = Ui.At(bottom, "Hechizos", 0.5f, 1, 0, -210, 980, 130).Write("", 34, Ui.Gold);
            combatView.OnSpell = e =>
            {
                string who = e.Value == 0 ? "Tú" : "Rival";
                if (rivalInfo != null) rivalInfo.text = $"{who}: {data.Spell(e.Id).name}";
            };
            Text label = null;
            var b = Ui.TextButton(bottom, "", Ui.Panel, 0.5f, 0, 0, 60, 320, 120, 46, () =>
            {
                speed = speed == 1 ? 2 : 1;
                combatView.Speed = speed;
                label.text = "Velocidad x" + speed;
            });
            label = b.GetComponentInChildren<Text>();
            label.text = "Velocidad x" + speed;
            label.fontSize = 38;
        }
    }
}
