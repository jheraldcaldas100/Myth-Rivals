using System.Collections;
using System.IO;
using System.Linq;
using MythRivals.Core;
using MythRivals.Game;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

/// <summary>Abre la escena real y juega como lo haría una persona, pulsando los botones. Guarda capturas en ../../artifacts/unity/capturas.</summary>
public class MatchPlayTest
{
    private static int shot;

    private static void Capture(string name)
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        var cam = Camera.main;
        var rt = new RenderTexture(540, 960, 24);
        cam.targetTexture = rt;
        Canvas.ForceUpdateCanvases();
        cam.Render();
        RenderTexture.active = rt;
        var t = new Texture2D(540, 960, TextureFormat.RGB24, false);
        t.ReadPixels(new Rect(0, 0, 540, 960), 0, 0);
        RenderTexture.active = null;
        Directory.CreateDirectory("../../artifacts/unity/capturas");
        File.WriteAllBytes($"../../artifacts/unity/capturas/{shot++:00}_{name}.png", t.EncodeToPNG());
        Object.Destroy(t);
    }

    private static Button Find(string prefix) =>
        Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Where(b => b.name.StartsWith(prefix)).OrderBy(b => b.transform.position.x).FirstOrDefault();

    [UnityTest, Timeout(300000)]
    public IEnumerator PartidaCompletaPulsandoBotones()
    {
        shot = 0;
        // Cámara en vertical desde el primer cuadro, como en un móvil.
        SceneManager.LoadScene("Juego");
        yield return null;
        var rt = new RenderTexture(540, 960, 24);
        Camera.main.targetTexture = rt;
        var game = Object.FindAnyObjectByType<GameController>();
        yield return new WaitForSecondsRealtime(0.5f);
        Capture("menu");
        Find("Mazo Zeus").onClick.Invoke();

        int round = 0, midShots = 0;
        bool moved = false;
        Time.timeScale = 6;
        float limit = Time.realtimeSinceStartup + 240;
        while (game.MatchesFinished == 0 && (game.Match == null || game.Match.Phase != Phase.Over))
        {
            Assert.Less(Time.realtimeSinceStartup, limit, "La partida no avanza");
            yield return null;
            if (game.Match == null) continue;
            Button b;
            if (game.Match.Round != round && game.Match.Phase == Phase.Draft) { round = game.Match.Round; midShots = 0; }
            if ((b = Find("Rama")) != null) { yield return null; Capture("rama"); b.onClick.Invoke(); yield return null; }
            else if ((b = Find("Carta")) != null) { yield return null; Capture("cartas_r" + round); b.onClick.Invoke(); yield return null; }
            else if ((b = Find("Boton ¡A LUCHAR!")) != null)
            {
                if (!moved)
                {
                    // Arrastre real del campeón a la esquina, en coordenadas de pantalla.
                    var board = Object.FindAnyObjectByType<BoardView>();
                    var champ = game.Match.Players[0].Champion;
                    Vector2 Screen(int c, int r) => Camera.main.WorldToScreenPoint(board.transform.TransformPoint(BoardView.ToLocal(c * 1000 + 500, r * 1000 + 500)));
                    board.PointerDown(Screen(champ.Col, champ.Row));
                    board.PointerDrag(Screen(1, 1));
                    board.PointerUp(Screen(0, 0));
                    Assert.AreEqual((0, 0), (champ.Col, champ.Row));
                    moved = true;
                }
                yield return null;
                Capture("listo_r" + round);
                b.onClick.Invoke();
                yield return null;
            }
            else if (game.Match.Phase == Phase.Combat && game.Match.Combat.Tick > 60 + midShots * 100 && midShots < 2) { midShots++; Capture("combate_r" + round); }
        }
        Time.timeScale = 1;
        yield return new WaitForSecondsRealtime(1.5f);
        Capture("final");
        Assert.AreEqual(Phase.Over, game.Match.Phase);
        Assert.IsNotNull(Find("Boton OTRA PARTIDA"));
        Find("Boton OTRA PARTIDA").onClick.Invoke();
        yield return null; yield return null;
        Assert.IsNotNull(Find("Mazo Medusa"), "Debe volver al menú");
    }
}
